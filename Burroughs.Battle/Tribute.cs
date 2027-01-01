using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Battle;

/// <summary>The companion whose life an enemy asks for in a negotiation (0x00318A34): one at random from the stock, or if there is nobody there one of those on the field.</summary>
public static class Tribute
{
    private const int Entrusted = 2;

    /// <param name="squad">Everyone, on the field or not.</param>
    /// <param name="but">The demon asking: it does not want its own kind.</param>
    /// <returns>The place in the party; -1 if there is nobody to ask for.</returns>
    public static int Pick(IReadOnlyList<Fighter> squad, IReadOnlyCollection<Fighter> field, int but, Func<int, int> upTo)
    {
        var fit = Enumerable.Range(0, squad.Count).Where(i => squad[i] is { Hero: false, Standing: true, Astray: false } f && !f.Has(Entrusted) && f.Demon != but).ToArray();
        var spare = fit.Where(i => !field.Contains(squad[i])).ToArray();
        var from = spare.Length > 0 ? spare : fit;
        return from.Length == 0 ? -1 : from[upTo(from.Length - 1)];
    }
}
