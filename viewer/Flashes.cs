using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Field;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>I quattro lampi del terminale: due partendo, due arrivando. Le figure le fa <see cref="Flash"/>, qui si disegnano. Senza i file della sonda non si vede niente.</summary>
public sealed partial class Flashes : Node3D
{
    /// <summary>Stanno tutti e quattro cento sopra la pedana (0x003FF000).</summary>
    private static readonly System.Numerics.Vector3 Spot = new(0, 100, 0);

    private readonly string _folder;
    private readonly Random _dice = new((int)Viewer.Luck);
    private readonly List<Flash> _on = new();
    /// <summary>Due piani per parte: col solo ordine delle superfici il motore non dice quale copre quale.</summary>
    private readonly List<ImmediateMesh> _planes = new();
    private ImmediateMesh _mesh;
    private readonly Dictionary<(object, bool, bool), Material> _paints = new();
    private readonly Dictionary<int, Texture2D> _pictures = new();
    private readonly Dictionary<int, IReadOnlyList<FlashNode>> _files = new();

    public Flashes(string folder)
    {
        _folder = folder;
    }

    private ImmediateMesh Plane(int turn)
    {
        while (_planes.Count <= turn)
        {
            var mesh = new ImmediateMesh();
            AddChild(new MeshInstance3D { Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = 10000, SortingOffset = 10000 * _planes.Count });
            _planes.Add(mesh);
        }
        return _planes[turn];
    }

    /// <param name="number">Da 1 a 4.</param>
    public void Strike(int number)
    {
        string file = Path.Combine(_folder, $"flash{number:00}.epl");
        if (!File.Exists(file)) { if (number == 1) GD.Print("the terminal flashes are missing: run the probe again, --solo terminali"); return; }
        if (!_files.TryGetValue(number, out var nodes)) _files[number] = nodes = FlashFile.Read(File.ReadAllBytes(file));
        _on.Add(new Flash(nodes, Spot, _dice.NextSingle, Size));
    }

    public void Stop() => _on.Clear();

    /// <param name="eye">Da dove si guarda: certe figure ci si voltano.</param>
    public void Step(Vector3 eye)
    {
        foreach (var f in _on) f.Step(new(eye.X, eye.Y, eye.Z));
        _on.RemoveAll(f => f.Over);
    }

