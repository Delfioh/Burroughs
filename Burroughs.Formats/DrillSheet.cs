using System;
using System.Buffers.Binary;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// Who fights in a training battle (battle/Systematic.tbb, 116 bytes per row; 0x0033B02C): Flynn as written here, borrowed demons and a borrowed bag, instead of
/// the player's own. Row 0 belongs to nobody; the others are named by the encounter (<see cref="Formation.Drill"/>).
/// </summary>
/// <param name="Limit">How many times the turn can pass, plus one: when time is over and enemies still stand, the challenge is lost (0x001FD358). With 2 there is a
/// single turn.</param>
/// <param name="Gear">The seven pieces worn, by item number.</param>
/// <param name="Hp">Maximum HP, equipment included; 0 if they are those of the level. The same for MP.</param>
/// <param name="Afield">The demons in the three seats, 0 if empty.</param>
/// <param name="Stock">All the demons, including those in battle.</param>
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
