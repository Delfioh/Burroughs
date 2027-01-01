using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Burroughs.Events;

/// <summary>Quanti argomenti toglie ogni comando nativo: una tabella nel programma (0x00406038), funzione e numero, 8 byte a voce.</summary>
public static class CommandTable
{
    private const int LoadedAt = 0x00100000, At = 0x00406038, Count = 642;

    /// <summary>I posti vuoti restano fuori. Vuoto se il programma non è quello che conosciamo.</summary>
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
            // Un numero fuori misura vuol dire che la tabella sta altrove: meglio niente che comandi sbagliati.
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
