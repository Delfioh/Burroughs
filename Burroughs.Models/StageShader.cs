using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using SPICA.Formats.CtrH3D.Model.Material;
using SPICA.Math3D;
using SPICA.PICA.Commands;

namespace Burroughs.Models;

/// <summary>
/// A 3DS material rewritten as a Godot shader: the same six stages, with all the textures, the light on vertices, the per-pixel one and fog. Arithmetic is done on
/// colors as they are written, which is how the 3DS does it. The light on vertices is read in the game's shader (nwgfx_DefaultShader.bcsdr, l_calc_color and
/// l_calc_vertex_lighting): vertex color PLUS ambient PLUS diffuse * max(N·L, 0). It adds, it does not multiply: this is why some backgrounds have negative lights,
/// which darken.
/// </summary>
public static class StageShader
{
    /// <summary>The values that change from place to place: the loader sets them (<see cref="StageLight"/> and fog).</summary>
    public static readonly string[] Shared =
        { "sun", "sun_ambient", "sun_diffuse", "fill_direction", "fill_diffuse", "ambient", "fog_color", "fog_strength", "fog_range" };

    /// <summary>Beyond this distance the last of the 128 fog steps begins: near plane 0.1 times 128.</summary>
    public const float FogStarts = 12.8f;

    /// <summary>
    /// The game's screen has 5, 6 and 5 bits per color (register 0x117, format 3) and cuts the rest: 3.5, 1.5 and 3.5 levels out of 255. Measured: with fog at its
    /// maximum, (60, 50, 70) becomes (57, 48, 66). Here the average loss is removed instead of cutting: the tint is the same, without the bands that would show
    /// when enlarged. It is lost once per pixel, not once per layer: the recompiled original draws at 8 bits and converts at the end. Measured on the fall
    /// of the prologue, where about twenty clouds over each other would turn green. The real 3DS may cut at every layer: not checked.
    /// </summary>
    public const string Lost = "vec3(3.5, 1.5, 3.5) / 255.0";

    /// <summary>
    /// What to write in ALBEDO so that exactly this color reaches the screen. Measured in Godot 4.7.2: Mobile and Forward+ want the linear value; Compatibility
    /// takes it as sRGB, but runs it through linear and back with two approximate formulas that crush blacks (0.05 becomes 0.031). Here that round trip is
    /// inverted, and the result is right to the single level.
    /// </summary>
    private const string Shown = """
        vec3 shown(vec3 c) {
          vec3 l = pow((c + 0.055) / 1.055, vec3(2.4));
        #if CURRENT_RENDERER == RENDERER_COMPATIBILITY
          vec3 y = max(c, 0.02);
          for (int i = 0; i < 4; i++)
            y -= (y * (y * (y * 0.305306011 + 0.682171111) + 0.012522878) - l) / (y * (y * 0.915918033 + 1.364342222) + 0.012522878);
          return y;
        #else
          return mix(c / 12.92, l, step(vec3(0.04045), c));
        #endif
        }

        """;

    /// <summary>
    /// How much fog there is at a distance. In battle it is all in the last step (<see cref="FogStarts"/>). On foot fog_range gives start, end, near and far plane:
    /// the 3DS has 128 equal depth steps, which are very long far away, and goes straight from one to the next. A correctly computed fog would be different from
    /// the game's.
    /// </summary>
    private static readonly string Fog = $$"""
        float fog_at(float step) {
          float away = fog_range.z * fog_range.w / (fog_range.w - step / 128.0 * (fog_range.w - fog_range.z));
          return clamp((away - fog_range.x) / (fog_range.y - fog_range.x), 0.0, 1.0);
        }
        float fog(float away) {
          if (fog_range.w == 0.0) return clamp(1.0 - {{Number(FogStarts)}} / away, 0.0, 1.0);
          float step = clamp(fog_range.w / (fog_range.w - fog_range.z) * (1.0 - fog_range.z / away), 0.0, 1.0) * 128.0;
          float low = min(floor(step), 127.0);
          return mix(fog_at(low), fog_at(low + 1.0), step - low);
        }

        """;

