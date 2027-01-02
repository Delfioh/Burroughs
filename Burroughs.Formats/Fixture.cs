using System;
using System.Collections.Generic;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>
/// Something placed on a map for a part of the story (map/all/MapObjTable.tbb, table 2, 16 bytes; read by 0x0024AF28 and placed by 0x0027CFxx): which model
/// (map/unit/uNNN), where, turned how, and between which flags it exists. The barrier of a Domain is one of these.
/// </summary>
public sealed record Fixture(int Map, int Part, int Unit, Vector3 At, float Facing, int After, int Until)
{
    public string Model => $"u{Unit:000}";

    public static IEnumerable<Fixture> ReadAll(TbcrFile table)
    {
        var rows = table.Tables[2];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i).ToArray();
            if (r[0] == 0xFF || Doorway.Short(r, 2) <= 0) continue;
            yield return new Fixture(r[0], r[1], Doorway.Short(r, 2), Doorway.Vector(r, 4), Doorway.Short(r, 10), Doorway.Short(r, 12), Doorway.Short(r, 14));
        }
    }

    /// <summary>The wall around it (0x0027AF3C): base and height; null if it can be walked through.</summary>
    public (Vector3[] Foot, float Height)? Wall => Unit switch
    {
        10 => Around(1000, 300, 15),
        11 or 16 => Around(500, 300, 15),
        12 => Around(600, 350, 160),
        20 => Around(600, 600, 80),
        21 => Around(600, 600, 60),
        23 => Around(1100, 600, 60),
        _ => null,
    };

    private (Vector3[], float) Around(float width, float height, float depth) => Box(At, Facing, width, height, depth);

    /// <summary>The base starts from the front side, as in the game's memory: at a corner, the one that pushes first decides where Flynn ends up.</summary>
    public static (Vector3[] Foot, float Height) Box(Vector3 at, float facing, float width, float height, float depth)
    {
        var (sin, cos) = MathF.SinCos(facing * MathF.PI / 180);
        Vector3 front = new Vector3(sin, 0, cos) * (depth / 2), side = new Vector3(cos, 0, -sin) * (width / 2);
        return (new[] { at - side + front, at + side + front, at + side - front, at - side - front }, height);
    }

    public bool Holds(Func<int, bool> flag) => (After == 0 || flag(After)) && (Until == 0 || !flag(Until));
}
