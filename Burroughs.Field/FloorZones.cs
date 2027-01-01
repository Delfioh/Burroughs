using System;
using System.Collections.Generic;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>
/// The rectangles laid on the floor of an area (map/all/MapYukaTable.tbb, table 0, 20 bytes; built by 0x00277F9C): those where figures
/// are in shadow, those, tilted over the stairs, that the camera follows and cannot cross, those that burn, the snares and the block numbers of map 22 (<see cref="Isles"/>). The other
/// types: 6 (names of places) and 7 (<see cref="Terrain"/>) are only on the world map.
/// </summary>
public sealed class FloorZones
{
    private const int Burning = 1, Snare = 2, Slant = 3, Numbered = 4, Shaded = 8;
    private const float Lift = 5, Near = 45;

    private readonly List<GroundFace> _slants = new();
    private readonly List<(GroundFace Face, int Level)> _shades = new();
    private readonly List<GroundFace> _burns = new();
    private readonly List<(GroundFace Face, int Id)> _snares = new(), _cells = new();

    /// <summary>Those that stop the eye (type 3): see <see cref="Ground.Slant"/>.</summary>
    public IReadOnlyList<GroundFace> Slants => _slants;

    /// <summary>Whether the camera follows the slope: everywhere, except in four areas (0x0021B014).</summary>
    public bool Lifts { get; private init; }

    public static FloorZones Of(TbcrFile floors, int map, int part)
    {
        var zones = new FloorZones { Lifts = (map, part) is not ((25, 3) or (26, 1) or (27, 1) or (28, 1)) };
        var rows = floors.Tables[0];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i);
            if (r[0] == 0xFF) break;
            if (r[0] != map || r[1] != part || r[2] is not (Burning or Snare or Slant or Numbered or Shaded)) continue;
            if (Short(r, 0xA) == 0 || Short(r, 0xC) == 0) continue; // with no sides the normal (0x00278890) is not a number, and the game never finds itself on it: it is an empty row of 13-1
            var face = Lay(r);
            switch (r[2])
            {
                case Burning: zones._burns.Add(face); break;
                case Snare: zones._snares.Add((face, r[3])); break;
                case Numbered: zones._cells.Add((face, r[3])); break;
                case Slant: zones._slants.Add(face); break;
                default: zones._shades.Add((face, Short(r, 0x12))); break;
            }
        }
        return zones;
    }

    /// <summary>
    /// From −2, the deepest dark, to 2; 0 where there is nothing special. The first rectangle touched by a sphere of 45 around the feet counts (0x002809E8).
    /// </summary>
    public int Shade(Vector3 foot)
    {
        foreach (var (face, level) in _shades)
            if (Touches(face, foot)) return level;
        return 0;
    }

    /// <summary>The number of the rectangle you are on, where the floor is numbered (type 4); 0 outside.</summary>
    public int Cell(Vector3 foot)
    {
        foreach (var (face, id) in _cells) if (Touches(face, foot)) return id;
        return 0;
    }

    /// <summary>A floor that burns (type 1, 0x00280840).</summary>
    public bool Burns(Vector3 foot)
    {
        foreach (var face in _burns) if (Touches(face, foot)) return true;
        return false;
    }

    /// <summary>
    /// The snare you have stepped on (type 2, 0x0028088C), marked as sprung; 0 if there is none. The game remembers only the number, without the map: two snares with the
    /// same number in different maps spring once between them (0x002D29AC).
    /// </summary>
    public int Spring(Vector3 foot, ISet<int> sprung)
    {
        foreach (var (face, id) in _snares) if (!sprung.Contains(id) && Touches(face, foot)) { sprung.Add(id); return id; }
        return 0;
    }

    /// <summary>The snares of a map, all areas: they are rearmed together with the crystals (0x001FC270, from 0x002F3898).</summary>
    public static IEnumerable<int> Snares(TbcrFile floors, int map)
    {
        for (int i = 0; i < floors.Tables[0].RowCount; i++)
        {
            var r = floors.Tables[0].Row(i).ToArray();
            if (r[0] == 0xFF) yield break;
            if (r[0] == map && r[2] == Snare) yield return r[3];
        }
    }

    internal static bool Touches(GroundFace face, Vector3 foot) => MathF.Abs(face.Height(foot)) < Near && face.Reach(foot, Near) >= 0;

    /// <summary>The corner, the width to the right and the depth toward the back; first it is tilted, then turned. It is five above the floor.</summary>
    private static GroundFace Lay(ReadOnlySpan<byte> r) => Lay(new Vector3(Short(r, 4), Short(r, 6), Short(r, 8)), Short(r, 0xA), Short(r, 0xC), Short(r, 0xE), Short(r, 0x10));

    internal static GroundFace Lay(Vector3 at, float wide, float depth, float facing, float slope)
    {
        float deep = -depth;
        var turn = Matrix4x4.CreateRotationX(slope * MathF.PI / 180) * Matrix4x4.CreateRotationY(facing * MathF.PI / 180);
        Vector3 Corner(float x, float z) => at + Vector3.Transform(new Vector3(x, Lift, z), turn);
        return new GroundFace(new[] { Corner(0, 0), Corner(wide, 0), Corner(wide, deep), Corner(0, deep) }, Vector3.TransformNormal(Vector3.UnitY, turn), true);
    }

    private static short Short(ReadOnlySpan<byte> r, int at) => BitConverter.ToInt16(r[at..]);
}
