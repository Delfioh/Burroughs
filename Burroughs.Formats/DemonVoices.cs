using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>The demons' cries (battle/devilVoceTable.tbb, 100 bytes per race): file numbers in snd/voice.</summary>
public sealed class DemonVoices
{
    /// <summary>Where each group starts in the row and how many places it has (0x002954CC, 0x004398BC): talks, is hit or upset, complains, laughs.</summary>
    private static readonly (int At, int Count)[] Groups = { (0x04, 8), (0x24, 8), (0x44, 5), (0x58, 3) };
    /// <summary>The cry of whoever starts the battle, and of whoever says goodbye happy.</summary>
    public const int Glad = 3;
    public const int Speaks = 0;

    private readonly Dictionary<int, int[][]> _races = new();

    public static DemonVoices Read(TbcrFile file)
    {
        var all = new DemonVoices();
        var rows = file.Tables[0];
        for (int i = 0; i < rows.RowCount; i++)
        {
            byte[] r = rows.Row(i).ToArray();
            all._races.TryAdd(BinaryPrimitives.ReadUInt16LittleEndian(r), Groups.Select(g =>
                Enumerable.Range(0, g.Count).Select(k => BinaryPrimitives.ReadInt32LittleEndian(r.AsSpan(g.At + k * 4))).ToArray()).ToArray());
        }
        return all;
    }

    public IEnumerable<int> Numbers => _races.Values.SelectMany(g => g).SelectMany(v => v).Where(v => v != 0).Distinct();

    /// <summary>
    /// A random one between the first and the last that exist; 0 if that race is silent.
    /// </summary>
    /// <param name="upTo">A random number from 0 to the given one, included (0x0023EC3C).</param>
    public int Pick(int race, int kind, Func<int, int> upTo)
    {
        if (kind < 0 || kind >= Groups.Length || !_races.TryGetValue(race, out var groups)) return 0;
        int last = Array.FindLastIndex(groups[kind], v => v != 0);
        return last < 0 ? 0 : groups[kind][upTo(last)];
    }
}
