using System;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>Che cosa può fare un reparto in una fase della giornata.</summary>
/// <param name="Percent">Quanto si paga del prezzo.</param>
/// <param name="Chance">Fino a 999 è la probabilità su cento; da mille in su le migliaia sono il gruppo, che capita una volta al giorno.</param>
/// <param name="Lasts">Per quante fasi.</param>
public sealed record SaleChance(int Percent, int Chance, int Lasts);

/// <summary>Le offerte di un reparto: riga da 148 byte di shop/ShopSale.tbb.</summary>
/// <param name="Shelf">Il reparto come lo conta il programma: 0-5 nei negozi di armi, 6 le loro reliquie; nelle botteghe 0 la merce, 1 le reliquie (0x00107244).</param>
public sealed record SaleRow(int Shop, bool Goods, int Shelf, SaleChance[] Phases)
{
    public const int PhasesInDay = 24;

    public static SaleRow[] ReadAll(TbcrFile file) => CityTable.Rows(file.Tables[0], 148).Where(r => r[0] != 0).Select(r => new SaleRow(r[0], r[1] == 1,
        (r[1] == 1, CityTable.U16(r, 2)) switch { (true, 6) => 0, (true, 7) => 1, (false, 7) => 6, (_, var shelf) => shelf },
        Enumerable.Range(0, PhasesInDay).Select(k => 4 + k * 6).Select(at => new SaleChance(CityTable.U16(r, at), CityTable.U16(r, at + 2), CityTable.U16(r, at + 4))).ToArray())).ToArray();
}
