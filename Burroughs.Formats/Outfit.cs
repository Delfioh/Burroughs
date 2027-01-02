using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// Which pieces the protagonist is made of: helmet, body and legs each state their model (0x00343F24). Helmets and legs sometimes have a second version, for the
/// body pieces that the first would go through: the lists are in the program (0x0023D04C).
/// </summary>
public sealed class Outfit
{
    private const uint LoadedAt = 0x00100000, HeadsAt = 0x0044D35C, LegsAt = 0x0044D410;
    private const int Heads = 15, LegRows = 62;

    /// <summary>For each helmet or pair of legs with two versions, the body pieces with which it wants the second.</summary>
    private readonly Dictionary<(GearKind, int), int[]> _second = new();

    /// <summary>The pieces in order: head, body, legs. File names in romfs/player, without extension.</summary>
    public string[] Pieces(Gear head, Gear body, Gear legs) =>
        new[] { $"{Stem(head)}hd{Version(head, body)}", $"{Stem(body)}bd0", $"{Stem(legs)}lg{Version(legs, body)}" };

    private static string Stem(Gear g) => $"pl{g.Look / 1000:00}_{g.Look % 1000:000}";

    private int Version(Gear piece, Gear body) => _second.TryGetValue((piece.Kind, piece.Look), out var with) && with.Contains(body.Look) ? 1 : 0;

    /// <returns>The lists, or null if there is something else at those addresses (a version of the game other than USA 1.0).</returns>
    public static Outfit? Read(ReadOnlySpan<byte> code)
    {
        var to = new Outfit();
        return to.Take(code, GearKind.Head, HeadsAt, Heads) && to.Take(code, GearKind.Legs, LegsAt, LegRows) ? to : null;
    }

    private bool Take(ReadOnlySpan<byte> code, GearKind kind, uint at, int rows)
    {
        for (int i = 0; i < rows; i++)
        {
            int row = (int)(at - LoadedAt) + i * 12;
            if (row + 12 > code.Length) return false;
            uint list = BinaryPrimitives.ReadUInt32LittleEndian(code[(row + 4)..]);
            int count = BinaryPrimitives.ReadInt32LittleEndian(code[(row + 8)..]);
            if (count is < 0 or > 200 || count > 0 && (list < LoadedAt || list - LoadedAt + count * 2 > code.Length)) return false;
            var with = new int[count];
            for (int k = 0; k < count; k++) with[k] = BinaryPrimitives.ReadUInt16LittleEndian(code[((int)(list - LoadedAt) + k * 2)..]);
            _second.TryAdd((kind, BinaryPrimitives.ReadUInt16LittleEndian(code[row..])), with); // the game stops at the first row that it finds
        }
        return true;
    }

    public void Save(TextWriter to)
    {
        foreach (var ((kind, look), with) in _second) to.WriteLine($"{(kind == GearKind.Head ? "elmo" : "gambe")} {look} {string.Join(' ', with)}");
    }

    public static Outfit Load(TextReader from)
    {
        var to = new Outfit();
        while (from.ReadLine() is { } line)
        {
            var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length < 2) continue;
            var v = words.Skip(1).Select(w => int.Parse(w, CultureInfo.InvariantCulture)).ToArray();
            to._second[(words[0] == "elmo" ? GearKind.Head : GearKind.Legs, v[0])] = v[1..];
        }
        return to;
    }
}
