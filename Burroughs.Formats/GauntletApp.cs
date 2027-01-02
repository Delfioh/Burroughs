using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>Whether an App can be bought: already owned, ready, too expensive, or not on display yet.</summary>
public enum AppState { Owned, Ready, Dear, Hidden }

/// <summary>
/// A Gauntlet App (item/GauntletAppTable.tbb).
/// </summary>
/// <param name="Kind">The category: 0 the party, 1 demons, 2 Flynn and the map, 3 fusions, 4 negotiations.</param>
/// <param name="Order">Its place among all of them, which breaks ties.</param>
/// <param name="Level">Flynn's level from which it appears.</param>
/// <param name="Flags">The flags that must all be raised.</param>
/// <param name="Needs">The Apps needed first.</param>
public sealed record GauntletApp(int Id, string Name, int Kind, int Order, int Cost, int Level, int[] Flags, int[] Needs)
{
    public const int Row = 0x40;
    /// <summary>Its place in alphabetical order.</summary>
    public int Letter { get; init; }
    /// <summary>The Cathedral of Shadows App.</summary>
    public const int Fusion = 24;

    public static GauntletApp[] ReadAll(TbcrFile file)
    {
        var table = file.Tables[0];
        return Enumerable.Range(0, table.RowCount).Select(i => Read(table.Row(i))).Where(a => a.Id != 0).OrderBy(a => a.Order).ToArray();
    }

    /// <summary>The help of each App, by number (item/GauntletAppHelpMessage.tbb).</summary>
    public static Dictionary<int, string> Helps(TbcrFile file)
    {
        var table = file.Tables[0];
        var all = new Dictionary<int, string>();
        for (int i = 0; i < table.RowCount; i++) all[GameTables.U16(table.Row(i), 0)] = GameTables.TextOf(table.Row(i)[2..]);
        return all;
    }

    private static GauntletApp Read(ReadOnlySpan<byte> r)
    {
        if (r.Length < Row) throw new System.IO.InvalidDataException($"Row of {r.Length} bytes: too short for an app.");
        return new(GameTables.U16(r, 0x20), GameTables.TextOf(r[..0x20]), r[0x23], GameTables.U16(r, 0x24), GameTables.U16(r, 0x26), r[0x2B], Three(r, 0x2C), Three(r, 0x32)) { Letter = GameTables.U16(r, 0x28) };
    }

    private static int[] Three(ReadOnlySpan<byte> r, int at)
    {
        int[] all = { GameTables.U16(r, at), GameTables.U16(r, at + 2), GameTables.U16(r, at + 4) };
        return all.Where(v => v != 0).ToArray();
    }

    /// <summary>0x00282C44: it appears with the level, flags and Apps that it asks for; then points count.</summary>
    public AppState StateFor(int heroLevel, int points, Func<int, bool> raised, Func<int, bool> bought) =>
        bought(Id) ? AppState.Owned : heroLevel < Level || !Flags.All(raised) || !Needs.All(bought) ? AppState.Hidden : Cost > points ? AppState.Dear : AppState.Ready;
}
