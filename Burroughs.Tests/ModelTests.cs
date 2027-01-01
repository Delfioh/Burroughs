using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text.Json.Nodes;
using Burroughs.Models;
using Xunit;

namespace Burroughs.Tests;

public class ModelTests
{
    /// <summary>Redoes the calculations of a glTF reader, without using anything of the one that wrote it.</summary>
    private sealed class Glb
    {
        public readonly JsonNode Json;
        private readonly byte[] _bin;

        public Glb(byte[] data)
        {
            Assert.Equal(data.Length, BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(8)));
            int n = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(12));
            Json = JsonNode.Parse(data.AsSpan(20, n))!;
            _bin = data[(28 + n)..];
            Assert.Equal(_bin.Length, (int)Json["buffers"]![0]!["byteLength"]!);
        }

        public byte[] View(int i)
        {
            var v = Json["bufferViews"]![i]!;
            return _bin.AsSpan((int)v["byteOffset"]!, (int)v["byteLength"]!).ToArray();
        }

        public float[] Floats(JsonNode accessor) =>
            View((int)Json["accessors"]![(int)accessor]!["bufferView"]!).Chunk(4).Select(b => BitConverter.ToSingle(b)).ToArray();

        public ushort[] Shorts(JsonNode accessor) =>
            View((int)Json["accessors"]![(int)accessor]!["bufferView"]!).Chunk(2).Select(b => BitConverter.ToUInt16(b)).ToArray();

        /// <summary>Matrix of the node in the world, with the animation at the given frame (−1: at rest).</summary>
        public Matrix4x4 World(int node, int frame)
        {
            var n = Json["nodes"]![node]!;
            var t = n["translation"]!.AsArray().Select(x => (float)x!).ToArray();
            var r = n["rotation"]!.AsArray().Select(x => (float)x!).ToArray();
            var s = n["scale"]!.AsArray().Select(x => (float)x!).ToArray();
            if (frame >= 0)
                foreach (var c in Json["animations"]![0]!["channels"]!.AsArray().Where(c => (int)c!["target"]!["node"]! == node))
                {
                    var values = Floats(Json["animations"]![0]!["samplers"]![(int)c!["sampler"]!]!["output"]!);
                    string path = (string)c["target"]!["path"]!;
                    int width = path == "rotation" ? 4 : 3;
                    var at = values.Skip(frame * width).Take(width).ToArray();
                    if (path == "rotation") r = at; else if (path == "scale") s = at; else t = at;
                }
            var local = Matrix4x4.CreateScale(s[0], s[1], s[2]) * Matrix4x4.CreateFromQuaternion(new Quaternion(r[0], r[1], r[2], r[3]))
                * Matrix4x4.CreateTranslation(t[0], t[1], t[2]);
            var nodes = Json["nodes"]!.AsArray();
            for (int p = 0; p < nodes.Count; p++)
                if (nodes[p]!["children"] is JsonArray kids && kids.Any(k => (int)k! == node) && nodes[p]!["translation"] != null)
                    return local * World(p, frame);
            return local;
        }

        public Vector3[] Skinned(int frame)
        {
            var a = Json["meshes"]![0]!["primitives"]![0]!["attributes"]!;
            var p = Floats(a["POSITION"]!);
            var j = Shorts(a["JOINTS_0"]!);
            var w = Floats(a["WEIGHTS_0"]!);
            var inverse = Floats(Json["skins"]![0]!["inverseBindMatrices"]!).Chunk(16).Select(m => new Matrix4x4(
                m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15])).ToArray();
            return Enumerable.Range(0, p.Length / 3).Select(v =>
            {
                var sum = Vector3.Zero;
                for (int k = 0; k < 4; k++)
                    if (w[v * 4 + k] > 0)
                        sum += w[v * 4 + k] * Vector3.Transform(new Vector3(p[v * 3], p[v * 3 + 1], p[v * 3 + 2]),
                            inverse[j[v * 4 + k]] * World(j[v * 4 + k], frame));
                return sum;
            }).ToArray();
        }
    }

    private static void Near(Vector3 expected, Vector3 actual) =>
        Assert.True((expected - actual).Length() < 1e-3f, $"atteso {expected}, trovato {actual}");

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]  // rigid skin: same vertices, written in the bone's coordinates
    [InlineData(false, true)]
    public void IlBraccioSiPiega(bool rigid, bool compensate)
    {
        var result = GlbWriter.Write(Fake.Arm(rigid, compensate));
        Assert.Equal((4, 2, 1), (result.Triangles, result.Bones, result.Animations));
        var glb = new Glb(result.Data);
        var rest = glb.Skinned(-1);
        Assert.Contains(rest, v => (v - new Vector3(0.5f, 2, 0)).Length() < 1e-3f);
        Assert.Equal(rest.Length, glb.Skinned(0).Zip(rest).Count(p => (p.First - p.Second).Length() < 1e-3f));

        // After 90° around Z, with the elbow at (0,1): (±0.5, 2) goes to (−1, 1±0.5). The rest does not move.
        int right = Array.FindIndex(rest, v => v.X > 0 && v.Y > 1.5f), left = Array.FindIndex(rest, v => v.X < 0 && v.Y > 1.5f);
        var bent = glb.Skinned(30);
        Near(new Vector3(-1, 1.5f, 0), bent[right]);
        Near(new Vector3(-1, 0.5f, 0), bent[left]);
        Near(rest[Array.FindIndex(rest, v => v.Y < 0.5f)], bent[Array.FindIndex(rest, v => v.Y < 0.5f)]);
        // Halfway: 45°, that is a real rotation and not an average of positions.
        float h = MathF.Sqrt(0.5f);
        Near(new Vector3(0.5f * h - h, 1 + 0.5f * h + h, 0), glb.Skinned(15)[right]);
    }

    /// <summary>Times and values of a channel of the first animation.</summary>
    private static (float[] Times, float[][] Values) Track(Glb glb, int node, string path)
    {
        var a = glb.Json["animations"]![0]!;
        var c = a["channels"]!.AsArray().Single(c => (int)c!["target"]!["node"]! == node && (string)c["target"]!["path"]! == path)!;
        var s = a["samplers"]![(int)c["sampler"]!]!;
        return (glb.Floats(s["input"]!), glb.Floats(s["output"]!).Chunk(path == "rotation" ? 4 : 3).ToArray());
    }

    [Fact]
    public void LePartiSpecchiateNonFannoPiroette()
    {
        var glb = new Glb(GlbWriter.Write(Fake.Mirrored()).Data);
        var turns = Track(glb, 1, "rotation").Values;
        for (int f = 1; f < turns.Length; f++)
        {
            float dot = MathF.Abs(turns[f - 1].Zip(turns[f]).Sum(p => p.First * p.Second));
            Assert.True(2 * MathF.Acos(MathF.Min(1, dot)) < 0.3f, $"jump at frame {f}");
        }
        // And the matrix stays the right one: mirror, then rotation.
        var expected = Matrix4x4.CreateScale(1, -1, 1) * Matrix4x4.CreateRotationX(4 * 0.5f) * Matrix4x4.CreateRotationZ(3 * 0.5f)
            * Matrix4x4.CreateTranslation(0, 1, 0);
        var found = glb.World(1, 15);
        Near(Vector3.Transform(new Vector3(1, 2, 3), expected), Vector3.Transform(new Vector3(1, 2, 3), found));
    }

    /// <summary>If only the scale of a mirrored bone moves, the rotation must be written too, although still: the loader would have chosen another.</summary>
    [Fact]
    public void UnOssoSpecchiatoScriveGiroEScalaInsieme()
    {
        var scene = Fake.Mirrored();
        var bone = scene.Models[0].Skeleton[1];
        bone.Scale = new Vector3(1, -1, 1);
        bone.InverseTransform = new SPICA.Math3D.Matrix3x4(new Matrix4x4(1, 0, 0, 0, 0, -1, 0, 0, 0, 0, 1, 0, 0, 1, 0, 1)); // its own inverse
        var move = (SPICA.Formats.CtrH3D.Animation.H3DAnimTransform)scene.SkeletalAnimations[0].Elements[0].Content;
        move.RotationX.KeyFrames.Clear();
        move.RotationZ.KeyFrames.Clear();
        move.ScaleY.KeyFrames[1] = new SPICA.Formats.Common.KeyFrame(30, -3);
        var glb = new Glb(GlbWriter.Write(scene).Data);
        Assert.Equal(Track(glb, 1, "scale").Times.Length, Track(glb, 1, "rotation").Times.Length);
    }

    [Fact]
    public void GliScattiRestanoScatti()
    {
        var scene = Fake.Arm();
        var curve = ((SPICA.Formats.CtrH3D.Animation.H3DAnimTransform)scene.SkeletalAnimations[0].Elements[0].Content).RotationZ;
        curve.KeyFrames.Insert(1, new SPICA.Formats.Common.KeyFrame(10, 1));
        curve.InterpolationType = SPICA.Formats.CtrH3D.Animation.H3DInterpolationType.Step;
        var (times, values) = Track(new Glb(GlbWriter.Write(scene).Data), 1, "rotation");
        // Still at zero until just before frame 10, then straight to the new value.
        int at = Array.FindIndex(times, t => t >= 10 / 30f - 1e-5f);
        Assert.InRange(times[at] - times[at - 1], 0, 0.0001f);
        Assert.Equal(0, values[at - 1][2], 4);
        Assert.Equal(MathF.Sin(0.5f), values[at][2], 4);
        Assert.True(times.Zip(times.Skip(1)).All(p => p.First < p.Second));
        // A smooth curve gets no extra keys.
        Assert.Equal(31, Track(new Glb(GlbWriter.Write(Fake.Arm()).Data), 1, "rotation").Times.Length);
    }

    [Fact]
    public void LePartiNascosteSiSanno()
    {
        var scene = Fake.Arm();
        var model = scene.Models[0];
        model.MeshNodesTree = new SPICA.Formats.CtrH3D.H3DPatriciaTree { "pannello" };
        model.MeshNodesVisibility.Add(false);
        var curve = new SPICA.Formats.CtrH3D.Animation.H3DAnimBoolean();
        curve.Values.AddRange(new[] { false, true, true, false });
        var animation = new SPICA.Formats.CtrH3D.Animation.H3DAnimation { Name = "piega", FramesCount = 4 };
        animation.Elements.Add(new SPICA.Formats.CtrH3D.Animation.H3DAnimationElement { Name = "pannello", Content = curve });
        scene.VisibilityAnimations.Add(animation);
        JsonNode Data() => new Glb(GlbWriter.Write(scene).Data).Json["nodes"]!.AsArray()[^1]!["extras"]!["visibility"]!;
        Assert.Equal("mesh_0_0", (string)Data()["hidden"]![0]!);
        Assert.Equal("0110", (string)Data()["animations"]!["piega"]!["mesh_0_0"]!);
        // Other files give the number of the piece instead of the name of the group.
        animation.Elements[0].Name = "Meshes[0]";
        Assert.Equal("0110", (string)Data()["animations"]!["piega"]!["mesh_0_0"]!);
        animation.Elements[0].Name = "Meshes[5]";
        Assert.Empty(Data()["animations"]!.AsObject());
    }

    [Fact]
    public void LaTextureNonECapovolta()
    {
        // On the 3DS the first pixel in memory is top left, but v = 0 is the bottom.
        var glb = new Glb(GlbWriter.Write(Fake.Arm()).Data);
        var (width, height, rgba) = Decode(glb.View((int)glb.Json["images"]![0]!["bufferView"]!));
        Assert.Equal((8, 8), (width, height));
        var greens = Enumerable.Range(0, 64).Where(i => rgba[i * 4 + 1] == 255 && rgba[i * 4] == 0).ToArray();
        Assert.Equal(new[] { 0 }, greens);

        var a = glb.Json["meshes"]![0]!["primitives"]![0]!["attributes"]!;
        var p = glb.Floats(a["POSITION"]!);
        var uv = glb.Floats(a["TEXCOORD_0"]!);
        int corner = Enumerable.Range(0, p.Length / 3).Single(v => p[v * 3] < 0 && p[v * 3 + 1] == 0);
        Assert.Equal((0f, 1f), (uv[corner * 2], uv[corner * 2 + 1])); // glTF: v = 1 is the bottom
    }

    private static (int, int, byte[]) Decode(byte[] png)
    {
        int w = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), h = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
        int n = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33));
        using var z = new ZLibStream(new MemoryStream(png, 41, n), CompressionMode.Decompress);
        using var raw = new MemoryStream();
        z.CopyTo(raw);
        return (w, h, raw.ToArray().Chunk(1 + w * 4).SelectMany(r => r.Skip(1)).ToArray());
    }

    [Fact]
    public void IlModelloPuoStareInFondoAlFile()
    {
        // In the real .bam files the CGFX comes after the effects: looking for it only at the start lost 844 out of 852.
        Assert.Empty(CgfxFile.Find("ATBC, e basta"u8));
        Assert.Null(CgfxFile.Open(new byte[32]));
        var bam = new byte[9000];
        "ATBC"u8.CopyTo(bam);
        "CGFX, ma è una scritta"u8.CopyTo(bam.AsSpan(100));
        Head(5000, 64);
        Head(6000, 200);
        Head(8990 - 20, 5000); // it goes past the file: it is not a model
        Assert.Equal(new[] { (5000, 64), (6000, 200) }, CgfxFile.Find(bam));

        void Head(int at, int size)
        {
            "CGFX"u8.CopyTo(bam.AsSpan(at));
            (bam[at + 4], bam[at + 5]) = (0xFF, 0xFE);
            BitConverter.TryWriteBytes(bam.AsSpan(at + 12), size);
        }
    }

    [Fact]
    public void TintaEColoriDeiVertici()
    {
        var scene = Fake.Arm();
        var p = scene.Models[0].Materials[0].MaterialParams;
        for (int i = 0; i < 6; i++)
        {
            p.TexEnvStages[i].Source.Color[0] = p.TexEnvStages[i].Source.Alpha[0] = SPICA.PICA.Commands.PICATextureCombinerSource.Previous;
            p.TexEnvStages[i].Combiner.Color = p.TexEnvStages[i].Combiner.Alpha = SPICA.PICA.Commands.PICATextureCombinerMode.Replace;
        }
        // Texture times constant: the tint is the constant.
        var stage = p.TexEnvStages[0];
        stage.Source.Color[0] = SPICA.PICA.Commands.PICATextureCombinerSource.Texture0;
        stage.Source.Color[1] = SPICA.PICA.Commands.PICATextureCombinerSource.Constant;
        stage.Combiner.Color = SPICA.PICA.Commands.PICATextureCombinerMode.Modulate;
        stage.Source.Alpha[0] = SPICA.PICA.Commands.PICATextureCombinerSource.Texture0;
        // The real constant is among the colors of the material; the one written in the stage, in the game's files, is always black.
        stage.Color = new SPICA.Math3D.RGBA(0, 0, 0, 255);
        p.Constant0Assignment = 0;
        p.Constant0Color = new SPICA.Math3D.RGBA(255, 0, 255, 255);
        var tint = new Glb(GlbWriter.Write(scene).Data).Json["materials"]![0]!["pbrMetallicRoughness"]!["baseColorFactor"]!.AsArray();
        Assert.Equal(new[] { 1f, 0f, 1f, 1f }, tint.Select(x => (float)x!));

        // Black with everything on: it is not a black material, it is a color that cannot be computed here.
        p.Constant0Color = new SPICA.Math3D.RGBA(0, 0, 0, 255);
        var unsure = GlbWriter.Write(scene);
        Assert.Contains(unsure.Notes, n => n.Contains("computed or animated"));
    }

    /// <summary>Without opacity a vertex is solid; with opacity at zero it is really transparent.</summary>
    [Theory]
    [InlineData(3, 1f)]
    [InlineData(4, 0f)]
    public void A_color_without_alpha_is_opaque(int elements, float alpha)
    {
        var glb = GlbWriter.Write(Fake.Arm(color: elements), stages: true).Data;
        int length = BitConverter.ToInt32(glb, 12);
        var json = new Glb(glb).Json;
        var at = json["accessors"]![(int)json["meshes"]![0]!["primitives"]![0]!["attributes"]!["COLOR_0"]!]!;
        int from = 28 + length + (int?)json["bufferViews"]![(int)at["bufferView"]!]!["byteOffset"] ?? 0;
        Assert.Equal(alpha, BitConverter.ToSingle(glb, from + 12));
    }

    [Fact]
    public void Bones_that_face_the_camera_are_named()
    {
        var scene = Fake.Arm();
        Assert.Null(new Glb(GlbWriter.Write(scene, stages: true).Data).Json["nodes"]!.AsArray().Last()!["extras"]?["boards"]);
        scene.Models[0].Skeleton[1].BillboardMode = SPICA.Formats.CtrH3D.Model.H3DBillboardMode.ScreenViewpoint;
        var boards = new Glb(GlbWriter.Write(scene, stages: true).Data).Json["nodes"]!.AsArray().Select(n => n!["extras"]?["boards"]).Single(b => b != null)!;
        Assert.Equal("ScreenViewpoint", (string)boards["gomito"]!);
        Assert.Single(boards.AsObject());
    }

    /// <summary>A made-up animation of a single bone, three matrices: SPICA recognizes the type and leaves the list empty.</summary>
    [Fact]
    public void Tracks_made_of_matrices_are_filled_in()
    {
        var d = new byte[0xF8];
        void I(int at, int v) => BitConverter.GetBytes(v).CopyTo(d, at);
        void F(int at, float v) => BitConverter.GetBytes(v).CopyTo(d, at);
        "CANM"u8.CopyTo(d); I(8, 0x18 - 8); "apre"u8.CopyTo(d.AsSpan(0x18));
        "DICT"u8.CopyTo(d.AsSpan(0x20)); I(0x28, 1); I(0x20 + 0x1C + 12, 0x50 - 0x48);
        I(0x54, 0xF0 - 0x54); I(0x58, 9); F(0x60, 0); F(0x64, 1); "asse"u8.CopyTo(d.AsSpan(0xF0));
        for (int f = 0; f < 2; f++) for (int k = 0; k < 12; k++) F(0x6C + f * 48 + k * 4, f * 100 + k);

        var track = new SPICA.Formats.CtrH3D.Animation.H3DAnimMtxTransform();
        var animation = new SPICA.Formats.CtrH3D.Animation.H3DAnimation { Name = "apre" };
        animation.Elements.Add(new SPICA.Formats.CtrH3D.Animation.H3DAnimationElement { Name = "asse", Content = track });
        var scene = new SPICA.Formats.CtrH3D.H3D();
        scene.SkeletalAnimations.Add(animation);
        CgfxFile.FillMatrices(scene, d);

        Assert.Equal(2, track.Frames.Count); // the third is past the end of the file: it stops, it does not invent
        var m = track.Frames[1];
        Assert.Equal((100f, 104f, 108f), (m.M11, m.M12, m.M13)); // rows of the file = columns of SPICA
        Assert.Equal((103f, 107f, 111f), (m.M41, m.M42, m.M43));
    }
}
