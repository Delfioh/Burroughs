using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>
/// A zone on the minimap: where it starts, its size, and where it is in the drawing of the whole place (map/all/MapNaviTable.tbb, table 0, 20 bytes).
/// </summary>
/// <param name="Id">The number that marks, passages and discovered parts call it by. A zone with several floors has more than one.</param>
/// <param name="Brush">How wide an area is uncovered around Flynn (<see cref="NaviTable.Brushes"/>).</param>
/// <param name="X0">The first and last square, of 500 units, counted from the zone's origin.</param>
/// <param name="Low">The heights that it holds between, in hundreds of units: the game never looks at it, arrival points and ramps decide the floor.</param>
/// <param name="At">Where the zone's origin falls in the drawing, at 12 pixels per square.</param>
public sealed record NaviFloor(int Map, int Zone, int Id, int Brush, int X0, int Z0, int X1, int Z1, int Low, int High, Vector2 At)
{
    /// <summary>The cells that get uncovered: two per side of a square (0x002F5898).</summary>
    public int Across => Half(X1 - X0 + 1);
    public int Down => Half(Z1 - Z0 + 1);
    private static int Half(int v) => (v + (v < 0 ? 1 : 0)) >> 1;
}

/// <summary>What a mark is. From the fifth up they are the dots on the overworld.</summary>
public enum NaviKind { Piece = 0, Line = 1, Way = 2, Third = 3, Room = 4, DotA = 5, DotB = 6 }

/// <summary>
/// Something to draw on the minimap (table 1, 20 bytes).
/// </summary>
/// <param name="Number">Which mark of the zone: 0 is the zone itself.</param>
/// <param name="Level">The floor. Only the current one is drawn.</param>
/// <param name="After">The flags: after this one, and until the other is raised. 0 if it does not matter.</param>
/// <param name="Big">The large and the small cutout, a thousand per texture.</param>
/// <param name="Nudge">How far to move the small one, which is at half of <paramref name="At"/>.</param>
public sealed record NaviMark(int Map, int Floor, int Number, int Level, int After, int Until, NaviKind Kind, int Big, int Small, Vector2 At, Vector2 Nudge)
{
    public bool Holds(Func<int, bool> flag) => (After == 0 || flag(After)) && (Until == 0 || !flag(Until));
}

/// <summary>Cells uncovered only from within a given rectangle (table 2, 16 bytes): where two roads run side by side with a wall in between.</summary>
public sealed record NaviGuard(int Floor, int X0, int Y0, int X1, int Y1, Vector2 Low, Vector2 High)
{
    public bool Bars(int across, int down, Vector2 foot) =>
        across >= X0 && down >= Y0 && across <= X1 && down <= Y1 && !(foot.X >= Low.X && foot.Y >= Low.Y && foot.X <= High.X && foot.Y <= High.Y);
}

/// <summary>A box that covers part of a zone until one of its marks is discovered (table 3, 12 bytes; 0x0039EC80). Only map 23 has them.</summary>
public sealed record NaviPatch(int Map, int Floor, int[] Until, Vector2 At, Vector2 Size);

/// <summary>
/// The drawing of a world (tex/stex/mapnavi/big_map00N): tiles of 64 pixels, five by seven, uncovered around Flynn (0x00399F28).
/// </summary>
/// <param name="Picture">The cutout's number.</param>
/// <param name="Corner">Which point of the world is in the top left corner.</param>
/// <param name="Scale">Pixels per unit.</param>
public sealed record WorldSheet(int Picture, Vector2 Corner, Vector2 Scale)
{
    public const int Tile = 64, Across = 5, Down = 7;
    private static readonly WorldSheet[] All =
    {
        new(6000, new(-25500, -18500), new(317 / 29500f, 400 / 38000f)), new(7000, new(-17000, -18000), new(317 / 31000f, 400 / 37000f)), new(8000, new(-17000, -19000), new(317 / 30000f, 400 / 37000f)),
    };
    public static WorldSheet? Of(int map) => map is >= 101 and <= 103 ? All[map - 101] : null;

    public Vector2 Foot(Vector2 at) => (at - Corner) * Scale;

