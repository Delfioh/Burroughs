using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>
/// The minimap of the places: what has been discovered, which floor you are on, what is drawn and where. Discovery happens even without the App, which only serves to see it
/// (0x0039F238 marks the cells before checking whether it is there).
/// </summary>
public sealed class Mapper
{
    /// <summary>The Mapper App, and the flag without which the minimap is not there anyway (0x0039D730).</summary>
    public const int App = 0x76, Gauntlet = 1024;
    private const int Numbers = 64;

    private readonly NaviTable _table;
    /// <summary>Where the cells of each area start, laid in a row one after the other (0x002F5898).</summary>
    private readonly Dictionary<int, (int First, int Across, int Down)> _grids = new();
    private readonly HashSet<int> _known;

    /// <param name="known">What has been discovered, to keep in the save: the cells by their number, the marks as negatives.</param>
    public Mapper(NaviTable table, HashSet<int> known)
    {
        (_table, _known) = (table, known);
        int next = 0;
        foreach (var f in table.Floors) { _grids[f.Id] = (next, f.Across, f.Down); next += f.Across * f.Down; }
    }

    /// <summary>The story Domains have their drawing under another place: map and area, from number one (0x001B8748).</summary>
    private static readonly (int Map, int Zone)[] Hosts = { (10, 11), (4, 6), (1, 15), (4, 7), (19, 14), (27, 3), (28, 3), (32, 4), (33, 4), (34, 3), (17, 5) };
    public static (int Map, int Zone)? Host(int domain) => domain >= 1 && domain <= Hosts.Length ? Hosts[domain - 1] : null;

    public NaviFloor? Floor { get; private set; }
    /// <summary>The floor being looked at: the one of the area you are in (0x0039C798), or another if you have paged through.</summary>
    public int Level => _turned ?? Own;
    private int Own => Piece(Floor)?.Level ?? 0;
    private int? _turned;

    /// <summary>The floors of this place of which something has already been seen, from the highest (0x0039CE04).</summary>
    public int[] Levels(Func<int, bool> flag) => Floor is not { } here ? Array.Empty<int>()
        : _table.Marks.Where(m => m.Map == here.Map && m.Holds(flag) && Seen(m.Floor, m.Number)).Select(m => m.Level).Distinct().OrderByDescending(l => l).ToArray();

    /// <summary>Whether from here you can look further up (1) or further down (-1): otherwise the arrow is off (0x00232594, 0x00232614).</summary>
    public bool Turns(int way, Func<int, bool> flag) => Next(way, flag) != null;
    private int? Next(int way, Func<int, bool> flag)
    {
        var all = Levels(flag);
        int now = Array.IndexOf(all, Level), next = now - way;
        return now >= 0 && next >= 0 && next < all.Length ? all[next] : null;
    }

    /// <summary>Page by one floor (0x0039AE80). It stays on that one until you change area, or go back to your own.</summary>
    public bool Turn(int way, Func<int, bool> flag)
    {
        if (Next(way, flag) is not { } level) return false;
        _turned = level;
        return true;
    }

    /// <summary>Again the floor you are on: the middle button (0x0039BB60).</summary>
    public bool Return() { bool away = Away; _turned = null; return away; }
    /// <summary>You are looking at a floor you are not on: there Flynn's arrow is not drawn (0x00399B50).</summary>
    public bool Away => _turned != null && _turned != Own;
    private NaviMark? Piece(NaviFloor? floor) => floor == null ? null : _table.Marks.FirstOrDefault(m => m.Map == floor.Map && m.Floor == floor.Id && m.Kind == NaviKind.Piece);

    /// <summary>How a mark is kept among what has been discovered; below, a tile of the overworld and a barrier knocked on.</summary>
    public static int MarkOf(int floor, int number) => -1 - (floor * Numbers + number);
    public bool Seen(int floor, int number) => _known.Contains(MarkOf(floor, number));

