using System;

namespace Burroughs.Events;

/// <summary>
/// The Smirk! text, step by step. On the panel of one of mine (0x0019CEDC, drawing 0x00260D7C): the portrait darkens, the text arrives big, a burst spins behind
/// it, then it goes and gets small where its icon is; from then on, as long as the ailment lasts, the portrait glows yellow on and off. Over an enemy (0x0019E130) there are only the text
/// and the burst, and afterwards nothing remains. The durations come from the tables at 0x00400BE4 and 0x00401A1C, the cuts between one piece and the next are measured in the original.
/// </summary>
public static class SmirkMark
{
    private const int Darkens = 8, Arrives = 4, Bursts = 17, Leaves = 41, Shrinks = 6, Spins = 24;
    /// <summary>The first step at which the portrait starts to glow; and the first at which nothing is left of an enemy's.</summary>
    public const int Settled = Leaves + Shrinks, Over = Settled - Darkens;
    /// <summary>It sounds when it is received (0x0034617C).</summary>
    public const int Sound = 0x1D3;

    /// <summary>How dark the portrait is, from 0 to 1.</summary>
    public static float Dark(int step) => step < Leaves ? Math.Clamp(step / (float)Darkens, 0, 1) : Math.Max(0, 1 - (step - Leaves + 1) / (float)Shrinks);

    /// <summary>The text: how big it is, how visible, and how far it has moved going toward the icon. An enemy skips the darkness and stays where it is.</summary>
    /// <param name="toIcon">From the center of the text to the corner of the icon.</param>
    public static (float Scale, float Light, int X, int Y) Word(int step, bool foe, (int X, int Y) toIcon = default)
    {
        if (foe) step += Darkens;
        int come = step - Darkens, gone = step - Leaves + 1;
        if (come < 1 || gone >= Shrinks) return default;
        if (gone < 1) return come < Arrives ? (4 - 3 * come / (float)Arrives, come / (float)Arrives, 0, 0) : (1, 1, 0, 0);
        float size = 1 - gone / (float)Shrinks;
        if (foe) return (size, size, 0, 0);
        // Half of what it has shrunk (it is 80x40) is added to the way, which is then covered a tenth per step.
        return (size, size, (toIcon.X + (int)(40 * (1 - size))) * gone / 10, (toIcon.Y - (int)(20 * (1 - size))) * gone / 10);
    }

    /// <summary>The burst behind the text, added to what is underneath: how big, how visible, how far rotated.</summary>
    public static (float Scale, float Light, float Turn) Burst(int step, bool foe)
    {
        int n = step + (foe ? Darkens : 0) - Bursts + 1;
        if (n is < 1 or > Spins) return default;
        return (1 + Math.Min(1, n / 8f), n <= 4 ? n / 4f : n <= 8 ? 1 : 1 - (n - 8) / 16f, n * 0.1570796f);
    }

    /// <summary>The icon appears while the text is landing on it.</summary>
    public static bool Signed(int step) => step >= Leaves + 3;

    /// <summary>How lit the portrait is: from 0.4 to 1 and back in thirty steps (0x00260E54).</summary>
    public static float Glow(int step)
    {
        const int half = 15;
        return step < Settled ? 0 : 1 - 0.6f * Math.Abs((step - Settled) % (2 * half) - half) / half;
    }

    /// <summary>Which ailment colors the portrait when there is more than one: twenty-four steps each (0x0019D5B8).</summary>
    public static int Shift(int step, int states) => states < 2 ? 0 : step / 24 % states;
}