    private static readonly Vector2[] Near = { new(0, 0), new(-8, 0), new(8, 0), new(0, -8), new(0, 8) }, Wide = { new(0, 0), new(-14, 0), new(14, 0), new(0, -14), new(0, 14), new(-14, 14) };
    /// <summary>How many pixels from Flynn to look for the tile to uncover: each world has its own, and a few more in some parts.</summary>
    public IEnumerable<Vector2> Reach(Vector2 at)
    {
        var all = (Picture == 7000 ? Wide : Near).AsEnumerable();
        if (Picture == 7000 && at.X > 5000) all = all.Append(new(32, -32)).Append(new(32, 14));
        if (Picture == 7000 && at.Y > -5000) all = all.Append(new(-28, -32)).Append(new(24, -32));
        if (Picture == 7000 && at.Y > 8000) all = all.Append(new(0, 32));
        if (Picture == 8000 && at.Y > 3000) all = all.Append(new(0, 16));
        return all;
    }
}

/// <summary>La mappina dei luoghi (App Mapper): MapNaviTable.tbb, letta come fa 0x0039D8B8.</summary>
public sealed class NaviTable
{
    /// <summary>A square, in units, and a cell that gets uncovered.</summary>
    public const float Square = 500, Cell = 1000;
    /// <summary>Pixels per unit on the large minimap; the small one is half (0x0039D8B8).</summary>
    public const float Scale = 0.024f;

    /// <summary>The nine points around Flynn where the cell is uncovered, in four sizes (0x00404BD0).</summary>
    public static readonly IReadOnlyList<Vector2[]> Brushes = new[] { Ring(-500, 500), Ring(-100, 100), Ring(-700, 700), Ring(-300, 100, 300) };
    private static Vector2[] Ring(float low, float high, float down = 0)
    {
        float last = down == 0 ? high : down;
        return new[] { low, 0, last }.SelectMany(z => new[] { low, 0, high }.Select(x => new Vector2(x, z))).ToArray();
    }

    public IReadOnlyList<NaviFloor> Floors { get; private init; } = Array.Empty<NaviFloor>();
    public IReadOnlyList<NaviMark> Marks { get; private init; } = Array.Empty<NaviMark>();
    public IReadOnlyList<NaviGuard> Guards { get; private init; } = Array.Empty<NaviGuard>();
    public IReadOnlyList<NaviPatch> Patches { get; private init; } = Array.Empty<NaviPatch>();

    public static NaviTable Read(TbcrFile file)
    {
        if (file.Tables.Count < 4) throw new InvalidDataException("MapNaviTable has four tables.");
        return new NaviTable
        {
            Floors = Rows(file.Tables[0], 20, r => S16(r, 0) == -1 ? null
                : new NaviFloor(S16(r, 0), S16(r, 2), r[4], r[5], S8(r, 6), S8(r, 7), S8(r, 8), S8(r, 9), S8(r, 10), S8(r, 11), new(S16(r, 12) + S16(r, 16), S16(r, 14) + S16(r, 18)))),
            Marks = Rows(file.Tables[1], 20, r => r[0] == 0xFF ? null
                : new NaviMark(r[0], r[1], r[2], S8(r, 3), S16(r, 4), S16(r, 6), (NaviKind)S16(r, 8), S16(r, 10), S16(r, 12), new(S16(r, 14), S16(r, 16)), new(S8(r, 18), S8(r, 19)))),
            Guards = Rows(file.Tables[2], 16, r => S16(r, 0) == -1 ? null
                : new NaviGuard(S16(r, 0), S8(r, 4), S8(r, 5), S8(r, 6), S8(r, 7), new(S16(r, 8), S16(r, 10)), new(S16(r, 12), S16(r, 14)))),
            Patches = Rows(file.Tables[3], 12, r => S16(r, 0) == -1 ? null
                : new NaviPatch(S16(r, 0), r[2], new[] { (int)r[3], r[4], r[5] }.Where((n, i) => i == 0 || n != 0).ToArray(), new(S16(r, 6), S16(r, 8)), new(r[10], r[11]))),
        };
    }

    private delegate T? Reader<T>(byte[] row) where T : class;
    /// <summary>The rows up to the one that closes the table.</summary>
    private static T[] Rows<T>(TblTable table, int size, Reader<T> read) where T : class
    {
        var all = new List<T>();
        for (int i = 0; i < table.RowCount; i++)
        {
            var row = table.Row(i).ToArray();
            if (row.Length < size) throw new InvalidDataException($"Row of {row.Length} bytes instead of {size}.");
            if (read(row) is not { } one) break;
            all.Add(one);
        }
        return all.ToArray();
    }
    private static int S16(byte[] r, int at) => BitConverter.ToInt16(r, at);
    private static int S8(byte[] r, int at) => (sbyte)r[at];
}
