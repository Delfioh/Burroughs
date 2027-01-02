using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// A place to search for relics: a sign among the rubble (map/all/ms_search_Table.tbb, 40 bytes).
/// </summary>
/// <param name="Name">What the place was: "Lumines", "Host Club". The game writes it on the map after the first search.</param>
/// <param name="Door">The point of the map where it is, of kind 0x18 or 0x36.</param>
/// <param name="Yield">What is found there: a row of <see cref="RummageYield"/>. It is also the number by which the game remembers whether it has been
/// emptied.</param>
public sealed record RummageSpot(int Row, string Name, uint Door, int Yield, int Map)
{
    public static RummageSpot[] ReadAll(TbcrFile table) => Enumerable.Range(0, table.Tables[0].RowCount).Select(i =>
    {
        var r = table.Tables[0].Row(i).ToArray();
        return new RummageSpot(i, GameTables.TextOf(r.AsSpan(0, 32)), BitConverter.ToUInt32(r, 0x20), BitConverter.ToInt16(r, 0x24), r[0x26]);
    }).Where(s => s.Door != uint.MaxValue).ToArray();
}

/// <summary>A bag of relics, from 951 to 1150: how many stars it has and its kind (item/ItemTable.tbb, table 3, +0x24 and +0x25).</summary>
public sealed record Sack(int Item, int Stars, int Genre)
{
    public static Sack[] ReadAll(TbcrFile items) => Enumerable.Range(0, items.Tables[3].RowCount).Select(i =>
    {
        var r = items.Tables[3].Row(i).ToArray();
        return (Named: r[0] != 0, Sack: new Sack(Worth.Sack + i, r[0x24], r[0x25]));
    }).Where(s => s.Named).Select(s => s.Sack).ToArray();
}

/// <summary>
/// What is found by searching a place (map/all/SearchPointTable.tbb, 24 bytes; 0x001F8D04).
/// </summary>
/// <param name="Sure">Three exact items, each with its percentage: drawn first, one at a time.</param>
/// <param name="Genres">The kinds of the bags that make up the number.</param>
public sealed record RummageYield(int Least, int Most, int FewStars, int ManyStars, (int Item, int Percent)[] Sure, int[] Genres)
{
    public static RummageYield[] ReadAll(TbcrFile table) => Enumerable.Range(0, table.Tables[0].RowCount).Select(i =>
    {
        var r = table.Tables[0].Row(i).ToArray();
        return new RummageYield(Math.Min(r[4], r[5]), Math.Max(r[4], r[5]), Math.Min(r[6], r[7]), Math.Max(r[6], r[7]),
            // The third byte is never other than zero: with another value the game skips the item.
            Enumerable.Range(0, 3).Select(k => 8 + 4 * k).Select(k => ((int)GameTables.U16(r, k), r[k + 2] == 0 ? r[k + 3] : 0)).ToArray(),
            r[0x14..0x18].Select(g => (int)g).ToArray());
    }).ToArray();

    /// <param name="upTo">A random number from 0 to the given one, included.</param>
    public int[] Draw(IReadOnlyList<Sack> sacks, Func<int, int> upTo)
    {
        int many = Least == Most ? Least : Least + upTo(Most - Least);
        var found = new List<int>();
        foreach (var (item, percent) in Sure)
        {
            if (found.Count >= many) break;
            if (item != 0 && percent != 0 && upTo(99) + 1 <= percent) found.Add(item);
        }
        var fit = sacks.Where(s => s.Stars >= FewStars && s.Stars <= ManyStars && Genres.Contains(s.Genre)).ToArray();
        while (fit.Length > 0 && found.Count < many) found.Add(fit[upTo(fit.Length - 1)].Item);
        return found.ToArray();
    }
}
