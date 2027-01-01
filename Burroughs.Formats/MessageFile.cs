using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Burroughs.Formats;

/// <summary>
/// I testi del gioco (.mbm, MSG2). Solo l'alfabeto latino a larghezza doppia, che è quello della versione USA: il resto
/// diventa "?". I codici F8 diventano a capo, oppure ciò che risponde <c>fill</c> al codice e al suo primo argomento.
/// </summary>
public static class MessageFile
{
    /// <summary>Il nome di chi parla: dopo il codice, fino a uno zero. Non fa parte del testo.</summary>
    private const int Speaker = 0x12;

    public static Dictionary<int, string> Parse(ReadOnlySpan<byte> d, Func<int, int, string>? fill = null)
    {
        if (d.Length < 0x20 || !d[4..].StartsWith("MSG2"u8)) throw new InvalidDataException("Not a text file.");
        var all = new Dictionary<int, string>();
        foreach (var (id, from, size) in Rows(d)) all[id] = Read(d.Slice(from, size), fill);
        return all;
    }

    /// <summary>
    /// Le righe piene. Il numero in testa al file conta solo quelle: la tabella invece ha una riga per ogni numero, anche vuota, e
    /// finisce dove comincia il primo testo. e005 ha undici testi, l'ultimo è il numero 100.
    /// </summary>
    internal static List<(int Id, int From, int Size)> Rows(ReadOnlySpan<byte> d)
    {
        int count = I32(d, 0x10), at = I32(d, 0x14), end = d.Length;
        if (count < 0 || at < 0 || at + (long)count * 16 > d.Length) throw new InvalidDataException("Truncated text file.");
        var rows = new List<(int, int, int)>();
        for (int i = 0; i < count || at + (i + 1) * 16 <= end; i++)
        {
            int id = I32(d, at + i * 16), size = I32(d, at + i * 16 + 4), from = I32(d, at + i * 16 + 8);
            if (size <= 0) continue;
            if (from < 0 || from + (long)size > d.Length) throw new InvalidDataException($"Text {id} runs past the end of the file.");
            if (from >= at) end = Math.Min(end, from);
            rows.Add((id, from, size));
        }
        return rows;
    }

    private static string Read(ReadOnlySpan<byte> b, Func<int, int, string>? fill)
    {
        var text = new StringBuilder();
        for (int i = 0; i + 1 < b.Length;)
        {
            if (b[i] == 0xFF && b[i + 1] == 0xFF) break;
            if (b[i] == 0xF8)
            {
                if (b[i + 1] == Speaker) { for (i += 2; i + 1 < b.Length && (b[i] != 0 || b[i + 1] != 0); i += 2) { } i += 2; continue; }
                int code = b[i + 1], arguments = Arguments(code);
                int first = i + 4 <= b.Length ? BinaryPrimitives.ReadUInt16LittleEndian(b[(i + 2)..]) : 0;
                if (code == 1) text.Append('\n');
                else if (code != 2 && fill != null) text.Append(fill(code, first));
                i += 2 + arguments * 2;
                continue;
            }
            if (b[i] == 0) { i++; continue; }
            if (b[i] is >= 0x81 and <= 0x9F or >= 0xE0 and <= 0xEF) { text.Append(Half(b[i] << 8 | b[i + 1])); i += 2; }
            else text.Append((char)b[i++]);
        }
        return text.ToString().TrimEnd('\n');
    }

    /// <summary>Quanti numeri da 2 byte seguono un codice F8.</summary>
    internal static int Arguments(int code) => code switch { 1 or 2 => 0, 0x7B or 0x13 => 4, 0x14 or 0x7C => 2, _ => 1 };

    /// <summary>Un testo senza codici, a larghezza semplice o doppia.</summary>
    internal static string Plain(ReadOnlySpan<byte> b)
    {
        var text = new StringBuilder();
        for (int i = 0; i < b.Length; i++)
        {
            if ((b[i] is >= 0x81 and <= 0x9F or >= 0xE0 and <= 0xEF) && i + 1 < b.Length) text.Append(Half(b[i] << 8 | b[++i]));
            else text.Append((char)b[i]);
        }
        return text.ToString();
    }

    /// <summary>Una lettera o una cifra a larghezza doppia.</summary>
    internal static int Double(char c) => c switch { >= 'a' and <= 'z' => 0x8281 + c - 'a', >= 'A' and <= 'Z' => 0x8260 + c - 'A', >= '0' and <= '9' => 0x824F + c - '0', _ => 0x8140 };

    /// <summary>
    /// Il gioco fa il contrario: porta anche le lettere strette a larghezza piena (0x002BD1B0, tabella a 0x004095AC) e disegna quel codice. Nei caratteri da 14 e da 16 i due disegni sono
    /// uguali (confrontati punto per punto), tranne barre, tilde e sottolineato. Ciò che qui non ha una lettera stretta resta col suo codice, che è lo stesso con cui il carattere è numerato.
    /// </summary>
    private static char Half(int code) => code switch
    {
        >= 0x824F and <= 0x8258 => (char)('0' + code - 0x824F),
        >= 0x8260 and <= 0x8279 => (char)('A' + code - 0x8260),
        >= 0x8281 and <= 0x829A => (char)('a' + code - 0x8281),
        0x8140 => ' ', 0x8143 => ',', 0x8144 => '.', 0x8146 => ':', 0x8147 => ';', 0x8148 => '?', 0x8149 => '!',
        0x8165 or 0x8166 => '\'', 0x8167 or 0x8168 => '"', 0x8169 => '(', 0x816A => ')', 0x817B => '+', 0x817C or 0x815D => '-',
        0x815E => '/', 0x8193 => '%', 0x8195 => '&', 0x8181 => '=', 0x817E => 'x',
        0x816D => '[', 0x816E => ']', 0x8171 or 0x8183 => '<', 0x8172 or 0x8184 => '>', 0x8160 => '〜', 0x8163 => '…',
        0x8196 => '*', 0x8194 => '#', 0x8190 => '$', 0x8197 => '@', 0x814F => '^', 0x816F => '{', 0x8170 => '}', _ => (char)code,
    };

    private static int I32(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadInt32LittleEndian(s[at..]);
}
