using System;

namespace Burroughs.Formats;

/// <summary>
/// Il ritorno delle uscite di riserva del processore sonoro. La libreria del gioco ci può agganciare un ritardo o un riverbero (0x0015E840, 0x0015E930), ma nessuno emette mai i comandi che
/// lo fanno (0x34 e 0x35 di 0x001545CC), e in Pocky i loro posti (0x004E6F48) sono vuoti ovunque. L'uscita però è accesa, e così ciò che un suono ci manda torna com'era, un blocco dopo:
/// 160 campioni, cinque millesimi di secondo. Il suono si somma a sé stesso.
/// </summary>
public static class SideReturn
{
    /// <summary>Un blocco del processore, e quanti campioni ne passano in un secondo.</summary>
    public const int Block = 160, Rate = 32728;

    /// <summary>Di quanto va alzata l'onda che esce da <see cref="Mix"/>: lì dentro è abbassata, se no non ci starebbe.</summary>
    public static float Gain(int sent) => 1 + sent / 127f;

    /// <param name="loopStart">Da dove ricomincia; meno di zero se non ricomincia: allora l'onda si allunga, per la coda.</param>
    public static short[] Mix(short[] wave, int rate, int sent, int loopStart = -1)
    {
        if (sent <= 0 || wave.Length == 0) return wave;
        int late = Math.Max(1, (int)Math.Round((double)Block * rate / Rate)), loop = wave.Length - loopStart;
        float back = sent / 127f, all = Gain(sent);
        var mixed = new short[wave.Length + (loopStart < 0 ? late : 0)];
        for (int i = 0; i < mixed.Length; i++)
        {
            int from = i - late;
            if (loopStart >= 0) while (from < loopStart && i >= loopStart) from += loop; // al giro dopo ciò che torna è la fine di quello prima
            mixed[i] = (short)Math.Round(((i < wave.Length ? wave[i] : 0) + (from >= 0 ? wave[from] * back : 0)) / all);
        }
        return mixed;
    }
}
