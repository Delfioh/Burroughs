using System;
using System.Numerics;

namespace Burroughs.Field;

/// <summary>
/// The mark above a point of the world map, thirty steps a second (0x001E5D84, types 0x22 and up). An unknown one appears all at once at
/// 1200, with a sound; from then on it is visible from 2500. It stands above its rug and sways; for whoever goes in front of it, it rises, grows and opens the sign.
/// </summary>
public sealed class Landmark
{
    public enum Phase { Unknown, Distant, Shown, Rising, Open }

    /// <summary>How high above the point the rug and the base of the heights are (0x0025320C), and the side of the rug (0x0025AC34).</summary>
    public const float Up = 40, Rug = 300;
    public const float Finds = 1200, Seen = 2500; // 0x0025320C, 0x001E62B0
    private const float Level = 200, Still = 200, Raised = 300, Sway = 35, Small = 120, Large = 168;
    private const int Leans = 4, Rises = 11;

    public Vector3 Point { get; }
    public Phase Now { get; private set; }
    public int Time { get; private set; }
    /// <summary>True in the step in which it is found: whoever keeps the game records it.</summary>
    public bool Learned { get; private set; }
    /// <summary>How high it is above the rug.</summary>
    public float Height { get; private set; }
    /// <summary>Half the side of the picture.</summary>
    public float Half { get; private set; } = Small;
    /// <summary>How far the picture has moved aside to make room for the sign; and how much of the sign has unrolled, from 0 to 1.</summary>
    public float Aside { get; private set; }
    public float Unroll => Now switch { Phase.Rising => Math.Clamp((Time - Leans) / 6f, 0, 1), Phase.Open => 1, _ => 0 };
    public bool Visible => Now >= Phase.Shown;

    /// <summary>The sign (0x0025A434): as wide as it is unrolled, it starts 210 left of the picture and sits 42 lower.</summary>
    public const float BoardWide = 1344, BoardHigh = 336, BoardBack = 210, BoardDown = 42;

    private float _swing;

    public Landmark(Vector3 point, bool known) => (Point, Now) = (point, known ? Phase.Distant : Phase.Unknown);

    /// <summary>On arrival, whatever is visible is already in place (0x00264900).</summary>
    public void Arrive(Vector3 walker)
    {
        if (Now == Phase.Distant && Within(walker, Seen)) (Now, Height) = (Phase.Shown, Still);
    }

    /// <summary>It became known some other way (0x00248FA4).</summary>
    public void Reveal() { if (Now == Phase.Unknown) (Now, Time) = (Phase.Distant, 0); }

    /// <returns>The sound to play, or zero.</returns>
    public int Step(Vector3 walker, bool faced)
    {
        Learned = false;
        int sound = 0;
        var was = Now;
        switch (Now)
        {
            case Phase.Unknown when Within(walker, Finds): (Now, Learned, sound) = (Phase.Shown, true, Beacon.Studied); break; // 0x001E6784
            case Phase.Distant when Within(walker, Seen): Now = Phase.Shown; break;
            case Phase.Shown when faced: (Now, sound) = (Phase.Rising, Beacon.Unrolled); break; // 0x0024F2E8
            case Phase.Shown when !Within(walker, Seen): Now = Phase.Distant; break;
            case Phase.Rising when !faced: Now = Phase.Shown; break;
            case Phase.Rising when Time + 1 >= Rises: Now = Phase.Open; break;
            case Phase.Open when !faced: Now = Phase.Shown; break;
        }
        Time = Now == was ? Time + 1 : 0;
        if (!Visible) { (Height, Half, Aside, _swing) = (0, Small, 0, 0); return sound; }
        float lifted = Now switch { Phase.Rising => Raised * MathF.Min(1, Time / (float)Leans), Phase.Open => Raised, _ => 0 };
        if (Now != Phase.Rising) _swing += 0.2f;
        float aim = Still + lifted + Sway * MathF.Sin(_swing);
        Height = Now == Phase.Rising ? aim : Height + (aim - Height) * 0.25f; // rising it goes straight there (0x001E6B24)
        Half += ((Now == Phase.Shown ? Small : Large) - Half) * 0.25f;
        Aside = Now switch { Phase.Open => -360, Phase.Rising when Time >= Leans => -60 * (Time - Leans), _ => Aside * 0.75f };
        return sound;
    }

    private bool Within(Vector3 walker, float reach) =>
        MathF.Abs(walker.Y - Point.Y) < Level && new Vector2(walker.X - Point.X, walker.Z - Point.Z).Length() < reach;
}
