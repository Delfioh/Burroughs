using System.Linq;
using Burroughs.Field;
using Godot;

namespace Burroughs.Viewer;

/// <summary>Disegna la polvere di <see cref="Dust"/>: quadrati in piedi, girati verso la telecamera attorno al loro asse, senza luci né nebbia.</summary>
public partial class Smoke : Node3D
{
    private const string Code = @"shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, fog_disabled, shadows_disabled;
uniform sampler2D icon : source_color, filter_linear, repeat_disable;
instance uniform float shows = 0.0;
instance uniform vec2 flip = vec2(0.0);
void fragment() { vec2 uv = mix(UV, 1.0 - UV, flip); ALBEDO = vec3(0.527, 0.434, 0.352); ALPHA = texture(icon, uv).a * shows; }";
    // 0xC0B0A0 (0x00208B78), qui già in luce lineare.

    private readonly MeshInstance3D[] _quads = new MeshInstance3D[Dust.Most];
    private Material _paint;
    private Mesh _square;

    public void Put(string folder)
    {
        string file = System.IO.Path.Combine(folder, "segni", "fumo.png");
        if (Viewer.Blind || !System.IO.File.Exists(file)) return;
        var paint = new ShaderMaterial { Shader = new Shader { Code = Code } };
        paint.SetShaderParameter("icon", ImageTexture.CreateFromImage(Image.LoadFromFile(file)));
        (_paint, _square) = (paint, new QuadMesh { Size = new Vector2(2, 2) });
    }

    public void Show(Dust dust, Vector3 eye)
    {
        if (_paint == null) return;
        var puffs = dust.Puffs;
        for (int i = 0; i < _quads.Length; i++)
        {
            if (i >= puffs.Count || puffs[i].Alpha <= 0) { if (_quads[i] != null) _quads[i].Visible = false; continue; }
            if (_quads[i] == null) AddChild(_quads[i] = new MeshInstance3D { Mesh = _square, MaterialOverride = _paint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            var (quad, p) = (_quads[i], puffs[i]);
            var at = new Vector3(p.At.X, p.At.Y, p.At.Z);
            quad.Visible = true;
            quad.Transform = new Transform3D(new Basis(Vector3.Up, Mathf.Atan2(eye.X - at.X, eye.Z - at.Z)).Scaled(Vector3.One * p.Half), at);
            quad.SetInstanceShaderParameter("shows", p.Alpha);
            quad.SetInstanceShaderParameter("flip", new Vector2(p.Flip & 1, p.Flip >> 1));
        }
    }
}
