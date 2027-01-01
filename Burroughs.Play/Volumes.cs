using System;
using System.Collections.Generic;

namespace Burroughs.Play;

/// <summary>
/// The volumes of "Audio Settings" (0x0044E0F8): music, effects, voices and area noises, which go with the effects. In the game they are four bytes, and the page shows eleven notches.
/// They start at 50, 80, 80 and 48 (0x00105C1C) and are in the save (0x002E0B50, 0x002E0C54).
/// </summary>
public sealed record Volumes(int Music, int Effects, int Voices, int Near)
{
    public const int Top = 10, Rows = 3;
    // 0x004077EB, 0x004077F6, 0x00407801, 0x0040780C
    private static readonly int[] OfMusic = { 0, 10, 20, 25, 30, 35, 40, 45, 50, 70, 90 }, OfEffects = { 0, 10, 20, 30, 40, 50, 60, 70, 80, 100, 120 }, OfNear = { 0, 10, 15, 20, 25, 30, 35, 40, 48, 56, 64 };

    public static readonly Volumes First = new(50, 80, 80, 48);

    /// <summary>The ambient tracks (STRM_ENV) that follow the music anyway: the others go with the effects volume (0x001062E0).</summary>
    private static readonly HashSet<int> Tunes = new() { 0x7B, 0x7C, 0x7D, 0x81, 0x82, 0x83, 0x8A, 0x8B, 0x8C, 0xA4 };

    /// <summary>At which notch a row is: the first that is enough (0x002CAB70, 0x0021F39C, 0x002E0AF4).</summary>
    public int Step(int row)
    {
        var (steps, now) = row switch { 0 => (OfMusic, Music), 1 => (OfEffects, Effects), _ => (OfEffects, Voices) };
        return Math.Max(0, Array.FindIndex(steps, s => s >= now));
    }

    public Volumes With(int row, int step)
    {
        step = Math.Clamp(step, 0, Top);
        return row switch { 0 => this with { Music = OfMusic[step] }, 1 => this with { Effects = OfEffects[step], Near = OfNear[step] }, _ => this with { Voices = OfEffects[step] } };
    }

    /// <summary>X: the row goes back to how it was at the start.</summary>
    public Volumes Reset(int row) => row switch { 0 => this with { Music = First.Music }, 1 => this with { Effects = First.Effects, Near = First.Near }, _ => this with { Voices = First.Voices } };

    public float Tune(int number, bool ambient) => Gain(ambient && !Tunes.Contains(number) ? Effects : Music);

    /// <summary>By how much a sound is multiplied: 64 leaves it as it is, 127 doubles it, zero mutes it (0x00126774, 0x0010DD70, 0x0010B7F4).</summary>
    public static float Gain(int volume) => volume <= 0 ? 0 : 1 + (Math.Min(volume, 127) - 64) * 0.01574803f;

    /// <summary>The area noises never go above their volume (0x0011A244).</summary>
    public float Around => Gain(Math.Min(Near, 64));

    public int[] Kept() => new[] { Music, Effects, Voices, Near };
    /// <returns>Nothing if the save is an older one and does not have them.</returns>
    public static Volumes? From(int[]? kept) => kept is { Length: 4 } k ? new(k[0], k[1], k[2], k[3]) : null;
}