    /// <summary>
    /// How much a point is in shadow: four blended cells, like the 3DS. Only the silhouette seen from the light counts, not who is closer: whoever casts it is dark
    /// too, all over, and the shadow also falls on what is between them and the light, up to the ceiling (measured in the original, map 2 zone 7; in the code the
    /// comparison is set up, 0x00131BBC, and was not seen).
    /// </summary>
    private const string Shadow = """
        uniform float shade;
        uniform sampler2D shade_map : filter_nearest, repeat_disable;
        uniform float shade_size = 1000.0;
        uniform vec3 shade_center;
        uniform vec3 shade_right;
        uniform vec3 shade_up;
        float shaded(vec3 p) {
          p = (p - shade_center) / shade_size;
          vec2 at = vec2(0.5 + dot(p, shade_right), 0.5 - dot(p, shade_up)) * 256.0 - 0.5, part = fract(at);
          vec4 dark;
          for (int i = 0; i < 4; i++) {
            ivec2 cell = ivec2(floor(at)) + ivec2(i & 1, i >> 1);
            dark[i] = cell.x < 0 || cell.y < 0 || cell.x > 255 || cell.y > 255 ? 0.0 : step(0.5, texelFetch(shade_map, cell, 0).r);
          }
          return mix(mix(dark.x, dark.y, part.x), mix(dark.z, dark.w, part.x), part.y);
        }

        """;

    /// <summary>
    /// What a material does with shadow: the game reads the number "shadow" written next to it in the file (0x0014E9F4, 0x002FB5C8). 0 receives it, by half; 1
    /// casts it; 2 casts and receives it, by four tenths (0x00464AF0, +0x60 and +0x64). Without a number, nothing. SPICA puts a dollar sign in front of the names.
    /// </summary>
    public static int? Shadowed(H3DMaterial material) =>
        material.MaterialParams.MetaData?.FirstOrDefault(v => v.Name == "$shadow")?.Values is { Count: > 0 } found && found[0] is int kind ? Math.Clamp(kind, 0, 2) : null;