    /// <summary>
    /// You are in an area, which discovers itself (0x0028550C). Which floor holds where there is more than one is told by the landing point (<see cref="Landing.Floor"/>), and then
    /// by the ramps you cross (<see cref="DoorwayKind.Storey"/>). Whoever does not say it, or says a floor that is not there, is on the first of the area (0x0039C798).
    /// </summary>
    /// <param name="floor">The floor just stated; null if you are still where you were.</param>
    public bool Enter(int map, int zone, int? floor = null)
    {
        var here = _table.Floors.Where(f => f.Map == map && f.Zone == zone).ToArray();
        var next = here.FirstOrDefault(f => f.Id == floor) ?? (Floor != null && here.Contains(Floor) ? Floor : here.FirstOrDefault());
        if (next == Floor) return false;
        (Floor, _turned) = (next, null);
        if (next != null) _known.Add(MarkOf(next.Id, 0));
        return true;
    }

    /// <summary>Passing here discovers up to three marks: usually the stairs, the area beyond, and the stairs seen from there (0x002C86A8).</summary>
    public void Pass(Doorway door)
    {
        foreach (var (floor, number) in door.Charts) Pass(floor, number);
    }

    /// <summary>A single mark, discovered by a script (0DF).</summary>
    public void Pass(int floor, int number) { if (floor != 0 || number != 0) _known.Add(MarkOf(floor, number)); }

    /// <summary>A whole place, for tests: the game too has a switch like this (0x0049FCFC).</summary>
    public void Reveal(int map)
    {
        foreach (var f in _table.Floors.Where(f => f.Map == map))
        {
            var (first, across, down) = _grids[f.Id];
            for (int i = 0; i < across * down; i++) _known.Add(first + i);
        }
        foreach (var m in _table.Marks.Where(m => m.Map == map)) _known.Add(MarkOf(m.Floor, m.Number));
        if (WorldSheet.Of(map) != null) for (int t = 0; t < WorldSheet.Across * WorldSheet.Down; t++) _known.Add(TileOf(map, t));
    }

    private const int Worlds = 1000000;
    public static int TileOf(int map, int tile) => Worlds + map * 100 + tile;

    private const int Barriers = 2000000;
    /// <summary>A passage was knocked on: from now on it has its mark (0x002FB090).</summary>
    public bool Knock(Doorway barrier) => _known.Add(KnockOf(barrier.Row));
    public bool Knocked(Doorway barrier) => _known.Contains(KnockOf(barrier.Row));
    public static int KnockOf(int row) => Barriers + row;

    /// <summary>
    /// A mark that is not in the table, but on a point of the area: the relic spots already searched, the passages, the sentries around (0x0039DB4C, 0x0039DF14,
    /// 0x0039B054). Null if it is not on this floor. It is the corner of the clip, which is fourteen wide.
    /// </summary>
    public Vector2? Pin(int part, int id, Vector3 at)
    {
        if (Floor is not { } here) return null;
        var floors = _table.Floors.Where(f => f.Map == here.Map && f.Zone == part).ToArray();
        var level = floors.FirstOrDefault(f => f.Id == id) ?? floors.FirstOrDefault();
        if (level == null || (Piece(level)?.Level ?? 1) != Level) return null;
        const int half = 7;
        return new Vector2((int)(level.At.X + at.X * NaviTable.Scale) - half, (int)(level.At.Y + at.Z * NaviTable.Scale) - half);
    }

    /// <summary>A step on the world map: the tiles around Flynn are discovered.</summary>
    public bool Roam(int map, Vector3 at)
    {
        if (WorldSheet.Of(map) is not { } sheet) return false;
        (Floor, _turned) = (null, null);
        var here = new Vector2(at.X, at.Z);
        var foot = sheet.Foot(here);
        bool fresh = false;
        foreach (var arm in sheet.Reach(here))
        {
            int x = (int)MathF.Floor((foot.X + arm.X) / WorldSheet.Tile), y = (int)MathF.Floor((foot.Y + arm.Y) / WorldSheet.Tile);
            if (x is >= 0 and < WorldSheet.Across && y is >= 0 and < WorldSheet.Down) fresh |= _known.Add(TileOf(map, x + WorldSheet.Across * y));
        }
        return fresh;
    }

