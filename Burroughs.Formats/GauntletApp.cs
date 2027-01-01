using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>Se un'App si può prendere: già presa, pronta, troppo cara, o non ancora in vetrina.</summary>
public enum AppState { Owned, Ready, Dear, Hidden }

/// <summary>Un'App del Guanto (item/GauntletAppTable.tbb).</summary>
/// <param name="Kind">La categoria: 0 la squadra, 1 i demoni, 2 Flynn e la mappa, 3 le fusioni, 4 le trattative.</param>
/// <param name="Order">Il posto fra tutte, che decide i pari merito.</param>
/// <param name="Level">Il livello di Flynn da cui compare.</param>
/// <param name="Flags">Le bandiere che devono essere tutte alzate.</param>
/// <param name="Needs">Le App da avere prima.</param>
public sealed record GauntletApp(int Id, string Name, int Kind, int Order, int Cost, int Level, int[] Flags, int[] Needs)
{
    public const int Row = 0x40;
    /// <summary>Il posto in ordine alfabetico.</summary>
    public int Letter { get; init; }
    /// <summary>L'App della Cattedrale delle Ombre.</summary>
    public const int Fusion = 24;

    public static GauntletApp[] ReadAll(TbcrFile file)
    {
        var table = file.Tables[0];
        return Enumerable.Range(0, table.RowCount).Select(i => Read(table.Row(i))).Where(a => a.Id != 0).OrderBy(a => a.Order).ToArray();
    }

    /// <summary>L'aiuto di ogni App, per numero (item/GauntletAppHelpMessage.tbb).</summary>
    public static Dictionary<int, string> Helps(TbcrFile file)
    {
        var table = file.Tables[0];
        var all = new Dictionary<int, string>();
        for (int i = 0; i < table.RowCount; i++) all[GameTables.U16(table.Row(i), 0)] = GameTables.TextOf(table.Row(i)[2..]);
        return all;
    }

    private static GauntletApp Read(ReadOnlySpan<byte> r)
    {
        if (r.Length < Row) throw new System.IO.InvalidDataException($"Riga da {r.Length} byte: troppo corta per un'App.");
        return new(GameTables.U16(r, 0x20), GameTables.TextOf(r[..0x20]), r[0x23], GameTables.U16(r, 0x24), GameTables.U16(r, 0x26), r[0x2B], Three(r, 0x2C), Three(r, 0x32)) { Letter = GameTables.U16(r, 0x28) };
    }

    private static int[] Three(ReadOnlySpan<byte> r, int at)
    {
        int[] all = { GameTables.U16(r, at), GameTables.U16(r, at + 2), GameTables.U16(r, at + 4) };
        return all.Where(v => v != 0).ToArray();
    }

    /// <summary>0x00282C44: compare con il livello, le bandiere e le App che chiede; poi contano i punti.</summary>
    public AppState StateFor(int heroLevel, int points, Func<int, bool> raised, Func<int, bool> bought) =>
        bought(Id) ? AppState.Owned : heroLevel < Level || !Flags.All(raised) || !Needs.All(bought) ? AppState.Hidden : Cost > points ? AppState.Dear : AppState.Ready;
}
