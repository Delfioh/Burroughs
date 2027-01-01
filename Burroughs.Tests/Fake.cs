using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;
using Burroughs.Formats;
using SPICA.Formats.Common;
using SPICA.Formats.CtrH3D;
using SPICA.Formats.CtrH3D.Animation;
using SPICA.Formats.CtrH3D.Model;
using SPICA.Formats.CtrH3D.Model.Material;
using SPICA.Formats.CtrH3D.Model.Mesh;
using SPICA.Math3D;
using SPICA.Formats.CtrH3D.Texture;
using SPICA.PICA.Commands;
using SPICA.PICA.Converters;

namespace Burroughs.Tests;

/// <summary>Fake files in the same formats as the game: the tests do not need the dump.</summary>
internal static class Fake
{
    public static byte[] Tbcr(params (int RowSize, byte[] Rows)[] tables)
    {
        using var file = new MemoryStream();
        using var w = new BinaryWriter(file);
        int start = 12 + tables.Length * 4;
        w.Write("TBCR"u8); w.Write(start); w.Write(tables.Length);
        int at = 0;
        foreach (var t in tables) { w.Write(at); at += 16 + t.Rows.Length; }
        foreach (var t in tables) { w.Write("TBL1"u8); w.Write(t.Rows.Length); w.Write(t.RowSize); w.Write(16); w.Write(t.Rows); }
        w.Flush();
        return file.ToArray();
    }

    public static byte[] Flw0(string procedure, params (Op Op, ushort Operand, uint Wide)[] code) => Flw0(procedure, Array.Empty<int>(), code);

    /// <param name="jumps">The positions in the code that labels 0, 1, 2… point to.</param>
    public static byte[] Flw0(string procedure, int[] jumps, params (Op Op, ushort Operand, uint Wide)[] code)
    {
        using var body = new MemoryStream();
        using var b = new BinaryWriter(body);
        foreach (var i in code)
        {
            b.Write((ushort)i.Op); b.Write(i.Operand);
            if (i.Op is Op.PushI or Op.PushF) b.Write(i.Wide);
        }
        b.Flush();
        const int sections = 5, label = 32;
        int labelsAt = 32 + sections * 16, codeAt = labelsAt + label * (1 + jumps.Length), end = codeAt + (int)body.Length;
        using var file = new MemoryStream();
        using var w = new BinaryWriter(file);
        w.Write(0); w.Write(end); w.Write("FLW0"u8); w.Write(0); w.Write(sections); w.Write(0); w.Write(0); w.Write(0);
        Section(0, label, 1, labelsAt);
        Section(1, label, jumps.Length, labelsAt + label);
        Section(2, 4, (int)body.Length / 4, codeAt);
        Section(3, 1, 0, end);
        Section(4, 1, 0, end);
        var name = new byte[24];
        Encoding.ASCII.GetBytes(procedure).CopyTo(name, 0);
        w.Write(name); w.Write(0); w.Write(0);
        foreach (int to in jumps) { w.Write(new byte[24]); w.Write(to); w.Write(0); }
        w.Write(body.ToArray());
        w.Flush();
        return file.ToArray();

        void Section(int type, int size, int count, int at) { w.Write(type); w.Write(size); w.Write(count); w.Write(at); }
    }

