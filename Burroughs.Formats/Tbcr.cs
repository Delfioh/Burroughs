using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Burroughs.Formats;

/// <summary>A TBL1 subtable: rows all of the same size.</summary>
public sealed class TblTable
{
    private readonly ReadOnlyMemory<byte> _rows;

    public int RowSize { get; }
    public int RowCount { get; }
    /// <summary>Bytes at the end that are not enough for a whole row (0 in a healthy file).</summary>
    public int Leftover { get; }

    internal TblTable(ReadOnlyMemory<byte> rows, int rowSize)
    {
        _rows = rows;
        RowSize = rowSize;
        RowCount = rowSize > 0 ? rows.Length / rowSize : 0;
        Leftover = rowSize > 0 ? rows.Length % rowSize : rows.Length;
    }

    /// <summary>The rows joined together: some tables declare 4-byte rows and then hold something else.</summary>
    internal ReadOnlyMemory<byte> Bytes => _rows;

    /// <summary>The same rows with another size: GuestParamData declares a wrong one, and the game uses its own.</summary>
    internal TblTable Cut(int rowSize) => new(_rows, rowSize);

    public ReadOnlySpan<byte> Row(int index)
    {
        if ((uint)index >= (uint)RowCount) throw new ArgumentOutOfRangeException(nameof(index));
        return _rows.Span.Slice(index * RowSize, RowSize);
    }
}

/// <summary>
/// A .tbb file: a TBCR container of TBL1 subtables. TBCR: magic, u32 base, u32 number, u32[] offsets relative to the base. TBL1: magic, u32 data bytes, u32 bytes
/// per row, u32 header size (16), rows.
/// </summary>
public sealed class TbcrFile
{
    public IReadOnlyList<TblTable> Tables { get; }

    private TbcrFile(List<TblTable> tables) => Tables = tables;

    public static bool IsTbcr(ReadOnlySpan<byte> data) => data.StartsWith("TBCR"u8);

    public static TbcrFile Parse(ReadOnlyMemory<byte> data)
    {
        var span = data.Span;
        if (!IsTbcr(span)) throw new InvalidDataException("Not a TBCR file.");
        uint sections = U32(span, 4), count = U32(span, 8);
        if (count > 4096) throw new InvalidDataException($"TBCR with {count} subtables: too many to be real.");

        var tables = new List<TblTable>((int)count);
        for (int i = 0; i < count; i++)
        {
            long at = (long)sections + U32(span, 12 + i * 4);
            if (at + 16 > span.Length) throw new InvalidDataException($"Subtable {i} outside the file.");
            var head = span[(int)at..];
            if (!head.StartsWith("TBL1"u8))
                throw new InvalidDataException($"Subtable {i}: expected TBL1, found \"{Printable(head[..4])}\".");
            uint bytes = U32(head, 4), row = U32(head, 8), rowsAt = U32(head, 12);
            if (at + rowsAt + bytes > span.Length) throw new InvalidDataException($"Subtable {i}: the rows run past the end of the file.");
            if (row > int.MaxValue) throw new InvalidDataException($"Subtable {i}: absurd row size.");
            tables.Add(new TblTable(data.Slice((int)(at + rowsAt), (int)bytes), (int)row));
        }
        return new TbcrFile(tables);
    }

    private static uint U32(ReadOnlySpan<byte> s, int at)
    {
        if (at < 0 || at + 4 > s.Length) throw new InvalidDataException("Truncated file.");
        return BinaryPrimitives.ReadUInt32LittleEndian(s[at..]);
    }

    private static string Printable(ReadOnlySpan<byte> s)
    {
        var text = new StringBuilder();
        foreach (byte b in s) text.Append(b is >= 32 and < 127 ? (char)b : '.');
        return text.ToString();
    }
}
