using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Events;

/// <summary>
/// Come si muove il pannello Effects della battaglia (0x0033D324, disegno a 0x0033CEB8) e dove stanno i riquadri (0x0033D4DC): letto, e
/// ritrovato in Pocky passo per passo. I primi tre passi sono quelli in cui il menu se ne va.
/// </summary>
public static class EffectsMotion
{
    /// <summary>In quanti passi se ne va.</summary>
    public const int Goes = 7;
    private const int Starts = 5, Climbs = 4, Fades = 8, Settles = Starts + Fades, Holds = 20, Turns = 4;
    /// <summary>Quanti stati si vedono fermi.</summary>
    public const int Shown = 3;
    /// <summary>Quanto dista un riquadro dal successivo.</summary>
    public const int Wide = 76;

    /// <summary>Le icone del turno, che escono a destra.</summary>
    public static float Aside(int step) => Math.Clamp((step - 2) / 3f, 0, 1);
    public static float Dark(int step) => Math.Clamp((step - 3) / 4f, 0, 1);
    /// <summary>Il pannello dei nemici si accende in otto passi, mentre scivola da destra.</summary>
    public static float In(int step) => Math.Clamp((step - Starts) / (float)Fades, 0, 1);
    /// <summary>Di quanti pixel è ancora a destra il pannello dei nemici: da trenta a zero, rallentando.</summary>
    public static float Slide(int step) => 30 * (1 - MathF.Sin(In(step) * MathF.PI / 2));
    /// <summary>Quello dei miei sale dal fondo, venti pixel a passo.</summary>
    public static int Rise(int step) => 20 * Math.Clamp(Starts + Climbs - step, 0, Climbs);
    public static float Out(int step) => 1 - Math.Clamp((step - 3) / 4f, 0, 1);

    /// <summary>Quale stato è in testa: con due o più girano, venti passi fermi e quattro di scivolata. È anche quello che tinge la faccina.</summary>
    public static int First(int step, int states) => states < 2 ? 0 : Math.Max(0, step - Settles) / (Holds + Turns) % states;

    /// <summary>Gli stati da disegnare: quale, in che posto (3 è quello che sta entrando), spostato di quanto a sinistra e quanto si vede.</summary>
    public static IEnumerable<(int State, int Place, int Left, float Seen)> States(int step, int states)
    {
        int first = First(step, states), turning = states < 2 ? 0 : Math.Max(0, step - Settles) % (Holds + Turns) - Holds;
        if (turning < 0 || states < 2) return Enumerable.Range(0, Math.Min(states, Shown)).Select(i => ((first + i) % states, i, 0, 1f));
        float gone = turning / (float)Turns;
        int last = Math.Min(states, Shown);
        return Enumerable.Range(0, last + 1).Select(i => ((first + i) % states, i, turning * 3, i == 0 ? 1 - gone : i == last ? gone : 1));
    }

    /// <summary>
    /// Dove comincia il riquadro di ogni nemico, data la sua x: da sinistra a destra come in campo, in mezzo allo schermo. Il gioco ha anche due
    /// file, ma sceglie quale con un valore del gruppo intero (0x003C0D50), e quindi ne esce sempre una, a metà altezza.
    /// </summary>
    public static float[] Places(IReadOnlyList<float> foes)
    {
        var places = new float[foes.Count];
        int[] all = Enumerable.Range(0, foes.Count).OrderBy(i => foes[i]).ToArray();
        for (int k = 0; k < all.Length; k++) places[all[k]] = k * Wide + (400 - all.Length * Wide) / 2f;
        return places;
    }
}
