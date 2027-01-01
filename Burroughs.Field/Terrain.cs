using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>
/// What ground you walk on in the world map (map/all/MapYukaTable.tbb, table 0, type 7): straight rectangles, per area, and the first that contains
/// Flynn counts (0x001E446C). It says where you fight and where the ground poisons.
/// </summary>
public sealed class Terrain
{
    private const int Ground = 7, Poison = 4, Embers = 9;

    private readonly List<(int Part, float Left, float Back, float Right, float Front, int Kind)> _all = new();
    private readonly int _map;

    private Terrain(int map) => _map = map;

    public static Terrain Of(TbcrFile floors, int map)
    {
        var land = new Terrain(map);
        for (int i = 0; i < floors.Tables[0].RowCount; i++)
        {
            var r = floors.Tables[0].Row(i).ToArray();
            if (r[0] == 0xFF) break;
            if (r[0] != map || r[2] != Ground) continue;
            float At(int at) => System.BitConverter.ToInt16(r, at);
            land._all.Add((r[1], At(4), At(8), At(0xA), At(0xC), (int)At(0x12)));
        }
        return land;
    }

    private IEnumerable<int> Under(int part, Vector3 at) =>
        _all.Where(a => a.Part == part && at.X >= a.Left && at.X <= a.Right && at.Z >= a.Back && at.Z <= a.Front).Select(a => a.Kind);

    /// <summary>The pools of Tokyo and the embers of the burning city (0x002781A4, 0x002D4EF4).</summary>
    public bool Hurts(int part, Vector3 at) => Under(part, at).Any(k => k is Poison or Embers);

    /// <summary>Where you fight (0x001D8EC8); where the terrain says nothing the map decides.</summary>
    public string Backdrop(int part, Vector3 at)
    {
        var (a, b) = Under(part, at).DefaultIfEmpty(-1).First() switch
        {
            0 => (1, 6),
            1 => (1, 4),
            2 => (5, 29),
            3 => (1, 5),
            4 or 9 => (5, 31),
            5 => (5, 36),
            6 => (5, 38),
            7 => (5, 30),
            8 => (5, 35),
            _ => _map switch { 102 => (5, 36), 103 => (5, 38), _ => (1, 6) },
        };
        return $"b{a:000}_{b:00}";
    }
}