    /// <param name="levels"> How many versions each of the three textures has, counting the full one; 0 if there is none, and then it counts as white. Almost all
    /// have a single one: the game does not blend them from afar, and the stages that multiply them by themselves give another tint. </param> <param name="figure">
    /// For walking figures: three per-pixel lights (lamp_at, lamp_diffuse, lamp_gloss, lamp_sheen) instead of the background's. With w zero lamp_at is a direction,
    /// otherwise a point. The second and the third go through lamp_spot (<see cref="StageLight.Spot"/>). The reflection counts as much as the normal looks half-way
    /// between light and eye. </param> <param name="gloss">The reflection's curve, 256 values from 0 to 1; without it, the reflection is full everywhere.</param>
    /// <param name="around">The ambient, if it is fixed and its own: see <see cref="StageLight.Around"/>.</param>
    public static string Write(H3DMaterial material, IReadOnlyList<int> levels, bool figure = false, IReadOnlyList<float>? gloss = null, System.Numerics.Vector3? around = null)
    {
        var p = material.MaterialParams;
        bool blend = Blends(p), times = Multiplies(p), add = blend && !times && p.BlendFunction.ColorDstFunc == PICABlendFunc.One;
        // Only one material subtracts, the red of the rite that goes wrong; only one multiplies, the hunters' hall in m002_09.
        bool takes = add && p.BlendFunction.ColorEquation == PICABlendEquation.FuncReverseSubtract;
        bool lit = p.Flags.HasFlag(H3DMaterialFlags.IsFragmentLightingEnabled), shaded = p.Flags.HasFlag(H3DMaterialFlags.IsVertexLightingEnabled);
        // What blends does not write depth, or a halo would cover the flame behind it. In backgrounds this holds for all 796 materials (bit IsMaskEnabled of the
        // file); SPICA loses that bit and always says yes in DepthWrite.
        var modes = new List<string> { "unshaded", times ? "blend_mul" : takes ? "blend_sub" : add ? "blend_add" : "blend_mix", blend ? "depth_draw_never" : "depth_draw_always" };
        modes.Add(p.FaceCulling == PICAFaceCulling.Never ? "cull_disabled" : "cull_back");

        var code = new StringBuilder();
        void Line(string text) => code.Append(text).Append('\n');
        Line("shader_type spatial;");
        Line($"render_mode {string.Join(", ", modes)};");
        for (int s = 0; s < 3; s++)
        {
            if (levels[s] == 0) continue;
            Line($"uniform sampler2D tex{s} : {Filter(material, s, levels[s])}, {(Repeats(material, s) ? "repeat_enable" : "repeat_disable")};");
            Line($"uniform vec3 u{s} = vec3(1.0, 0.0, 0.0);");
            Line($"uniform vec3 v{s} = vec3(0.0, 1.0, 0.0);");
        }
        Line($"uniform vec4 diffuse = {Four(p.DiffuseColor.ToVector4())};");
        Line("uniform vec4 sun = vec4(0.0, 1.0, 0.0, 0.0);\nuniform vec3 sun_ambient;\nuniform vec3 sun_diffuse;");
        Line("uniform vec3 fill_direction = vec3(0.0, 1.0, 0.0);\nuniform vec3 fill_diffuse;\nuniform vec3 ambient = vec3(0.5);\nuniform vec4 fill_at;");
        Line("uniform vec3 fog_color;\nuniform float fog_strength;\nuniform vec4 fog_range;");
        Line("varying vec4 primary;\nvarying vec3 facing;\nvarying float far;");
        figure &= lit;
        // On foot the game puts the shadow map in place of texture 0 and adds two stages that darken (0x002A34A4): on transparent things too.
        bool shadow = Shadowed(material) is 0 or 2;
        if (shadow) code.Append(Shadow);
        if ((shadow || lit) && !figure) Line("varying vec3 place;");
        if (figure)
        {
            Line("uniform vec4 lamp_at[3];\nuniform vec3 lamp_diffuse[3];\nuniform vec3 lamp_gloss[3];\nuniform float lamp_sheen[3];\nuniform float lamp_spot[256];\nvarying vec3 place;");
            Line("float spot_at(float x) { x *= 256.0; int i = min(int(x), 255); return mix(lamp_spot[i], lamp_spot[min(i + 1, 255)], clamp(x - float(i), 0.0, 1.0)); }");
            if (gloss != null)
            {
                Line($"const float curve[256] = float[]({string.Join(", ", gloss.Select(Number))});");
                Line("float gloss_at(float x) { x *= 256.0; int i = min(int(x), 255); return mix(curve[i], curve[min(i + 1, 255)], clamp(x - float(i), 0.0, 1.0)); }");
            }
        }
        code.Append(Shown);
        Line($"const vec3 lost = {Lost};");
        code.Append(Fog);
        if (Enumerable.Range(0, 3).Any(s => levels[s] > 0 && !Repeats(material, s)))
            Line("float mirror(float x) { x = mod(x, 2.0); return x > 1.0 ? 2.0 - x : x; }");
        Line("void vertex() {");
        Line("  facing = normalize(MODEL_NORMAL_MATRIX * NORMAL);");
        Line("  primary = vec4(COLOR.rgb, COLOR.a * diffuse.a);");
        if (shaded)
        {
            Line("  vec3 to_sun = sun.w == 0.0 ? sun.xyz : normalize(sun.xyz - (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz);");
            Line($"  primary.rgb += {Three(p.AmbientColor)} * sun_ambient + diffuse.rgb * sun_diffuse * max(dot(facing, to_sun), 0.0);");
        }
        Line("  far = -(MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).z;");
        if (figure || shadow || lit) Line("  place = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;");
        Line("}");

        // Which of the reduced versions: chosen as the 3DS does, which stops at the last one in the file.
        if (levels.Any(l => l > 1))
            Line("float level(vec2 at, vec2 size, float bias, float last) {\n  vec2 x = dFdx(at) * size, y = dFdy(at) * size;\n" +
                "  return clamp(0.5 * log2(max(max(dot(x, x), dot(y, y)), 1e-8)) + bias, 0.0, last);\n}");
        Line("void fragment() {");
        Line("  vec4 primary_color = clamp(primary, 0.0, 1.0);");
        for (int s = 0; s < 3; s++)
        {
            if (levels[s] == 0) { Line($"  vec4 t{s} = vec4(1.0);"); continue; }
            string uv = $"{(SetOf(p, s) == 1 ? "UV2" : "UV")}, 1.0";
            string bias = Number(material.TextureMappers[s].LODBias);
            // The 3DS counts from below, the GLB's textures from above.
            Line($"  vec2 w{s} = vec2(dot(u{s}, vec3({uv})), dot(v{s}, vec3({uv})));");
            var map = material.TextureMappers[s];
            string place = Repeats(material, s) ? $"w{s}.x, 1.0 - w{s}.y" : $"{Wrap(map.WrapU, $"w{s}.x")}, 1.0 - {Wrap(map.WrapV, $"w{s}.y")}";
            Line($"  vec4 t{s} = textureLod(tex{s}, vec2({place}), {(levels[s] > 1 ? $"level(w{s}, vec2(textureSize(tex{s}, 0)), {bias}, {levels[s] - 1}.0)" : "0.0")});");
        }
        if (figure)
        {
            Line($"  vec3 lit = {Three(p.EmissionColor)} + {Three(p.AmbientColor)} * ambient, shine = vec3(0.0), n = normalize(facing), eye = normalize(CAMERA_POSITION_WORLD - place);");
            Line("  for (int i = 0; i < 3; i++) {");
            Line("    vec3 to = normalize(lamp_at[i].xyz - place * lamp_at[i].w);");
            Line("    float half_way = max(dot(n, normalize(to + eye)), 0.0), share = i == 0 ? 1.0 : spot_at(half_way);");
            Line("    lit += diffuse.rgb * lamp_diffuse[i] * (max(dot(n, to), 0.0) * share);");
            Line($"    shine += ({Three(p.Specular0Color)} * lamp_gloss[i]{(gloss == null ? "" : " * gloss_at(half_way)")} + {Three(p.Specular1Color)} * lamp_sheen[i]) * share;");
            Line("  }");
            Line("  vec4 light = vec4(clamp(lit, 0.0, 1.0), 1.0), second = vec4(clamp(shine, 0.0, 1.0), 1.0);");
        }
        else Line(lit
            ? $"  vec4 light = vec4(clamp({Three(p.EmissionColor)} + {Three(p.AmbientColor)} * {(around is { } own ? $"vec3({Number(own.X)}, {Number(own.Y)}, {Number(own.Z)})" : "ambient")} + diffuse.rgb * fill_diffuse * max(dot(normalize(facing), fill_at.w > 0.0 ? normalize(fill_at.xyz - place) : fill_direction), 0.0), 0.0, 1.0), 1.0);"
            : "  vec4 light = vec4(0.0);");
        Line($"  vec4 now = vec4(0.0), buffer = {Four(p.TexEnvBufferColor.ToVector4())}, next = buffer;");
        for (int i = 0; i < p.TexEnvStages.Length; i++)
        {
            var stage = p.TexEnvStages[i];
            string Source(PICATextureCombinerSource from) => from switch
            {
                PICATextureCombinerSource.PrimaryColor => "primary_color",
                PICATextureCombinerSource.FragmentPrimaryColor => "light",
                PICATextureCombinerSource.FragmentSecondaryColor => figure ? "second" : $"vec4({Three(p.Specular0Color)}, 1.0)", // on backgrounds the game's light has no tables: the reflection is a constant
                PICATextureCombinerSource.Texture0 => "t0",
                PICATextureCombinerSource.Texture1 => "t1",
                PICATextureCombinerSource.Texture2 => "t2",
                PICATextureCombinerSource.Texture3 => "vec4(1.0)",
                PICATextureCombinerSource.Constant => Four(ConstantOf(p, i)),
                PICATextureCombinerSource.PreviousBuffer => "buffer",
                _ => "now",
            };
            var c = Enumerable.Range(0, 3).Select(k => ColorOf(Source(stage.Source.Color[k]), stage.Operand.Color[k])).ToArray();
            var a = Enumerable.Range(0, 3).Select(k => AlphaOf(Source(stage.Source.Alpha[k]), stage.Operand.Alpha[k])).ToArray();
            Line("  now = clamp(vec4(" +
                $"{Combine(stage.Combiner.Color, c, "vec3")} * {1 << (int)stage.Scale.Color}.0, " +
                $"{Combine(stage.Combiner.Alpha, a, "float")} * {1 << (int)stage.Scale.Alpha}.0), 0.0, 1.0);");
            // The buffer register takes this stage's output and offers it from the next one.
            Line("  buffer = next;");
            if (stage.UpdateColorBuffer) Line("  next.rgb = now.rgb;");
            if (stage.UpdateAlphaBuffer) Line("  next.a = now.a;");
        }
        if (p.AlphaTest.Enabled && p.AlphaTest.Function is PICATestFunc.Greater or PICATestFunc.Gequal)
            Line($"  if (now.a {(p.AlphaTest.Function == PICATestFunc.Greater ? "<=" : "<")} {Number(p.AlphaTest.Reference / 255f)}) discard;");
        if (shadow) Line("  if (shade > 0.0) now.rgb *= 1.0 - shade * shaded(place);");
        // Every environment has a single fog, number 0: those that ask for another stay without.
        if (p.Flags.HasFlag(H3DMaterialFlags.IsFogEnabled) && p.FogIndex == 0)
            Line($"  now.rgb = mix(now.rgb, fog_color, fog_strength * fog(max(far, 0.1)));");
        // The background has already lost its part (see Lost): what is laid over loses it in proportion to how much it covers, what is added does not.
        Line(add ? "  now = vec4(now.rgb * now.a, 1.0);"
            : times ? "  now.a = 1.0;"
            : blend ? "  now.rgb = max(now.rgb - lost, 0.0);"
            : "  now.rgb = clamp((now.rgb - lost) / (1.0 - 2.0 * lost), 0.0, 1.0);");
        Line("  ALBEDO = shown(now.rgb);");
        if (blend) Line("  ALPHA = now.a;");
        Line("}");
        return code.ToString();
    }

