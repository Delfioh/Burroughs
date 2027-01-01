using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>Un posto dove cercare reliquie: un'insegna fra le macerie (map/all/ms_search_Table.tbb, 40 byte).</summary>
/// <param name="Name">Com'era il posto: "Lumines", "Host Club". Il gioco lo scrive sulla mappa dopo la prima ricerca.</param>
/// <param name="Door">Il punto della mappa in cui sta, di tipo 0x18 o 0x36.</param>
/// <param name="Yield">Che cosa ci si trova: una riga di <see cref="RummageYield"/>. È anche il numero con cui il gioco ricorda se è già stato svuotato.</param>
public sealed record RummageSpot(int Row, string Name, uint Door, int Yield, int Map)
{
    public static RummageSpot[] ReadAll(TbcrFile table) => Enumerable.Range(0, table.Tables[0].RowCount).Select(i =>
    {
        var r = table.Tables[0].Row(i).ToArray();
        return new RummageSpot(i, GameTables.TextOf(r.AsSpan(0, 32)), BitConverter.ToUInt32(r, 0x20), BitConverter.ToInt16(r, 0x24), r[0x26]);
    }).Where(s => s.Door != uint.MaxValue).ToArray();
}

/// <summary>Un sacchetto di reliquie, da 951 a 1150: quante stelle ha e di che genere è (item/ItemTable.tbb, tabella 3, +0x24 e +0x25).</summary>
public sealed record Sack(int Item, int Stars, int Genre)
{
    public static Sack[] ReadAll(TbcrFile items) => Enumerable.Range(0, items.Tables[3].RowCount).Select(i =>
    {
        var r = items.Tables[3].Row(i).ToArray();
        return (Named: r[0] != 0, Sack: new Sack(Worth.Sack + i, r[0x24], r[0x25]));
    }).Where(s => s.Named).Select(s => s.Sack).ToArray();
}

/// <summary>Che cosa si trova cercando in un posto (map/all/SearchPointTable.tbb, 24 byte; 0x001F8D04).</summary>
/// <param name="Sure">Tre oggetti precisi, ognuno con la sua percentuale: si tirano per primi, uno alla volta.</param>
/// <param name="Genres">I generi dei sacchetti che completano il numero.</param>
public sealed record RummageYield(int Least, int Most, int FewStars, int ManyStars, (int Item, int Percent)[] Sure, int[] Genres)
{
    public static RummageYield[] ReadAll(TbcrFile table) => Enumerable.Range(0, table.Tables[0].RowCount).Select(i =>
    {
        var r = table.Tables[0].Row(i).ToArray();
        return new RummageYield(Math.Min(r[4], r[5]), Math.Max(r[4], r[5]), Math.Min(r[6], r[7]), Math.Max(r[6], r[7]),
            // Il terzo byte non è mai diverso da zero: con un altro valore il gioco salta l'oggetto.
            Enumerable.Range(0, 3).Select(k => 8 + 4 * k).Select(k => ((int)GameTables.U16(r, k), r[k + 2] == 0 ? r[k + 3] : 0)).ToArray(),
            r[0x14..0x18].Select(g => (int)g).ToArray());
    }).ToArray();

    /// <param name="upTo">Un numero a caso da 0 a quello dato, compreso.</param>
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
