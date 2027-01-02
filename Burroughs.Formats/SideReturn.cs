using System;

namespace Burroughs.Formats;

/// <summary>
/// The return of the sound processor's auxiliary outputs. The game's library can attach a delay or a reverb to them (0x0015E840, 0x0015E930), but nobody ever
/// issues the commands that do it (0x34 and 0x35 of 0x001545CC), and in the running game their slots (0x004E6F48) are empty everywhere. The output is on though, so
/// what a sound sends there comes back as it was, one block later: 160 samples, five thousandths of a second. The sound is added to itself.
/// </summary>
public static class SideReturn
{
    /// <summary>A block of the processor, and how many samples go by in a second.</summary>
    public const int Block = 160, Rate = 32728;

    /// <summary>How much to raise the wave that comes out of <see cref="Mix"/>: it is lowered there, otherwise it would not fit.</summary>
    public static float Gain(int sent) => 1 + sent / 127f;

    /// <param name="loopStart">Where it starts again; below zero if it does not: then the wave gets longer, for the tail.</param>
    public static short[] Mix(short[] wave, int rate, int sent, int loopStart = -1)
    {
        if (sent <= 0 || wave.Length == 0) return wave;
        int late = Math.Max(1, (int)Math.Round((double)Block * rate / Rate)), loop = wave.Length - loopStart;
        float back = sent / 127f, all = Gain(sent);
        var mixed = new short[wave.Length + (loopStart < 0 ? late : 0)];
        for (int i = 0; i < mixed.Length; i++)
        {
            int from = i - late;
            if (loopStart >= 0) while (from < loopStart && i >= loopStart) from += loop; // in the next loop, what comes back is the end of the one before
            mixed[i] = (short)Math.Round(((i < wave.Length ? wave[i] : 0) + (from >= 0 ? wave[from] * back : 0)) / all);
        }
        return mixed;
    }
}
