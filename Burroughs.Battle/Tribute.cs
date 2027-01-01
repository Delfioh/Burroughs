using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Battle;

/// <summary>Il compagno di cui un nemico, trattando, chiede la vita (0x00318A34): uno a sorte della riserva, o se lì non c'è nessuno uno di quelli in campo.</summary>
public static class Tribute
{
    private const int Entrusted = 2;

    /// <param name="squad">Tutti, in campo e no.</param>
    /// <param name="but">Il demone che chiede: i suoi simili non li vuole.</param>
    /// <returns>Il posto nella squadra; -1 se non c'è nessuno da chiedere.</returns>
    public static int Pick(IReadOnlyList<Fighter> squad, IReadOnlyCollection<Fighter> field, int but, Func<int, int> upTo)
    {
        var fit = Enumerable.Range(0, squad.Count).Where(i => squad[i] is { Hero: false, Standing: true, Astray: false } f && !f.Has(Entrusted) && f.Demon != but).ToArray();
        var spare = fit.Where(i => !field.Contains(squad[i])).ToArray();
        var from = spare.Length > 0 ? spare : fit;
        return from.Length == 0 ? -1 : from[upTo(from.Length - 1)];
    }
}
