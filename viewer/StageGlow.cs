using Godot;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>
/// Il bagliore delle battaglie, come lo fa il gioco (0x001191E8): lo schermo appena disegnato, ridotto a un ottavo, si somma
/// a se stesso con una tinta; poi torna un po' dell'originale, e si somma la copia a metà. Le copie ridotte sono
/// quadrate, 64 e 256 per lato: misurato contro due scene del gioco con e senza bagliore, l'errore medio è 3-5 livelli su 255. Sta sopra il fondale e le figure e sotto il menu.
/// </summary>
public partial class StageGlow : ColorRect
{
    private const string Code = @"shader_type canvas_item;
uniform sampler2D screen : hint_screen_texture, filter_linear_mipmap, repeat_disable;
uniform vec4 glow;
uniform float sharp;
uniform float halo;
uniform vec2 grid = vec2(64.0);
uniform vec2 spread = vec2(3.0);
uniform sampler2D veil : filter_linear, repeat_disable; // 512x256, ma il disegno sta nei primi 400x240
uniform int veil_blend = -1;
uniform float veil_shown;
uniform sampler2D pure : filter_nearest, repeat_disable; // i segni da soli, senza niente che li copra
uniform bool signed_ = false;
vec3 veiled(vec3 c, vec2 uv) {
  if (veil_blend < 0) return c;
  vec3 v = textureLod(veil, uv * vec2(400.0, 240.0) / vec2(512.0, 256.0), 0.0).rgb;
  if (veil_blend == 0) return mix(c, v, veil_shown);
  return clamp(c + (veil_blend == 1 ? v : -v) * veil_shown, 0.0, 1.0);
}
// La copia ridotta a cells.x per cells.y quadretti, letta sfumando fra i quattro vicini come fa la GPU del 3DS. Ogni quadretto è la media di ciò che copre: una lettura nel suo mezzo, da un livello
// ridotto coi punti grandi circa la metà del quadretto, che la scheda sfuma già coi vicini. Leggere un livello grande quanto il quadretto spargerebbe la luce anche dove il gioco lascia il nero; leggere i
// quadretti punto per punto costava 80 letture, e due per quadretto 16: su un telefono ogni lettura a schermo intero è un terzo di millesimo (31/12).
vec3 reduced(vec2 at, vec2 cells) {
  vec2 p = at * cells - 0.5, corner = floor(p), part = p - corner, wide = vec2(textureSize(screen, 0)) / cells;
  float level = max(floor(0.5 * log2(wide.x * wide.y / 4.0) + 0.5), 0.0);
  vec3 sum = vec3(0.0);
  for (int y = 0; y < 2; y++) for (int x = 0; x < 2; x++) {
    vec2 near = vec2(float(x), float(y)), weight = mix(1.0 - part, part, near);
    sum += textureLod(screen, (corner + near + 0.5) / cells, level).rgb * weight.x * weight.y;
  }
  return sum;
}
// Coi quadretti piccoli, di pochi punti, basta la sfumatura della scheda.
vec3 fine(vec2 at, vec2 cells) {
  vec2 wide = vec2(textureSize(screen, 0)) / cells;
  return textureLod(screen, at, max(0.5 * log2(wide.x * wide.y), 0.0)).rgb;
}
void fragment() {
  // il gioco stende la copia un filo più grande dello schermo: in battaglia da -3 a 403 per -3 a 243
  vec2 at = (SCREEN_UV * vec2(400.0, 240.0) + spread) / (vec2(400.0, 240.0) + 2.0 * spread);
  vec3 c = textureLod(screen, SCREEN_UV, 0.0).rgb, plain = c;
  c = veiled(c, SCREEN_UV);
  if (glow.a > 0.0) c = min(c + glow.rgb * glow.a * reduced(at, grid), 1.0);
  if (sharp > 0.0) c = mix(c, textureLod(screen, at, 0.0).rgb, sharp);
  if (halo > 0.0) c = min(c + glow.rgb * halo * fine(at, vec2(256.0)), 1.0);
  // lo schermo del gioco taglia i colori (StageShader.Lost). Tre volte, una per passaggio, sarebbe troppo: contro le foto
  // del gioco torna una volta sola, e il perché non è chiaro.
  c = max(c - vec3(3.5, 1.5, 3.5) / 255.0, 0.0);
  // Il gioco disegna i segni dopo filtro e bagliore, ma coperti da chi ci sta davanti: dove lo schermo ha già il colore del segno, lo si lascia com'era.
  if (signed_) {
    vec4 own = textureLod(pure, SCREEN_UV, 0.0);
    if (own.a > 0.01) c = mix(c, plain, own.a * (1.0 - smoothstep(0.03, 0.08, distance(plain, own.rgb / own.a) * own.a)));
  }
  COLOR = vec4(c, 1.0);
}";

