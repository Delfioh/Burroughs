using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;

namespace Burroughs.Formats;

/// <summary>
/// A barrier (map/all/ms_kekai_Table.tbb, table 0, 36 bytes): the passage that shows it, between which flags it exists, which Domain it leads to, and the script
/// that starts at the end, in front of its master.
/// </summary>
/// <param name="Area">Map and zone of EncountData for the encounters inside: for Domain 1 it is (24, 6), measured in the original.</param>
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
