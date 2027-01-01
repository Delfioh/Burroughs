using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Burroughs.Formats;

/// <summary>Un terminale: riga da 36 byte di una tabella che sta dentro il programma (0x00432CF8).</summary>
/// <param name="Number">Il posto nella tabella: è il numero che portano i punti di tipo 8 sulle mappe, e lo zero è quello di Mikado.</param>
/// <param name="Map">La mappa in cui si trova; oltre la 200 è una schermata della città.</param>
/// <param name="World">Si viaggia solo fra terminali dello stesso mondo: 0 Mikado e Tokyo, 1 e 2 le altre due Tokyo (0x002FBFCC).</param>
/// <param name="Other">Usa il secondo dei due modelli.</param>
/// <param name="Greeting">Quale procedura di tmnl_scr.bf saluta chi arriva.</param>
public sealed record TerminalSpot(int Number, int Map, int Part, int Spot, int World, bool Other, string Name, int Greeting)
{
    public const int Many = 20;
    /// <summary>Quello di Naraku, a cui dà il nome chi gioca (e064_01).</summary>
    public const int Named = 1;
    private const int At = 0x432CF8 - 0x100000, Size = 36, Towns = 200;

    /// <summary>La sua riga di SortMenuTable, dove sta la guida (0x001DA288); 0 se il gioco non ne ha una.</summary>
    public int Label => Map switch
    {
        > Towns => 0x3D, >= 1 and <= 8 => 0x33 + Map, 10 => 0x40, 22 => 0x41, 23 => 0x42, 25 => 0x45, 26 => 0x43, 27 => 0x44, 28 => 0x46, >= 31 and <= 34 => 0x28 + Map, _ => 0,
    };

    /// <summary>La schermata della città, se è là.</summary>
    public int? Town => Map >= Towns ? Map - Towns : null;

    /// <returns>Null se il programma non è quello che ci si aspetta (USA 1.0).</returns>
    public static TerminalSpot[]? Read(ReadOnlySpan<byte> code)
    {
        if (code.Length < At + Many * Size) return null;
        var all = new TerminalSpot[Many];
        for (int i = 0; i < Many; i++)
        {
            var r = code.Slice(At + i * Size, Size);
            var name = r[6..0x20];
            int end = name.IndexOf((byte)0), greeting = BinaryPrimitives.ReadInt32LittleEndian(r[0x20..]);
            if (end <= 0 || name[..end].IndexOfAnyExceptInRange((byte)' ', (byte)'~') >= 0 || r[4] > 2 || r[5] > 1 || greeting is < 1 or > Many) return null;
            all[i] = new(i, BinaryPrimitives.ReadInt16LittleEndian(r), r[2], r[3], r[4], r[5] != 0, Encoding.ASCII.GetString(name[..end]), greeting);
        }
        return all;
    }

    public static void Save(TextWriter to, IEnumerable<TerminalSpot> all)
    {
        foreach (var t in all) to.WriteLine(string.Join(';', new[] { t.Number, t.Map, t.Part, t.Spot, t.World, t.Other ? 1 : 0, t.Greeting }.Select(n => n.ToString(CultureInfo.InvariantCulture)).Append(t.Name)));
    }

    /// <exception cref="FormatException">Una riga non è come la scrive <see cref="Save"/>.</exception>
    public static TerminalSpot[] Load(TextReader from)
    {
        var all = new List<TerminalSpot>();
        while (from.ReadLine() is { } line)
        {
            if (line.Length == 0) continue;
            var c = line.Split(';', 8);
            if (c.Length != 8) throw new FormatException($"Terminali: riga incompleta, \"{line}\".");
            var n = c.Take(7).Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            all.Add(new(n[0], n[1], n[2], n[3], n[4], n[5] != 0, c[7], n[6]));
        }
        return all.ToArray();
    }
}
