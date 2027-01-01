using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace Burroughs.Formats;

/// <summary>Qualcuno in piedi su una mappa (map/all/MapNpcTable.tbb, tabella 0, 52 byte). La stessa persona può avere più righe: valgono le bandiere.</summary>
/// <param name="After">La bandiera che lo fa comparire; 0 nessuna.</param>
/// <param name="Until">Quella che lo fa sparire.</param>
/// <param name="Script">La procedura di chi gli parla; "0" se non risponde.</param>
/// <param name="Model">character/npc/npc_NN.bam</param>
/// <param name="Route">La strada che percorre; niente se sta fermo.</param>
public sealed record MapPerson(int Map, int Part, int After, int Until, string Script, Vector3 At, float Facing, int Model, int? Route = null)
{
    /// <summary>Se ha qualcosa da dire.</summary>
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
    /// Le strade di una zona (tabella 1, 12 byte): una riga con mappa, zona e numero, poi i punti, fino a 999998 (0x001E3408). Chi cammina porta il numero con cui
    /// sono state lette, non quello scritto (0x0021E070).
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
