using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace Burroughs.Formats;

/// <summary>
/// Someone standing on a map (map/all/MapNpcTable.tbb, table 0, 52 bytes). The same person can have several rows: flags decide.
/// </summary>
/// <param name="After">The flag that makes them appear; 0 none.</param>
/// <param name="Until">The one that makes them disappear.</param>
/// <param name="Script">The procedure run when talked to; "0" if they do not answer.</param>
/// <param name="Model">character/npc/npc_NN.bam</param>
/// <param name="Route">The path that they walk; none if they stand still.</param>
public sealed record MapPerson(int Map, int Part, int After, int Until, string Script, Vector3 At, float Facing, int Model, int? Route = null)
{
    /// <summary>Whether they have something to say.</summary>
    public bool Talks => Script is not ("" or "0");


    public bool Here(Func<int, bool> flag) => (After <= 0 || flag(After)) && (Until <= 0 || !flag(Until));

    public static IEnumerable<MapPerson> ReadAll(TbcrFile table)
    {
        var rows = table.Tables[0];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i).ToArray();
            int Short(int at) => BinaryPrimitives.ReadInt16LittleEndian(r.AsSpan(at));
            if (Short(0) <= 0) continue;
            int end = Array.IndexOf(r, (byte)0, 8);
            yield return new MapPerson(Short(0), r[2], Short(4), Short(6), Encoding.ASCII.GetString(r, 8, Math.Max(0, end - 8)),
                new Vector3(Short(42), Short(44), Short(46)), Short(48), r[51], Short(40) == 1 ? r[50] : null);
        }
    }

    /// <summary>
    /// The paths of a zone (table 1, 12 bytes): a row with map, zone and number, then the points, up to 999998 (0x001E3408). Walkers carry the number in the order
    /// of reading, not the written one (0x0021E070).
    /// </summary>
    public static IEnumerable<Vector3[]> Routes(TbcrFile table, int map, int part)
    {
        const int Ends = 999998, Over = 999999;
        var rows = table.Tables[1];
        int At(int row, int column) => BinaryPrimitives.ReadInt32LittleEndian(rows.Row(row)[(column * 4)..]);
        for (int i = 0; i < rows.RowCount; i++)
        {
            if (At(i, 0) == Over) yield break;
            bool ours = At(i, 0) == map && At(i, 1) == part;
            var points = new List<Vector3>();
            for (i++; i < rows.RowCount && At(i, 0) != Ends; i++) points.Add(new Vector3(At(i, 0), At(i, 1), At(i, 2)));
            if (ours) yield return points.ToArray();
        }
    }
}