    public StageGlow()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = (int)RenderingServer.CanvasItemZMax;
        SetAnchorsPreset(LayoutPreset.FullRect);
        Material = new ShaderMaterial { Shader = new Shader { Code = Code } };
    }

    /// <summary>I segni che filtro e bagliore non devono toccare, disegnati da soli.</summary>
    public void Spare(Texture2D signs)
    {
        ((ShaderMaterial)Material).SetShaderParameter("pure", signs);
        ((ShaderMaterial)Material).SetShaderParameter("signed_", signs != null);
    }

    private bool _spares = true;
    /// <summary>Se di segni adesso ce ne sono: senza, si risparmia una lettura.</summary>
    public void Spares(bool any)
    {
        if (any == _spares) return;
        ((ShaderMaterial)Material).SetShaderParameter("signed_", _spares = any);
    }

    public void Show(StageLook look)
    {
        Visible = look != null;
        if (look == null) return;
        var material = (ShaderMaterial)Material;
        material.SetShaderParameter("glow", new Vector4(look.Glow.X, look.Glow.Y, look.Glow.Z, look.Glow.W));
        material.SetShaderParameter("sharp", look.Sharp);
        material.SetShaderParameter("halo", look.Halo);
    }

    /// <summary>
    /// A piedi (0x0025B98C) la copia è una, ridotta solo alla metà (misurato: foto con meno foto senza, errore 2,7 su 255), e
    /// niente la rimette a fuoco. Il gioco la fa più forte o più debole con la luce del posto, da -2 a 2; qui vale quella
    /// normale. Prima passa il filtro della zona (0x001FB520).
    /// </summary>
    public void Show(FieldLook look, Texture2D filter, bool glows)
    {
        var material = (ShaderMaterial)Material;
        material.SetShaderParameter("veil", filter);
        material.SetShaderParameter("veil_blend", filter == null ? -1 : look.FilterBlend);
        material.SetShaderParameter("veil_shown", look.FilterShown);
        material.SetShaderParameter("glow", glows && look.GlowKind == 3 ? new Vector4(look.Glow.X, look.Glow.Y, look.Glow.Z, look.Glow.W) : Vector4.Zero);
        material.SetShaderParameter("sharp", 0);
        material.SetShaderParameter("halo", 0);
        material.SetShaderParameter("grid", new Vector2(200, 120));
        material.SetShaderParameter("spread", new Vector2(look.GlowSpread.X, look.GlowSpread.Y));
    }

    /// <summary>Chi il gioco disegna dopo filtro e bagliore, ma sfumato e in mezzo alle cose: ha bisogno dei loro numeri per arrivarci col colore giusto (<see cref="Field.Puff"/>).</summary>
    public void Lend(ShaderMaterial to)
    {
        foreach (string what in new[] { "veil", "veil_blend", "veil_shown", "glow" }) to.SetShaderParameter(what, ((ShaderMaterial)Material).GetShaderParameter(what));
    }
}
