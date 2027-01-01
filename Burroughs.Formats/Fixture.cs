using System;
using System.Collections.Generic;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>
/// Una cosa posata su una mappa finché dura un pezzo di storia (map/all/MapObjTable.tbb, tabella 2, 16 byte; la legge 0x0024AF28 e la
/// posa 0x0027CFxx): quale modello (map/unit/uNNN), dove, voltata come, e fra quali bandiere c'è. La barriera del Dominio è una di queste.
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

    /// <summary>Il muro che le sta attorno (0x0027AF3C): base e altezza; null se ci si passa.</summary>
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

    /// <summary>La base comincia dal lato davanti, come nella memoria del gioco: allo spigolo chi spinge per primo decide dove si finisce.</summary>
    public static (Vector3[] Foot, float Height) Box(Vector3 at, float facing, float width, float height, float depth)
    {
        var (sin, cos) = MathF.SinCos(facing * MathF.PI / 180);
        Vector3 front = new Vector3(sin, 0, cos) * (depth / 2), side = new Vector3(cos, 0, -sin) * (width / 2);
        return (new[] { at - side + front, at + side + front, at + side - front, at - side - front }, height);
    }

    public bool Holds(Func<int, bool> flag) => (After == 0 || flag(After)) && (Until == 0 || !flag(Until));
}
