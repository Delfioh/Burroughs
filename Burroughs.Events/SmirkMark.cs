using System;

namespace Burroughs.Events;

/// <summary>
/// La scritta Smirk!, passo per passo. Sul riquadro di uno dei miei (0x0019CEDC, disegno 0x00260D7C): il ritratto si scurisce, la scritta arriva grande, uno scoppio le gira
/// dietro, poi va a farsi piccola dov'è la sua icona; da lì, finché lo stato dura, il ritratto si accende e si spegne di giallo. Sopra un nemico (0x0019E130) ci sono solo la scritta
/// e lo scoppio, e dopo non resta niente. Le durate vengono dalle tabelle a 0x00400BE4 e 0x00401A1C, gli stacchi fra un pezzo e l'altro sono misurati in Pocky.
/// </summary>
public static class SmirkMark
{
    private const int Darkens = 8, Arrives = 4, Bursts = 17, Leaves = 41, Shrinks = 6, Spins = 24;
    /// <summary>Il primo passo in cui il ritratto comincia ad accendersi; e il primo in cui di un nemico non c'è più niente.</summary>
    public const int Settled = Leaves + Shrinks, Over = Settled - Darkens;
    /// <summary>Suona quando lo si riceve (0x0034617C).</summary>
    public const int Sound = 0x1D3;

    /// <summary>Quanto è scuro il ritratto, da 0 a 1.</summary>
    public static float Dark(int step) => step < Leaves ? Math.Clamp(step / (float)Darkens, 0, 1) : Math.Max(0, 1 - (step - Leaves + 1) / (float)Shrinks);

    /// <summary>La scritta: quanto è grande, quanto si vede, e di quanto si è spostata andando verso l'icona. Un nemico salta il buio e resta dov'è.</summary>
    /// <param name="toIcon">Dal centro della scritta all'angolo dell'icona.</param>
    public static (float Scale, float Light, int X, int Y) Word(int step, bool foe, (int X, int Y) toIcon = default)
    {
        if (foe) step += Darkens;
        int come = step - Darkens, gone = step - Leaves + 1;
        if (come < 1 || gone >= Shrinks) return default;
        if (gone < 1) return come < Arrives ? (4 - 3 * come / (float)Arrives, come / (float)Arrives, 0, 0) : (1, 1, 0, 0);
        float size = 1 - gone / (float)Shrinks;
        if (foe) return (size, size, 0, 0);
        // Metà di quanto si è ristretta (è 80x40) si aggiunge alla strada, che poi si fa un decimo a passo.
        return (size, size, (toIcon.X + (int)(40 * (1 - size))) * gone / 10, (toIcon.Y - (int)(20 * (1 - size))) * gone / 10);
    }

    /// <summary>Lo scoppio dietro la scritta, sommato a ciò che c'è sotto: quanto è grande, quanto si vede, di quanto è girato.</summary>
    public static (float Scale, float Light, float Turn) Burst(int step, bool foe)
    {
        int n = step + (foe ? Darkens : 0) - Bursts + 1;
        if (n is < 1 or > Spins) return default;
        return (1 + Math.Min(1, n / 8f), n <= 4 ? n / 4f : n <= 8 ? 1 : 1 - (n - 8) / 16f, n * 0.1570796f);
    }

    /// <summary>L'icona compare mentre la scritta le arriva addosso.</summary>
    public static bool Signed(int step) => step >= Leaves + 3;

    /// <summary>Quanto è acceso il ritratto: da 0,4 a 1 e ritorno in trenta passi (0x00260E54).</summary>
    public static float Glow(int step)
    {
        const int half = 15;
        return step < Settled ? 0 : 1 - 0.6f * Math.Abs((step - Settled) % (2 * half) - half) / half;
    }

    /// <summary>Quale stato colora il ritratto quando sono più d'uno: ventiquattro passi l'uno (0x0019D5B8).</summary>
    public static int Shift(int step, int states) => states < 2 ? 0 : step / 24 % states;
}