    /// <summary>The discovered tiles, and the dots of the places already entered: where, and which clip (0x00231984).</summary>
    public ((int X, int Y)[] Tiles, (Vector2 At, int Picture)[] Dots) World(int map, Func<int, bool> flag)
    {
        if (WorldSheet.Of(map) is not { } sheet) return (Array.Empty<(int, int)>(), Array.Empty<(Vector2, int)>());
        var tiles = Enumerable.Range(0, WorldSheet.Across * WorldSheet.Down).Where(t => _known.Contains(TileOf(map, t))).Select(t => (t % WorldSheet.Across, t / WorldSheet.Across)).ToArray();
        var dots = _table.Marks.Where(m => m.Map == map && m.Holds(flag) && Seen(m.Floor, m.Number))
            .Select(m => (sheet.Foot(m.At), m.Kind switch { NaviKind.DotA => 7107, NaviKind.DotB => 7108, _ => 7109 })).ToArray();
        return (tiles, dots);
    }

    /// <summary>One step: the cells around Flynn are discovered. True if there are new ones.</summary>
    public bool Walk(Vector3 at)
    {
        if (Floor is not { } f || !_grids.TryGetValue(f.Id, out var grid)) return false;
        var foot = Flat(f, at);
        bool fresh = false;
        foreach (var arm in NaviTable.Brushes[Math.Clamp(f.Brush, 0, NaviTable.Brushes.Count - 1)])
        {
            int x = (int)((int)(foot.X + arm.X - f.X0 * NaviTable.Square) / NaviTable.Cell), y = (int)((int)(foot.Y + arm.Y - f.Z0 * NaviTable.Square) / NaviTable.Cell);
            if (x < 0 || y < 0 || x >= grid.Across || y >= grid.Down) continue;
            if (_table.Guards.FirstOrDefault(g => g.Floor == f.Id && x >= g.X0 && y >= g.Y0 && x <= g.X1 && y <= g.Y1) is { } guard && guard.Bars(x, y, foot)) continue;
            fresh |= _known.Add(grid.First + x + grid.Across * y);
        }
        return fresh;
    }

    /// <summary>Two areas have a mirrored drawing (0x0039F49C).</summary>
    private static Vector2 Flat(NaviFloor f, Vector3 at) => new(f.Id switch { 0x73 => 1000 - at.X, 0x77 => 1050 - at.X, _ => at.X }, at.Z);
    private static bool Mirrored(NaviFloor f) => f.Id is 0x73 or 0x77;

    /// <summary>Where you are in the big drawing of the place (0x003998E4).</summary>
    public Vector2 Foot(Vector3 at)
    {
        if (Floor is not { } f) return default;
        var flat = Flat(f, at) * NaviTable.Scale;
        return f.At + new Vector2((int)flat.X, (int)flat.Y);
    }

    /// <summary>A piece of area, or a mark, to draw.</summary>
    /// <param name="Here">It is the area you are in: it has another color.</param>
    /// <param name="Open">The parts that are visible, in pixels of the big drawing. Empty for marks, which are seen whole.</param>
    public sealed record Drawn(NaviMark Mark, bool Here, Box[] Open);

    /// <summary>A rectangle: from where, to where.</summary>
    public readonly record struct Box(float X0, float Y0, float X1, float Y1)
    {
        /// <summary>What is left after taking another one away.</summary>
        public IEnumerable<Box> Minus(Box o)
        {
            if (o.X0 >= X1 || o.X1 <= X0 || o.Y0 >= Y1 || o.Y1 <= Y0) { yield return this; yield break; }
            float top = Math.Max(Y0, o.Y0), low = Math.Min(Y1, o.Y1);
            if (o.Y0 > Y0) yield return this with { Y1 = o.Y0 };
            if (o.Y1 < Y1) yield return this with { Y0 = o.Y1 };
            if (o.X0 > X0) yield return new(X0, top, o.X0, low);
            if (o.X1 < X1) yield return new(o.X1, top, X1, low);
        }
    }

