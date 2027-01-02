using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// An article: an 8-byte row of a price list (read by 0x003A4818, chosen by 0x003A04A0).
/// </summary>
/// <param name="From">The flag from which it is there; 0 if always.</param>
/// <param name="Until">The flag at which it disappears.</param>
/// <param name="Quest">The quest that must be completed.</param>
public sealed record Ware(int Item, int From, int Until, int Quest)
{
    /// <summary>Whether it has not always been there: the first time it is seen it is marked NEW.</summary>
    public bool Arrives => (From | Until | Quest) != 0;

    public bool Offered(Func<int, bool> flag, Func<int, bool> finished) =>
        Item != 0 && (From == 0 || flag(From)) && (Until == 0 || !flag(Until)) && (Quest == 0 || finished(Quest));
}

/// <summary>
/// A shop: a 104-byte row of table 1 of shop/ShopTable.tbb, and its list.
/// </summary>
/// <param name="Goods">Sells items; otherwise weapons and clothes.</param>
public sealed record Shop(int Number, bool Goods, string Name, IReadOnlyList<Ware> Wares)
{
    /// <summary>The background, who is at the counter (zero if nobody) and the texts, chosen by the program and not by the table (0x003A18F4).</summary>
    public (int Wall, int Keeper, string Words) Look => Goods
        ? Number switch { 9 => (0x59, 0x1A, "shop_mkditm"), 5 => (0x8B, 0x50, "shop_tkyitm"), 10 => (0x89, 0xA3, "shop_tkyitm"), _ => (0x5B, 0, "shop_tkyitm") }
        : Number switch { 8 => (0x58, 0x19, "shop_mkdwpn"), 6 or 7 => (0x8B, 0x50, "shop_ginzawpn"), 9 => (0x88, 0xA2, "shop_tkywpn"), _ => (0x5A, 0, "shop_tkywpn") };

    public static Shop[] ReadAll(TbcrFile file)
    {
        const int size = 104, lists = 2;
        return CityTable.Rows(file.Tables[1], size).Select(r => new Shop(CityTable.U16(r, 0x20), CityTable.U16(r, 0x24) == 1, CityTable.Text(r, 0, 32).Trim(),
            CityTable.Rows(file.Tables[lists + CityTable.U16(r, 0x26)], 8)
                .Select(w => new Ware(CityTable.U16(w, 0), CityTable.U16(w, 2), CityTable.U16(w, 4), CityTable.U16(w, 6))).ToArray())).ToArray();
    }

    /// <summary>The names of the entries (table 0).</summary>
    public static string[] Labels(TbcrFile file) => CityTable.Rows(file.Tables[0], 128).Select(r => CityTable.Text(r, 0, 32)).ToArray();
}

/// <summary>
/// What a thing costs, what it sells for and how many can be kept (0x0023088C, 0x002B9100).
/// </summary>
/// <param name="Family">As in <see cref="Thing"/>: 1 items, 2 to 8 equipment, 10 relics. Bags (9) have no price: they are opened, <see cref="Sacks"/>.</param>
/// <param name="Rank">Its place among things of its kind: the "Item Type" order, also used for things otherwise even (0x002310D8).</param>
/// <param name="Letter">Its place in alphabetical order (0x0039FF60); relics do not have one.</param>
/// <param name="Effect">The power of swords, guns and bullets times their percentage (0x002541D4). Zero for the others.</param>
public sealed record Worth(int Id, string Name, int Family, int Buy, int Sell, int Most, int Rank = 0, int Letter = 0, int Effect = 0)
{
    public const int Plenty = 999, Relics = 10, Sack = 951, Relic = 1151;

    public static IReadOnlyDictionary<int, Worth> ReadAll(TbcrFile itemTable)
    {
        static int I32(byte[] r, int at) => BitConverter.ToInt32(r, at);
        static string Name(byte[] r) => CityTable.Text(r, 0, 32);
        static int Effect(byte[] r) => r[0x52] is not (2 or 3 or 8) || (I32(r, 0x54) & 0x3FF) is not (> 0 and var power) || CityTable.U16(r, 0x5E) is not (> 0 and var part) ? 0 : Math.Max(1, power * part / 100);
        var all = new Dictionary<int, Worth>();
        int id = 1;
        foreach (var r in CityTable.Rows(itemTable.Tables[1], 128)) { if (r[0] != 0) all[id] = new(id, Name(r), 1, I32(r, 0x78), I32(r, 0x7C), I32(r, 0x70) >>> 8 is > 0 and var most ? most : Plenty, r[0x6F], r[0x70]); id++; }
        id = Gear.First;
        foreach (var r in CityTable.Rows(itemTable.Tables[2], 168)) { if (r[0] != 0) all[id] = new(id, Name(r), r[0x52], I32(r, 0x9C), I32(r, 0xA0), (CityTable.U16(r, 0x9A) >> 2 & 31) is > 0 and var most ? most : Plenty, CityTable.U16(r, 0x98), CityTable.U16(r, 0xA6), Effect(r)); id++; }
        id = Relic;
        foreach (var r in CityTable.Rows(itemTable.Tables[4], 48)) { if (r[0] != 0) all[id] = new(id, Name(r), Relics, 0, I32(r, 0x2C), Plenty, CityTable.U16(r, 0x28)); id++; }
        return all;
    }

    /// <summary>
    /// What is in a bag ("2-Star Jewelry", from 951 to 1150): up to five relics with a weight. It is picked up closed and opened at the counter (0x003A63D0), with
    /// the same arithmetic as chests.
    /// </summary>
    public static IReadOnlyDictionary<int, TreasureLot> Sacks(TbcrFile itemTable) => CityTable.Rows(itemTable.Tables[3], 60).Select((r, i) => (r, Id: Sack + i)).Where(s => s.r[0] != 0)
        .ToDictionary(s => s.Id, s => new TreasureLot(Enumerable.Range(0, 5).Select(k => ((int)CityTable.U16(s.r, 0x28 + 4 * k), (int)CityTable.U16(s.r, 0x2A + 4 * k), 0)).ToArray()));
}
