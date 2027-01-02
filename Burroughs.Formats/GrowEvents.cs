using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// What happens to demons as they grow (battle/GrowEventTable.tbb): how much a mutating skill changes in worth, and the gifts.
/// </summary>
/// <param name="Shifts">For the skill's worth, five percentages: two less, one less, same, one more, two more.</param>
/// <param name="Gifts">By row number, twelve common items and then twelve rare ones.</param>
public sealed record GrowEvents(IReadOnlyDictionary<int, int[]> Shifts, IReadOnlyDictionary<int, int[]> Gifts)
{
    public const int Kinds = 12;

    public static GrowEvents Read(TbcrFile file)
    {
        var (shifts, gifts) = (file.Tables[0], file.Tables[1]);
        return new(Enumerable.Range(0, shifts.RowCount).Select(i => shifts.Row(i).ToArray()).ToDictionary(r => (int)r[0], r => r.Skip(1).Take(5).Select(b => (int)b).ToArray()),
            Enumerable.Range(0, gifts.RowCount).Select(i => gifts.Row(i).ToArray()).ToDictionary(r => (int)GameTables.U16(r, 0), r => Enumerable.Range(0, Kinds * 2).Select(k => (int)GameTables.U16(r, 2 + k * 2)).ToArray()));
    }
}