    private const int Side = 24;
    /// <summary>In these areas, if they are the last discovered, what covers is two pixels wider on each side (0x0039ECE4).</summary>
    private static readonly HashSet<int> Loose = new() { 0x11, 0x2D, 0x2E, 0x4F, 0x58, 0x67, 0x89, 0x8C, 0x9D, 0xA1, 0xA4 };
    /// <summary>Areas that count as a single one (0x0039E8C0).</summary>
    private static bool Same(int a, int b) => a == b || (a, b) is (0x8D, 0x8E) or (0x8E, 0x8D) or (0x5C, 0x5D) or (0x5D, 0x5C);

    /// <summary>
    /// The pieces, from the lowest to the highest, and then the marks on top. The game first lays the still undiscovered cells of the areas already seen, invisible, and the
    /// drawing underneath does not get through: a cell covers its own area and those lower down (0x0039D2EC).
    /// </summary>
    /// <param name="size">How big a clip is, from its number.</param>
    public (Drawn[] Pieces, Drawn[] Marks) Look(Func<int, bool> flag, Func<int, Vector2> size)
    {
        if (Floor is not { } here) return (Array.Empty<Drawn>(), Array.Empty<Drawn>());
        int level = Level;
        var shown = _table.Marks.Where(m => m.Map == here.Map && m.Level == level && m.Holds(flag) && Seen(m.Floor, m.Number)).ToArray();
        var pieces = shown.Where(m => m.Kind == NaviKind.Piece).ToArray();
        var hidden = Hidden(here.Map, level);
        Box[] Open(NaviMark m)
        {
            var whole = size(m.Big);
            IEnumerable<Box> left = new[] { new Box(m.At.X, m.At.Y, m.At.X + whole.X, m.At.Y + whole.Y) };
            int mine = Array.IndexOf(pieces, m);
            foreach (var (floor, box) in hidden)
                if (Array.FindIndex(pieces, p => p.Floor == floor) >= mine) left = left.SelectMany(b => b.Minus(box)).ToArray();
            return left.ToArray();
        }
        // In the game's order: the lines, the rooms, the passages (0x0039D8E0). The fourth type is in the data but the game does not draw it.
        var marks = new[] { NaviKind.Line, NaviKind.Room, NaviKind.Way }.SelectMany(k => shown.Where(m => m.Kind == k));
        return (pieces.Select(m => new Drawn(m, Same(m.Floor, here.Id), Open(m))).ToArray(), marks.Select(m => new Drawn(m, Same(m.Floor, here.Id), Array.Empty<Box>())).ToArray());
    }

    private List<(int Floor, Box)> Hidden(int map, int level)
    {
        var floors = _table.Floors.Where(f => f.Map == map && Piece(f)?.Level == level && Seen(f.Id, 0)).ToArray();
        int wide = floors.Length > 0 && Loose.Contains(floors[^1].Id) ? 2 : 0;
        var all = new List<(int, Box)>();
        foreach (var f in floors)
        {
            var (first, across, down) = _grids[f.Id];
            var at = Piece(f)!.At;
            for (int y = 0; y < down; y++)
                for (int x = 0; x < across; x++)
                {
                    if (f.Id == 0x8E && (x is 3 or 4) && (y is <= 2 or 5 or 6)) continue; // two holes that the game always leaves open (0x0039E45C)
                    if (_known.Contains(first + x + across * y)) continue;
                    all.Add((f.Id, new Box(at.X + x * Side - wide, at.Y + y * Side - wide, at.X + (x + 1) * Side + wide, at.Y + (y + 1) * Side + wide)));
                }
            foreach (var p in _table.Patches.Where(p => p.Map == map && p.Floor == f.Id && !p.Until.Any(n => Seen(p.Floor, n))))
                all.Add((f.Id, new Box(p.At.X, p.At.Y, p.At.X + p.Size.X, p.At.Y + p.Size.Y)));
        }
        return all;
    }

    /// <summary>Which of the eight arrows, for a direction in degrees: 0 is up, then counterclockwise (0x00231E38).</summary>
    public static int Arrow(float degrees) => ((4 - (int)MathF.Floor(((degrees % 360 + 360) % 360 + 22.5f) / 45)) % 8 + 8) % 8;
    /// <summary>The direction to give the arrow: in mirrored areas it turns too.</summary>
    public float Turned(float degrees) => Floor is { } f && Mirrored(f) ? -degrees : degrees;
}
