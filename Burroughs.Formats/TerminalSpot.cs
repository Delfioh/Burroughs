using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Burroughs.Formats;

/// <summary>
/// A terminal: a 36-byte row of a table inside the program (0x00432CF8).
/// </summary>
/// <param name="Number">Its place in the table: the number carried by points of kind 8 on maps; zero is Mikado's.</param>
/// <param name="Map">The map that it is on; beyond 200 it is a screen of the city.</param>
/// <param name="World">Travel is only between terminals of the same world: 0 Mikado and Tokyo, 1 and 2 the other two Tokyos (0x002FBFCC).</param>
/// <param name="Other">It uses the second of the two models.</param>
/// <param name="Greeting">Which procedure of tmnl_scr.bf greets those who arrive.</param>
public sealed record TerminalSpot(int Number, int Map, int Part, int Spot, int World, bool Other, string Name, int Greeting)
{
    public const int Many = 20;
    /// <summary>Naraku's, which the player gives a name to (e064_01).</summary>
    public const int Named = 1;
    private const int At = 0x432CF8 - 0x100000, Size = 36, Towns = 200;

    /// <summary>Its row in SortMenuTable, where the help line is (0x001DA288); 0 if the game has none.</summary>
    public int Label => Map switch
    {
        > Towns => 0x3D, >= 1 and <= 8 => 0x33 + Map, 10 => 0x40, 22 => 0x41, 23 => 0x42, 25 => 0x45, 26 => 0x43, 27 => 0x44, 28 => 0x46, >= 31 and <= 34 => 0x28 + Map, _ => 0,
    };

    /// <summary>The screen of the city, if it is there.</summary>
    public int? Town => Map >= Towns ? Map - Towns : null;

    /// <returns>Null if the program is not the expected one (USA 1.0).</returns>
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

    /// <exception cref="FormatException">A row is not as <see cref="Save"/> writes it.</exception>
    public static TerminalSpot[] Load(TextReader from)
    {
        var all = new List<TerminalSpot>();
        while (from.ReadLine() is { } line)
        {
            if (line.Length == 0) continue;
            var c = line.Split(';', 8);
            if (c.Length != 8) throw new FormatException($"Terminals: incomplete row, \"{line}\".");
            var n = c.Take(7).Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            all.Add(new(n[0], n[1], n[2], n[3], n[4], n[5] != 0, c[7], n[6]));
        }
        return all.ToArray();
    }
}
