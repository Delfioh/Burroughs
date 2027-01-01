using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Burroughs.Events;

/// <summary>How many arguments each native command takes: a table in the program (0x00406038), function and number, 8 bytes per entry.</summary>
public static class CommandTable
{
    private const int LoadedAt = 0x00100000, At = 0x00406038, Count = 642;

    /// <summary>Empty slots are left out. Empty if the program is not the one we know.</summary>
    public static IReadOnlyDictionary<int, int> Read(ReadOnlySpan<byte> program)
    {
        var all = new SortedDictionary<int, int>();
        int from = At - LoadedAt;
        if (program.Length < from + Count * 8) return all;
        for (int i = 0; i < Count; i++)
        {
            uint function = BinaryPrimitives.ReadUInt32LittleEndian(program[(from + i * 8)..]);
            int takes = BinaryPrimitives.ReadInt32LittleEndian(program[(from + i * 8 + 4)..]);
            if (function == 0) continue;
            // An out-of-range number means the table is somewhere else: better nothing than wrong commands.
            if (function < LoadedAt || function >= LoadedAt + program.Length || function % 4 != 0 || takes is < 0 or > 27) { all.Clear(); return all; }
            all[i] = takes;
        }
        return all;
    }

    public static void Save(IReadOnlyDictionary<int, int> table, TextWriter to)
    {
        foreach (var (command, takes) in table) to.WriteLine($"{command:X3} {takes}");
    }

    public static IReadOnlyDictionary<int, int> Load(TextReader from)
    {
        var all = new Dictionary<int, int>();
        while (from.ReadLine() is { } line)
            if (line.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: 2 } two) all[Convert.ToInt32(two[0], 16)] = int.Parse(two[1]);
        return all;
    }
}
