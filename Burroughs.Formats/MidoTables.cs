using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Burroughs.Formats;

/// <summary>A search condition: the numbers are those of the table.</summary>
public enum SearchKind { Include = 0, Demon = 1, Race = 2, SkillName = 3, SkillType = 4, Affinity = 5, Compendium = 6, NoElements = 7, TopTen = 8, NewOnly = 9, More = 10, EvenMore = 11, Additional = 12, Exclude = 13 }

/// <summary>A row of the conditions page (unite/SearchTable.tbb, table 0, 144 bytes).</summary>
public sealed record SearchLine(SearchKind Kind, string Name, string Help)
{
    /// <summary>Opens and closes the rows after it, up to the next one of this kind.</summary>
    public bool Folds => Kind is SearchKind.More or SearchKind.EvenMore or SearchKind.Additional;
    /// <summary>Switches on and off, with nothing to choose.</summary>
    public bool Toggles => Kind is SearchKind.TopTen or SearchKind.NewOnly or SearchKind.Compendium or SearchKind.NoElements;

    public static SearchLine[] ReadAll(TbcrFile file) => Rows(file.Tables[0]).Select(r => new SearchLine((SearchKind)r[0], Text(r, 4, 60), Text(r, 64, r.Length - 64))).ToArray();

    internal static IEnumerable<byte[]> Rows(TblTable table) => Enumerable.Range(0, table.RowCount).Select(i => table.Row(i).ToArray());
    internal static string Text(byte[] r, int at, int most)
    {
        while (most > 1 && r[at] == 0) (at, most) = (at + 1, most - 1);
        int end = Array.IndexOf(r, (byte)0, at, most);
        return Encoding.ASCII.GetString(r, at, (end < 0 ? at + most : end) - at);
    }
}

/// <summary>Something to ask Mido (table 1, 64 bytes): the title, the procedure of unite.bf that answers, and the flag without which it is not there.</summary>
public sealed record MidoTopic(int Id, int Flag, int Procedure, string Title)
{
    public static MidoTopic[] ReadAll(TbcrFile file) =>
        SearchLine.Rows(file.Tables[1]).Select(r => new MidoTopic(BitConverter.ToUInt16(r, 0), BitConverter.ToUInt16(r, 2), BitConverter.ToInt32(r, 4), SearchLine.Text(r, 8, r.Length - 8))).ToArray();
}
