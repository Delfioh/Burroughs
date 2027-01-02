using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace Burroughs.Formats;

/// <summary>
/// Something that belongs to a place and stays there (map/all/MapObjTable.tbb, table 0, 32 bytes): a figure, a wall around it and, for signs, a text to read. Set
/// up by 0x0021E3C0; the wall is from 0x0027B100, the reader's point from 0x00277E4C.
/// </summary>
/// <param name="Figure">map/obj/obj_NN.bam. From 100 up it is not a figure and the game does not draw it: 102 says where a ladder that is already in the model ends
/// (0x002C8B2C).</param>
/// <param name="Floor">Height of the point from which it is read: usually its own, for figure 6 the row says it.</param>
/// <param name="Script">The map's procedure (msNN_kan_X), or "0".</param>
public sealed record Board(int Row, int Map, int Part, int Figure, Vector3 At, float Facing, float Floor, string Script)
{
    public bool Drawn => Figure < 100;
    public string Model => $"obj_{Figure:00}";

    public static IEnumerable<Board> ReadAll(TbcrFile table)
    {
        var rows = table.Tables[0];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i).ToArray();
            int map = Doorway.Short(r, 0), figure = Doorway.Short(r, 4);
            if (map < 0 || figure <= 0) continue;
            int end = Array.IndexOf(r, (byte)0, 16);
            var at = Doorway.Vector(r, 6);
            yield return new Board(i, map, Doorway.Short(r, 2), figure, at, Doorway.Short(r, 12), figure == 6 ? Doorway.Short(r, 14) : at.Y,
                Encoding.ASCII.GetString(r, 16, (end < 0 ? r.Length : end) - 16));
        }
    }

    private Vector3 Ahead => new(MathF.Sin(Facing * MathF.PI / 180), 0, MathF.Cos(Facing * MathF.PI / 180));

    /// <summary>The four base points of the wall around it, and its height; null if it can be walked through.</summary>
    public (Vector3[] Foot, float Height)? Wall
    {
        get
        {
            (float ahead, float down, float width, float height, float depth)? size = Figure switch
            {
                2 => (20, 400, 80, 350, 50),
                7 or 11 => (-17.5f, 0, 200, 300, 50),
                9 => (-17.5f, 0, 150, 300, 50),
                10 => (20, 550, 80, 500, 50),
                15 or 16 => (0, 0, 50, 50, 50),
                17 => (0, 0, 100, 50, 60),
                _ => null,
            };
            if (size is not { } s) return null;
            var middle = At + Ahead * s.ahead - new Vector3(0, s.down, 0);
            Vector3 front = Ahead * (s.depth / 2), side = new Vector3(Ahead.Z, 0, -Ahead.X) * (s.width / 2);
            return (new[] { middle - side + front, middle + side + front, middle + side - front, middle - side - front }, s.height);
        }
    }

    /// <summary>The point from which it is read, 60 in front; null if there is nothing to read. The number is the game's: 0x1000 plus the row.</summary>
    public Doorway? Point => Figure is 6 or 7 or 9 or 11 && Script is not ("" or "0")
        ? new Doorway(0x1000 + (uint)Row, 0, Map, Part, DoorwayKind.Board, 0, 0, 0, new Vector3(At.X, Floor, At.Z) + Ahead * 60, Facing, 11) { Row = 0x1000 + Row }
        : null;

    public DoorwayRule Rule => new(0x1000 + (uint)Row, 0, 0, Script);
}
