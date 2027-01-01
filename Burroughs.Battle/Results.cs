using System;
using System.Linq;

namespace Burroughs.Battle;

/// <summary>
/// One's card on the results screen (0x0018BFEC, state 5): how much they got, how much they still need, the flash when they level up. In steps of a thirtieth. Experience is in
/// four-thousand-ninety-sixths, as in the original: at each step a sixtieth of the gain, the rest on the sixty-first. At each level the leftover goes back to being counted, after the flash.
/// </summary>
public sealed class ResultCard
{
    /// <summary>Which step the count starts from; over how many steps; how long a level's flash lasts.</summary>
    public const int CountFrom = 50, CountLasts = 60, FlashLasts = 31;
    private const int Unit = 12, Grows = 4, GainFrom = 16, GainTo = 40, GainFades = 8, Lights = 8, SweepRises = 5, SweepFalls = 25, WordsFrom = 20;

    private readonly Func<int, long> _next;
    private readonly long _each;
    private long _left, _into;

    /// <param name="level">The previous level.</param>
    /// <param name="had">The experience they already had toward the next one.</param>
    /// <param name="next">What it costs to go from one level to the next; zero at the top.</param>
    public ResultCard(int level, long had, int gain, Func<int, long> next) => (Level, _into, Gain, _left, _each, _next) = (level, had << Unit, gain, (long)gain << Unit, ((long)gain << Unit) / CountLasts, next);

    public int Gain { get; }
    public int Level { get; private set; }
    /// <summary>How much is left to the next level.</summary>
    public long Left => Flashing ? 0 : Math.Max(0, Cost - (_into >> Unit));
    /// <summary>How full the bar is.</summary>
    public float Filled => Flashing || Cost == 0 ? 1 : Math.Clamp((_into >> Unit) / (float)Cost, 0, 1);
    /// <summary>Steps since the last level gained, until the end of the flash; −1 if none was gained.</summary>
    public int Flash { get; private set; } = -1;
    public bool Flashing => Flash >= 0 && Flash < FlashLasts;
    public bool Rose => Flash >= 0;
    public bool Done => _left == 0 && !Flashing;
    public int Passed { get; private set; }

    private long Cost => _next(Level);

    /// <returns>Whether they went up on this step.</returns>
    public bool Step()
    {
        Passed++;
        if (Flashing) { if (++Flash == FlashLasts) _into = 0; return false; }
        if (Passed < CountFrom || _left == 0) return false;
        long by = Math.Min(_left, _each);
        (_left, _into) = (_left - by, _into + by);
        return Climb();
    }

    /// <summary>The button: it goes straight to the end.</summary>
    /// <returns>Whether they went up.</returns>
    public bool Hurry()
    {
        if (Flashing) (Flash, _into) = (FlashLasts, 0);
        bool rose = false;
        while (_left > 0)
        {
            (_left, _into) = (0, _into + _left);
            if (!Climb()) break;
            (Flash, _into, rose) = (FlashLasts, 0, true);
        }
        return rose;
    }

    private bool Climb()
    {
        long cost = Cost << Unit;
        if (cost <= 0 || _into < cost) return false;
        (_left, _into, Flash) = (_left + _into - cost, cost, 0);
        Level++;
        return true;
    }

    /// <summary>The gain figure: how big it is and how visible. It grows to one and a half times, comes back to size, and fades before the count.</summary>
    public (float Scale, float Alpha) GainAt()
    {
        int t = Passed - GainFrom;
        if (t <= 0 || Gain <= 0) return (1, 0);
        float scale = t <= Grows ? 1.5f * t / Grows : Math.Max(1, 1.5f - 0.5f * Math.Max(0, t - Grows - 1) / Grows);
        return (scale, Math.Clamp(Passed > GainTo ? 1 - (Passed - GainTo) / (float)GainFades : t / (float)Grows, 0, 1));
    }

    /// <summary>The halo of the full bar, and the LEVEL UP text: they light up in eight steps.</summary>
    public float Light => Flash < 0 ? 0 : Math.Min(1, Flash / (float)Lights);
    /// <summary>How much lower the text is while it arrives.</summary>
    /// <param name="from">Where it starts from: twenty pixels on the card of one on the field, twelve on that of one in the stock.</param>
    public int WordsDrop(int from = WordsFrom) => Flash is > 0 and < Lights ? Math.Max(0, from - 2 * Flash) : 0;

    /// <summary>The green band that opens on the card: how tall it is, from zero to twice its piece, and how visible.</summary>
    public (float Height, float Alpha) Sweep => Flash switch
    {
        <= 0 or >= FlashLasts => (0, 0),
        <= SweepRises => (Flash / (float)SweepRises, Flash / (float)SweepRises),
        _ => (1 + (Flash - SweepRises - 1) / (float)SweepFalls, 1 - (Flash - SweepRises - 1) / (float)SweepFalls),
    };
}

/// <summary>The points to allocate at a gained level. One can go back until confirming.</summary>
public sealed class Allotment
{
    private readonly int[] _stats;

    public Allotment(int[] stats, int points) => (_stats, Points, Added) = (stats, points, new int[stats.Length]);

    public int Points { get; }
    public int[] Added { get; }
    public int Row { get; private set; }
    public int Left => Points - Added.Sum();
    public int Before(int row) => _stats[row];
    public int Now(int row) => _stats[row] + Added[row];

    /// <summary>The list wraps around.</summary>
    public void Move(int by) => Row = (Row + by % _stats.Length + _stats.Length) % _stats.Length;

    /// <summary>Right adds a point, left takes it back: only the ones from now.</summary>
    public bool Add(int by)
    {
        if (by > 0 ? Left == 0 || Now(Row) >= 999 : Added[Row] == 0) return false;
        Added[Row] += Math.Sign(by);
        return true;
    }

    public void Reset() => Array.Clear(Added);

    /// <summary>The same share to all, starting over.</summary>
    public void Even()
    {
        for (int i = 0; i < Added.Length; i++) Added[i] = Math.Clamp(Points / Added.Length, 0, 999 - _stats[i]);
    }
}
