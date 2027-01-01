using System.Collections.Generic;

namespace Burroughs.Formats;

/// <summary>Una voce del menu del titolo (title/TitleTable.tbb): nome e riga di spiegazione.</summary>
public sealed record TitleItem(string Name, string Help)
{
    private const int Label = 22, Size = 86, Long = 150;

    /// <summary>Il file dichiara righe lunghe zero: la misura vera sta solo nel programma.</summary>
    public static IEnumerable<TitleItem> ReadAll(TbcrFile table)
    {
        return Read(table, 0, Size);
    }

    /// <summary>Le tre righe di "Audio Settings", nella seconda tabella.</summary>
    public static IEnumerable<TitleItem> ReadTones(TbcrFile table) => Read(table, 1, Long);

    private static IEnumerable<TitleItem> Read(TbcrFile table, int which, int size)
    {
        if (table.Tables.Count <= which) yield break;
        var rows = table.Tables[which].Cut(size);
        for (int i = 0; i < rows.RowCount; i++) yield return new TitleItem(GameTables.TextOf(rows.Row(i)[..Label]), GameTables.TextOf(rows.Row(i)[Label..]));
    }
}