    public static bool Blends(H3DMaterialParams p) =>
        p.ColorOperation.BlendMode == PICABlendMode.Blend && (p.BlendFunction.ColorDstFunc != PICABlendFunc.Zero || Multiplies(p));

    /// <summary>What is already there, times its color.</summary>
    private static bool Multiplies(H3DMaterialParams p) => p.ColorOperation.BlendMode == PICABlendMode.Blend
        && (p.BlendFunction.ColorSrcFunc, p.BlendFunction.ColorDstFunc) == (PICABlendFunc.DestinationColor, PICABlendFunc.Zero);

    /// <summary>
    /// A stage's constant. The GPU command saved in the file always carries black: the real color is one of the material's six, and the game writes it over when
    /// drawing.
    /// </summary>
    public static Vector4 ConstantOf(H3DMaterialParams p, int stage) => (p.GetConstantIndex(stage) switch
    {
        0 => p.Constant0Color, 1 => p.Constant1Color, 2 => p.Constant2Color, 3 => p.Constant3Color,
        4 => p.Constant4Color, 5 => p.Constant5Color, 6 => p.EmissionColor, 7 => p.AmbientColor,
        8 => p.DiffuseColor, 9 => p.Specular0Color, 10 => p.Specular1Color, _ => p.TexEnvStages[stage].Color,
    }).ToVector4();

