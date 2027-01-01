using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json.Nodes;
using SPICA.Formats.CtrH3D;
using SPICA.Formats.CtrH3D.Animation;
using SPICA.Formats.CtrH3D.Model;
using SPICA.Formats.CtrH3D.Model.Material;
using SPICA.Formats.CtrH3D.Model.Mesh;
using SPICA.Formats.CtrH3D.Texture;
using SPICA.PICA.Commands;
using SPICA.PICA.Converters;

namespace Burroughs.Models;

public sealed class GlbResult
{
    public byte[] Data { get; init; } = System.Array.Empty<byte>();
    public int Triangles { get; init; }
    public int Bones { get; init; }
    public int Animations { get; init; }
    /// <summary>Ciò che nel GLB non è come nel gioco.</summary>
    public IReadOnlyList<string> Notes { get; init; } = System.Array.Empty<string>();
}

/// <summary>
/// Scrive un modello 3DS come GLB: geometria, scheletro, animazioni scheletriche, prima texture di ogni materiale.
/// I materiali escono senza luci (KHR_materials_unlit): gli shader del 3DS vanno rifatti in Godot, qui non si imitano.
/// </summary>
public sealed class GlbWriter
{
    /// <summary>In coda al nome dei materiali che sommano la luce invece di coprire.</summary>
    public const string AdditiveSuffix = "#add";
    private const int Float = 5126, UShort = 5123;

    private readonly H3D _scene;
    private readonly H3DModel _model;
    private readonly float _fps;
    private readonly MemoryStream _bin = new();
    private readonly JsonArray _views = new(), _accessors = new(), _nodes = new(), _meshes = new(), _materials = new(),
        _textures = new(), _samplers = new(), _images = new(), _animations = new(), _skins = new();
    private readonly Dictionary<string, (int Image, bool Alpha)> _imageOf = new();
    private readonly SortedSet<string> _notes = new(StringComparer.Ordinal);
    private Matrix4x4[] _bind = System.Array.Empty<Matrix4x4>(), _inverseBind = System.Array.Empty<Matrix4x4>();
    private int _triangles;

    private readonly bool _draft;
    private readonly bool _stages, _figure;
    private Vector3? _around;
    private MaterialTint[] _tints = System.Array.Empty<MaterialTint>();

    private GlbWriter(H3D scene, H3DModel model, float fps, bool draft, bool stages, bool figure) =>
        (_scene, _model, _fps, _draft, _stages, _figure) = (scene, model, fps, draft, stages, figure);

    /// <param name="fps">Fotogrammi al secondo delle animazioni: il file non lo dice.</param>
    /// <param name="draft">Solo per contare: le texture si decodificano ma non si comprimono in PNG, che è la parte lenta.</param>
    /// <param name="stages">
    /// Per chi esegue gli stadi del 3DS come il visore: ogni materiale porta negli "extras" il suo shader e tutte le sue
    /// texture, le coordinate restano quelle del file e i colori dei vertici non passano per lo spazio lineare.
    /// Un programma qualsiasi lo apre lo stesso, ma con texture spostate e colori un po' slavati.
    /// </param>
    /// <param name="light">Le luci del posto, da mettere accanto al modello.</param>
    /// <param name="figure">Chi cammina prende tre luci sue, e riflette: vedi <see cref="StageShader.Write"/>.</param>
    public static GlbResult Write(H3D scene, int modelIndex = 0, float fps = 30, bool draft = false, bool stages = false, StageLight? light = null, bool figure = false) =>
        new GlbWriter(scene, scene.Models[modelIndex], fps, draft, stages, figure).Build(light);

    /// <summary>In un file con più modelli, l'animazione che porta il nome di uno è solo sua: le morti dei boss sono fatte così.</summary>
    private bool Mine(string animation) => _scene.Models.Count < 2 || animation == _model.Name || !_scene.Models.Any(m => m.Name == animation);

