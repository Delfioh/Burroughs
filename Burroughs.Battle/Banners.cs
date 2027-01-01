using System;
using System.Collections.Generic;

namespace Burroughs.Battle;

/// <summary>
/// Timings of the text that says whose turn it is and what they are doing, in steps of a thirtieth of a second. Measured in the original at every step:
/// the part of the program that moves them was not found. The drawings are clips 41-50 and 126-127 of tex/buttleup.
/// </summary>
public static class Banners
{
    /// <summary>The band lasts 48 steps; when it starts to fade, after 40, it is already our turn. The enemies do not wait: they act with the band still open.</summary>
    public const int BandLasts = 48, BandHolds = 40, TheyWait = 20 - LabelComes;

    /// <param name="Height">How far it is open, from the center.</param>
    /// <param name="Alpha">The full color.</param>
    /// <param name="Words">The text, cut out of a black strip: how visible it is, how tall, and how far it still is to the right.</param>
    /// <param name="Glow">The flash that crosses it: where its center is, from 0 to 400, and how much it is stretched. Null if there is none.</param>
    public readonly record struct Band(float Height, float Alpha, (float Alpha, float Height, float Shift) Words, (float At, float Wide)? Glow);

    /// <summary>The band at step <paramref name="step"/>, counting from one.</summary>
    public static Band? BandAt(int step)
    {
        if (step is < 1 or > BandLasts) return null;
        float gone = Math.Clamp((BandLasts - step) / (float)(BandLasts - BandHolds), 0, 1);
        int words = Math.Clamp(step - 8, 0, 3);
        return new Band(Math.Min(1, (step + 1) / 8f), Math.Min(1, step / 7f) * gone,
            (words / 3f * gone, words switch { 0 => 0, 1 => 0.5f, 2 => 0.75f, _ => 1 }, words == 3 ? 0 : 200),
            step is >= 14 and <= 24 ? (200 + 50 * (step - 19), 3 - Math.Abs(step - 19) * 0.35f) : null);
    }

    /// <summary>The band between one step and the next, for those who want it smoother than the game. The text appears all at once here too.</summary>
    public static Band? BandBetween(int step, float share)
    {
        if (share <= 0 || BandAt(step) is not { } a || BandAt(step + 1) is not { } b) return BandAt(step);
        float Mix(float x, float y) => x + (y - x) * share;
        return new Band(Mix(a.Height, b.Height), Mix(a.Alpha, b.Alpha),
            a.Words.Alpha > 0 ? (Mix(a.Words.Alpha, b.Words.Alpha), Mix(a.Words.Height, b.Words.Height), b.Words.Shift < a.Words.Shift ? a.Words.Shift : Mix(a.Words.Shift, b.Words.Shift)) : a.Words,
            a.Glow is { } from && b.Glow is { } to ? (Mix(from.At, to.At), Mix(from.Wide, to.Wide)) : a.Glow);
    }
    /// <summary>The label with the name of the action: it pops up a bit larger and settles. Size and opacity.</summary>
    public static (float Scale, float Alpha) LabelIn(int step) => step switch { < 1 => (0, 0), 1 => (0.86f, 0.15f), 2 => (0.94f, 0.8f), 3 => (1.02f, 1), 4 or 5 => (1.1f, 1), _ => (1, 1) };

    public const int LabelLeaves = 3;
    public static (float Scale, float Alpha) LabelOut(int step) => step switch { <= 1 => (1.1f, 1), 2 => (1.1f, 0.9f), 3 => (0.98f, 0.6f), _ => (0, 0) };

    /// <summary>
    /// The red border shown when the enemies move first: it rises in eight steps, holds, and from the twelfth it brightens further. The first
    /// layer covers, the second is added.
    /// </summary>
    public static (float Cover, float Add) AlarmIn(int step) => (Math.Clamp(step / 8f, 0, 1) * 0.64f, Math.Clamp((step - 12) / 6f, 0, 1) * 0.5f);
    public const int AlarmLeaves = 6;
    /// <summary>How long the text about who moves first stays, if nobody acts before (0x003AE3E0).</summary>
    public const int BeatenStays = 40;

    /// <summary>
    /// How long the opening notice lasts; how long the label stays; and how many steps after the direction starts it appears, for them and for us (measured with
    /// a single picture per run, which does not delay the others: War Cry sounds at step 20, 17 after the label). When the hit lands is set by the direction (<see cref="Burroughs.Formats.Staging"/>).
    /// </summary>
    public const int Warns = 16, LabelStays = 42, LabelComes = 2;

