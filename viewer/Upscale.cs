using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Il filtro che ricostruisce i bordi dei disegni ingranditi. Non è del gioco, che mostra punti quadrati: si accende da Options, e spento non cambia niente.
/// Non tocca le immagini: lo fa la scheda video mentre disegna, quindi non costa memoria né caricamenti. Scritto da noi secondo il metodo pubblico degli xBR: per ogni angolo di un punto si guarda se fra i
/// vicini passa un bordo in diagonale, e se sì quell'angolo prende il colore di là, lungo una linea a 45, 30 o 60 gradi, sfumata quanto un punto dello schermo.
/// Dove un bordo non c'è, i colori scorrono da un punto all'altro.
/// </summary>
public static class Upscale
{
    /// <summary>La funzione "redrawn(immagine, dove, quanto è grande un suo punto)", da mettere in testa a uno shader; il colore esce com'è nell'immagine, non moltiplicato per la trasparenza.</summary>
    public const string Function = """
        vec4 picked(sampler2D from, ivec2 at, ivec2 most) { vec4 c = texelFetch(from, clamp(at, ivec2(0), most), 0); return vec4(c.rgb * c.a, c.a); }
        float apart(vec4 a, vec4 b) { return dot(abs(a - b), vec4(0.35, 0.55, 0.25, 0.6)); }
        vec4 bent(vec4 base, vec4 e, vec4 b, vec4 c, vec4 d, vec4 f, vec4 g, vec4 h, vec4 i, vec4 f4, vec4 i4, vec4 h5, vec4 i5, vec2 into, float soft) {
            float along = apart(e, c) + apart(e, g) + apart(i, h5) + apart(i, f4) + 4.0 * apart(h, f);
            float across = apart(h, d) + apart(h, i5) + apart(f, i4) + apart(f, b) + 4.0 * apart(e, i);
            float ef = apart(e, f), eh = apart(e, h);
            if (along >= across || ef < 0.02 || eh < 0.02) return base;
            float fg = apart(f, g), hc = apart(h, c);
            float past = (into.x + into.y - 1.5) * 0.7071;
            if (fg * 2.0 <= hc && apart(e, g) > 0.02 && apart(d, g) > 0.02) past = max(past, (into.y + 0.5 * into.x - 1.0) * 0.8944);
            if (hc * 2.0 <= fg && apart(e, c) > 0.02 && apart(b, c) > 0.02) past = max(past, (into.x + 0.5 * into.y - 1.0) * 0.8944);
            return mix(base, ef <= eh ? f : h, smoothstep(-soft, soft, past));
        }
        vec4 redrawn(sampler2D from, vec2 uv) {
            ivec2 size = textureSize(from, 0), most = size - 1;
            vec2 spot = uv * vec2(size), wide = fwidth(spot);
            float soft = max(wide.x, wide.y);
            if (soft > 0.75 || size.x < 4) return texture(from, uv);
            ivec2 at = ivec2(floor(spot));
            vec2 in_ = fract(spot), out_ = 1.0 - in_;
            soft *= 0.6;
            // Prima solo i nove più vicini: in mezzo a una tinta unita, o nel vuoto attorno a una figura, si finisce qui.
            vec4 a = picked(from, at + ivec2(-1, -1), most), b = picked(from, at + ivec2(0, -1), most), c = picked(from, at + ivec2(1, -1), most);
            vec4 d = picked(from, at + ivec2(-1, 0), most), e = picked(from, at, most), f = picked(from, at + ivec2(1, 0), most);
            vec4 g = picked(from, at + ivec2(-1, 1), most), h = picked(from, at + ivec2(0, 1), most), i = picked(from, at + ivec2(1, 1), most);
            vec4 away = vec4(apart(e, b), apart(e, d), apart(e, f), apart(e, h)), bias = vec4(apart(e, a), apart(e, c), apart(e, g), apart(e, i));
            if (max(max(max(away.x, away.y), max(away.z, away.w)), max(max(bias.x, bias.y), max(bias.z, bias.w))) < 0.004) return texelFetch(from, clamp(at, ivec2(0), most), 0);
            // Le sfumature: ogni vicino conta quanto è vicino e quanto somiglia, così i colori scorrono e i bordi no.
            vec2 low = max(0.5 - in_, 0.0), high = max(in_ - 0.5, 0.0), rest = 1.0 - low - high;
            vec4 like = exp(-away * away * 90.0), alike = exp(-bias * bias * 90.0);
            vec4 near = vec4(rest.x * low.y, low.x * rest.y, high.x * rest.y, rest.x * high.y) * like, corner = vec4(low.x * low.y, high.x * low.y, low.x * high.y, high.x * high.y) * alike;
            vec4 now = e * (1.0 - dot(near, vec4(1.0)) - dot(corner, vec4(1.0))) + b * near.x + d * near.y + f * near.z + h * near.w + a * corner.x + c * corner.y + g * corner.z + i * corner.w;
            // Un bordo in diagonale c'è solo se da una parte e dall'altra qualcosa cambia davvero.
            if (max(max(away.x, away.y), max(away.z, away.w)) > 0.02) {
                vec4 a1 = picked(from, at + ivec2(-1, -2), most), b1 = picked(from, at + ivec2(0, -2), most), c1 = picked(from, at + ivec2(1, -2), most);
                vec4 a0 = picked(from, at + ivec2(-2, -1), most), c4 = picked(from, at + ivec2(2, -1), most), d0 = picked(from, at + ivec2(-2, 0), most), f4 = picked(from, at + ivec2(2, 0), most);
                vec4 g0 = picked(from, at + ivec2(-2, 1), most), i4 = picked(from, at + ivec2(2, 1), most);
                vec4 g5 = picked(from, at + ivec2(-1, 2), most), h5 = picked(from, at + ivec2(0, 2), most), i5 = picked(from, at + ivec2(1, 2), most);
                // Un punto dello schermo sta in un quarto solo: basta l'angolo da quella parte, e i due accanto per le linee più piatte.
                if (in_.x + in_.y > 0.7) now = bent(now, e, b, c, d, f, g, h, i, f4, i4, h5, i5, in_, soft);
                if (out_.y + in_.x > 0.7) now = bent(now, e, d, a, h, b, i, f, c, b1, c1, f4, c4, vec2(out_.y, in_.x), soft);
                if (out_.x + out_.y > 0.7) now = bent(now, e, h, g, f, d, c, b, a, d0, a0, b1, a1, out_, soft);
                if (in_.y + out_.x > 0.7) now = bent(now, e, f, i, b, h, a, d, g, h5, g5, d0, g0, vec2(in_.y, out_.x), soft);
            }
            return now.a > 0.0 ? vec4(now.rgb / now.a, now.a) : vec4(0.0);
        }

        """;

