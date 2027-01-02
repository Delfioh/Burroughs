using System;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// What a department can do in a phase of the day.
/// </summary>
/// <param name="Percent">How much of the price is paid.</param>
/// <param name="Chance">Up to 999 it is the chance out of a hundred; from a thousand up the thousands are the group, which comes up once a day.</param>
/// <param name="Lasts">For how many phases.</param>
public sealed record SaleChance(int Percent, int Chance, int Lasts);

/// <summary>
/// A department's offers: a 148-byte row of shop/ShopSale.tbb.
/// </summary>
/// <param name="Shelf">The department as the program counts it: 0-5 in weapon shops, 6 their relics; in item shops 0 the goods, 1 the relics (0x00107244).</param>
public sealed record SaleRow(int Shop, bool Goods, int Shelf, SaleChance[] Phases)
{
    public const int PhasesInDay = 24;

    public static SaleRow[] ReadAll(TbcrFile file) => CityTable.Rows(file.Tables[0], 148).Where(r => r[0] != 0).Select(r => new SaleRow(r[0], r[1] == 1,
        (r[1] == 1, CityTable.U16(r, 2)) switch { (true, 6) => 0, (true, 7) => 1, (false, 7) => 6, (_, var shelf) => shelf },
        Enumerable.Range(0, PhasesInDay).Select(k => 4 + k * 6).Select(at => new SaleChance(CityTable.U16(r, at), CityTable.U16(r, at + 2), CityTable.U16(r, at + 4))).ToArray())).ToArray();
}
