using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Burroughs.Formats;

/// <summary>Che cosa c'è per terra da raccogliere. I numeri sono quelli del gioco, e a ognuno corrisponde un modello (0x0027C640).</summary>
public enum TreasureKind
{
    /// <summary>I cristalli, che si riformano: ne luccica uno solo per zona.</summary>
    Crystal = 0, CrystalDeep = 6,
    Body = 1,
    /// <summary>Un oggetto lasciato lì dalla storia: sparisce quando si accende la sua bandiera.</summary>
    Keepsake = 2,
    Chest = 3, ChestChained = 4, ChestPlain = 5,
    Locker = 7,
}

/// <summary>Un punto in cui si raccoglie qualcosa (map/all/ms_takara_Table.tbb, 40 byte).</summary>
/// <param name="Row">Il numero della riga: con quello il gioco ricorda i forzieri aperti e i cristalli presi.</param>
/// <param name="After">La bandiera che deve essere accesa, 0 se non importa; <paramref name="Until"/> quella che deve essere spenta.</param>
/// <param name="Raises">La bandiera che si accende raccogliendo.</param>
/// <param name="Fixed">L'oggetto, se è sempre quello; altrimenti si estrae da <paramref name="Lot"/>.</param>
/// <param name="Script">L'evento che parte dopo, se c'è.</param>
public sealed record Treasure(int Row, int Map, int Part, Vector3 At, float Facing, TreasureKind Kind, int After, int Until, int Raises, int Fixed, int Lot, string Script)
{
    public bool IsCrystal => Kind is TreasureKind.Crystal or TreasureKind.CrystalDeep;
    /// <summary>Resta dov'è, aperto. Ci si deve mettere davanti.</summary>
    public bool IsChest => Kind is TreasureKind.Chest or TreasureKind.ChestChained or TreasureKind.ChestPlain;
    /// <summary>Una volta aperto non si può più prendere niente.</summary>
    public bool Once => IsChest || Kind is TreasureKind.Locker or TreasureKind.Body;

    /// <summary>Come <see cref="Doorway.Group"/> (0x0027CD20): -1 per i sette forzieri della mappa 18, zero per tutti gli altri.</summary>
    public int Group { get; init; }

    /// <summary>Lo stesso punto, visto come un passaggio: serve solo a mettergli sopra il segno.</summary>
    public Doorway Spot => new(0x2000u + (uint)Row, 0, Map, Part, 0, 0, 0, 0, At, Facing, 0) { Group = Group };

    /// <summary>Il muro che gli sta attorno, aperto o chiuso che sia (0x0027B424); null se ci si passa, come attraverso cristalli e caduti.</summary>
    public (Vector3[] Foot, float Height)? Wall => IsChest ? Fixture.Box(At, Facing, 80, 70, 36) : Kind == TreasureKind.Locker ? Fixture.Box(At, Facing, 60, 70, 36) : null;

    /// <summary>map/unit/, senza estensione.</summary>
    public string Model => Kind switch
    {
        TreasureKind.Crystal => "u001", TreasureKind.Body => "u002", TreasureKind.Keepsake => "u003", TreasureKind.Chest => "u004",
        TreasureKind.ChestChained => "u007", TreasureKind.ChestPlain => "u008", TreasureKind.CrystalDeep => "u009", _ => "u024",
    };

    public static IEnumerable<Treasure> ReadAll(TbcrFile table)
    {
        var rows = table.Tables[0];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i).ToArray();
            if (r[0] == 0xFF || r[0xB] > 7) continue;
            int end = Array.IndexOf(r, (byte)0, 0x18);
            string script = Encoding.ASCII.GetString(r, 0x18, (end < 0 ? r.Length : end) - 0x18);
            yield return new Treasure(i, r[0], r[1], Doorway.Vector(r, 2), Doorway.Short(r, 8), (TreasureKind)r[0xB],
                Doorway.Short(r, 0xC), Doorway.Short(r, 0xE), Doorway.Short(r, 0x10), Doorway.Short(r, 0x12), Doorway.Short(r, 0x14), Doorway.Short(r, 0x16) == 0 ? "" : script) { Group = (sbyte)r[0xA] };
        }
    }

    public bool Holds(Func<int, bool> flag) => (After == 0 || flag(After)) && (Until == 0 || !flag(Until));
}