    /// <summary>Which coordinate each of the three textures uses.</summary>
    public static int CoordinateOf(H3DMaterialParams p, int slot) =>
        slot == 2 && p.TexCoordConfig is H3DTexCoordConfig.Config0110 or H3DTexCoordConfig.Config0111 or H3DTexCoordConfig.Config0112
            ? Math.Min(slot, 1) : slot;

    private static int SetOf(H3DMaterialParams p, int slot) => (int)p.TextureSources[CoordinateOf(p, slot)];

    private static string Filter(H3DMaterial m, int slot, int levels) =>
        m.TextureMappers[slot].MagFilter == H3DTextureMagFilter.Nearest ? "filter_nearest" : levels > 1 ? "filter_linear_mipmap" : "filter_linear";

    private static bool Repeats(H3DMaterial m, int slot) =>
        m.TextureMappers[slot] is { WrapU: PICATextureWrap.Repeat, WrapV: PICATextureWrap.Repeat };

    private static string Wrap(PICATextureWrap wrap, string x) => wrap switch
    {
        PICATextureWrap.Repeat => $"fract({x})", PICATextureWrap.Mirror => $"mirror({x})", _ => $"clamp({x}, 0.0, 1.0)",
    };

    private static string Number(float x) => x.ToString("0.0#####", CultureInfo.InvariantCulture);
    private static string Four(Vector4 v) => $"vec4({Number(v.X)}, {Number(v.Y)}, {Number(v.Z)}, {Number(v.W)})";
    private static string Three(RGBA c) => $"vec3({Number(c.R / 255f)}, {Number(c.G / 255f)}, {Number(c.B / 255f)})";