    /// <summary>
    /// La curva di Catmull-Rom su quattro punti per lato, con cinque letture già mescolate dalla scheda video al posto di sedici; il risultato resta fra i colori letti, così vicino a
    /// un bordo forte non nascono aloni. Da molto vicino (<c>clean</c>) i salti piccoli, che sono quadretti di compressione, si stendono con una curva B-spline, e restano netti solo quelli grandi.
    /// </summary>
    private const string Curve = """
        vec4 curved(sampler2D from, vec2 uv, float clean) {
            vec2 size = vec2(textureSize(from, 0)), spot = uv * size, mid = floor(spot - 0.5) + 0.5, f = spot - mid;
            vec2 w0 = f * (-0.5 + f * (1.0 - 0.5 * f)), w1 = 1.0 + f * f * (-2.5 + 1.5 * f), w2 = f * (0.5 + f * (2.0 - 1.5 * f)), w3 = f * f * (-0.5 + 0.5 * f);
            vec2 w12 = w1 + w2, p0 = (mid - 1.0) / size, p3 = (mid + 2.0) / size, p12 = (mid + w2 / w12) / size;
            vec4 up = vec4(p12.x, p0.y, w12.x * w0.y, 0.0), left = vec4(p0.x, p12.y, w0.x * w12.y, 0.0), heart = vec4(p12, w12.x * w12.y, 0.0), right = vec4(p3.x, p12.y, w3.x * w12.y, 0.0), down = vec4(p12.x, p3.y, w12.x * w3.y, 0.0);
            vec4 t0 = textureLod(from, up.xy, 0.0), t1 = textureLod(from, left.xy, 0.0), t2 = textureLod(from, heart.xy, 0.0), t3 = textureLod(from, right.xy, 0.0), t4 = textureLod(from, down.xy, 0.0);
            vec4 now = t0 * up.z + t1 * left.z + t2 * heart.z + t3 * right.z + t4 * down.z;
            now /= up.z + left.z + heart.z + right.z + down.z;
            now = clamp(now, min(min(min(t0, t1), min(t2, t3)), t4), max(max(max(t0, t1), max(t2, t3)), t4));
            if (clean <= 0.0) return now;
            vec2 g = 1.0 - f, b0 = g * g * g / 6.0, b1 = 2.0 / 3.0 - 0.5 * f * f * (2.0 - f), b3 = f * f * f / 6.0, s0 = b0 + b1, s1 = 1.0 - s0;
            vec2 q0 = (mid - 1.0 + b1 / s0) / size, q1 = (mid + 1.0 + b3 / s1) / size;
            vec4 soft = (textureLod(from, q0, 0.0) * s0.x + textureLod(from, vec2(q1.x, q0.y), 0.0) * s1.x) * s0.y + (textureLod(from, vec2(q0.x, q1.y), 0.0) * s0.x + textureLod(from, q1, 0.0) * s1.x) * s1.y;
            vec4 gap = abs(now - soft);
            return mix(now, soft, clean * (1.0 - smoothstep(0.012, 0.04, max(max(gap.r, gap.g), max(gap.b, gap.a)))));
        }

        """;

