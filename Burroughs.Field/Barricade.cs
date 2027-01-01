using System;
using System.Collections.Generic;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>
/// Un mucchio di roba che chiude la strada finché non lo si abbatte con la spada (map/all/MapObjTable.tbb, tabella 1, 12 byte; lo posa 0x002D3A74, modello map/unit/u005).
/// Abbattuto, non torna più: il gioco si segna la riga nel salvataggio (0x002DF7B0). Da dietro la spada non lo tocca: quasi tutti aprono una scorciatoia.
/// </summary>
public sealed record Barricade(int Row, int Map, int Part, Vector3 At, float Facing)
{
    public const string Model = "u005";
    /// <summary>Dal colpo: la terra trema al secondo passo, il muro cade al quarantesimo, la figura sparisce al sessantesimo (0x001A8D68).</summary>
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

    /// <summary>Se quel colpo la prende: a meno di tre metri, entro settanta gradi, e dal davanti (0x001A8C64).</summary>
    public bool Falls(Blade cut)
    {
        static float Toward(Vector3 from, Vector3 to) => Turn.Whole(MathF.Atan2(to.X - from.X, to.Z - from.Z) * Turn.Degrees);
        return Before(cut.At) && Vector3.Distance(cut.At, At) < 300 && MathF.Abs(Turn.Between(Turn.Whole(cut.Facing), Toward(cut.At, At))) < 70;
    }

    /// <summary>Se si è dal lato da cui si può abbattere.</summary>
    public bool Before(Vector3 at) => Vector3.Dot(at - At, Turn.Forward(Facing)) > 0;
}