    private static string ColorOf(string v, PICATextureCombinerColorOp op) => op switch
    {
        PICATextureCombinerColorOp.Color => $"{v}.rgb",
        PICATextureCombinerColorOp.OneMinusColor => $"(1.0 - {v}.rgb)",
        PICATextureCombinerColorOp.Alpha => $"{v}.aaa",
        PICATextureCombinerColorOp.OneMinusAlpha => $"(1.0 - {v}.aaa)",
        PICATextureCombinerColorOp.Red => $"{v}.rrr",
        PICATextureCombinerColorOp.OneMinusRed => $"(1.0 - {v}.rrr)",
        PICATextureCombinerColorOp.Green => $"{v}.ggg",
        PICATextureCombinerColorOp.OneMinusGreen => $"(1.0 - {v}.ggg)",
        PICATextureCombinerColorOp.Blue => $"{v}.bbb",
        _ => $"(1.0 - {v}.bbb)",
    };

    private static string AlphaOf(string v, PICATextureCombinerAlphaOp op) => op switch
    {
        PICATextureCombinerAlphaOp.Alpha => $"{v}.a", PICATextureCombinerAlphaOp.OneMinusAlpha => $"(1.0 - {v}.a)",
        PICATextureCombinerAlphaOp.Red => $"{v}.r", PICATextureCombinerAlphaOp.OneMinusRed => $"(1.0 - {v}.r)",
        PICATextureCombinerAlphaOp.Green => $"{v}.g", PICATextureCombinerAlphaOp.OneMinusGreen => $"(1.0 - {v}.g)",
        PICATextureCombinerAlphaOp.Blue => $"{v}.b", _ => $"(1.0 - {v}.b)",
    };

    private static string Combine(PICATextureCombinerMode mode, string[] x, string type) => mode switch
    {
        PICATextureCombinerMode.Replace => x[0],
        PICATextureCombinerMode.Modulate => $"({x[0]} * {x[1]})",
        PICATextureCombinerMode.Add => $"({x[0]} + {x[1]})",
        PICATextureCombinerMode.AddSigned => $"({x[0]} + {x[1]} - 0.5)",
        PICATextureCombinerMode.Interpolate => $"mix({x[1]}, {x[0]}, {x[2]})",
        PICATextureCombinerMode.Subtract => $"({x[0]} - {x[1]})",
        PICATextureCombinerMode.MultAdd => $"({x[0]} * {x[1]} + {x[2]})",
        PICATextureCombinerMode.AddMult => $"(min({x[0]} + {x[1]}, {type}(1.0)) * {x[2]})",
        _ => type == "vec3" ? $"vec3(4.0 * dot({x[0]} - 0.5, {x[1]} - 0.5))" : "1.0",
    };
}
