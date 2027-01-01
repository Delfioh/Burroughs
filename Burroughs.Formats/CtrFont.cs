using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Burroughs.Formats;

/// <param name="X">Dove sta il disegno nel foglio; <paramref name="Left"/> quanto spostarlo, <paramref name="Advance"/> quanto avanzare.</param>
public readonly record struct Glyph(int Sheet, int X, int Y, int Width, int Left, int Advance);

/// <summary>
/// Un carattere del 3DS (.bcfnt) con i fogli a 8 bit di sola opacità, come i "rodin" del gioco. I codici sono Shift-JIS: per
/// l'inglese bastano quelli da 32 a 126.
/// </summary>
public sealed class CtrFont
{
    private const int A8 = 8;

    public int SheetWidth { get; private init; }
    public int SheetHeight { get; private init; }
    /// <summary>Altezza di un disegno e distanza tra le righe.</summary>
    public int GlyphHeight { get; private init; }
    public int LineHeight { get; private init; }
    /// <summary>Un byte di opacità per pixel, un foglio dopo l'altro.</summary>
    public IReadOnlyList<byte[]> Sheets { get; private init; } = Array.Empty<byte[]>();
    public IReadOnlyDictionary<int, Glyph> Glyphs { get; private init; } = new Dictionary<int, Glyph>();

    public static CtrFont Parse(ReadOnlySpan<byte> d)
    {
        if (d.Length < 0x34 || !d.StartsWith("CFNT"u8)) throw new InvalidDataException("Non è un carattere del 3DS.");
        int at = U16(d, 6), line = 0, defaultAdvance = 0;
        int cellWidth = 0, cellHeight = 0, columns = 0, rows = 0, width = 0, height = 0;
        var sheets = new List<byte[]>();
        var widths = new Dictionary<int, (int Left, int Width, int Advance)>();
        var codes = new Dictionary<int, int>();
        while (at + 8 <= d.Length)
        {
            var tag = d.Slice(at, 4);
            int size = I32(d, at + 4);
            if (size < 8 || at + (long)size > d.Length) throw new InvalidDataException("Carattere troncato.");
            var b = d.Slice(at, size);
            if (tag.SequenceEqual("FINF"u8)) { line = b[9]; defaultAdvance = b[0x0E]; }
            else if (tag.SequenceEqual("TGLP"u8))
            {
                (cellWidth, cellHeight) = (b[8], b[9]);
                int sheetSize = I32(b, 0x0C), count = U16(b, 0x10), format = U16(b, 0x12) & 0x7FFF, start = I32(b, 0x1C);
                (columns, rows, width, height) = (U16(b, 0x14), U16(b, 0x16), U16(b, 0x18), U16(b, 0x1A));
                if (format != A8 || width * height != sheetSize || width % 8 != 0 || height % 8 != 0) throw new InvalidDataException($"Fogli di tipo {format} da {width}x{height}: non previsti.");
                for (int i = 0; i < count; i++)
                {
                    long from = start + (long)i * sheetSize;
                    if (start < 0 || from + sheetSize > d.Length) throw new InvalidDataException("Mancano dei fogli.");
                    sheets.Add(Untile(d.Slice((int)from, sheetSize), width, height));
                }
            }
            else if (tag.SequenceEqual("CWDH"u8))
            {
                int first = U16(b, 8), last = U16(b, 10);
                for (int i = first; i <= last && 16 + (i - first) * 3 + 3 <= size; i++)
                    widths[i] = ((sbyte)b[16 + (i - first) * 3], b[17 + (i - first) * 3], b[18 + (i - first) * 3]);
            }
            else if (tag.SequenceEqual("CMAP"u8))
            {
                int first = U16(b, 8), last = U16(b, 10), how = U16(b, 12);
                if (how == 0) for (int c = first; c <= last; c++) codes[c] = U16(b, 0x14) + c - first;
                else if (how == 1) { for (int c = first; c <= last && 0x16 + (c - first) * 2 <= size; c++) if (U16(b, 0x14 + (c - first) * 2) is var g and not 0xFFFF) codes[c] = g; }
                else for (int i = 0; i < U16(b, 0x14) && 0x1A + i * 4 <= size; i++) codes[U16(b, 0x16 + i * 4)] = U16(b, 0x18 + i * 4);
            }
            at += size;
        }
        if (sheets.Count == 0 || columns * rows == 0) throw new InvalidDataException("Il carattere non ha fogli.");
        var glyphs = new Dictionary<int, Glyph>();
        foreach (var (code, index) in codes)
        {
            int sheet = index / (columns * rows), cell = index % (columns * rows);
            if (sheet >= sheets.Count) continue;
            var (left, w, advance) = widths.TryGetValue(index, out var known) ? known : (0, cellWidth, defaultAdvance);
            glyphs[code] = new Glyph(sheet, cell % columns * (cellWidth + 1) + 1, cell / columns * (cellHeight + 1) + 1, Math.Min(w, cellWidth), left, advance);
        }
        return new CtrFont { SheetWidth = width, SheetHeight = height, GlyphHeight = cellHeight, LineHeight = line, Sheets = sheets, Glyphs = glyphs };
    }

    /// <summary>I pixel del 3DS sono a quadretti da 8x8, e dentro ogni quadretto a zig zag.</summary>
    private static byte[] Untile(ReadOnlySpan<byte> from, int width, int height)
    {
        var to = new byte[width * height];
        int at = 0;
        for (int ty = 0; ty < height; ty += 8)
            for (int tx = 0; tx < width; tx += 8)
                for (int i = 0; i < 64; i++)
                {
                    int x = i & 1 | i >> 1 & 2 | i >> 2 & 4, y = i >> 1 & 1 | i >> 2 & 2 | i >> 3 & 4;
                    to[(ty + y) * width + tx + x] = from[at++];
                }
        return to;
    }

    private static int U16(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadUInt16LittleEndian(s[at..]);
    private static int I32(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadInt32LittleEndian(s[at..]);
}