/// <summary>Che cosa può uscire da un forziere (map/all/TakaraTable.tbb): fino a quattro oggetti con un peso, e una bandiera che li ammette.</summary>
public sealed record TreasureLot((int Item, int Weight, int Flag)[] Entries)
{
    /// <summary>La tabella 0 dice quale riga della 1.</summary>
    public static TreasureLot[] ReadAll(TbcrFile table)
    {
        var lots = Enumerable.Range(0, table.Tables[1].RowCount).Select(i =>
        {
            var r = table.Tables[1].Row(i).ToArray();
            return new TreasureLot(Enumerable.Range(0, 4).Select(k => ((int)GameTables.U16(r, k * 8), (int)GameTables.U16(r, k * 8 + 2), (int)GameTables.U16(r, k * 8 + 4))).ToArray());
        }).ToArray();
        var first = table.Tables[0];
        return Enumerable.Range(0, first.RowCount).Select(i => GameTables.U16(first.Row(i), 0)).Select(i => i < lots.Length ? lots[i] : new(Array.Empty<(int, int, int)>())).ToArray();
    }

    /// <summary>
    /// 0x0021E6F8. Il numero va da 0 al totale meno uno e si prende il primo a cui la somma arriva, compresa: il primo della lista ha
    /// quindi un punto in più di quanto dice il suo peso, e l'ultimo uno in meno. È così nel gioco.
    /// </summary>
    /// <param name="upTo">Un numero a caso da 0 a quello dato, compreso.</param>
    /// <returns>0 se non c'è niente da prendere.</returns>
    public int Draw(Func<int, int> upTo, Func<int, bool> flag)
    {
        var here = Entries.Where(e => e.Item != 0 && (e.Flag == 0 || flag(e.Flag))).ToArray();
        int all = here.Sum(e => e.Weight), sum = 0;
        if (all == 0) return 0;
        int drawn = upTo(all - 1);
        foreach (var e in here) if (drawn <= (sum += e.Weight)) return e.Item;
        return 0;
    }
}

/// <summary>Come si chiama un oggetto e di che famiglia è: basta per nominarlo e dargli l'icona, qualunque cosa sia.</summary>
/// <param name="Family">1 si usa, 2-8 si porta addosso (<see cref="GearKind"/>), 9 reliquia, 10 e 11 merce, 0 importante.</param>
/// <param name="Element">Per ciò che si usa: di che elemento è, 10 se cura. Per gli oggetti importanti: quale icona, 0 la chiave, 15 il carretto degli incarichi (`+0x53`).</param>
public sealed record Thing(int Id, string Name, int Family, int Element = -1)
{
    /// <summary>Il posto fra le cose del suo genere, e quello in ordine alfabetico. Reliquie e sacchetti non li hanno.</summary>
    public int Rank { get; init; }
    public int Letter { get; init; }

    /// <summary>In ItemTable i sei gruppi non sono in ordine di numero: da dove comincia ognuno.</summary>
    private static readonly int[] First = { 831, 1, Gear.First, 951, 1151, 1951 };

    public static IReadOnlyDictionary<int, Thing> ReadAll(TbcrFile itemTable)
    {
        var all = new Dictionary<int, Thing>();
        for (int t = 0; t < First.Length && t < itemTable.Tables.Count; t++)
            for (int i = 0; i < itemTable.Tables[t].RowCount; i++)
            {
                var r = itemTable.Tables[t].Row(i);
                if (r[0] == 0) continue;
                int id = First[t] + i;
                all[id] = new Thing(id, GameTables.Text(r[..32]), t switch { 0 => 0, 1 => 1, 2 => r[0x52], 3 => 9, 4 => 10, _ => 11 }, t switch { 1 => r[0x6C], 0 => r[0x53], _ => -1 })
                {
                    Rank = t switch { 0 => r[0x54], 1 => r[0x6F], 2 => GameTables.U16(r, 0x98), _ => 0 }, Letter = t switch { 0 => r[0x55], 1 => r[0x70], 2 => GameTables.U16(r, 0xA6), _ => 0 },
                };
            }
        return all;
    }
}
