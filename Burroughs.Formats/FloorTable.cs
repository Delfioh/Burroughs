using System;
using System.Collections.Generic;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>
/// A piece of floor different from the rest of the zone (map/all/MapYukaTable.tbb, table 3, 20 bytes): a rectangle that goes from <paramref name="At"/> to the
/// right and to the back, turned around that corner.
/// </summary>
/// <param name="Kind">0 and 2 count at any height, 1 and 3 only when standing on them. In the same place 3 wins, then 2, 1 and 0 (0x002DF714).</param>
/// <param name="Turn">The turns around the three axes.</param>
public sealed record FloorPatch(int Kind, int Material, Vector3 At, float Wide, float Deep, Matrix4x4 Turn)
{
    private const float Near = 45;

    public bool Under(Vector3 foot)
    {
        var there = Vector3.Transform(foot - At, Matrix4x4.Transpose(Turn));
        return there.X >= 0 && there.X <= Wide && there.Z <= 0 && there.Z >= -Deep && (Kind is 0 or 2 || MathF.Abs(there.Y) < Near);
    }
}

/// <summary>
/// What the floor is made of: the zone says it (map/all/MapSystemTable.tbb, table 3, byte 2), and some pieces have their own. Used for the sound of steps.
/// </summary>
public sealed class FloorTable
{
    /// <summary>The first of the four sounds of each material (0x0025BF18).</summary>
    private static readonly int[] Steps = { 0x203, 0x208, 0x20D, 0x212, 0x217 };

    private readonly int _own;
    private readonly List<FloorPatch> _patches = new();

    private FloorTable(int own) => _own = own;

    public static FloorTable Of(TbcrFile system, TbcrFile floors, int map, int part)
    {
        int own = 0; // a zone that the table does not name keeps the material set when the game starts (0x00287EE0)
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

    /// <summary>Burning floor always sounds like this (0x001FB0AC): it wins over all the others.</summary>
    public const int Burning = 4;
    /// <summary>Whether the floor here burns.</summary>
    public bool Burns { get; set; }

    /// <summary>The material under that point. Of the flat pieces the last one counts, of the raised ones the first (0x002805D0, 0x0028075C).</summary>
    public int At(Vector3 foot)
    {
        if (Burns) return Burning;
        FloorPatch? best = null;
        foreach (var p in _patches)
            if ((best == null || p.Kind > best.Kind || p.Kind == best.Kind && p.Kind is 0 or 2) && p.Under(foot)) best = p;
        return best?.Material ?? _own;
    }

    /// <summary>Take-off and landing on that material (0x002719E8): consecutive numbers, 21B and 21C for the first. 0 if it has none.</summary>
    public int LeapAt(Vector3 foot, bool lands) => At(foot) is >= 0 and < 5 and var m ? 0x21B + m * 2 + (lands ? 1 : 0) : 0;

    /// <summary>For each body piece, which of the three pairs of rustles it makes (MapSystemTable 1; 0x0020DB80).</summary>
    public static Dictionary<int, int> Rustles(TbcrFile system)
    {
        var all = new Dictionary<int, int>();
        for (int i = 0; i < system.Tables[1].RowCount; i++) if (system.Tables[1].Row(i) is var r) all[BitConverter.ToInt16(r)] = BitConverter.ToInt16(r[2..]);
        return all;
    }

    /// <summary>Walking away into another zone: in the dark, one last time (0x00316E44). 0 if that material has none.</summary>
    public int LeaveAt(Vector3 foot) => At(foot) is >= 0 and < 5 and var m ? new[] { 0x207, 0x20C, 0x211, 0x216, 0x225 }[m] : 0;

    /// <summary>The first of the four sounds, or 0 if that material has none.</summary>
    public int StepAt(Vector3 foot) => At(foot) is >= 0 and < 5 and var m ? Steps[m] : 0;
}
