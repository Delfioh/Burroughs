using System;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// Un ospite: chi combatte accanto alla squadra senza farne parte (Yonatan, Walter, Isabeau, e altri nella storia). GuestParamData ha
/// una tabella per ognuno e una riga per livello: si prende quella del livello del protagonista (0x003C8650).
/// </summary>
/// <param name="Script">Il file di battle/AI che decide per lui.</param>
public sealed record GuestSheet(int Level, int Hp, int Mp, int[] Stats, Strike Strike, Resistance[] Resistances, string Script)
{
    /// <summary>Quante volte su cento Death's Door lo lascia a un punto, se è malato (0x003380A0).</summary>
    public int Doomed { get; init; }
    /// <summary>La sua faccina, un numero di "faceiconall" (0x00261C94).</summary>
    public int Face { get; init; }
    /// <summary>Il file dichiara 84, ma il codice conta 92 (0x002B6DF8): 99 righe esatte, una per livello.</summary>
    private const int RowSize = 92;

    public static GuestSheet Read(ReadOnlySpan<byte> r)
    {
        if (r.Length < 0x58) throw new ArgumentException($"Riga da {r.Length} byte: troppo corta per un ospite.");
        uint bits = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(r[0x08..]);
        int Bits(int from, int many) => (int)(bits >> from & (1u << many) - 1);
        var stats = new int[5];
        for (int i = 0; i < 5; i++) stats[i] = GameTables.U16(r, 0x18 + i * 2);
        var resist = new Resistance[Resistance.Count];
        for (int i = 0; i < resist.Length; i++) resist[i] = Resistance.Decode(GameTables.U16(r, 0x24 + i * 2));
        var strike = new Strike(Bits(17, 5), Bits(11, 3), Bits(14, 3), r[0x0C], GameTables.U16(r, 0x10), GameTables.U16(r, 0x12)) // 0x00247958
        {
            Ailment = r[0x0D], AilmentChance = r[0x0E], Reach = Skill.ReachOf(Bits(7, 4)),
        };
        return new GuestSheet(Bits(0, 7), GameTables.U16(r, 0x14), GameTables.U16(r, 0x16), stats, strike, resist, GameTables.Text(r[0x48..0x58])) { Doomed = Bits(22, 8), Face = r.Length >= RowSize ? GameTables.U16(r, 0x5A) : 0 };
    }

    public const int Merkabah = 92, Lucifer = 93;

    /// <summary>L'ospite numero 3, 4, 5, 92 o 93 (0x002B6D94) al livello chiesto; null se la tabella non ce l'ha. Merkabah (92) e Lucifer (93) hanno una riga sola, che vale a ogni livello.</summary>
    public static GuestSheet? Find(TbcrFile guests, int who, int level)
    {
        var t = guests.Tables[who switch { 4 => 1, 5 => 2, 93 => 3, 92 => 4, _ => 0 }];
        t = t.Cut(RowSize);
        return Enumerable.Range(0, t.RowCount).Select(i => Read(t.Row(i))).FirstOrDefault(g => g.Level == level || who is Merkabah or Lucifer);
    }
}
