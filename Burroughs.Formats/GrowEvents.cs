using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>Ciò che succede ai demoni che crescono (battle/GrowEventTable.tbb): di quanto cambia di valore un'abilità che muta, e i doni.</summary>
/// <param name="Shifts">Per il valore dell'abilità, cinque percentuali: due in meno, uno in meno, uguale, uno in più, due in più.</param>
/// <param name="Gifts">Per numero di fila, dodici oggetti comuni e poi dodici rari.</param>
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
