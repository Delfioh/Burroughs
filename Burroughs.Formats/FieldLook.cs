using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>A light of the figures: how much it colors, how much it shines where they reflect, and how much it brightens everywhere.</summary>
public sealed record FigureLight(Vector3 Diffuse, Vector3 Gloss, float Sheen)
{
    internal FigureLight Raised(float by, float sheen) => new(Vector3.Min(Diffuse + new Vector3(by), Vector3.One), Vector3.Min(Gloss + new Vector3(by), Vector3.One), sheen);
    internal FigureLight Scaled(float diffuse, float gloss, float sheen) => new(Vector3.Min(Diffuse * diffuse, Vector3.One), Vector3.Min(Gloss * gloss, Vector3.One), MathF.Min(1, Sheen * sheen));
    internal FigureLight Toward(FigureLight to, float share) => new(Vector3.Lerp(Diffuse, to.Diffuse, share), Vector3.Lerp(Gloss, to.Gloss, share), Sheen + (to.Sheen - Sheen) * share);
}

/// <summary>The three lights of the figures together (Light_Player1, 2 and 3).</summary>
public sealed record FigureLights(FigureLight Key, FigureLight Rim, FigureLight Fill)
{
    /// <summary>How much they move at each step towards those of the place (0x001E3DA0).</summary>
    private const float Pace = 0.2f;

    /// <summary>How they change where the floor says that it is darker, down to −2, or brighter, up to 2 (0x001E3A4C). The numbers are the game's.</summary>
    public FigureLights Under(int level) => level switch
    {
        2 => new(Key.Raised(0.6f, Key.Sheen), Rim.Raised(0.8f, 1), Fill.Scaled(1.6f, 1.6f, 1.6f)),
        1 => new(Key.Raised(0.3f, Key.Sheen), Rim.Raised(0.5f, 1), Fill.Scaled(1.2f, 1.2f, 1.2f)),
        -1 => new(Key.Scaled(0.4f, 0.5f, 0.5f), Rim.Scaled(0.4f, 0.5f, 1), Fill.Scaled(0.6f, 0.6f, 0.6f)),
        -2 => new(Key.Scaled(0.2f, 0.2f, 0.2f), Rim.Scaled(0.2f, 0.2f, 1), Fill.Scaled(0.4f, 0.4f, 0.4f)),
        _ => this,
    };

    public FigureLights Toward(FigureLights to) => new(Key.Toward(to.Key, Pace), Rim.Toward(to.Rim, Pace), Fill.Toward(to.Fill, Pace));
}