    /// <summary>An enemy with two one-piece poses and three keys: pose 1 for 10 beats, pose 0 for 20, then from the start.</summary>
    public static byte[] Nkdw(string texture)
    {
        using var file = new MemoryStream();
        using var w = new BinaryWriter(file);
        w.Write("NKDW"u8);
        Shorts(1, 2); w.Write(2); Shorts(3, 1);
        Shorts(4, 128, 40, 40, 0, 103, 0, 96, 60, -37, 143, 175);
        var name = new byte[32];
        Encoding.ASCII.GetBytes(texture).CopyTo(name, 0);
        w.Write(name);
        for (int i = 0; i < 2; i++)
        {
            foreach (float f in new float[] { 10 + i, -20, 30, 40, 1, 2, 30, 40 }) w.Write(f);
            w.Write(new byte[] { 0, 0, (byte)(i == 0 ? 40 : 100), (byte)i, 0, (byte)(1 - i), 0, 0 });
        }
        Shorts(0, 1, 1, 1);
        foreach (var (pose, time) in new[] { (1, 0), (0, 10), (1, 30) })
        {
            Shorts(pose, 0, time, 0);
            foreach (float f in new float[] { 0, 0, 100, 100 }) w.Write(f);
        }
        Shorts(0, 3);
        w.Flush();
        return file.ToArray();

        void Shorts(params int[] values) { foreach (int v in values) w.Write((short)v); }
    }

    public static byte[] Stex(int width, int height)
    {
        var data = new byte[0x80 + width * height * 4];
        "STEX"u8.CopyTo(data);
        foreach (var (at, value) in new[] { (0x08, 0x0DE1), (0x0C, width), (0x10, height), (0x14, 0x1401), (0x18, 0x6752), (0x1C, width * height * 4), (0x20, 0x80) })
            BitConverter.TryWriteBytes(data.AsSpan(at), value);
        for (int i = 0; i < 4; i++) data[0x80 + i] = 255; // first pixel in memory: white
        return data;
    }

    /// <summary>One triangle floor and one quadrilateral floor, one wall.</summary>
    public static byte[] Map4()
    {
        using var file = new MemoryStream();
        using var w = new BinaryWriter(file);
        w.Write("MAP4"u8); w.Write(0); w.Write(0); w.Write(16);
        int at = 0x80;
        foreach (var (count, row) in new[] { (5, 16), (2, 16), (1, 24), (1, 24), (0, 24), (1, 24) })
        {
            w.Write(count > 0 ? at : 0); w.Write(count);
            at += count * row;
        }
        w.Write(new byte[0x80 - (int)file.Length]);
        foreach (var v in new[] { (0f, 0f, 0f), (0f, 0f, 1f), (1f, 0f, 1f), (1f, 0f, 0f), (0f, 1f, 0f) })
        {
            w.Write(v.Item1); w.Write(v.Item2); w.Write(v.Item3); w.Write(float.NaN);
        }
        foreach (float f in new float[] { 0, 1, 0, 0, 1, 0, 0, 0 }) w.Write(f);
        foreach (int i in new[] { 0, 1, 2, -1, 0, 0, 0, 1, 2, 3, 0, 0x101, 0, 1, 4, 4, 1, 0 }) w.Write(i);
        w.Flush();
        return file.ToArray();
    }

    /// <summary>
    /// An arm: a column 2 high, two bones, half of the vertices per bone. The animation bends the second bone by 90° in 30 frames.
    /// The texture has a different row per quadrant, to notice if it is upside down.
    /// </summary>
    /// <summary>Like the arm, but the elbow is born mirrored and rotates: it is the case where the decomposition changes its mind.</summary>
    public static H3D Mirrored()
    {
        var scene = Arm();
        var move = (H3DAnimTransform)scene.SkeletalAnimations[0].Elements[0].Content;
        Line(move.RotationX, 0, 4);
        Line(move.RotationZ, 0, 3);
        Line(move.ScaleY, -1, -1);
        return scene;

        static void Line(H3DFloatKeyFrameGroup curve, float from, float to)
        {
            curve.KeyFrames.Clear();
            curve.KeyFrames.Add(new KeyFrame(0, from));
            curve.KeyFrames.Add(new KeyFrame(30, to));
            curve.InterpolationType = H3DInterpolationType.Linear;
        }
    }

