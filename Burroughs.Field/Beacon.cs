using System;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>The mark above a point of the map: which picture, which sign opens beside it, and where it is (0x002526FC).</summary>
/// <param name="Board">The sign, or null: the wide arrows have none.</param>
/// <param name="Up">How far above the point.</param>
/// <param name="Beyond">How far past the point, toward the other side.</param>
/// <param name="Fixed">Turned like the door; otherwise it always faces the camera.</param>
/// <param name="Pose">0: the sign opens as soon as you are in reach. The others wait for you to take up a pose, and each opens it at a different spot.</param>
/// <param name="Appears">Within what distance the question mark is seen, and <paramref name="Studies"/> within what distance it is examined.</param>
public sealed record BeaconLook(string Icon, string? Board, float Up, float Beyond, bool Fixed, int Pose, float Appears = 700, float Studies = 300)
{
    /// <summary>The ones already seen are visible from here (0x001E62B0).</summary>
    public const float Seen = 2500;
    public bool Wide => Board == null;

    /// <summary>
    /// Closer than this to the camera the mark is not drawn (0x001E85E4: from the camera to the center of the picture; types 1, 2, 3, 4, 5 and 7 of
    /// 0x002EABF4 have 210, the others 165). Without it, arriving from a ladder, its sign covered the whole screen.
    /// </summary>
    public float Closest => Icon is "area_next" or "area_up" or "area_down" or "are_enter" or "area_ride" or "area_exit" ? 210 : 165;

    /// <summary>0x002EABF4 says which mark each point has. Those of the world map are not here: they have pictures of their own.</summary>
    public static BeaconLook? Of(DoorwayKind kind, int map)
    {
        const string look = "action_investigation", enter = "action_in", mark = "scan_exclamation", odd = "test_icon009";
        static BeaconLook Arrow(string icon) => new(icon, null, 150, 50, true, 0, 1100, 800);
        // In some maps of Tokyo the counters say "Enter" instead of "Talk".
        bool shut = map is 5 or 6, away = shut || map is >= 0x19 and <= 0x23;
        return (int)kind switch
        {
            0x00 => Arrow("area_next"),
            0x01 => Arrow("area_up"),
            0x02 => Arrow("area_down"),
            0x0A or 0x2A => Arrow("area_exit"),
            0x0B or 0x2C or 0x2D => Arrow("area_exit2"),
            0x03 or 0x12 => new("are_enter", null, 150, 50, true, 0),
            0x25 => new("area_ride", null, 150, 50, true, 0),
            0x04 => new("facility_elevator", enter, 150, 50, true, 0),
            0x06 => new("facility_weapon", away ? enter : "action_talk", 150, 50, true, 0),
            0x07 => new("facility_item", shut || map == 0x1A ? enter : "action_talk", 150, 50, true, 0),
            0x08 => new("facility_terminal", enter, 150, 50, true, 0),
            0x09 => new("facility_hunter", enter, 150, 50, true, 0),
            0x0C or 0x0D or 0x0F or 0x10 or 0x1D => new("facility_event", enter, 140, 50, true, 0),
            0x05 => new(mark, "action_down", 80, 50, true, -3),
            0x24 => new(mark, "action_down", 80, 50, true, -3),
            0x20 => new(mark, enter, 80, 50, true, -2),
            0x1F or 0x28 => new(mark, "action_down", 60, 0, false, -1),
            0x21 => new(mark, "action_up", 150, 50, true, 1),
            0x23 => new(mark, "action_up", 140, 50, true, 1),
            0x22 => new(mark, "action_jump", 120, 50, true, 0),
            0x13 or 0x1E => new(mark, look, 120, 50, true, 0),
            0x14 or 0x16 => new(mark, look, 120, 0, false, 0),
            0x15 => new(mark, look, 120, -15, true, 0),
            0x18 or 0x1B or 0x1C => new(odd, look, 150, 50, true, 0),
            0x19 => new(odd, look, 60, 0, false, -1),
            0x1A => new(odd, look, 150, 50, true, 1),
            0x2B => new(odd, look, 140, 50, true, 0),
            _ => null,
        };
    }

    /// <summary>
    /// Treasures (0x00284AA8): the game always treats them as already seen, so no question mark. They turn with the camera, and lockers have
    /// the mark a bit higher (types 1D, 1E and 1F of 0x002526FC).
    /// </summary>
    public static BeaconLook Of(TreasureKind kind) => new(kind is TreasureKind.Crystal or TreasureKind.CrystalDeep or TreasureKind.Keepsake
        ? "test_icon009" : "treasure_chest", "action_investigation", kind == TreasureKind.Locker ? 140 : 110, 0, false, 0, 1000);

    /// <summary>With the sign open: how much farther, how much higher, and how much the picture moves aside.</summary>
    public (float Beyond, float Up, float Aside) Opened => Pose switch
    {
        0 => (0, 55, -60),
        1 => (0, 55, -30),
        -1 => (90, 25, -60),
        -2 => (30, 35, -55),
        _ => (200, 0, -70),
    };
}

/// <summary>
/// What a mark does, thirty steps a second (0x001E5D84, seen step by step in the original): the first time it is a question mark, from close up you
/// examine it, it bursts into the real picture, and from then on it is recognized from far away. To whoever stands in front of it, it opens the sign.
/// </summary>
public sealed class Beacon
{
    public enum Phase { Unknown, Distant, Question, Checking, Opening, Shown, Unrolling, Open }

