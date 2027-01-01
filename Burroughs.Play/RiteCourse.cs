using System;

namespace Burroughs.Play;

/// <summary>
/// What happens along the fusion ritual, step by step (0x00329DA4): the sounds, the flash, when the newborn is seen, where the skip button leads. The scenes
/// belong to Rite, in the viewer.
/// </summary>
/// <param name="Demons">How many demons are given: two, three or four.</param>
/// <param name="Stray">It goes wrong: the newborn is seen later.</param>
public sealed record RiteCourse(int Demons, bool Stray)
{
    /// <summary>The music of the ritual and of the results; how many Mido has, from the first.</summary>
    public const int Music = 0x6B, Results = 0x3C, Hall = 0x67, Halls = 3;
    /// <summary>In how many steps the music rises (0x00329E60). The 60 passed along with it the game does not look at: the previous one always leaves in 45 (0x0032C94C).</summary>
    public const int Rises = 10;
    /// <summary>The steps in which the screen brightens from black, those in which the flash stays full and then leaves, and those in which the newborn fades at the end.</summary>
    public const int Opens = 10, Holds = 5, Fades = 30, Leaves = 20;

    private const int Reveal = 0xAD, Goes = 0xAE;

    private int First => Demons <= 2 ? 654 : 785;
    private int Second => Demons <= 2 ? 800 : 885;
    /// <summary>The step of the flash: from the next one the newborn is seen.</summary>
    public int Birth => Stray ? Second : First;

    /// <summary>The sound that starts with the ritual.</summary>
    public int Opening => 0xAA + Math.Clamp(Demons, 2, 4) - 2;

    /// <summary>The sound of that step; 0 if it has none. If it goes wrong, the two-demon one starts one step later.</summary>
    public int SoundAt(int step) => !Stray ? step == First ? Reveal : 0 : step == (Demons <= 2 ? First + 1 : First) ? Goes : 0;

    /// <summary>Where the skip button leads, from that step; nothing if there is nothing left to skip. If it goes wrong you skip twice, and the second sounds like a successful ritual.</summary>
    public (int Step, int Sound)? Skip(int step) => step < First ? (First, 0) : Stray && step < Second ? (Second, Reveal) : null;

    public bool Shows(double step) => step >= Birth + 1;

    /// <summary>How much the white covers.</summary>
    public float Flash(double step) => step < Birth ? 0 : (float)Math.Clamp(1 - (step - Birth - Holds) / Fades, 0, 1);

    /// <summary>The music of the hall after a fusion: the three rotate (0x00184858).</summary>
    public static int Next(int hall) => Hall + (hall - Hall + 1) % Halls;
}
