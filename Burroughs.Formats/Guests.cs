using System;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// A guest: someone who fights next to the party without being part of it (Yonatan, Walter, Isabeau, and others in the story). GuestParamData has a table for each
/// and a row per level: the one of the protagonist's level is used (0x003C8650).
/// </summary>
/// <param name="Script">The battle/AI file that decides for them.</param>
public sealed record GuestSheet(int Level, int Hp, int Mp, int[] Stats, Strike Strike, Resistance[] Resistances, string Script)
{
    /// <summary>How many times out of 100 Death's Door leaves them with one HP, if they are sick (0x003380A0).</summary>
    public int Doomed { get; init; }
    /// <summary>Their small face, a number in "faceiconall" (0x00261C94).</summary>
    public int Face { get; init; }
    /// <summary>The file declares 84, but the code counts 92 (0x002B6DF8): exactly 99 rows, one per level.</summary>
    private const int RowSize = 92;

    public static GuestSheet Read(ReadOnlySpan<byte> r)
    {
        if (r.Length < 0x58) throw new ArgumentException($"Row of {r.Length} bytes: too short for a partner.");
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

    /// <summary>
    /// Guest number 3, 4, 5, 92 or 93 (0x002B6D94) at the given level; null if the table does not have it. Merkabah (92) and Lucifer (93) have a single row, which
    /// holds at every level.
    /// </summary>
    public static GuestSheet? Find(TbcrFile guests, int who, int level)
    {
        var t = guests.Tables[who switch { 4 => 1, 5 => 2, 93 => 3, 92 => 4, _ => 0 }];
        t = t.Cut(RowSize);
        return Enumerable.Range(0, t.RowCount).Select(i => Read(t.Row(i))).FirstOrDefault(g => g.Level == level || who is Merkabah or Lucifer);
    }
}