    public static H3D Arm(bool rigid = false, bool scaleCompensate = false, int color = 0)
    {
        var scene = new H3D();
        var model = new H3DModel { Name = "braccio" };
        scene.Models.Add(model);
        var bones = new[]
        {
            new H3DBone(Vector3.Zero, Vector3.Zero, Vector3.One, "spalla", -1),
            new H3DBone(new Vector3(0, 1, 0), Vector3.Zero, Vector3.One, "gomito", 0),
        };
        if (scaleCompensate) bones[1].Flags = H3DBoneFlags.IsSegmentScaleCompensate;
        bones[0].InverseTransform = Moved(0);
        bones[1].InverseTransform = Moved(-1);
        foreach (var b in bones) model.Skeleton.Add(b);

        var material = new H3DMaterial { Name = "pelle", Texture0Name = "quadranti" };
        material.EnabledTextures[0] = true;
        material.MaterialParams.TextureCoords[0].Scale = Vector2.One;
        material.TextureMappers[0].WrapU = material.TextureMappers[0].WrapV = PICATextureWrap.Repeat;
        model.Materials.Add(material);

        var vertices = new List<PICAVertex>();
        for (int y = 0; y <= 2; y++)
            for (int x = 0; x < 2; x++)
            {
                int bone = y == 2 ? 1 : 0;
                var v = new PICAVertex
                {
                    Position = new Vector4(x - 0.5f, rigid ? y - bone : y, 0, 1), Normal = new Vector4(0, 0, 1, 0),
                    TexCoord0 = new Vector4(x, y / 2f, 0, 0), Color = new Vector4(1, 0, 1, 0),
                };
                v.Indices[0] = bone;
                v.Weights[0] = 1;
                vertices.Add(v);
            }
        var indices = new ushort[] { 0, 1, 2, 1, 3, 2, 2, 3, 4, 3, 5, 4 };
        var names = new List<PICAAttributeName> { PICAAttributeName.Position, PICAAttributeName.Normal, PICAAttributeName.TexCoord0, PICAAttributeName.BoneIndex };
        if (!rigid) names.Add(PICAAttributeName.BoneWeight);
        var sub = new H3DSubMesh(indices, new ushort[] { 0, 1 }, rigid ? H3DSubMeshSkinning.Rigid : H3DSubMeshSkinning.Smooth);
        var attributes = PICAAttribute.GetAttributes(names.ToArray());
        if (color > 0) attributes.Add(new PICAAttribute { Name = PICAAttributeName.Color, Format = PICAAttributeFormat.Ubyte, Elements = color, Scale = 1 / 255f });
        var mesh = new H3DMesh(vertices, attributes, new List<H3DSubMesh> { sub });
        model.Meshes.Add(mesh);

        // 8x8 RGBA8 in the 3DS tiled order: here the first small tile is enough, all red except pixel 0.
        var raw = new byte[8 * 8 * 4];
        for (int i = 0; i < 64; i++) { raw[i * 4] = 255; raw[i * 4 + 3] = 255; }
        (raw[1], raw[2], raw[3]) = (0, 255, 0); // pixel (0, 0), green: A B G R
        scene.Textures.Add(new H3DTexture { Name = "quadranti", Width = 8, Height = 8, Format = PICATextureFormat.RGBA8, RawBuffer = raw });

        var bend = new H3DAnimTransform();
        bend.RotationZ.KeyFrames.Add(new KeyFrame(0, 0));
        bend.RotationZ.KeyFrames.Add(new KeyFrame(30, MathF.PI / 2));
        bend.RotationZ.InterpolationType = H3DInterpolationType.Linear;
        bend.RotationZ.StartFrame = 0;
        bend.RotationZ.EndFrame = 30;
        var animation = new H3DAnimation { Name = "piega", FramesCount = 30, AnimationType = H3DAnimationType.Skeletal };
        animation.Elements.Add(new H3DAnimationElement { Name = "gomito", TargetType = H3DTargetType.Bone, PrimitiveType = H3DPrimitiveType.Transform, Content = bend });
        scene.SkeletalAnimations.Add(animation);
        return scene;

        static Matrix3x4 Moved(float y) => new(Matrix4x4.CreateTranslation(0, y, 0));
    }
}