    /// <summary>A question mark seen up close, the real picture opening, the sign.</summary>
    public const int Studied = 0x1FD, Revealed = 0x1FE, Unrolled = 0x1FF;
    public const int Checks = 31, Opens = 9, Unrolls = 11, Leans = 4;
    private const float Floor = 200;

    public BeaconLook Look { get; }
    public Vector3 Point { get; }
    public Phase Now { get; private set; }
    /// <summary>How many steps this phase has lasted.</summary>
    public int Time { get; private set; }
    /// <summary>True in the step in which you learn what it is: whoever keeps the game records it.</summary>
    public bool Learned { get; private set; }
    /// <summary>How far it is from its usual spot: it chases its spot by a quarter at each step, and sways meanwhile.</summary>
    public float Lift { get; private set; }
    private float _swing;

    public Beacon(BeaconLook look, Vector3 point, bool known)
    {
        (Look, Point) = (look, point);
        Now = known ? Phase.Distant : Phase.Unknown;
    }

    /// <summary>It became known some other way: it starts over as already seen (0x00248FA4).</summary>
    public void Reveal() { if (Now is Phase.Unknown or Phase.Question or Phase.Checking) (Now, Time) = (Phase.Distant, 0); }

    /// <param name="faced">The walker is in reach, or has taken up the pose.</param>
    /// <param name="lively">False while you are passing elsewhere or picking up (0x49FB45): a mark being examined goes back to unknown, a visible one goes back to distant.</param>
    /// <returns>The sound to play, or zero.</returns>
    public int Step(Vector3 walker, bool faced, bool lively = true)
    {
        Learned = false;
        int sound = 0;
        var was = Now;
        switch (Now)
        {
            case Phase.Unknown:
                if (lively && Within(walker, Look.Appears)) Now = Phase.Question;
                break;
            case Phase.Distant:
                if (lively && Within(walker, BeaconLook.Seen)) Now = Phase.Shown;
                break;
            case Phase.Question:
                if (!lively) Now = Phase.Unknown;
                else if (Within(walker, Look.Studies)) (Now, sound) = (Phase.Checking, Studied);
                else if (!Within(walker, Look.Appears)) Now = Phase.Unknown;
                break;
            case Phase.Checking:
                if (!lively) Now = Phase.Unknown;
                else if (Time + 1 >= Checks)
                {
                    if (Look.Wide) (Now, Learned) = (Phase.Shown, true); // arrows open without a burst
                    else (Now, sound) = (Phase.Opening, Revealed);
                }
                else if (!Within(walker, Look.Studies)) Now = Within(walker, Look.Appears) ? Phase.Question : Phase.Unknown;
                break;
            case Phase.Opening:
                if (Time + 1 >= Opens) (Now, Learned) = (Phase.Shown, true);
                break;
            case Phase.Shown:
                if (faced) (Now, sound) = (Phase.Unrolling, Unrolled);
                else if (!lively || !Within(walker, BeaconLook.Seen)) Now = Phase.Distant;
                break;
            case Phase.Unrolling:
                if (Time + 1 >= (Look.Wide ? 7 : Unrolls)) Now = Phase.Open;
                break;
            case Phase.Open:
                if (!faced) Now = Phase.Shown;
                break;
        }
        Time = Now == was ? Time + 1 : 0;
        _swing = Now is Phase.Unknown or Phase.Distant or Phase.Opening ? 0 : _swing + 0.2f;
        // Those with no sign rise too, and all at once (states 0xD and 0xE, 0x001E7EA0 and 0x001E7F98).
        float aim = 5 * MathF.Sin(_swing) + Look.Opened.Up * (Look.Wide ? Now is Phase.Unrolling or Phase.Open ? 1 : 0 : Leaning);
        Lift += (aim - Lift) * 0.25f;
        return sound;
    }

    /// <summary>It is within sight: the veil opens and closes with this, not with what the mark is doing (0x001E5FE8).</summary>
    public bool Near(Vector3 walker) => Look.Wide || (walker - Point).Length() <= BeaconLook.Seen;

    private bool Within(Vector3 walker, float reach) =>
        MathF.Abs(walker.Y - Point.Y) < Floor && new Vector2(walker.X - Point.X, walker.Z - Point.Z).Length() < reach;

    /// <summary>How far it has already moved to where the sign opens, from 0 to 1: it takes four steps.</summary>
    public float Leaning => Now switch { Phase.Unrolling => MathF.Min(1, Time / (float)Leans), Phase.Open => 1, _ => 0 };
    /// <summary>How much of the sign has unrolled, from the left, from 0 to 1.</summary>
    public float Unroll => Look.Wide ? 0 : Now switch { Phase.Unrolling => Math.Clamp((Time - Leans) / 6f, 0, 1), Phase.Open => 1, _ => 0 };
    /// <summary>"Checking" flashes in four strips, two steps each.</summary>
    public int Strip => Time / 2 % 4;
    /// <summary>While it bursts: how much the picture has grown, and the two white squares closing in. Half size; zero if absent.</summary>
    public (float Icon, float First, float Second) Burst
    {
        get
        {
            int at = Math.Min(16, Time * 2);
            return (10 - at * 2 / 3f, at >= 9 ? 0 : 25 - at * 25 / 9f, at < 6 ? 0 : MathF.Max(0, 25 - (at - 6) * 25 / 9f));
        }
    }
}
