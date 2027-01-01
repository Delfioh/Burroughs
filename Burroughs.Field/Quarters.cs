using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>
/// The names of the districts on the world map (map/all/MapYukaTable.tbb: table 0, type 6, and names in table 2). The first rectangle of the area that
/// contains Flynn counts; outside all of them the last name stays (0x002E0328).
/// </summary>
public sealed class Quarters
{
    private const int Named = 6;
    private readonly List<(int Part, float Left, float Back, float Right, float Front, string Name)> _all = new();
    private string _last = "";

    public static Quarters Of(TbcrFile floors, int map)
    {
        var all = new Quarters();
        for (int i = 0; i < floors.Tables[0].RowCount; i++)
        {
            var r = floors.Tables[0].Row(i).ToArray();
            if (r[0] == 0xFF) break;
            if (r[0] != map || r[2] != Named) continue;
            float At(int at) => System.BitConverter.ToInt16(r, at);
            int name = (int)At(0x12);
            if (name >= 0 && name < floors.Tables[2].RowCount)
                all._all.Add((r[1], At(4), At(8), At(0xA), At(0xC), Encoding.ASCII.GetString(floors.Tables[2].Row(name)).Split('\0')[0]));
        }
        return all;
    }

    public string Name(int part, Vector3 at) =>
        _last = _all.Where(a => a.Part == part && at.X >= a.Left && at.X <= a.Right && at.Z >= a.Back && at.Z <= a.Front).Select(a => a.Name).FirstOrDefault() ?? _last;
}