    private GlbResult Build(StageLight? light)
    {
        _around = light?.Around;
        int bones = _model.Skeleton.Count;
        ReadBind();

        // Nodi 0..n-1: le ossa, con gli stessi indici del modello. Poi la radice e le mesh.
        var rest = new Matrix4x4[bones];
        for (int i = 0; i < bones; i++)
        {
            int parent = _model.Skeleton[i].ParentIndex;
            rest[i] = parent < 0 ? _bind[i] : _bind[i] * _inverseBind[parent];
            var node = new JsonObject { ["name"] = Unique(_model.Skeleton[i].Name, i) };
            var (s, r, t) = Split(rest[i]);
            node["translation"] = Array(t.X, t.Y, t.Z);
            node["rotation"] = Array(r.X, r.Y, r.Z, r.W);
            node["scale"] = Array(s.X, s.Y, s.Z);
            _nodes.Add((JsonNode)node);
        }
        for (int i = 0; i < bones; i++)
        {
            var children = Enumerable.Range(0, bones).Where(c => _model.Skeleton[c].ParentIndex == i).ToArray();
            if (children.Length > 0) _nodes[i]!["children"] = Array(children);
        }

        if (bones > 0)
            _skins.Add((JsonNode)new JsonObject
            {
                ["joints"] = Array(Enumerable.Range(0, bones).ToArray()),
                ["inverseBindMatrices"] = Accessor(_inverseBind.SelectMany(Floats).ToArray(), "MAT4", 16),
            });

        _tints = _model.Materials.Select((m, i) => MaterialTint.Read(m,
            _model.Meshes.Any(x => x.MaterialIndex == i && Has(x, PICAAttributeName.Color)))).ToArray();
        for (int m = 0; m < _model.Materials.Count; m++) AddMaterial(_model.Materials[m], _tints[m]);
        var top = Enumerable.Range(0, bones).Where(i => _model.Skeleton[i].ParentIndex < 0).ToList();
        var groups = new List<(string, int)>();
        // Chi copre chi, come la chiave del gioco (0x003F8910): strato, precedenza di cui contano solo quattro bit, materiale; a pari merito stesso posto, e decide la distanza.
        var keys = _model.Meshes.Select(m => (m.Layer, m.Priority & 15, m.MaterialIndex)).ToArray();
        var order = keys.Distinct().Order().ToArray();
        for (int m = 0; m < _model.Meshes.Count; m++) AddMesh(m, System.Array.IndexOf(order, keys[m]), top, groups);
        for (int a = 0; a < _scene.SkeletalAnimations.Count && bones > 0; a++) if (Mine(_scene.SkeletalAnimations[a].Name)) AddAnimation(a, rest);

        var root = new JsonObject { ["name"] = _model.Name ?? "modello", ["children"] = Array(top.ToArray()) };
        var world = SkeletonPose.Affine(_model.WorldTransform);
        // Molti file lasciano a zero la trasformazione del modello: vuol dire "nessuna".
        if (Matrix4x4.Invert(world, out _) && world != Matrix4x4.Identity) root["matrix"] = Array(Floats(world).ToArray());
        var extras = new JsonObject();
        if (Visibility(groups) is { } visibility) extras["visibility"] = visibility;
        var boards = _model.Skeleton.Where(b => b.BillboardMode != H3DBillboardMode.Off).ToArray();
        if (_stages && boards.Length > 0) extras["boards"] = new JsonObject(boards.Select(b => KeyValuePair.Create(b.Name, (JsonNode?)JsonValue.Create(b.BillboardMode.ToString()))));
        if (light != null) extras["light"] = light.ToJson();
        if (_stages)
        {
            var motions = _scene.MaterialAnimations.Where(a => Mine(a.Name)).Select(a => (a.Name, Motion: Motion(a))).Where(m => m.Motion != null).ToArray();
            // Di solito ce n'è una sola, e gira per conto suo. Chi ne ha di più (forzieri, cristalli) le lega ai gesti: vanno per nome.
            if (motions.Length > 0) extras["motion"] = motions[0].Motion;
            if (motions.Length > 1) extras["motions"] = new JsonObject(motions.Skip(1).DistinctBy(m => m.Name).Select(m => KeyValuePair.Create(m.Name, (JsonNode?)m.Motion)));
        }
        if (extras.Count > 0) root["extras"] = extras;
        _nodes.Add((JsonNode)root);

        var gltf = new JsonObject
        {
            ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = "Pocky, Burroughs.Models" },
            ["scene"] = 0,
            ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = Array(_nodes.Count - 1) }),
        };
        if (_materials.Count > 0) gltf["extensionsUsed"] = new JsonArray("KHR_materials_unlit");
        foreach (var (name, list) in new[]
                 {
                     ("nodes", _nodes), ("meshes", _meshes), ("materials", _materials), ("textures", _textures),
                     ("samplers", _samplers), ("images", _images), ("skins", _skins), ("animations", _animations),
                     ("accessors", _accessors), ("bufferViews", _views),
                 })
            if (list.Count > 0) gltf[name] = list;
        Pad(_bin, 0);
        if (_bin.Length > 0) gltf["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = _bin.Length });

        return new GlbResult
        {
            Data = Pack(gltf, _bin.ToArray()), Triangles = _triangles, Bones = bones, Animations = _animations.Count, Notes = _notes.ToArray(),
        };
    }

    // ----- Scheletro -----

    private void ReadBind()
    {
        int n = _model.Skeleton.Count;
        _bind = new Matrix4x4[n];
        _inverseBind = new Matrix4x4[n];
        var done = new bool[n];
        for (int i = 0; i < n; i++) Resolve(i, 0);

        Matrix4x4 Resolve(int i, int depth)
        {
            if (done[i]) return _bind[i];
            if (depth > n) throw new InvalidDataException("Lo scheletro ha un ciclo.");
            var bone = _model.Skeleton[i];
            if (bone.ParentIndex >= n) throw new InvalidDataException($"Genitore inesistente per l'osso {i}.");
            var up = bone.ParentIndex < 0 ? Matrix4x4.Identity : Resolve(bone.ParentIndex, depth + 1);
            _inverseBind[i] = SkeletonPose.Affine(bone.InverseTransform);
            if (!Matrix4x4.Invert(_inverseBind[i], out _bind[i]))
            {
                _bind[i] = bone.Transform * up;
                if (!Matrix4x4.Invert(_bind[i], out _inverseBind[i]))
                    throw new InvalidDataException($"Osso {i} schiacciato a zero.");
                _notes.Add("posa di riposo ricostruita per alcune ossa");
            }
            done[i] = true;
            return _bind[i];
        }
    }

    private void AddAnimation(int index, Matrix4x4[] rest)
    {
        var animation = _scene.SkeletalAnimations[index];
        var pose = new SkeletonPose(_model, animation);
        if (pose.Matched == 0) { _notes.Add("animazioni che non riguardano questo scheletro, saltate"); return; }
        if (pose.Unmatched > 0) _notes.Add("alcune tracce non trovano il loro osso");
        if (!float.IsFinite(animation.FramesCount) || animation.FramesCount is < 0 or > 36000)
            throw new InvalidDataException($"Animazione lunga {animation.FramesCount} fotogrammi.");

        // Un campione per fotogramma del gioco: è quanto il 3DS mostra davvero. Un secondo subito prima del fotogramma
        // dopo dice se il valore ci arriva scorrendo o a scatto: gli scatti non vanno ammorbiditi.
        int last = (int)MathF.Ceiling(animation.FramesCount);
        float At(int f) => MathF.Min(f, animation.FramesCount);
        float Before(int f) => At(f) + (At(f + 1) - At(f)) * 0.999f;
        var poses = new Matrix4x4[last + 1][];
        var ends = new Matrix4x4[last][];
        for (int f = 0; f <= last; f++) poses[f] = pose.Local(At(f));
        for (int f = 0; f < last; f++) ends[f] = pose.Local(Before(f));

        var samplers = new JsonArray();
        var channels = new JsonArray();
        var times = new Dictionary<string, int>();
        for (int bone = 0; bone < pose.Count; bone++)
        {
            var (s0, r0, t0) = Split(rest[bone]);
            var parts = new (Vector3 S, Quaternion R, Vector3 T)[last + 1];
            var closing = new (Vector3 S, Quaternion R, Vector3 T)[last];
            var (s, r) = (s0, r0);
            for (int f = 0; f <= last; f++)
            {
                parts[f] = Split(poses[f][bone], s, r);
                (s, r) = (parts[f].S, parts[f].R);
                if (f < last) closing[f] = Split(ends[f][bone], s, r);
            }
            bool between = pose.HasBetween(bone);
            Channel(bone, "translation", between, parts.Select(p => Row(p.T)).ToArray(), closing.Select(p => Row(p.T)).ToArray(), Row(t0));
            // Un osso specchiato a riposo: chi carica ricava giro e scala dalla matrice e ne sceglie un'altra coppia. Se poi si muove
            // solo una delle due, l'altra non le corrisponde più: qui si scrivono insieme o per niente.
            bool mirrored = (s0.X < 0 || s0.Y < 0 || s0.Z < 0) && parts.Any(p => Far(Row(p.R), Row(r0)) >= 1e-5f || Far(Row(p.S), Row(s0)) >= 1e-5f);
            Channel(bone, "rotation", between, parts.Select(p => Row(p.R)).ToArray(), closing.Select(p => Row(p.R)).ToArray(), Row(r0), mirrored);
            Channel(bone, "scale", between, parts.Select(p => Row(p.S)).ToArray(), closing.Select(p => Row(p.S)).ToArray(), Row(s0), mirrored);
        }
        if (channels.Count == 0) { _notes.Add("animazioni che lasciano tutto fermo, saltate"); return; }
        _animations.Add((JsonNode)new JsonObject
        {
            ["name"] = string.IsNullOrEmpty(animation.Name) ? $"anim_{index}" : animation.Name,
            ["samplers"] = samplers, ["channels"] = channels,
        });

        void Channel(int bone, string path, bool between, float[][] values, float[][] ends, float[] still, bool always = false)
        {
            if (!always && values.All(v => Far(v, still) < 1e-5f)) return;
            var at = new List<float>();
            var to = new List<float>();
            for (int f = 0; f <= last; f++)
            {
                at.Add(At(f) / _fps);
                to.AddRange(values[f]);
                // A scatto: un attimo prima del fotogramma dopo il valore è ancora quello di adesso.
                if (f == last || !between || Before(f) <= At(f)) continue;
                float jump = Far(values[f], values[f + 1]);
                if (jump < 1e-4f || Far(ends[f], values[f]) > jump * 0.1f) continue;
                at.Add(Before(f) / _fps);
                to.AddRange(values[f]);
            }
            string key = string.Join(' ', at);
            if (!times.TryGetValue(key, out int time)) times[key] = time = Accessor(at.ToArray(), "SCALAR", 1, bounds: true);
            channels.Add((JsonNode)new JsonObject
            {
                ["sampler"] = samplers.Count,
                ["target"] = new JsonObject { ["node"] = bone, ["path"] = path },
            });
            samplers.Add((JsonNode)new JsonObject
            {
                ["input"] = time, ["output"] = Accessor(to.ToArray(), still.Length == 4 ? "VEC4" : "VEC3", still.Length), ["interpolation"] = "LINEAR",
            });
        }

        static float Far(float[] a, float[] b)
        {
            float most = 0;
            for (int i = 0; i < a.Length; i++) most = MathF.Max(most, MathF.Abs(a[i] - b[i]));
            return most;
        }
    }

    private static float[] Row(Vector3 v) => new[] { v.X, v.Y, v.Z };
    private static float[] Row(Quaternion q) => new[] { q.X, q.Y, q.Z, q.W };

    // ----- Visibilità -----

    /// <summary>
    /// Quali parti sono nascoste, a riposo e durante ogni animazione. glTF non lo sa dire: finisce negli "extras" della
    /// radice, e chi carica lo applica. Senza, le parti che il gioco nasconde mentre le sposta si vedono saltare in giro.
    /// </summary>
    private JsonObject? Visibility(List<(string Node, int Group)> meshes)
    {
        var names = new Dictionary<string, int>(StringComparer.Ordinal);
        if (_model.MeshNodesTree != null)
            for (int i = 0; i < _model.MeshNodesVisibility.Count; i++) names.TryAdd(_model.MeshNodesTree.Find(i), i);
        bool Shown(int group) => group >= _model.MeshNodesVisibility.Count || _model.MeshNodesVisibility[group];

        var hidden = meshes.Where(m => !Shown(m.Group)).Select(m => (JsonNode)m.Node!).ToArray();
        var animations = new JsonObject();
        foreach (var animation in _scene.VisibilityAnimations)
        {
            var parts = new JsonObject();
            foreach (var e in animation.Elements)
            {
                if (e.Content is not H3DAnimBoolean { Values.Count: > 0 } curve) continue;
                string frames = string.Concat(curve.Values.Select(v => v ? '1' : '0'));
                // Certi file nascondono un gruppo per nome, altri un pezzo per numero: "Meshes[12]".
                if (e.Name.StartsWith("Meshes[", StringComparison.Ordinal))
                {
                    if (!frames.Contains('0')) continue;
                    foreach (var m in meshes.Where(m => m.Node.StartsWith($"mesh_{e.Name[7..^1]}_", StringComparison.Ordinal))) parts[m.Node] = frames;
                }
                else if (names.TryGetValue(e.Name, out int group)) foreach (var m in meshes.Where(m => m.Group == group)) parts[m.Node] = frames;
            }
            if (parts.Count > 0 && !string.IsNullOrEmpty(animation.Name)) animations[animation.Name] = parts;
        }
        if (hidden.Length == 0 && animations.Count == 0) return null;
        if (hidden.Length > 0) _notes.Add("parti nascoste a riposo");
        if (animations.Count > 0) _notes.Add("parti che compaiono e scompaiono durante le animazioni");
        return new JsonObject { ["fps"] = _fps, ["hidden"] = new JsonArray(hidden), ["animations"] = animations };
    }

    // ----- Geometria -----

    private void AddMesh(int index, int order, List<int> top, List<(string, int)> groups)
    {
        var mesh = _model.Meshes[index];
        var all = mesh.GetVertices();
        // Un colore di tre valori è pieno: l'opacità che manca vale 1 (così disegna il 3DS), non 0.
        if (mesh.Attributes.Any(a => a.Name == PICAAttributeName.Color && a.Elements < 4)) for (int i = 0; i < all.Length; i++) all[i].Color.W = 1;
        ApplyFixed(mesh, all);
        for (int s = 0; s < mesh.SubMeshes.Count; s++)
        {
            var sub = mesh.SubMeshes[s];
            var triangles = Triangulate(sub);
            if (triangles.Count == 0) continue;
            if (triangles.Max() >= all.Length) throw new InvalidDataException("Un triangolo punta a un vertice che non c'è.");

            var material = mesh.MaterialIndex < _model.Materials.Count ? _model.Materials[mesh.MaterialIndex] : null;
            if (material?.MaterialParams.FaceCulling == PICAFaceCulling.FrontFace)
                for (int i = 0; i < triangles.Count; i += 3) (triangles[i], triangles[i + 1]) = (triangles[i + 1], triangles[i]);

            var used = new Dictionary<ushort, ushort>();
            var vertices = new List<PICAVertex>();
            var indices = new ushort[triangles.Count];
            for (int i = 0; i < indices.Length; i++)
            {
                if (!used.TryGetValue(triangles[i], out ushort at))
                {
                    used[triangles[i]] = at = (ushort)vertices.Count;
                    vertices.Add(all[triangles[i]]);
                }
                indices[i] = at;
            }

            bool skinned = sub.BoneIndicesCount > 0 && _bind.Length > 0;
            bool smooth = sub.Skinning == H3DSubMeshSkinning.Smooth;
            var position = new float[vertices.Count * 3];
            var normal = new float[vertices.Count * 3];
            var uv = new float[vertices.Count * 2];
            var joints = new ushort[vertices.Count * 4];
            var weights = new float[vertices.Count * 4];
            var map = material == null ? null : UvOf(material);
            bool hasNormal = Has(mesh, PICAAttributeName.Normal);
            bool painted = Has(mesh, PICAAttributeName.Color);
            var color = material != null && (_stages || _tints[mesh.MaterialIndex].UsesVertexColor && painted)
                ? new float[vertices.Count * 4] : null;
            var second = _stages && Has(mesh, PICAAttributeName.TexCoord1) ? new float[vertices.Count * 2] : null;
            // Senza colori propri il vertice parte dal colore del materiale, o dal nero se lo accende la luce.
            var blank = material == null || material.MaterialParams.Flags.HasFlag(H3DMaterialFlags.IsVertexLightingEnabled)
                ? new Vector4(0, 0, 0, 1) : material.MaterialParams.DiffuseColor.ToVector4() with { W = 1 };

            for (int v = 0; v < vertices.Count; v++)
            {
                var x = vertices[v];
                var p = new Vector3(x.Position.X, x.Position.Y, x.Position.Z);
                var n = new Vector3(x.Normal.X, x.Normal.Y, x.Normal.Z);
                if (skinned && !smooth)
                {
                    // Pelle rigida: il vertice è nelle coordinate del suo unico osso.
                    int bone = Palette(sub, x.Indices[0]);
                    p = Vector3.Transform(p, _bind[bone]);
                    n = Vector3.TransformNormal(n, Matrix4x4.Transpose(_inverseBind[bone]));
                    joints[v * 4] = (ushort)bone;
                    weights[v * 4] = 1;
                }
                else if (skinned)
                {
                    float total = 0;
                    for (int k = 0; k < 4; k++) total += MathF.Max(0, x.Weights[k]);
                    if (total <= 0) { joints[v * 4] = (ushort)Palette(sub, x.Indices[0]); weights[v * 4] = 1; _notes.Add("vertici senza peso, attaccati al primo osso"); }
                    else
                        for (int k = 0; k < 4; k++)
                        {
                            float w = MathF.Max(0, x.Weights[k]) / total;
                            if (w <= 0) continue;
                            joints[v * 4 + k] = (ushort)Palette(sub, x.Indices[k]);
                            weights[v * 4 + k] = w;
                        }
                }
                p.CopyTo(position, v * 3);
                n = n.LengthSquared() > 0 ? Vector3.Normalize(n) : Vector3.UnitY;
                n.CopyTo(normal, v * 3);
                if (color != null)
                {
                    var c = painted ? x.Color : blank;
                    for (int k = 0; k < 4; k++) color[v * 4 + k] = k == 3 || _stages ? Math.Clamp(c[k], 0, 1) : Linear(c[k]);
                }
                if (second != null) (second[v * 2], second[v * 2 + 1]) = (x.TexCoord1.X, x.TexCoord1.Y);
                if (_stages) (uv[v * 2], uv[v * 2 + 1]) = (x.TexCoord0.X, x.TexCoord0.Y);
                else if (map is { } m)
                {
                    var from = m.Set == 0 ? x.TexCoord0 : m.Set == 1 ? x.TexCoord1 : x.TexCoord2;
                    var to = Vector4.Transform(new Vector4(from.X, from.Y, 0, 1), m.Transform);
                    uv[v * 2] = to.X;
                    uv[v * 2 + 1] = 1 - to.Y; // il 3DS conta dal basso, glTF dall'alto
                }
            }

            var attributes = new JsonObject { ["POSITION"] = Accessor(position, "VEC3", 3, bounds: true) };
            if (hasNormal) attributes["NORMAL"] = Accessor(normal, "VEC3", 3);
            if (color != null) attributes["COLOR_0"] = Accessor(color, "VEC4", 4);
            if (map != null) attributes["TEXCOORD_0"] = Accessor(uv, "VEC2", 2);
            if (map != null && second != null) attributes["TEXCOORD_1"] = Accessor(second, "VEC2", 2);
            if (skinned)
            {
                attributes["JOINTS_0"] = Accessor(joints, "VEC4", 4, 34962);
                attributes["WEIGHTS_0"] = Accessor(weights, "VEC4", 4);
            }
            var primitive = new JsonObject { ["attributes"] = attributes, ["indices"] = Accessor(indices, "SCALAR", 1, 34963) };
            if (material != null) primitive["material"] = (int)mesh.MaterialIndex;
            _triangles += indices.Length / 3;

            var node = new JsonObject
            {
                ["name"] = $"mesh_{index}_{s}", ["mesh"] = _meshes.Count, ["extras"] = new JsonObject { ["order"] = order, ["layer"] = mesh.Layer, ["priority"] = mesh.Priority },
            };
            groups.Add(($"mesh_{index}_{s}", mesh.NodeIndex));
            _meshes.Add((JsonNode)new JsonObject { ["name"] = $"mesh_{index}_{s}", ["primitives"] = new JsonArray(primitive) });
            if (skinned) node["skin"] = 0;
            top.Add(_nodes.Count);
            _nodes.Add((JsonNode)node);
        }
    }

    /// <summary>Il 3DS mescola i colori così come sono scritti; glTF li vuole lineari.</summary>
    private static float Linear(float c)
    {
        c = Math.Clamp(c, 0, 1);
        return c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
    }

    private int Palette(H3DSubMesh sub, int index)
    {
        if ((uint)index >= sub.BoneIndicesCount || sub.BoneIndices[index] >= _bind.Length)
            throw new InvalidDataException("Un vertice punta a un osso che non c'è.");
        return sub.BoneIndices[index];
    }

    private static bool Has(H3DMesh mesh, PICAAttributeName name) =>
        mesh.Attributes.Any(a => a.Name == name) || mesh.FixedAttributes.Any(a => a.Name == name);

    /// <summary>Attributi uguali per tutta la mesh: il 3DS li tiene una volta sola.</summary>
    private static void ApplyFixed(H3DMesh mesh, PICAVertex[] vertices)
    {
        foreach (var fixedOne in mesh.FixedAttributes)
        {
            var value = new Vector4(fixedOne.Value.X, fixedOne.Value.Y, fixedOne.Value.Z, fixedOne.Value.W);
            for (int i = 0; i < vertices.Length; i++)
            {
                ref var v = ref vertices[i];
                switch (fixedOne.Name)
                {
                    case PICAAttributeName.Position: v.Position = value + mesh.PositionOffset; break;
                    case PICAAttributeName.Normal: v.Normal = value; break;
                    // Nessun colore fisso è trasparente per scelta: lo zero è la quarta cifra che nel file non c'è (solo nelle scene del titolo).
                    case PICAAttributeName.Color: v.Color = value.W == 0 ? value with { W = 1 } : value; break;
                    case PICAAttributeName.TexCoord0: v.TexCoord0 = value; break;
                    case PICAAttributeName.TexCoord1: v.TexCoord1 = value; break;
                    case PICAAttributeName.TexCoord2: v.TexCoord2 = value; break;
                    case PICAAttributeName.BoneIndex: for (int k = 0; k < 4; k++) v.Indices[k] = (int)value[k]; break;
                    case PICAAttributeName.BoneWeight: for (int k = 0; k < 4; k++) v.Weights[k] = value[k]; break;
                }
            }
        }
    }

    private static List<ushort> Triangulate(H3DSubMesh sub)
    {
        var from = sub.Indices ?? throw new InvalidDataException("Parte di modello senza triangoli.");
        if (sub.PrimitiveMode == PICAPrimitiveMode.Triangles) return from.Take(from.Length - from.Length % 3).ToList();
        if (sub.PrimitiveMode is not (PICAPrimitiveMode.TriangleStrip or PICAPrimitiveMode.TriangleFan))
            throw new NotSupportedException("Geometria generata da uno shader.");
        var to = new List<ushort>();
        for (int i = 2; i < from.Length; i++)
        {
            ushort a = sub.PrimitiveMode == PICAPrimitiveMode.TriangleFan ? from[0] : from[i - 2], b = from[i - 1], c = from[i];
            if (sub.PrimitiveMode == PICAPrimitiveMode.TriangleStrip && i % 2 != 0) (a, b) = (b, a);
            if (a != b && b != c && a != c) to.AddRange(new[] { a, b, c });
        }
        return to;
    }

    // ----- Materiali -----

    /// <summary>Quale texture mostrare: la prima accesa che esiste nel file.</summary>
    private int SlotOf(H3DMaterial material)
    {
        for (int slot = 0; slot < 3; slot++)
            if (material.EnabledTextures[slot] && Image(NameOf(material, slot)) != null) return slot;
        return -1;
    }

    private static string? NameOf(H3DMaterial m, int slot) => slot switch { 0 => m.Texture0Name, 1 => m.Texture1Name, _ => m.Texture2Name };

    private (int Set, Matrix4x4 Transform)? UvOf(H3DMaterial material)
    {
        int slot = SlotOf(material);
        if (slot < 0) return null;
        int coordinate = slot == 2 && material.MaterialParams.TexCoordConfig is H3DTexCoordConfig.Config0110
            or H3DTexCoordConfig.Config0111 or H3DTexCoordConfig.Config0112 ? Math.Min(slot, 1) : slot;
        var coord = material.MaterialParams.TextureCoords[coordinate];
        int set = (int)material.MaterialParams.TextureSources[coordinate];
        if (set is < 0 or > 2 || coord.MappingType != H3DTextureMappingType.UvCoordinateMap)
        {
            _notes.Add("texture proiettate (riflessi), messe con le coordinate normali");
            return (0, Matrix4x4.Identity);
        }
        return (set, SkeletonPose.Affine(coord.GetTransform()));
    }

    private void AddMaterial(H3DMaterial material, MaterialTint tint)
    {
        var p = material.MaterialParams;
        var pbr = new JsonObject { ["metallicFactor"] = 0, ["roughnessFactor"] = 1 };
        var to = new JsonObject
        {
            ["name"] = material.Name, ["pbrMetallicRoughness"] = pbr,
            ["extensions"] = new JsonObject { ["KHR_materials_unlit"] = new JsonObject() },
        };
        int slot = SlotOf(material);
        bool alpha = false;
        if (slot >= 0)
        {
            var image = Image(NameOf(material, slot))!.Value;
            alpha = image.Alpha;
            var mapper = material.TextureMappers[slot];
            _samplers.Add((JsonNode)new JsonObject
            {
                ["magFilter"] = 9729, ["minFilter"] = 9987, ["wrapS"] = Wrap(mapper.WrapU), ["wrapT"] = Wrap(mapper.WrapV),
            });
            pbr["baseColorTexture"] = new JsonObject { ["index"] = _textures.Count };
            _textures.Add((JsonNode)new JsonObject { ["sampler"] = _samplers.Count - 1, ["source"] = image.Image });
            if (!_stages && Enumerable.Range(0, 3).Count(i => material.EnabledTextures[i]) > 1)
                _notes.Add("materiali con più texture: c'è solo la prima");
        }
        else _notes.Add("materiali senza texture nel file");
        pbr["baseColorFactor"] = Array(Linear(tint.Color.X), Linear(tint.Color.Y), Linear(tint.Color.Z), tint.Color.W);
        if (!tint.Certain) _notes.Add("materiali dal colore calcolato o animato, lasciati bianchi");

        if (p.AlphaTest.Enabled && p.AlphaTest.Function is PICATestFunc.Greater or PICATestFunc.Gequal && alpha)
        {
            to["alphaMode"] = "MASK";
            to["alphaCutoff"] = p.AlphaTest.Reference / 255f;
        }
        else if (StageShader.Blends(p))
        {
            to["alphaMode"] = "BLEND";
            // glTF non ha la somma: la si scrive accanto, e chi carica (il visore, il gioco) la applica.
            if (p.BlendFunction.ColorDstFunc == PICABlendFunc.One && p.BlendFunction.ColorEquation == PICABlendEquation.FuncAdd) to["name"] = $"{material.Name}{AdditiveSuffix}";
        }
        if (p.FaceCulling == PICAFaceCulling.Never) to["doubleSided"] = true;
        if (_stages) to["extras"] = Stages(material);
        _materials.Add((JsonNode)to);
    }

    /// <summary>Lo shader del materiale, quali immagini usa e come sono messe le coordinate da ferme.</summary>
    private JsonObject Stages(H3DMaterial material)
    {
        var images = new JsonArray();
        var levels = new int[3];
        var extras = new JsonObject();
        for (int slot = 0; slot < 3; slot++)
        {
            int image = material.EnabledTextures[slot] && Image(NameOf(material, slot)) is { } found ? found.Image : -1;
            images.Add((JsonNode)image);
            if (image < 0) continue;
            levels[slot] = 1 + Smaller(_scene.Textures.First(t => t.Name == NameOf(material, slot))).Count();
            var (u, v) = Rows(material.MaterialParams.TextureCoords[StageShader.CoordinateOf(material.MaterialParams, slot)]);
            extras[$"u{slot}"] = Array(u.X, u.Y, u.Z);
            extras[$"v{slot}"] = Array(v.X, v.Y, v.Z);
        }
        extras["images"] = images;
        // Le morti dei nemici hanno un segnaposto: il gioco cerca "dami" nel nome (0x00310914) e lì mette il disegno di chi cade.
        int standIn = Enumerable.Range(0, 3).FirstOrDefault(s => material.EnabledTextures[s] && NameOf(material, s)?.Contains("dami") == true, -1);
        if (standIn >= 0) extras["stand_in"] = standIn;
        if (StageShader.Shadowed(material) is { } shadow) extras["shadow"] = shadow;
        // Dove i due gruppi di luci sono separati, quelle delle figure non toccano i materiali del secondo.
        var around = material.MaterialParams.LightSetIndex == 1 ? _around : null;
        bool figure = _figure && around == null;
        extras["shader"] = StageShader.Write(material, levels, figure, figure ? Gloss(material.MaterialParams) : null, around);
        return extras;
    }

    /// <summary>La curva del riflesso di un materiale, se la usa e il file ce l'ha.</summary>
    private float[]? Gloss(H3DMaterialParams p)
    {
        if (!p.FragmentFlags.HasFlag(H3DFragmentFlags.IsLUTDist0Enabled)) return null;
        var curve = _scene.LUTs.FirstOrDefault(l => l.Name == p.LUTDist0TableName)?.Samplers.FirstOrDefault(s => s.Name == p.LUTDist0SamplerName);
        curve ??= _scene.LUTs.SelectMany(l => l.Samplers).FirstOrDefault(s => s.Name == p.LUTDist0SamplerName || s.Name == p.LUTDist0TableName);
        if (curve == null) _notes.Add("curva del riflesso mancante");
        return curve?.Table;
    }

    /// <summary>Come il materiale sposta le coordinate: u e v nuove sono il prodotto di queste righe per (u, v, 1).</summary>
    private static (Vector3 U, Vector3 V) Rows(H3DTextureCoord coord)
    {
        var m = SkeletonPose.Affine(coord.GetTransform());
        return (new Vector3(m.M11, m.M21, m.M41), new Vector3(m.M12, m.M22, m.M42));
    }

    /// <summary>
    /// Le animazioni dei materiali: texture che scorrono, girano o si ingrandiscono, immagini che si alternano, e il colore che pulsa. Un valore per fotogramma, solo
    /// per ciò che si muove, più quello finale: chi gira in ciclo non lo usa, chi si ferma si ferma lì.
    /// </summary>
    private JsonObject? Motion(H3DMaterialAnim animation)
    {
        int count = (int)MathF.Ceiling(animation.FramesCount);
        if (count is < 1 or > 36000) return null;
        var tracks = new JsonObject();
        foreach (var group in animation.Elements.GroupBy(e => e.Name))
        {
            var material = _model.Materials.FirstOrDefault(m => m.Name == group.Key);
            if (material == null) continue;
            var p = material.MaterialParams;
            var moves = new JsonObject();
            for (int slot = 0; slot < 3; slot++)
            {
                if (!material.EnabledTextures[slot] || Image(NameOf(material, slot)) == null) continue;
                int at = StageShader.CoordinateOf(p, slot);
                var shift = group.FirstOrDefault(e => e.TargetType == (H3DTargetType)((int)H3DTargetType.MaterialTexCoord0Trans + 3 * at))?.Content as H3DAnimVector2D;
                var turn = group.FirstOrDefault(e => e.TargetType == (H3DTargetType)((int)H3DTargetType.MaterialTexCoord0Rot + 3 * at))?.Content as H3DAnimFloat;
                var size = group.FirstOrDefault(e => e.TargetType == (H3DTargetType)((int)H3DTargetType.MaterialTexCoord0Scale + 3 * at))?.Content as H3DAnimVector2D;
                if (shift == null && turn == null && size == null) continue;
                var (us, vs) = (new float[count * 3 + 3], new float[count * 3 + 3]);
                for (int f = 0; f <= count; f++)
                {
                    var coord = p.TextureCoords[at];
                    if (shift is { X.Exists: true }) coord.Translation.X = shift.X.GetFrameValue(f);
                    if (shift is { Y.Exists: true }) coord.Translation.Y = shift.Y.GetFrameValue(f);
                    if (size is { X.Exists: true }) coord.Scale.X = size.X.GetFrameValue(f);
                    if (size is { Y.Exists: true }) coord.Scale.Y = size.Y.GetFrameValue(f);
                    if (turn is { Value.Exists: true }) coord.Rotation = turn.Value.GetFrameValue(f);
                    var (u, v) = Rows(coord);
                    u.CopyTo(us, f * 3);
                    v.CopyTo(vs, f * 3);
                }
                moves[$"u{slot}"] = Short(us);
                moves[$"v{slot}"] = Short(vs);
            }
            // Immagini che si danno il cambio: per ogni fotogramma il numero di quella da mostrare.
            for (int slot = 0; slot < 3; slot++)
                if (group.FirstOrDefault(e => e.TargetType == (H3DTargetType)((int)H3DTargetType.MaterialMapper0Texture + 2 * slot))?.Content is H3DAnimTexture { Value.Exists: true } turns)
                {
                    int still = Image(NameOf(material, slot))?.Image ?? -1;
                    if (still >= 0) moves[$"tex{slot}"] = Short(Enumerable.Range(0, count + 1).Select(f => (int)MathF.Round(turns.Value.GetFrameValue(f)) is var n && n >= 0 && n < turns.Names.Count ? (float)(Image(turns.Names[n])?.Image ?? still) : still).ToArray());
                }
            if (group.FirstOrDefault(e => e.TargetType == H3DTargetType.MaterialDiffuse)?.Content is H3DAnimRGBA tint)
            {
                var still = p.DiffuseColor.ToVector4();
                var values = new float[count * 4 + 4];
                for (int f = 0; f <= count; f++)
                    for (int k = 0; k < 4; k++)
                    {
                        var curve = k switch { 0 => tint.R, 1 => tint.G, 2 => tint.B, _ => tint.A };
                        values[f * 4 + k] = curve.Exists ? curve.GetFrameValue(f) : still[k];
                    }
                moves["diffuse"] = Short(values);
            }
            if (group.Any(e => e.TargetType is not (H3DTargetType.MaterialDiffuse or H3DTargetType.MaterialTexCoord0Trans
                    or H3DTargetType.MaterialTexCoord1Trans or H3DTargetType.MaterialTexCoord2Trans or H3DTargetType.MaterialTexCoord0Rot
                    or H3DTargetType.MaterialTexCoord1Rot or H3DTargetType.MaterialTexCoord2Rot
                    or H3DTargetType.MaterialTexCoord0Scale or H3DTargetType.MaterialTexCoord1Scale or H3DTargetType.MaterialTexCoord2Scale
                    or H3DTargetType.MaterialMapper0Texture or H3DTargetType.MaterialMapper1Texture or H3DTargetType.MaterialMapper2Texture)))
                _notes.Add("animazioni di materiali che nessuno esegue ancora: " + string.Join(", ", group.Select(e => e.TargetType).Distinct().Where(t => t is not (H3DTargetType.MaterialDiffuse
                    or >= H3DTargetType.MaterialTexCoord0Scale and <= H3DTargetType.MaterialTexCoord2Trans or H3DTargetType.MaterialMapper0Texture or H3DTargetType.MaterialMapper1Texture or H3DTargetType.MaterialMapper2Texture))));
            if (moves.Count > 0) tracks[material.Name] = moves;
        }
        return tracks.Count == 0 ? null : new JsonObject { ["fps"] = _fps, ["frames"] = count, ["tracks"] = tracks };

        static JsonArray Short(float[] values) => new(values.Select(v => (JsonNode)MathF.Round(v, 5)!).ToArray());
    }

    private static int Wrap(PICATextureWrap wrap) => wrap switch
    {
        PICATextureWrap.Repeat => 10497, PICATextureWrap.Mirror => 33648, _ => 33071,
    };

    private (int Image, bool Alpha)? Image(string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (_imageOf.TryGetValue(name, out var known)) return known;
        var texture = _scene.Textures.FirstOrDefault(t => t.Name == name);
        if (texture?.RawBuffer == null) return null;

        var (pixels, alpha) = Pixels(texture);
        var png = _draft ? new byte[4] : Png.Encode(pixels, texture.Width, texture.Height);
        var added = (_images.Count, alpha);
        JsonObject Picture(string called, byte[] data) => new() { ["name"] = called, ["mimeType"] = "image/png", ["bufferView"] = View(data, null) };
        var full = Picture(name, png);
        _images.Add((JsonNode)full);
        var smaller = new JsonArray();
        foreach (var level in Smaller(texture))
        {
            smaller.Add((JsonNode)_images.Count);
            _images.Add((JsonNode)Picture($"{name}@{smaller.Count}", _draft ? new byte[4] : Png.Encode(Pixels(level).Pixels, level.Width, level.Height)));
        }
        if (smaller.Count > 0) full["extras"] = new JsonObject { ["levels"] = smaller };
        return _imageOf[name] = added;
    }

    /// <summary>
    /// Le versioni ridotte che stanno nel file dietro a quella intera, ognuna la metà di quella prima. Il gioco usa queste e
    /// si ferma all'ultima: inventarne altre, fino a un pixel solo, da lontano spegne i disegni fitti in una tinta unita.
    /// </summary>
    public static IEnumerable<H3DTexture> Smaller(H3DTexture texture)
    {
        int at = 0, w = texture.Width, h = texture.Height;
        for (int level = 1; level < texture.MipmapSize; level++)
        {
            at += SizeOf(texture.Format, w, h);
            (w, h) = (w / 2, h / 2);
            int size = SizeOf(texture.Format, w, h);
            if (w < 8 || h < 8 || at + size > texture.RawBuffer.Length) yield break;
            yield return new H3DTexture { Name = texture.Name, Width = w, Height = h, Format = texture.Format, RawBuffer = texture.RawBuffer[at..(at + size)] };
        }
    }

    /// <summary>I byte di un'immagine nel formato del 3DS.</summary>
    public static int SizeOf(PICATextureFormat format, int width, int height) => width * height * format switch
    {
        PICATextureFormat.RGBA8 => 32,
        PICATextureFormat.RGB8 => 24,
        PICATextureFormat.RGBA5551 or PICATextureFormat.RGB565 or PICATextureFormat.RGBA4 or PICATextureFormat.LA8 or PICATextureFormat.HiLo8 => 16,
        PICATextureFormat.ETC1 or PICATextureFormat.L4 or PICATextureFormat.A4 => 4,
        _ => 8,
    } / 8;

    /// <summary>RGBA dall'alto in basso.</summary>
    public static (byte[] Pixels, bool Alpha) Pixels(H3DTexture texture)
    {
        int w = texture.Width, h = texture.Height, stride = w * 4;
        var up = texture.ToRGBA();
        var down = new byte[stride * h];
        for (int y = 0; y < h; y++) Buffer.BlockCopy(up, (h - 1 - y) * stride, down, y * stride, stride);
        bool alpha = false;
        for (int i = 3; i < down.Length && !alpha; i += 4) alpha = down[i] < 255;
        return (down, alpha);
    }

    // ----- glTF -----

    /// <summary>
    /// La stessa matrice si scompone in quattro modi: girare di 180° attorno a un asse equivale a cambiare segno alla scala
    /// degli altri due. Per un osso specchiato .NET ne sceglie uno a ogni fotogramma, e la parte fa una piroetta tra
    /// l'uno e l'altro. Qui si prende quello più vicino al fotogramma prima.
    /// </summary>
    private static (Vector3 S, Quaternion R, Vector3 T) Split(Matrix4x4 m, Vector3 scale, Quaternion turn)
    {
        var (s, r, t) = Split(m);
        var best = (S: s, R: r);
        float closest = float.MaxValue;
        foreach (var (flip, half) in new[]
                 {
                     (Vector3.One, Quaternion.Identity), (new Vector3(1, -1, -1), new Quaternion(1, 0, 0, 0)),
                     (new Vector3(-1, 1, -1), new Quaternion(0, 1, 0, 0)), (new Vector3(-1, -1, 1), new Quaternion(0, 0, 1, 0)),
                 })
        {
            // S·D · D·R: in .NET il prodotto a·b applica prima b.
            var q = r * half;
            if (Quaternion.Dot(turn, q) < 0) q = Quaternion.Negate(q); // q e −q sono uguali, ma tra loro si fa la strada lunga
            float size = MathF.Max(scale.Length(), 1e-6f);
            float distance = (1 - Quaternion.Dot(turn, q)) + (s * flip - scale).Length() / size * 0.25f;
            if (distance >= closest - 1e-6f) continue;
            closest = distance;
            best = (s * flip, q);
        }
        return (best.S, best.R, t);
    }

    private static (Vector3 S, Quaternion R, Vector3 T) Split(Matrix4x4 m)
    {
        if (Matrix4x4.Decompose(m, out var s, out var r, out var t)) return (s, Quaternion.Normalize(r), t);
        // Scala zero su un asse: capita alle ossa nascoste. La rotazione non conta più.
        return (new Vector3(new Vector3(m.M11, m.M12, m.M13).Length(), new Vector3(m.M21, m.M22, m.M23).Length(),
            new Vector3(m.M31, m.M32, m.M33).Length()), Quaternion.Identity, m.Translation);
    }

    /// <summary>System.Numerics per righe con vettore riga: in memoria è già l'ordine per colonne che vuole glTF.</summary>
    private static IEnumerable<float> Floats(Matrix4x4 m) => new[]
    {
        m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44,
    };

    private int Accessor(float[] values, string type, int width, bool bounds = false)
    {
        if (values.Any(v => !float.IsFinite(v))) throw new InvalidDataException("Numeri non validi nel modello.");
        var bytes = new byte[values.Length * 4];
        for (int i = 0; i < values.Length; i++) BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(i * 4), values[i]);
        var accessor = new JsonObject
        {
            ["bufferView"] = View(bytes, null), ["componentType"] = Float, ["count"] = values.Length / width, ["type"] = type,
        };
        if (bounds)
        {
            accessor["min"] = Array(Enumerable.Range(0, width).Select(k => Enumerable.Range(0, values.Length / width).Min(i => values[i * width + k])).ToArray());
            accessor["max"] = Array(Enumerable.Range(0, width).Select(k => Enumerable.Range(0, values.Length / width).Max(i => values[i * width + k])).ToArray());
        }
        _accessors.Add((JsonNode)accessor);
        return _accessors.Count - 1;
    }

    private int Accessor(ushort[] values, string type, int width, int target)
    {
        var bytes = new byte[values.Length * 2];
        for (int i = 0; i < values.Length; i++) BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i * 2), values[i]);
        _accessors.Add((JsonNode)new JsonObject
        {
            ["bufferView"] = View(bytes, target), ["componentType"] = UShort, ["count"] = values.Length / width, ["type"] = type,
        });
        return _accessors.Count - 1;
    }

    private int View(byte[] bytes, int? target)
    {
        Pad(_bin, 0);
        var view = new JsonObject { ["buffer"] = 0, ["byteOffset"] = _bin.Length, ["byteLength"] = bytes.Length };
        if (target != null) view["target"] = target;
        _bin.Write(bytes);
        _views.Add((JsonNode)view);
        return _views.Count - 1;
    }

    private static void Pad(Stream s, byte with) { while (s.Length % 4 != 0) s.WriteByte(with); }

    internal static byte[] Pack(JsonObject gltf, byte[] bin)
    {
        using var json = new MemoryStream();
        json.Write(System.Text.Encoding.UTF8.GetBytes(gltf.ToJsonString()));
        Pad(json, (byte)' ');
        using var file = new MemoryStream();
        using var w = new BinaryWriter(file);
        w.Write(0x46546C67u); // glTF
        w.Write(2u);
        w.Write((uint)(12 + 8 + json.Length + (bin.Length > 0 ? 8 + bin.Length : 0)));
        w.Write((uint)json.Length);
        w.Write(0x4E4F534Au); // JSON
        w.Write(json.ToArray());
        if (bin.Length > 0)
        {
            w.Write((uint)bin.Length);
            w.Write(0x004E4942u); // BIN
            w.Write(bin);
        }
        w.Flush();
        return file.ToArray();
    }

    private readonly HashSet<string> _names = new();
    private string Unique(string? name, int i)
    {
        name = string.IsNullOrEmpty(name) ? $"osso_{i}" : name;
        return _names.Add(name) ? name : $"{name}_{i}";
    }

    private static JsonArray Array(params float[] v) => new(v.Select(x => (JsonNode)JsonValue.Create(x)!).ToArray());
    private static JsonArray Array(params int[] v) => new(v.Select(x => (JsonNode)JsonValue.Create(x)!).ToArray());
}
