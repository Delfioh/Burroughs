using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;

namespace Burroughs.Formats;

/// <summary>
/// Una barriera (map/all/ms_kekai_Table.tbb, tabella 0, 36 byte): il passaggio che la mostra, fra quali bandiere c'è, in quale
/// Dominio porta, e lo script che parte in fondo, davanti al padrone di casa.
/// </summary>
/// <param name="Area">Mappa e zona di EncountData da cui vengono gli incontri là dentro: per il Dominio 1 è la (24, 6), misurata in Pocky.</param>
public sealed record Barrier(uint Door, int After, int Until, int Maze, string Script, (int Map, int Part) Area = default)
{
    public static IEnumerable<Barrier> ReadAll(TbcrFile table)
    {
        var rows = table.Tables[0];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i);
            uint door = BinaryPrimitives.ReadUInt32LittleEndian(r);
            if (door is 0 or uint.MaxValue) continue;
            int end = r[20..].IndexOf((byte)0);
            yield return new Barrier(door, BinaryPrimitives.ReadInt16LittleEndian(r[4..]), BinaryPrimitives.ReadInt16LittleEndian(r[6..]),
                BinaryPrimitives.ReadInt16LittleEndian(r[8..]), Encoding.ASCII.GetString(end < 0 ? r[20..] : r.Slice(20, end)),
                (BinaryPrimitives.ReadInt16LittleEndian(r[12..]), BinaryPrimitives.ReadInt16LittleEndian(r[14..])));
        }
    }

    public bool Holds(Func<int, bool> flag) => (After == 0 || flag(After)) && (Until == 0 || !flag(Until));
}
