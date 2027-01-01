using System;

namespace Burroughs.Events;

public enum TallyKind { DemonTypes, Demon, ItemTypes, Item, Obtained, AllItems }

/// <summary>
/// Che cosa dice Burroughs di un incarico tornando sulla mappa: quanti ne restano di quel demone o di quella cosa, quanti tipi, o che c'è tutto (0x002E8558, 0x002E876C).
/// Le parole stanno nel programma, non fra i testi: le estrae la sonda.
/// </summary>
/// <param name="What">Il demone o la cosa di cui parla.</param>
/// <param name="Left">Quanti ne mancano, o quanti tipi.</param>
public readonly record struct Tally(TallyKind Kind, int What, int Left)
{
    /// <summary>C'è tutto: Flynn sta fermo finché la striscia non se n'è andata (stato 0x45 di 0x001B7E78).</summary>
    public bool Holds => Kind is TallyKind.Obtained or TallyKind.AllItems;

    private const int Types = 400063, Demons = 502000, Items = 502009, Needed = 502022;
    /// <summary>La voce: una per ognuno fino a cinque, poi per dieci, quindici e venti; per gli altri numeri una sola.</summary>
    public int Voice => Kind switch
    {
        TallyKind.DemonTypes or TallyKind.ItemTypes => Types,
        TallyKind.Demon => Demons + Step(Left),
        TallyKind.Item => Items + Step(Left),
        _ => Needed,
    };
    private static int Step(int left) => left switch { >= 1 and <= 5 => left - 1, 10 => 5, 15 => 6, 20 => 7, _ => 8 };

    /// <param name="patterns">Le frasi, in ordine di <see cref="TallyKind"/>, con %s dove va il numero o il nome.</param>
    public string Text(string[] patterns, Func<int, string> demon, Func<int, string> item)
    {
        string name = Kind == TallyKind.Demon ? demon(What) : item(What), text = patterns[(int)Kind];
        var words = Kind switch { TallyKind.DemonTypes or TallyKind.ItemTypes => new[] { $"{Left}" }, TallyKind.Obtained => new[] { name }, TallyKind.AllItems => Array.Empty<string>(), _ => new[] { name, $"{Left}" } };
        foreach (string word in words)
            if (text.IndexOf("%s", StringComparison.Ordinal) is >= 0 and var at) text = text[..at] + word + text[(at + 2)..];
        return text;
    }
}
