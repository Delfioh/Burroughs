using System;
using System.Numerics;

namespace Burroughs.Field;

/// <summary>What a floor can do to whoever walks on it: burn them or catch them in a snare.</summary>
public enum Harm { None, Burn, Snare }

/// <summary>
/// How long until the next burn (0x001FB03C, `+0x15C`). The first is paid as soon as you set foot on it, then one every 500 units walked; off the
/// bad floor what is left is used up by walking, so whoever leaves and comes straight back does not pay twice.
/// </summary>
public sealed class Scorch
{
    private const float Every = 500, EverySlow = 1500, Spared = 100;
    /// <summary>The first hundred walked are free: it starts like this every time the map is opened (0x001D2B14).</summary>
    private float _left = Spared;

    /// <summary>In 5/9 you pay less often, but 5% instead of 3 (0x001FB088, 0x00272B34).</summary>
    public static bool Slow(int map, int part) => (map, part) == (5, 9);
    public static int Percent(int map, int part) => Slow(map, part) ? 5 : 3;
    /// <summary>With what chance, out of a hundred, it also poisons.</summary>
    public static int Poisons(int map, int part) => Slow(map, part) ? 5 : 15;

    public bool Step(bool burning, float moved, bool slow)
    {
        if (!burning)
        {
            _left = MathF.Max(0, _left - moved);
            return false;
        }
        _left -= moved;
        if (_left >= 0) return false;
        _left = slow ? EverySlow : Every;
        return true;
    }
}

/// <summary>
/// Flynn getting burned (state 0x20, 0x00272A4C) or ending up in a snare (state 0x1F, 0x00272754), one step at a time. You get free of the snare on your own in 120
/// steps; with the stick and the buttons it takes less. Meanwhile the enemies move and can reach you.
/// </summary>
public sealed class Ordeal
{
    private const int Stings = 10, Springs = 20, Holds = 120, Frees = 10;

    public Harm Kind { get; }
    /// <summary>Flynn's animation, and in how many steps it is reached.</summary>
    public (int Clip, float Blend) Pose { get; private set; }
    /// <summary>The first step: a sound, the ground shakes, HP is lost.</summary>
    public bool Strikes { get; private set; }
    /// <summary>The clothes, in this step.</summary>
    public bool Rustles { get; private set; }
    /// <summary>The snare opens now.</summary>
    public bool Loosens { get; private set; }
    public bool Over { get; private set; }

    private int _phase, _time, _struggle;

    public Ordeal(Harm kind) => Kind = kind;

    /// <param name="stick">The stick.</param>
    /// <param name="mashed">One of the buttons pressed now.</param>
    public void Step(Vector2 stick, bool mashed)
    {
        (Strikes, Rustles, Loosens) = (false, false, false);
        if (Over) return;
        if (_phase == 0)
        {
            (Strikes, _phase, _time) = (true, 1, 0);
            (Pose, Rustles) = Kind == Harm.Burn ? ((3, 2), true) : ((9, 0), false);
            return;
        }
        _time++;
        if (Kind == Harm.Burn) { Over = _time > Stings; return; }
        switch (_phase)
        {
            case 1:
                Rustles = _time == 6;
                if (_time > Springs) (Pose, _phase, _time, _struggle) = ((10, 3), 2, 0, 0);
                break;
            case 2:
                if (Pulls(stick)) _struggle += 2;
                if (mashed) _struggle += 3;
                Rustles = _time is 10 or 40 or 75 or 110 or 145;
                if (_time + _struggle > Holds) (Loosens, Rustles, Pose, _phase, _time) = (true, true, (11, 3), 3, 0);
                break;
            default:
                Over = _time > Frees;
                break;
        }
    }

    /// <summary>
    /// The stick counts at every step in which it is tilted more than halfway, in any direction except straight up. The game compares the direction with the last one, but never
    /// writes the last one: it stays zero, that is up (0x002728E4). We left it that way.
    /// </summary>
    private static bool Pulls(Vector2 stick)
    {
        if (MathF.Abs(stick.X) <= 0.5f && MathF.Abs(stick.Y) <= 0.5f) return false;
        int eighth = (int)MathF.Round(Turn.Whole(MathF.Atan2(stick.X, stick.Y) * Turn.Degrees) / 45) % 8;
        return eighth != 0;
    }
}
