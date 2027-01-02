using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// Who must be brought home safe during a quest: a person, a thing, a lit candle. It is a demon like the others with these rules on top (third part of
/// SubQuestData.tbb, 16 bytes per row; 0x0022A0C4). If it falls, the battle ends and the quest fails.
/// </summary>
/// <param name="Hidden">Enemies do not target it (0x003C8608).</param>
/// <param name="Still">It does not act (0x00245DE4).</param>
/// <param name="Shields">Flynn gets no ailments while it is there (0x0023DE18).</param>
/// <param name="Shares">How much of the damage that Flynn takes it feels too, in hundredths (0x003CE230).</param>
/// <param name="Burns">HP that it loses by itself, every <paramref name="Every"/> turns (0x003CBCB0). Zero if none.</param>
public sealed record Escort(int Demon, bool Hidden, bool Still, bool Shields, int Shares, int Burns, int Every)
{
    /// <summary>
    /// What is shown when it cannot move, when it is hurt with Flynn and when it burns down: numbers of event/quest/SubQuestGuest.mbm (0x003C8A78, +8, 0x003C8AA8).
    /// </summary>
    public (int Idle, int Hurt, int Burns) Says { get; init; }

    private const int Size = 16;

    public static Dictionary<int, Escort> ReadAll(TbcrFile file)
    {
        if (file.Tables.Count < 3) return new();
        // The table declares 8 bytes per row: the game reads them in pairs.
        var table = file.Tables[2];
        byte[] all = Enumerable.Range(0, table.RowCount).SelectMany(i => table.Row(i).ToArray()).ToArray();
        int U16(int at) => BitConverter.ToUInt16(all, at);
        return Enumerable.Range(0, all.Length / Size).Select(i => i * Size)
            .Select(at => new Escort(U16(at), all[at + 2] != 0, all[at + 3] != 0, (U16(at + 4) & 1) != 0, U16(at + 6), U16(at + 10), U16(at + 14)) { Says = (U16(at + 4) >> 1, U16(at + 8), U16(at + 12)) })
            .Where(e => e.Demon != 0).GroupBy(e => e.Demon).ToDictionary(g => g.Key, g => g.First());
    }
}
