namespace Burroughs.Formats;

/// <summary>
/// How the fog grows between its start and its end. The shaders in the converted data only know the straight one (StageShader.Fog in Burroughs.Models): here they get the others when they are loaded, so
/// that nobody has to convert again. The game fills its table of 128 steps with one of three formulas (0x0014AAC8): straight (0x0014AAEC), exponential (0x0014AAFC),
/// exponential of the square (0x0014AB14). Before the start there is none and past the end it covers everything, whatever the kind (0x0014AAA0, 0x0014AAB0). Checked against the table that the GPU
/// receives in zone 18-6: all 128 values are the same.
/// </summary>
public static class FogCurve
{
    private const string Straight = "return clamp((away - fog_range.x) / (fog_range.y - fog_range.x), 0.0, 1.0);";

    /// <summary>fog_range.xy are start and end, fog_curve.x is the kind (<see cref="FieldLook.Fog"/>) and fog_curve.y the density.</summary>
    private const string Code = """
        float part = (away - fog_range.x) / (fog_range.y - fog_range.x);
          if (fog_curve.x < 0.5 || part <= 0.0 || part > 1.0) return clamp(part, 0.0, 1.0);
          part *= fog_curve.y;
          return 1.0 - exp(fog_curve.x < 1.5 ? -part : -part * part);
        """;

    /// <summary>The same shader with all the curves. Without fog_curve, or with zero in it, nothing changes.</summary>
    public static string Into(string shader) => !shader.Contains(Straight) ? shader : shader.Replace(Straight, Code).Replace("uniform vec4 fog_range;", "uniform vec4 fog_range;\nuniform vec2 fog_curve;");
}
