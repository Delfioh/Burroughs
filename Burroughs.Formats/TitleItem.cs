using System.Collections.Generic;

namespace Burroughs.Formats;

/// <summary>An entry of the title menu (title/TitleTable.tbb): name and help line.</summary>
public sealed record TitleItem(string Name, string Help)
{
    private const int Label = 22, Size = 86, Long = 150;

    /// <summary>The file declares zero-length rows: the real size is only in the program.</summary>
    public static IEnumerable<TitleItem> ReadAll(TbcrFile table)
    {
        return Read(table, 0, Size);
    }

    /// <summary>The three rows of "Audio Settings", in the second table.</summary>
    public static IEnumerable<TitleItem> ReadTones(TbcrFile table) => Read(table, 1, Long);

    private static IEnumerable<TitleItem> Read(TbcrFile table, int which, int size)
    {
        if (table.Tables.Count <= which) yield break;
        var rows = table.Tables[which].Cut(size);
        for (int i = 0; i < rows.RowCount; i++) yield return new TitleItem(GameTables.TextOf(rows.Row(i)[..Label]), GameTables.TextOf(rows.Row(i)[Label..]));
    }
}
