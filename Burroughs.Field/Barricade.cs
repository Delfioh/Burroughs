using System;
using System.Collections.Generic;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>
/// A pile of junk that blocks the way until you knock it down with the sword (map/all/MapObjTable.tbb, table 1, 12 bytes; placed by 0x002D3A74, model map/unit/u005).
/// Once knocked down it does not come back: the game records the row in the save (0x002DF7B0). The sword does not affect it from behind: almost all of them open a shortcut.
/// </summary>
public sealed record Barricade(int Row, int Map, int Part, Vector3 At, float Facing)
{
    public const string Model = "u005";
    /// <summary>From the hit: the ground shakes at the second step, the wall falls at the fortieth, the figure disappears at the sixtieth (0x001A8D68).</summary>
    public const int Shakes = 2, Opens = 40, Gone = 60;

    public (Vector3[] Foot, float Height) Wall => Fixture.Box(At, Facing, 500, 300, 200); // 0x002D2E50

    public static IEnumerable<Barricade> ReadAll(TbcrFile things)
    {
        var rows = things.Tables[1];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i).ToArray();
            int Short(int at) => BitConverter.ToInt16(r, at);
            if (Short(0) != -1) yield return new Barricade(i, Short(0), Short(2), new(Short(4), Short(6), Short(8)), Short(10));
        }
    }

    /// <summary>Whether that hit gets it: less than three meters away, within seventy degrees, and from the front (0x001A8C64).</summary>
    public bool Falls(Blade cut)
    {
        static float Toward(Vector3 from, Vector3 to) => Turn.Whole(MathF.Atan2(to.X - from.X, to.Z - from.Z) * Turn.Degrees);
        return Before(cut.At) && Vector3.Distance(cut.At, At) < 300 && MathF.Abs(Turn.Between(Turn.Whole(cut.Facing), Toward(cut.At, At))) < 70;
    }

    /// <summary>Whether you are on the side from which it can be knocked down.</summary>
    public bool Before(Vector3 at) => Vector3.Dot(at - At, Turn.Forward(Facing)) > 0;
}
