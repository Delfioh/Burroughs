using System.Collections.Generic;

namespace Burroughs.Battle;

/// <summary>
/// The demons carried off by the wind. At the start of each battle it counts how many they have missed (0x003BF140), then rolls whether one has found its
/// way back (0x003BF1B8): if so, it shows up in place of the enemies, and there is no fight. The scene is `stray_Main` of talk.bf.
/// </summary>
public static class Straying
{
    /// <summary>The probability that one who has missed so many battles comes back.</summary>
    public static int ChanceAfter(int missed) => missed switch { <= 1 => 25, 2 => 75, 3 => 90, _ => 99 };

    /// <param name="stock">The demons, in the order they are kept.</param>
    /// <param name="meeting">An encounter like any other: in story battles nobody comes back.</param>
    /// <returns>Who comes back, or nothing: at most one at a time.</returns>
    public static Fighter? Next(IEnumerable<Fighter> stock, bool meeting, GameRandom random)
    {
        Fighter? back = null;
        foreach (var f in stock)
        {
            f.Missed = f.Astray ? f.Missed + 1 : 0;
            // The game rolls for each one, even when one has already come back. A bit of +0x44A8 would make them always come back: who sets it was not looked for.
            if (meeting && f.Astray && random.UpTo(99) < ChanceAfter(f.Missed)) back ??= f;
        }
        return back;
    }

    /// <summary>With us again, as it was.</summary>
    public static void Return(Fighter f) => (f.Ailments, f.Missed) = (f.Ailments & ~(1 << (int)Ailment.Lost), 0);
}
