using System;

namespace Burroughs.Events;

public enum TallyKind { DemonTypes, Demon, ItemTypes, Item, Obtained, AllItems }

/// <summary>
/// What Burroughs says about a quest on returning to the map: how many of that demon or thing are left, how many types, or that it is all there (0x002E8558, 0x002E876C).
/// The words are in the program, not among the texts: the probe extracts them.
/// </summary>
/// <param name="What">The demon or thing it talks about.</param>
/// <param name="Left">How many are missing, or how many types.</param>
public readonly record struct Tally(TallyKind Kind, int What, int Left)
{
    /// <summary>It is all there: Flynn stands still until the strip has gone (state 0x45 of 0x001B7E78).</summary>
    public bool Holds => Kind is TallyKind.Obtained or TallyKind.AllItems;

    private const int Types = 400063, Demons = 502000, Items = 502009, Needed = 502022;
    /// <summary>The voice line: one for each up to five, then for ten, fifteen and twenty; for the other numbers a single one.</summary>
    public int Voice => Kind switch
    {
        TallyKind.DemonTypes or TallyKind.ItemTypes => Types,
        TallyKind.Demon => Demons + Step(Left),
        TallyKind.Item => Items + Step(Left),
        _ => Needed,
    };
    private static int Step(int left) => left switch { >= 1 and <= 5 => left - 1, 10 => 5, 15 => 6, 20 => 7, _ => 8 };

    /// <param name="patterns">The sentences, in the order of <see cref="TallyKind"/>, with %s where the number or the name goes.</param>
    public string Text(string[] patterns, Func<int, string> demon, Func<int, string> item)
    {
        string name = Kind == TallyKind.Demon ? demon(What) : item(What), text = patterns[(int)Kind];
        var words = Kind switch { TallyKind.DemonTypes or TallyKind.ItemTypes => new[] { $"{Left}" }, TallyKind.Obtained => new[] { name }, TallyKind.AllItems => Array.Empty<string>(), _ => new[] { name, $"{Left}" } };
        foreach (string word in words)
            if (text.IndexOf("%s", StringComparison.Ordinal) is >= 0 and var at) text = text[..at] + word + text[(at + 2)..];
        return text;
    }
}
