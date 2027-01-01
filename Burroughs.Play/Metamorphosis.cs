using System;

namespace Burroughs.Play;

/// <summary>
/// The light with which a demon transforms (state 12 of the results, 0x00216D68): a green wave rises from below in eight steps, then everything turns white, and under the white the demon changes. The durations
/// are motion 7 of the screen (0x003B7D78): 8 steps to appear, 10 still, 30 to fade. Measured in the original: 58 steps in all.
/// </summary>
public static class Metamorphosis
{
    public const int Swaps = 16, Lasts = 58;
    private const int Whitens = 8, Comes = 8, Stays = 10, Goes = 30, High = 240, Climbs = 30;

    /// <summary>Where the soft edge of the wave is: below it everything is green. Nothing once the white has covered it.</summary>
    public static float? Wave(int step) => step is < 1 or >= Swaps ? null : Math.Max(-High, -Climbs * step);

    /// <summary>How white the screen is.</summary>
    public static float White(int step) => step - Whitens is var n && n <= 0 ? 0 : n <= Comes ? n / (float)Comes : n <= Comes + Stays ? 1 : Math.Max(0, 1 - (n - Comes - Stays) / (float)Goes);
}