    /// <summary>If they move first, how many steps after the alarm the theme starts: nine before the label of the first hit (measured in the original, `primo.py tema`).</summary>
    public const int TuneWarns = Warns - 9;

    /// <summary>How large the digits are in the first steps: they appear small, overshoot and settle.</summary>
    public static readonly IReadOnlyList<float> Grown = new[] { 0.33f, 0.78f, 1.07f, 1.45f, 1.36f, 1.24f, 1.12f, 1 };
    /// <summary>How many pixels HP and DAMAGE still are to the right while they slide into place.</summary>
    public static readonly IReadOnlyList<float> Late = new[] { 16, 15, 12, 10, 7, 4.5f, 1.5f, 0 };
    /// <summary>How many steps after their command the number and the word start to show (measured in the original by reading the command queue: 0x00344390 and 0x00345690).</summary>
    public const int NumberComes = 4, WordComes = 7;
    /// <summary>How many steps after the HP the MP appear, and after the last number what returns to the one who drains (measured; the second also in 0x003CEBD4).</summary>
    public const int MpAfter = 12, BackAfter = 10;
    /// <summary>How large the word is in the first steps: it appears wide and narrows (measured).</summary>
    public static readonly IReadOnlyList<float> Shrunk = new[] { 1.72f, 1.55f, 1.23f, 1 };
    /// <summary>
    /// With auto-battle actions are brief (flag 0x80 of the sequences, 0x003D3DD4): no effect, label, numbers or close-up. In steps, measured in the original:
    /// how long to wait before, then from when the outcome is rolled the sound of whoever falls, the figure disappearing, the Smirk on the portrait and the camera from the next one's side. 21 steps in all.
    /// </summary>
    public const int BriefWaits = 4, BriefTheirs = 5, BriefFalls = 5, BriefGone = 9, BriefGrins = 10, BriefEnds = 17, BriefTheirEnd = 11;
    /// <summary>A partner in auto-battle: how long they wait before the hit, counting from when their panel lights up, and how long after (measured with Walter).</summary>
    public const int BriefGuestWaits = 9, BriefGuestEnds = 12;
    /// <summary>How much a brief action is lengthened depending on how it went (measured in the original by changing the Minotaur's resistances). For a partner, blocked takes three steps less.</summary>
    public static int BriefMore(Outcome outcome, bool guest) => outcome switch { Outcome.Blocked => guest ? 17 : 20, Outcome.Reflected => 3, Outcome.Absorbed => 2, Outcome.Missed => -1, _ => 0 };
    /// <summary>The sound of the extra icons lost, steps after the hit: missed, blocked, repelled, drained (0x0026C22C, 0x0026C2B4). Silent in auto-battle.</summary>
    public const int CostlyWaits = 5;
    /// <summary>From our last brief action to the band of their turn, and from the band to the first decision.</summary>
    public const int BriefTurns = 6, BriefDecides = 4;
    /// <summary>The same the other way round: our band waits until theirs has passed.</summary>
    public const int BriefReturns = 31, BriefBegins = 10;
    /// <summary>
    /// Measured in the original frame by frame, on attacks and Zan: the damage number stays 25 steps, and fades over the last 7; from the damage to the band of the
    /// next turn 36 pass; an enemy following another waits 7 more; and from confirming to our label, 11.
    /// </summary>
    public const int NumberStays = 25, NumberFades = 7, Settles = 36, TheyFollow = 7 - LabelComes, WeWait = 11 - LabelComes;

    /// <summary>The spent icon: it doubles in size, then shrinks and disappears. It starts six steps after the hit.</summary>
    public const int IconWaits = 6;
    /// <summary>The icons that become half say so when they start (0x001E0CDC).</summary>
    public const int HalfSound = 0x173;
    public static float SpentIcon(int step) => step switch { <= 0 => 1, <= 4 => 1 + step * 0.25f, 5 => 2, < 9 => 2 - (step - 5) * 0.5f, _ => 0 };

    /// <summary>While an enemy acts, or is hit, the others stay at half light; they get there and back in six steps.</summary>
    public const float Aside = 0.53f;
    public const int AsideTakes = 6;
}
