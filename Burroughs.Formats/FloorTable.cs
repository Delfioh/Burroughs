using System;
using System.Collections.Generic;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>
/// Un pezzo di pavimento diverso dal resto della zona (map/all/MapYukaTable.tbb, tabella 3, 20 byte): un rettangolo che va da <paramref name="At"/> verso destra e
/// verso il fondo, girato attorno a quell'angolo.
/// </summary>
/// <param name="Kind">0 e 2 contano a qualunque altezza, 1 e 3 solo standoci sopra. A parità di posto vince il 3, poi il 2, l'1 e lo 0 (0x002DF714).</param>
/// <param name="Turn">I giri attorno ai tre assi.</param>
public sealed record FloorPatch(int Kind, int Material, Vector3 At, float Wide, float Deep, Matrix4x4 Turn)
{
    private const float Near = 45;

    public bool Under(Vector3 foot)
    {
        var there = Vector3.Transform(foot - At, Matrix4x4.Transpose(Turn));
        return there.X >= 0 && there.X <= Wide && there.Z <= 0 && there.Z >= -Deep && (Kind is 0 or 2 || MathF.Abs(there.Y) < Near);
    }
}

/// <summary>Di che cosa è fatto il pavimento: lo dice la zona (map/all/MapSystemTable.tbb, tabella 3, byte 2), e certi pezzi hanno il loro. Serve al rumore dei passi.</summary>
public sealed class FloorTable
{
    /// <summary>Il primo dei quattro rumori di ogni materiale (0x0025BF18).</summary>
    private static readonly int[] Steps = { 0x203, 0x208, 0x20D, 0x212, 0x217 };

    private readonly int _own;
    private readonly List<FloorPatch> _patches = new();

    private FloorTable(int own) => _own = own;

    public static FloorTable Of(TbcrFile system, TbcrFile floors, int map, int part)
    {
        int own = 0; // la zona che la tabella non nomina resta col materiale di quando il gioco comincia (0x00287EE0)
        for (int i = 0; i < system.Tables[3].RowCount; i++)
            if (system.Tables[3].Row(i) is var z && z[0] == map && z[1] == part) { own = (sbyte)z[2]; break; }
        var all = new FloorTable(own);
        for (int i = 0; i < floors.Tables[3].RowCount; i++)
        {
            var r = floors.Tables[3].Row(i).ToArray();
            if (r[0] == 0xFF) break;
            if (r[0] != map || r[1] != part) continue;
            float S(int at) => BitConverter.ToInt16(r, at);
            var turn = Matrix4x4.CreateRotationX(S(16) * MathF.PI / 180) * Matrix4x4.CreateRotationY(S(14) * MathF.PI / 180) * Matrix4x4.CreateRotationZ(S(18) * MathF.PI / 180);
            all._patches.Add(new FloorPatch(r[2], (sbyte)r[3], new Vector3(S(4), S(6), S(8)), S(10), S(12), r[2] is 0 or 2 ? Matrix4x4.CreateRotationY(S(14) * MathF.PI / 180) : turn));
        }
        return all;
    }

    /// <summary>Il pavimento che scotta suona sempre così (0x001FB0AC): vince su tutti gli altri.</summary>
    public const int Burning = 4;
    /// <summary>Se dove si è adesso scotta.</summary>
    public bool Burns { get; set; }

    /// <summary>Il materiale sotto quel punto. Dei pezzi piatti vale l'ultimo che c'entra, di quelli in quota il primo (0x002805D0, 0x0028075C).</summary>
    public int At(Vector3 foot)
    {
        if (Burns) return Burning;
        FloorPatch? best = null;
        foreach (var p in _patches)
            if ((best == null || p.Kind > best.Kind || p.Kind == best.Kind && p.Kind is 0 or 2) && p.Under(foot)) best = p;
        return best?.Material ?? _own;
    }

    /// <summary>Stacco e atterraggio su quel materiale (0x002719E8): numeri vicini, 21B e 21C per il primo. 0 se non ne ha.</summary>
    public int LeapAt(Vector3 foot, bool lands) => At(foot) is >= 0 and < 5 and var m ? 0x21B + m * 2 + (lands ? 1 : 0) : 0;

    /// <summary>Per ogni busto, quale delle tre coppie di fruscii fa chi lo porta (MapSystemTable 1; 0x0020DB80).</summary>
    public static Dictionary<int, int> Rustles(TbcrFile system)
    {
        var all = new Dictionary<int, int>();
        for (int i = 0; i < system.Tables[1].RowCount; i++) if (system.Tables[1].Row(i) is var r) all[BitConverter.ToInt16(r)] = BitConverter.ToInt16(r[2..]);
        return all;
    }

    /// <summary>Chi se ne va a piedi in un'altra zona: al buio, un'ultima volta (0x00316E44). 0 se quel materiale non ne ha.</summary>
    public int LeaveAt(Vector3 foot) => At(foot) is >= 0 and < 5 and var m ? new[] { 0x207, 0x20C, 0x211, 0x216, 0x225 }[m] : 0;

    /// <summary>Il primo dei quattro rumori, o 0 se quel materiale non ne ha.</summary>
    public int StepAt(Vector3 foot) => At(foot) is >= 0 and < 5 and var m ? Steps[m] : 0;
}
