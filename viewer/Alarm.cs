using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Il bollo dentato sopra chi ha visto Flynn (0x001F9EC0): 40 per 40, a 220 da terra, voltato verso chi guarda. Pulsa fra due
/// disegni, dieci passi l'uno, e il colore dice quanto è vicino: rosso, arancio, giallo, azzurro.
/// </summary>
public partial class Alarm : MeshInstance3D
{
    private const string Code = @"shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled;
uniform sampler2D icon : filter_linear, repeat_disable;
uniform vec3 top;
uniform vec3 bottom;
uniform float frame;
void fragment() {
  // three 42 by 42 drawings: the two discs, and the face that goes on top
  vec2 at = UV * vec2(0.328125, 0.65625);
  vec4 disc = texture(icon, at + vec2(frame * 0.328125, 0.0)), face = texture(icon, at + vec2(0.65625, 0.0));
  vec3 c = mix(disc.rgb * mix(top, bottom, UV.y), face.rgb, face.a);
  ALBEDO = c;
  ALPHA = 1.0 - (1.0 - disc.a) * (1.0 - face.a);
}";
    private static readonly (float Within, Color Top, Color Bottom)[] Colours =
    {
        (400, new Color(0xef6c3eff), new Color(0xfe0b22ff)), (800, new Color(0xfbc30dff), new Color(0xff6c2bff)),
        (1200, new Color(0xfff2c0ff), new Color(0xffd52dff)), (float.MaxValue, Colors.White, new Color(0x2db5ffff)),
    };

    private readonly ShaderMaterial _paint = new() { Shader = new Shader { Code = Code } };
    private int _time;

    public Alarm() { }

    public Alarm(Texture2D icon)
    {
        Mesh = new QuadMesh { Size = new Vector2(40, 40) };
        MaterialOverride = _paint;
        _paint.SetShaderParameter("icon", icon);
    }

    /// <summary>Un passo in più, con Flynn a questa distanza.</summary>
    public void Ring(float away)
    {
        _paint.SetShaderParameter("frame", ++_time % 20 < 10 ? 0 : 1);
        foreach (var (within, top, bottom) in Colours)
        {
            if (away >= within) continue;
            _paint.SetShaderParameter("top", new Vector3(top.R, top.G, top.B));
            _paint.SetShaderParameter("bottom", new Vector3(bottom.R, bottom.G, bottom.B));
            return;
        }
    }

    public void Float(Vector3 at, Vector3 eye)
    {
        Position = at + new Vector3(0, 220, 0);
        Rotation = new Vector3(0, Mathf.Atan2(eye.X - at.X, eye.Z - at.Z), 0);
    }
}