/// <summary>
/// The air of a zone on foot (map/mNNN/SKYNNN.TBL, read by 0x001E4190): screen filter, fog, lights on the figures, glow. Forty rows of 48 bytes, then an 8-byte
/// index per zone that says which one to use: several zones can share one.
/// </summary>
/// <param name="Filter">Which drawing of tex/stex/MAPFILTER covers the whole screen (0x001FB520); 0 none. It is what darkens the corners.</param>
/// <param name="FilterBlend">0 covers, 1 adds, 2 subtracts.</param>
/// <param name="FilterShown">How much of it is visible, from 0 to 1. The game can also make it pulse (0x001FB448): none of the 158 zones asks for it, and it is not done
/// here.</param>
/// <param name="Fog">0 grows straight with distance, 1 is exponential, 2 is exponential of the square (0x0014AAC8). Three zones ask for 1 and none for 2.</param>
/// <param name="FogStart">Where it starts, in map units. It can be behind the camera.</param>
/// <param name="FogEnd">Where it covers everything.</param>
/// <param name="FogDensity">Only for the two exponential ones: the linear one does not read it (0x0014AAEC).</param>
/// <param name="Glow">The glow: tint, and how much of the reduced screen is added to itself.</param>
/// <param name="GlowKind">0 none, 3 the one of the undergrounds; 1 and 2 are not done here: none of the 158 zones asks for them.</param>
/// <param name="GlowSpread">How far the copy sticks out of the screen, in pixels of the 400 by 240.</param>
/// <param name="Key">The light that the figures get from one side.</param>
/// <param name="ToKey">Towards where it is, from any point: it is far away.</param>
/// <param name="Rim">The second, between the viewer and the camera. The third is the same everywhere: <see cref="Fill"/>.</param>
/// <param name="ToShade">Where shadows come from: the side of the first light, but always 50 degrees high (measured on the matrix sent to the GPU).</param>
public sealed record FieldLook(int Filter, int FilterBlend, float FilterShown, int Fog, Vector3 FogColor, float FogStart, float FogEnd, float FogDensity,
    int GlowKind, Vector4 Glow, Vector2 GlowSpread, FigureLight Key, Vector3 ToKey, FigureLight Rim, Vector3 ToShade)
{
    public const int Rows = 40, RowSize = 48, ZonesAt = Rows * RowSize;

    /// <summary>The camera's planes on foot (0x00277D20): the 3DS's fog has 128 depth steps, and depends on these.</summary>
    public const float Near = 10, Far = 205000;
    /// <summary>And on the overworld (0x002665B0).</summary>
    public const float WorldNear = 20, WorldFar = 2560000;

    /// <summary>Width of the square around Flynn in which there are shadows.</summary>
    public const float ShadeSize = 1000;
    private const float ShadeHeight = 50 * MathF.PI / 180;

    /// <summary>The third light of the figures (0x001E38F8), the same everywhere.</summary>
    public static readonly FigureLight Fill = new(new Vector3(0.8f, 0.6f, 0.6f), new Vector3(0.4f, 0.3f, 0.3f), 0.5f);

    public FigureLights Figures => new(Key, Rim, Fill);

    /// <summary>
    /// Where the second and the third light are (0x002D52C8): 300 and 120 from what the camera looks at, coming towards it, the third 130 from the ground. They
    /// follow the camera, so Flynn is never black.
    /// </summary>
    public static (Vector3 Rim, Vector3 Fill) Lamps(Vector3 eye, Vector3 look, float floor)
    {
        var back = eye - look;
        float away = MathF.Max(0.01f, back.Length());
        back /= away;
        var fill = look + back * MathF.Min(away, 120);
        return (look + back * MathF.Min(away, 300), new Vector3(fill.X, floor + 130, fill.Z));
    }

    public static FieldLook Read(ReadOnlySpan<byte> r)
    {
        int wide = (sbyte)r[0x2A];
        float angle = Short(r, 0x1A) * MathF.PI / 180;
        return new FieldLook(Short(r, 0), Short(r, 6), Math.Clamp(255 + Short(r, 4), 0, 255) / 255f, r[8], new Vector3(r[9], r[10], r[11]) / 255, Short(r, 0xC) * 100f, Short(r, 0xE) * 100f,
            BinaryPrimitives.ReadSingleLittleEndian(r[0x10..]), r[0x28], new Vector4(r[0x2D], r[0x2E], r[0x2F], r[0x2C]) / 255,
            new Vector2(wide + 2, wide * 3 / 5 + 2),
            new FigureLight(new Vector3(r[0x14], r[0x15], r[0x16]) / 255, new Vector3(r[0x17], r[0x18], r[0x19]) / 255, 1),
            -Vector3.Normalize(new Vector3(MathF.Sin(angle), BinaryPrimitives.ReadSingleLittleEndian(r[0x1C..]), MathF.Cos(angle))),
            new FigureLight(new Vector3(r[0x20], r[0x21], r[0x22]) / 255, new Vector3(r[0x23], Short(r, 0x24), Short(r, 0x26)) / 255, 0.8f),
            new Vector3(-MathF.Sin(angle) * MathF.Cos(ShadeHeight), MathF.Sin(ShadeHeight), -MathF.Cos(angle) * MathF.Cos(ShadeHeight)));
    }

    /// <summary>Which map/sky/sky_NN.bam is behind a zone (0x0020E5A4); 0 none: almost all of Naraku has a ceiling.</summary>
    public static int Sky(ReadOnlySpan<byte> table, int zone) => BinaryPrimitives.ReadInt32LittleEndian(table[(ZonesAt + zone * 8)..]);

    /// <summary>The row that the game uses in a zone.</summary> <param name="instead">A row in place of its own (<see cref="Instead"/>).</param>
    public static FieldLook Of(ReadOnlySpan<byte> table, int zone, int? instead = null)
    {
        int row = instead ?? BinaryPrimitives.ReadInt32LittleEndian(table[(ZonesAt + zone * 8 + 4)..]);
        if (row is < 0 or >= Rows) throw new ArgumentOutOfRangeException(nameof(zone), $"Area {zone} asks for row {row}.");
        return Read(table.Slice(row * RowSize, RowSize));
    }

    private const int Reddens = 0xD2, Clears = 0xD4;
    /// <summary>
    /// A single exception, written in the code (0x0027D700): in 18-4 and 18-5, from flag 0D2 to 0D4, the air is the sixth row, which no zone asks for.
    /// </summary>
    public static int? Instead(int map, int zone, Func<int, bool> flag) => map == 18 && zone is 4 or 5 && flag(Reddens) && !flag(Clears) ? 6 : null;

    private static int Short(ReadOnlySpan<byte> r, int at) => BinaryPrimitives.ReadInt16LittleEndian(r[at..]);
}