    /// <summary>Nel frammento COLOR arriva già moltiplicato per l'immagine: la tinta da sola bisogna portarsela dal vertice.</summary>
    /// <summary>
    /// Le lettere sono solo trasparenza: si ricostruisce la forma con una curva morbida su nove punti e la si taglia netta alla misura dello schermo. Chi le disegna lo dice con una tinta sotto zero
    /// (<see cref="Letters"/>).
    /// </summary>
    private const string Lettered = """
        float lettered(sampler2D from, vec2 uv) {
            ivec2 size = textureSize(from, 0), most = size - 1;
            vec2 spot = uv * vec2(size), wide = fwidth(spot);
            float soft = max(wide.x, wide.y);
            if (soft > 0.75) return texture(from, uv).a;
            ivec2 at = ivec2(floor(spot));
            vec2 f = fract(spot), lo = 0.5 * (1.0 - f) * (1.0 - f), hi = 0.5 * f * f, mid = 1.0 - lo - hi;
            float sum = 0.0;
            for (int j = -1; j <= 1; j++) {
                float a = texelFetch(from, clamp(at + ivec2(-1, j), ivec2(0), most), 0).a, b = texelFetch(from, clamp(at + ivec2(0, j), ivec2(0), most), 0).a, c = texelFetch(from, clamp(at + ivec2(1, j), ivec2(0), most), 0).a;
                sum += (a * lo.x + b * mid.x + c * hi.x) * (j < 0 ? lo.y : j > 0 ? hi.y : mid.y);
            }
            float edge = clamp(soft * 0.9, 0.06, 0.3);
            return smoothstep(0.4 - edge, 0.4 + edge, sum);
        }
        vec4 drawn(sampler2D from, vec2 uv, vec4 tint) { return tint.r < 0.0 ? vec4(-tint.rgb, tint.a * lettered(from, uv)) : tint * redrawn(from, uv); }

        """;

    /// <summary>La tinta di una lettera, se chi la disegna ha il filtro: il segno resta anche se più su c'è chi scurisce o sfuma.</summary>
    public static Color Letters(Color tint) => new(-tint.R - 0.002f, -tint.G - 0.002f, -tint.B - 0.002f, tint.A);

    public const string Tinted = "varying vec4 tint;\nvoid vertex() { tint = COLOR; }\n";

    private static ShaderMaterial Of(string mode) => new() { Shader = new Shader { Code = $"shader_type canvas_item;\nrender_mode {mode};\n{Function}\n{Lettered}\n{Tinted}void fragment() {{ COLOR = drawn(TEXTURE, UV, tint); }}\n" } };
    private static readonly System.Lazy<ShaderMaterial> Plain = new(() => Of("blend_mix")), Sum = new(() => Of("blend_add"));

