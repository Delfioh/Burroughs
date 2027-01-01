using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Burroughs.Formats;

/// <summary>Una sottotabella TBL1: righe tutte della stessa misura.</summary>
public sealed class TblTable
{
    private readonly ReadOnlyMemory<byte> _rows;

    public int RowSize { get; }
    public int RowCount { get; }
    /// <summary>Byte in coda che non bastano per una riga intera (in un file sano è 0).</summary>
    public int Leftover { get; }

    internal TblTable(ReadOnlyMemory<byte> rows, int rowSize)
    {
        _rows = rows;
        RowSize = rowSize;
        RowCount = rowSize > 0 ? rows.Length / rowSize : 0;
        Leftover = rowSize > 0 ? rows.Length % rowSize : rows.Length;
    }

    /// <summary>Le righe di fila: certe tabelle ne dichiarano di 4 byte e poi ci mettono altro.</summary>
    internal ReadOnlyMemory<byte> Bytes => _rows;

    /// <summary>Le stesse righe con un'altra misura: GuestParamData ne dichiara una sbagliata, e il gioco usa la sua.</summary>
    internal TblTable Cut(int rowSize) => new(_rows, rowSize);

    public ReadOnlySpan<byte> Row(int index)
    {
        if ((uint)index >= (uint)RowCount) throw new ArgumentOutOfRangeException(nameof(index));
        return _rows.Span.Slice(index * RowSize, RowSize);
    }
}

/// <summary>
/// Un file .tbb: contenitore TBCR di sottotabelle TBL1.
/// TBCR: magic, u32 base, u32 numero, u32[] offset relativi alla base.
/// TBL1: magic, u32 byte di dati, u32 byte per riga, u32 misura dell'intestazione (16), righe.
/// </summary>
public sealed class TbcrFile
{
    public IReadOnlyList<TblTable> Tables { get; }

    private TbcrFile(List<TblTable> tables) => Tables = tables;

    public static bool IsTbcr(ReadOnlySpan<byte> data) => data.StartsWith("TBCR"u8);

    public static TbcrFile Parse(ReadOnlyMemory<byte> data)
    {
        var span = data.Span;
        if (!IsTbcr(span)) throw new InvalidDataException("Non è un file TBCR.");
        uint sections = U32(span, 4), count = U32(span, 8);
        if (count > 4096) throw new InvalidDataException($"TBCR con {count} sottotabelle: troppe per essere vero.");

        var tables = new List<TblTable>((int)count);
        for (int i = 0; i < count; i++)
        {
            long at = (long)sections + U32(span, 12 + i * 4);
            if (at + 16 > span.Length) throw new InvalidDataException($"Sottotabella {i} fuori dal file.");
            var head = span[(int)at..];
            if (!head.StartsWith("TBL1"u8))
                throw new InvalidDataException($"Sottotabella {i}: attesa TBL1, trovato \"{Printable(head[..4])}\".");
            uint bytes = U32(head, 4), row = U32(head, 8), rowsAt = U32(head, 12);
            if (at + rowsAt + bytes > span.Length) throw new InvalidDataException($"Sottotabella {i}: le righe escono dal file.");
            if (row > int.MaxValue) throw new InvalidDataException($"Sottotabella {i}: misura della riga assurda.");
            tables.Add(new TblTable(data.Slice((int)(at + rowsAt), (int)bytes), (int)row));
        }
        return new TbcrFile(tables);
    }

    private static uint U32(ReadOnlySpan<byte> s, int at)
    {
        if (at < 0 || at + 4 > s.Length) throw new InvalidDataException("File troncato.");
        return BinaryPrimitives.ReadUInt32LittleEndian(s[at..]);
    }

    private static string Printable(ReadOnlySpan<byte> s)
    {
        var text = new StringBuilder();
        foreach (byte b in s) text.Append(b is >= 32 and < 127 ? (char)b : '.');
        return text.ToString();
    }
}
