using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>Una merce: riga da 8 byte di un listino (lo legge 0x003A4818, e sceglie 0x003A04A0).</summary>
/// <param name="From">La bandiera da cui c'è; 0 se c'è da sempre.</param>
/// <param name="Until">La bandiera a cui sparisce.</param>
/// <param name="Quest">L'incarico che bisogna aver finito.</param>
public sealed record Ware(int Item, int From, int Until, int Quest)
{
    /// <summary>Se non c'è da sempre: la prima volta che si vede porta la scritta NEW.</summary>
    public bool Arrives => (From | Until | Quest) != 0;

    public bool Offered(Func<int, bool> flag, Func<int, bool> finished) =>
        Item != 0 && (From == 0 || flag(From)) && (Until == 0 || !flag(Until)) && (Quest == 0 || finished(Quest));
}

/// <summary>Un negozio: riga da 104 byte della tabella 1 di shop/ShopTable.tbb, e il suo listino.</summary>
/// <param name="Goods">Vende oggetti; altrimenti armi e vestiti.</param>
public sealed record Shop(int Number, bool Goods, string Name, IReadOnlyList<Ware> Wares)
{
    /// <summary>Il fondale, chi sta al banco (zero se nessuno) e i testi, scelti dal programma e non dalla tabella (0x003A18F4).</summary>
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

    /// <summary>I nomi delle voci (tabella 0).</summary>
    public static string[] Labels(TbcrFile file) => CityTable.Rows(file.Tables[0], 128).Select(r => CityTable.Text(r, 0, 32)).ToArray();
}

/// <summary>Quanto costa una cosa, a quanto si rivende e quante se ne possono tenere (0x0023088C, 0x002B9100).</summary>
/// <param name="Family">Come in <see cref="Thing"/>: 1 oggetti, da 2 a 8 equipaggiamento, 10 reliquie. I sacchetti (9) non hanno prezzo: si aprono, <see cref="Sacks"/>.</param>
/// <param name="Rank">Il posto fra le cose del suo genere: l'ordine "Item Type", e quello di chi per il resto è pari (0x002310D8).</param>
/// <param name="Letter">Il posto in ordine alfabetico (0x0039FF60); le reliquie non ce l'hanno.</param>
/// <param name="Effect">La potenza di spade, pistole e proiettili per la loro percentuale (0x002541D4). Per gli altri zero.</param>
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
    /// Che cosa c'è in un sacchetto ("2-Star Jewelry", da 951 a 1150): fino a cinque reliquie con un peso. Si raccoglie chiuso e lo apre chi sta al banco
    /// (0x003A63D0), con lo stesso conto dei forzieri.
    /// </summary>
    public static IReadOnlyDictionary<int, TreasureLot> Sacks(TbcrFile itemTable) => CityTable.Rows(itemTable.Tables[3], 60).Select((r, i) => (r, Id: Sack + i)).Where(s => s.r[0] != 0)
        .ToDictionary(s => s.Id, s => new TreasureLot(Enumerable.Range(0, 5).Select(k => ((int)CityTable.U16(s.r, 0x28 + 4 * k), (int)CityTable.U16(s.r, 0x2A + 4 * k), 0)).ToArray()));
}
