using System;
using System.Buffers.Binary;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// Con chi si combatte una battaglia d'allenamento (battle/Systematic.tbb, 116 byte per riga; 0x0033B02C): Flynn com'è scritto qui, i demoni prestati e la borsa, al posto
/// dei propri. La riga 0 non è di nessuno; le altre le nomina l'incontro (<see cref="Formation.Drill"/>).
/// </summary>
/// <param name="Limit">Quante volte può passare la mano, più una: finito il tempo coi nemici in piedi la sfida è persa (0x001FD358). Con 2 c'è un turno solo.</param>
/// <param name="Gear">I sette pezzi che ha addosso, per numero d'oggetto.</param>
/// <param name="Hp">PV massimi, vestiti compresi; 0 se sono quelli del livello. Lo stesso per i PM.</param>
/// <param name="Afield">I demoni nei tre posti, 0 se è vuoto.</param>
/// <param name="Stock">Tutti i demoni, quelli in campo compresi.</param>
public sealed record DrillSheet(int Limit, int Macca, int[] Gear, int Level, int Hp, int Mp, int[] Stats, int[] Skills, int[] Afield, int[] Stock, (int Item, int Many)[] Bag)
{
    public const int Size = 116;

    public static DrillSheet? Read(TbcrFile file, int row)
    {
        if (row <= 0 || file.Tables.Count == 0 || row >= file.Tables[0].RowCount) return null;
        var r = file.Tables[0].Row(row).ToArray();
        if (r.Length < Size) return null;
        int U(int at) => BinaryPrimitives.ReadUInt16LittleEndian(r.AsSpan(at));
        int[] Many(int at, int many) => Enumerable.Range(0, many).Select(i => U(at + i * 2)).ToArray();
        return new DrillSheet(U(2), BinaryPrimitives.ReadInt32LittleEndian(r.AsSpan(4)), Many(8, 7), r[0x34], U(0x16), U(0x18), Many(0x1A, 5), Many(0x24, 8).Where(s => s != 0).ToArray(),
            Many(0x48, 3), Many(0x4E, 8).Where(d => d != 0).ToArray(), Enumerable.Range(0, 5).Select(i => 0x60 + i * 4).Select(at => (U(at), U(at + 2))).Where(i => i.Item1 != 0 && i.Item2 != 0).ToArray());
    }
}