    /// <summary>Le parti di un lampo si coprono nell'ordine del file, dischi compresi: nel secondo il bianco sta sotto alle scie.</summary>
    public void Draw(Camera3D camera)
    {
        foreach (var plane in _planes) plane.ClearSurfaces();
        if (Viewer.Blind) return;
        foreach (var flash in _on)
            for (int turn = 0; turn < flash.Parts; turn++)
            {
                // Chi ha particelle e figure mette le particelle sotto: le scie coprono le loro scintille (0x0021ACC4).
                _mesh = Plane(2 * turn + 1);
                foreach (var patch in flash.Patches.Where(p => p.Turn == turn))
                {
                    _mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles, Paint(patch.Picture, null, patch.Glows, patch.Deep));
                    foreach (var p in patch.Points)
                    {
                        _mesh.SurfaceSetColor(new Color(p.Colour.X, p.Colour.Y, p.Colour.Z, p.Colour.W));
                        _mesh.SurfaceSetUV(new Vector2(p.Uv.X, p.Uv.Y));
                        _mesh.SurfaceAddVertex(new Vector3(p.At.X, p.At.Y, p.At.Z));
                    }
                    _mesh.SurfaceEnd();
                }
                foreach (var disc in flash.Discs.Where(d => d.Turn == turn)) Spread(disc, camera);
                _mesh = Plane(2 * turn);
                // Senza immagini che scorrono, tutte insieme: le scintille in testa alle scie sono centinaia, e una superficie l'una il motore non le regge.
                foreach (var same in flash.Plumes.Where(p => p.Turn == turn && p.Node.Film.Length == 0 && p.Plume.Seen.Count > 0).GroupBy(p => (p.Node.Picture, p.Plume.Sheet.Glows, p.Plume.Sheet.Deep)))
                {
                    _mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles, Paint(same.Key.Picture, null, same.Key.Glows, same.Key.Deep));
                    float scale = Size(same.Key.Picture).X / Flash.Unit;
                    foreach (var m in same.SelectMany(p => p.Plume.Seen)) Field.Billow(_mesh, camera, m with { Size = m.Size * scale });
                    _mesh.SurfaceEnd();
                }
                foreach (var (node, plume, _) in flash.Plumes.Where(p => p.Turn == turn && p.Node.Film.Length > 0))
                    foreach (var m in plume.Seen)
                    {
                        // Le immagini del fumo scorrono con l'età; di quanto, nel file non è scritto: una a passo.
                        var frame = node.Film[Math.Min(m.Age, node.Film.Length - 1)];
                        _mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles, Paint(node.Picture, frame, plume.Sheet.Glows, plume.Sheet.Deep));
                        Field.Billow(_mesh, camera, m with { Size = m.Size * frame.Width / Flash.Unit });
                        _mesh.SurfaceEnd();
                    }
            }
    }

    /// <summary>Lo schermo del gioco è alto 240: il disco sta nel mezzo del nostro, alla stessa misura, appena davanti a chi guarda.</summary>
    private void Spread(FlashDisc disc, Camera3D camera)
    {
        float far = camera.Near * 2, half = far * MathF.Tan(Mathf.DegToRad(camera.Fov) / 2), scale = half / 120;
        var basis = camera.GlobalBasis;
        var centre = camera.GlobalPosition - basis.Z * far;
        var heart = new Color(disc.Colour.X, disc.Colour.Y, disc.Colour.Z, disc.Colour.W);
        _mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles, Paint(-1, null, true, false));
        void Put(Vector3 at, Color colour) { _mesh.SurfaceSetColor(colour); _mesh.SurfaceSetUV(default); _mesh.SurfaceAddVertex(at); }
        Vector3 Rim(int i) => centre + (basis.X * MathF.Cos(MathF.Tau * i / FlashDisc.Slices) + basis.Y * MathF.Sin(MathF.Tau * i / FlashDisc.Slices)) * disc.Radius * scale;
        for (int i = 0; i < FlashDisc.Slices; i++) { Put(centre, heart); Put(Rim(i), new Color(heart, 0)); Put(Rim(i + 1), new Color(heart, 0)); }
        _mesh.SurfaceEnd();
    }

    private Texture2D Picture(int number)
    {
        if (_pictures.TryGetValue(number, out var known)) return known;
        string file = Path.Combine(_folder, $"be_{number + 1:0000}.png");
        return _pictures[number] = number >= 0 && File.Exists(file) ? ImageTexture.CreateFromImage(Image.LoadFromFile(file)) : null;
    }

    private System.Numerics.Vector2 Size(int number) => Picture(number) is { } p ? new(p.GetWidth(), p.GetHeight()) : new(Flash.Unit);

    private Material Paint(int number, FlashFrame frame, bool glows, bool deep)
    {
        object key = frame != null ? frame : number;
        if (_paints.TryGetValue((key, glows, deep), out var made)) return made;
        Texture2D picture = frame != null ? ImageTexture.CreateFromImage(Image.CreateFromData(frame.Width, frame.Height, false, Image.Format.Rgba8, frame.Rgba))
            : Picture(number);
        var paint = new ShaderMaterial { RenderPriority = GlbScene.Last + 1, Shader = new Shader { Code = Field.Puff.Replace("BLEND", glows ? "blend_add" : "blend_mix").Replace("LIGHT_ONLY", "true").Replace("depth_draw_never", deep ? "depth_draw_never" : "depth_draw_never, depth_test_disabled").Replace("picture : filter_linear, repeat_disable", "picture : filter_linear, repeat_enable") } };
        if (picture != null) paint.SetShaderParameter("picture", picture);
        return _paints[(key, glows, deep)] = paint;
    }
}
