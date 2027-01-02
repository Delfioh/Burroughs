using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// What matters of a demon when talking to it: from the two tables of NKMBaseTable.
/// </summary>
/// <param name="Tone">How it talks: which TalkTone and which Tone (+0x30 of the first table); the second is for those who do not understand it.</param>
/// <param name="Bits">+0x16 of the second: 5 it can be recruited, 9 it can join together with another, 10 it can be asked for in exchange.</param>
/// <param name="Gifts">The items that it can leave, and therefore ask for.</param>
/// <param name="Near">It comes forward to talk: bit 1 of +0xA5 marks those who do not.</param>
public sealed record ParleySheet(int Tone, int OtherTone, int Race, int Level, int Bits, int[] Gifts, int Experience, int Swap, int BegMacca, int BegItem, int Special, bool Near)
{
    public bool Bit(int n) => (Bits >> n & 1) != 0;

    public static ParleySheet[] ReadAll(TbcrFile kin)
    {
        var (ours, theirs) = (kin.Tables[0], kin.Tables[1]);
        return Enumerable.Range(0, Math.Min(ours.RowCount, theirs.RowCount)).Select(i =>
        {
            ReadOnlySpan<byte> a = ours.Row(i), b = theirs.Row(i);
            if (a.Length < 0x32 || b.Length < 0xA6) throw new System.IO.InvalidDataException("Rows too short for negotiations.");
            return new ParleySheet(a[0x30], a[0x31], a[2], b[2], GameTables.U16(b, 0x16),
                new[] { GameTables.U16(b, 0x58), GameTables.U16(b, 0x5E), GameTables.U16(b, 0x64) }.Select(x => (int)x).Where(x => x != 0).ToArray(),
                BinaryPrimitives.ReadInt32LittleEndian(b[0x74..]), GameTables.U16(b, 0x82), GameTables.U16(b, 0x84), GameTables.U16(b, 0x86), GameTables.U16(b, 0xA0), (b[0xA5] >> 1 & 1) == 0);
        }).ToArray();
    }
}

/// <summary>The eighteen tables of TalkBaseData.tbb: two-byte numbers in a row. What they are is known to those who read them.</summary>
public sealed class ParleyTables
{
    private readonly int[][] _all;
    private ParleyTables(int[][] all) => _all = all;

    public static ParleyTables Read(TbcrFile file) => new(file.Tables.Select(t => Numbers(t.Bytes.Span)).ToArray());

    public int this[int table, int at] => table < _all.Length && at >= 0 && at < _all[table].Length ? _all[table][at] : 0;
    public IReadOnlyList<int> Table(int n) => n < _all.Length ? _all[n] : Array.Empty<int>();

    internal static int[] Numbers(ReadOnlySpan<byte> b)
    {
        var all = new int[b.Length / 2];
        for (int i = 0; i < all.Length; i++) all[i] = BinaryPrimitives.ReadUInt16LittleEndian(b[(i * 2)..]);
        return all;
    }
}

/// <summary>
/// The topics that a demon can talk about (Tone*.tbb), 124 bytes each: the question, the answers to choose from, and for each answer how likely it is to please and
/// what it says next.
/// </summary>
public sealed class ParleyTopics
{
    public const int RowSize = 124;
    private readonly int[] _all;
    private ParleyTopics(int[] all) => _all = all;

    public static ParleyTopics Read(TbcrFile file) => new(ParleyTables.Numbers(file.Tables[0].Bytes.Span));

    public int Count => _all.Length / (RowSize / 2);
    /// <summary>A field (0x00318BFC): answer 0 for the question, 1 to 3 for the answers.</summary>
    public int this[int topic, int answer, int field] =>
        topic * (RowSize / 2) + (answer == 0 ? 0 : answer * 18 - 14) + field is var at && at >= 0 && at < _all.Length ? _all[at] : 0;
    public bool Valid(int topic) => Wide(topic, 0x74) != 0;
    /// <summary>The story flag that it needs, 0 none.</summary>
    public int Needs(int topic) => Wide(topic, 0x78);
    private int Wide(int topic, int at) => _all[topic * (RowSize / 2) + at / 2] | _all[topic * (RowSize / 2) + at / 2 + 1] << 16;
}