    /// <summary>
    /// Per chi in un disegno solo stende e somma, come il gioco quando cambia il modo a metà (0x002C5FA4: 6 e 7 stende, 6 e 1 somma). Una tinta con la trasparenza sotto zero si somma, con quella forza;
    /// tutto il resto si stende come sempre.
    /// </summary>
    private static ShaderMaterial Twofold(string color) => new() { Shader = new Shader { Code = $"shader_type canvas_item;\nrender_mode blend_premul_alpha;\n{(color == "COLOR" ? "" : Function + Lettered)}\n{Tinted}void fragment() {{ if (tint.a < 0.0) COLOR = vec4(tint.rgb * -tint.a, 0.0); else {{ vec4 now = {color}; COLOR = vec4(now.rgb * now.a, now.a); }} }}\n" } };
    private static readonly System.Lazy<ShaderMaterial> Both = new(() => Twofold("COLOR")), BothRedrawn = new(() => Twofold("drawn(TEXTURE, UV, tint)"));
    public static ShaderMaterial Sums => Both.Value;
    /// <summary>La tinta che, su chi ha <see cref="Sums"/>, si somma a ciò che c'è sotto.</summary>
    public static Color Summed(Color tint, float force) => tint with { A = -force };

    private static readonly System.Text.RegularExpressions.Regex Reads = new(@"\btexture(Lod)?\((tex0)\b");

    /// <summary>
    /// Per lo shader di un modello, e solo per la sua prima texture, quella col disegno: le altre sono luci e ombre già morbide, e su un telefono ogni lettura in più costa (a tre texture e tredici letture l'una si
    /// andava a 20 fotogrammi, 31/12). Dove legge una texture più da vicino di quanto è fitta, usa la curva migliore (<see cref="Curve"/>). Ogni texture ha la sua copia della funzione, perché Godot non ne lascia passare
    /// dalla stessa due che si ripetono in modo diverso.
    /// </summary>
    public static string Staged(string shader)
    {
        if (!Options.RedrawsModels) return shader;
        var known = new System.Collections.Generic.SortedSet<string>();
        shader = Reads.Replace(shader, m => { known.Add(m.Groups[2].Value); return $"{(m.Groups[1].Success ? "deep" : "wide")}_{m.Groups[2].Value}({m.Groups[2].Value}"; });
        if (known.Count == 0) return shader;
        var code = new System.Text.StringBuilder();
        foreach (string tex in known)
        {
            // Le texture dei modelli somigliano a foto: coi bordi ricostruiti, da vicino la roccia pare dipinta a olio. Qui basta una curva migliore di quella della scheda video.
            code.Append(Curve.Replace("curved(", $"curved_{tex}("));
            string near = $"vec2 wide = fwidth(uv * vec2(textureSize(from, 0)));\n    float span = max(wide.x, wide.y);\n    if (span <= 0.8) return curved_{tex}(from, uv, 1.0 - smoothstep(0.12, 0.3, span));\n";
            code.Append($"vec4 wide_{tex}(sampler2D from, vec2 uv) {{\n    {near}    return texture(from, uv);\n}}\nvec4 deep_{tex}(sampler2D from, vec2 uv, float level) {{\n    {near}    return textureLod(from, uv, level);\n}}\n");
        }
        int at = shader.IndexOf("void vertex()", System.StringComparison.Ordinal);
        return at < 0 ? shader : shader.Insert(at, code.ToString());
    }

    private static CanvasItem _last;
    private static bool _taken;

    /// <summary>Chi sta per disegnare ritagli lo passa di qui: se non ha un modo suo di mescolarsi, o solo si somma, prende il filtro.</summary>
    /// <returns>Se ce l'ha.</returns>
    public static bool Take(CanvasItem on)
    {
        if (!Options.Redraws) return false;
        if (ReferenceEquals(on, _last)) return _taken;
        _last = on;
        var worn = on.Material; // una volta sola: ogni domanda a Godot costa, e questa si fa per ogni riquadro a ogni fotogramma
        if (worn is null) on.Material = worn = Plain.Value;
        else if (worn is CanvasItemMaterial { BlendMode: CanvasItemMaterial.BlendModeEnum.Add }) on.Material = worn = Sum.Value;
        else if (Both.IsValueCreated && worn == Both.Value) on.Material = worn = BothRedrawn.Value;
        return _taken = worn == Plain.Value || worn == Sum.Value || BothRedrawn.IsValueCreated && worn == BothRedrawn.Value;
    }
}
