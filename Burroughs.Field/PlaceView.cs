using System;
using System.Numerics;

namespace Burroughs.Field;

/// <summary>
/// The framings of a place (0x002D27F8). Almost everywhere the three of the dungeons; one area of Naraku has the second a bit lower; four arenas have
/// only one, from far away and above: there the D-pad changes nothing, walls do not bring the eye closer, and its height is told by <see cref="Height"/>.
/// </summary>
public sealed class PlaceView
{
    public static readonly PlaceView Common = new(FieldView.Dungeons, FieldCamera.FieldOfView);

    public FieldView[] Views { get; }
    /// <summary>Degrees of field of view, vertical.</summary>
    public float Opening { get; }
    public bool Arena => _map != 0;
    private readonly int _map;

    private PlaceView(FieldView[] views, float opening, int map = 0) => (Views, Opening, _map) = (views, opening, map);

    public static PlaceView Of(int map, int part) => (map, part) switch
    {
        (10, 8) => new(new[] { FieldView.Dungeons[0], new FieldView(100, 200, 380), FieldView.Dungeons[2] }, FieldCamera.FieldOfView),
        (25, 3) or (26, 1) or (27, 1) => new(new[] { new FieldView(250, 170, 700) }, 50, map),
        (28, 1) => new(new[] { new FieldView(350, 170, 550) }, 55, map),
        _ => Common,
    };

    private static float Past(float value, float most, float by = 1) => Math.Clamp(value * by, 0, most);

    /// <summary>
    /// 0x001F82AC: at what height the eye is in an arena. It rises with Flynn and toward the edges, and more when looking toward the center from outside: past 70 degrees, up
    /// to the full amount at 160.
    /// </summary>
    /// <param name="at">Where the figure is.</param>
    /// <param name="eye">Where the eye would be: only its position on the plane counts.</param>
    public float Height(Vector3 at, Vector3 eye, float angle)
    {
        var (height, middle, low, more) = _map switch
        {
            25 => (-100 + Past(at.Z - 3000, 200, 0.5f) + (at.X < -2400 ? Past(-2400 - at.X, 400, 0.5f) : 0) + Past(-3000 - at.Z, 200, 0.5f), (950f, 500f), -600f, 900f),
            26 => (-500 + Past(at.Y + 1500, 900) * (2 / 3f) + Past(-400 - at.Z, 150), (350f, -100f), -600f, 900f),
            27 => (-500 + Past(at.Y + 1500, 900) * (2 / 3f) + Past(at.Z - 1000, 200, 0.5f), (100f, -600f), -700f, 900f),
            28 => (-700 + Past(at.Y + 1400, 700) * (8 / 7f), (1800f, 1000f), -700f, 100f),
            _ => throw new InvalidOperationException("not an arena"),
        };
        float turn = MathF.Abs(Turn.Between(angle, Turn.Toward(new Vector3(middle.Item1, 0, middle.Item2), eye)));
        if (at.Y > low && turn > 70) height += MathF.Min(turn - 70, 90) / 90 * more * (MathF.Min(at.Y - low, 500) / 500);
        return height;
    }
}
