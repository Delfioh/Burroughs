using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>
/// La mappina dei luoghi: che cosa si è scoperto, su quale piano si è, che cosa si disegna e dove. Si scopre anche senza l'App, che serve solo a vederla
/// (0x0039F238 segna le caselle prima di guardare se c'è).
/// </summary>
public sealed class Mapper
{
    /// <summary>L'App Mapper, e la bandiera senza la quale la mappina non c'è comunque (0x0039D730).</summary>
    public const int App = 0x76, Gauntlet = 1024;
    private const int Numbers = 64;

    private readonly NaviTable _table;
    /// <summary>Dove cominciano le caselle di ogni zona, in fila una dopo l'altra (0x002F5898).</summary>
    private readonly Dictionary<int, (int First, int Across, int Down)> _grids = new();
    private readonly HashSet<int> _known;

    /// <param name="known">Ciò che si è scoperto, da tenere nel salvataggio: le caselle col loro numero, i segni in negativo.</param>
    public Mapper(NaviTable table, HashSet<int> known)
    {
        (_table, _known) = (table, known);
        int next = 0;
        foreach (var f in table.Floors) { _grids[f.Id] = (next, f.Across, f.Down); next += f.Across * f.Down; }
    }

    /// <summary>I Dominii della storia hanno il disegno sotto un altro luogo: mappa e zona, dal numero uno (0x001B8748).</summary>
    private static readonly (int Map, int Zone)[] Hosts = { (10, 11), (4, 6), (1, 15), (4, 7), (19, 14), (27, 3), (28, 3), (32, 4), (33, 4), (34, 3), (17, 5) };
    public static (int Map, int Zone)? Host(int domain) => domain >= 1 && domain <= Hosts.Length ? Hosts[domain - 1] : null;

    public NaviFloor? Floor { get; private set; }
    /// <summary>Il piano che si guarda: quello della zona in cui si è (0x0039C798), o un altro se lo si è sfogliato.</summary>
    public int Level => _turned ?? Own;
    private int Own => Piece(Floor)?.Level ?? 0;
    private int? _turned;

    /// <summary>I piani di questo luogo di cui si è già visto qualcosa, dal più alto (0x0039CE04).</summary>
    public int[] Levels(Func<int, bool> flag) => Floor is not { } here ? Array.Empty<int>()
        : _table.Marks.Where(m => m.Map == here.Map && m.Holds(flag) && Seen(m.Floor, m.Number)).Select(m => m.Level).Distinct().OrderByDescending(l => l).ToArray();

    /// <summary>Se da qui si può guardare più su (1) o più giù (-1): se no la freccia è spenta (0x00232594, 0x00232614).</summary>
    public bool Turns(int way, Func<int, bool> flag) => Next(way, flag) != null;
    private int? Next(int way, Func<int, bool> flag)
    {
        var all = Levels(flag);
        int now = Array.IndexOf(all, Level), next = now - way;
        return now >= 0 && next >= 0 && next < all.Length ? all[next] : null;
    }

    /// <summary>Si sfoglia di un piano (0x0039AE80). Resta quello finché non si cambia zona, o si torna al proprio.</summary>
    public bool Turn(int way, Func<int, bool> flag)
    {
        if (Next(way, flag) is not { } level) return false;
        _turned = level;
        return true;
    }

    /// <summary>Di nuovo il piano in cui si è: il pulsante di mezzo (0x0039BB60).</summary>
    public bool Return() { bool away = Away; _turned = null; return away; }
    /// <summary>Si guarda un piano in cui non si è: lì la freccia di Flynn non si disegna (0x00399B50).</summary>
    public bool Away => _turned != null && _turned != Own;
    private NaviMark? Piece(NaviFloor? floor) => floor == null ? null : _table.Marks.FirstOrDefault(m => m.Map == floor.Map && m.Floor == floor.Id && m.Kind == NaviKind.Piece);

    private static int MarkOf(int floor, int number) => -1 - (floor * Numbers + number);
    public bool Seen(int floor, int number) => _known.Contains(MarkOf(floor, number));

    /// <summary>
    /// Si è in una zona, che si scopre da sé (0x0028550C). Quale piano vale dove ce n'è più d'uno lo dice il punto d'arrivo (<see cref="Landing.Floor"/>), e poi
    /// le rampe che si attraversano (<see cref="DoorwayKind.Storey"/>). Chi non lo dice, o dice un piano che lì non c'è, sta al primo della zona (0x0039C798).
    /// </summary>
    /// <param name="floor">Il piano appena detto; nullo se si è ancora dov'era.</param>
    public bool Enter(int map, int zone, int? floor = null)
    {
        var here = _table.Floors.Where(f => f.Map == map && f.Zone == zone).ToArray();
        var next = here.FirstOrDefault(f => f.Id == floor) ?? (Floor != null && here.Contains(Floor) ? Floor : here.FirstOrDefault());
        if (next == Floor) return false;
        (Floor, _turned) = (next, null);
        if (next != null) _known.Add(MarkOf(next.Id, 0));
        return true;
    }

    /// <summary>Passando di qui si scoprono fino a tre segni: di solito la scala, la zona di là, e la scala vista da là (0x002C86A8).</summary>
    public void Pass(Doorway door)
    {
        foreach (var (floor, number) in door.Charts) Pass(floor, number);
    }

    /// <summary>Un segno solo, che scopre uno script (0DF).</summary>
    public void Pass(int floor, int number) { if (floor != 0 || number != 0) _known.Add(MarkOf(floor, number)); }

    /// <summary>Tutto un luogo, per le prove: anche il gioco ha un interruttore così (0x0049FCFC).</summary>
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
    private static int TileOf(int map, int tile) => Worlds + map * 100 + tile;

    private const int Barriers = 2000000;
    /// <summary>Si è bussato a un varco: da adesso ha il suo segno (0x002FB090).</summary>
    public bool Knock(Doorway barrier) => _known.Add(Barriers + barrier.Row);
    public bool Knocked(Doorway barrier) => _known.Contains(Barriers + barrier.Row);

    /// <summary>
    /// Un segno che non sta nella tabella, ma su un punto della zona: i posti di reliquie già cercati, i varchi, le guardie in giro (0x0039DB4C, 0x0039DF14,
    /// 0x0039B054). Nullo se non è su questo piano. È l'angolo del ritaglio, che è largo quattordici.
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

    /// <summary>Un passo sulla mappa del mondo: si scoprono i riquadri attorno a Flynn.</summary>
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

    /// <summary>I riquadri scoperti, e i puntini dei luoghi in cui si è già entrati: dove, e quale ritaglio (0x00231984).</summary>
    public ((int X, int Y)[] Tiles, (Vector2 At, int Picture)[] Dots) World(int map, Func<int, bool> flag)
    {
        if (WorldSheet.Of(map) is not { } sheet) return (Array.Empty<(int, int)>(), Array.Empty<(Vector2, int)>());
        var tiles = Enumerable.Range(0, WorldSheet.Across * WorldSheet.Down).Where(t => _known.Contains(TileOf(map, t))).Select(t => (t % WorldSheet.Across, t / WorldSheet.Across)).ToArray();
        var dots = _table.Marks.Where(m => m.Map == map && m.Holds(flag) && Seen(m.Floor, m.Number))
            .Select(m => (sheet.Foot(m.At), m.Kind switch { NaviKind.DotA => 7107, NaviKind.DotB => 7108, _ => 7109 })).ToArray();
        return (tiles, dots);
    }

    /// <summary>Un passo: si scoprono le caselle attorno a Flynn. Vero se ce n'è di nuove.</summary>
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

    /// <summary>Due zone hanno il disegno specchiato (0x0039F49C).</summary>
    private static Vector2 Flat(NaviFloor f, Vector3 at) => new(f.Id switch { 0x73 => 1000 - at.X, 0x77 => 1050 - at.X, _ => at.X }, at.Z);
    private static bool Mirrored(NaviFloor f) => f.Id is 0x73 or 0x77;

    /// <summary>Dove si è nel disegno grande del luogo (0x003998E4).</summary>
    public Vector2 Foot(Vector3 at)
    {
        if (Floor is not { } f) return default;
        var flat = Flat(f, at) * NaviTable.Scale;
        return f.At + new Vector2((int)flat.X, (int)flat.Y);
    }

    /// <summary>Un pezzo di zona, o un segno, da disegnare.</summary>
    /// <param name="Here">È la zona in cui si è: ha un altro colore.</param>
    /// <param name="Open">Le parti che si vedono, in pixel del disegno grande. Vuoto per i segni, che si vedono interi.</param>
    public sealed record Drawn(NaviMark Mark, bool Here, Box[] Open);

    /// <summary>Un rettangolo: da dove, fin dove.</summary>
    public readonly record struct Box(float X0, float Y0, float X1, float Y1)
    {
        /// <summary>Ciò che ne resta togliendone un altro.</summary>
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
    /// <summary>In queste zone, se sono le ultime scoperte, ciò che copre è due pixel più largo per lato (0x0039ECE4).</summary>
    private static readonly HashSet<int> Loose = new() { 0x11, 0x2D, 0x2E, 0x4F, 0x58, 0x67, 0x89, 0x8C, 0x9D, 0xA1, 0xA4 };
    /// <summary>Zone che valgono per una sola (0x0039E8C0).</summary>
    private static bool Same(int a, int b) => a == b || (a, b) is (0x8D, 0x8E) or (0x8E, 0x8D) or (0x5C, 0x5D) or (0x5D, 0x5C);

    /// <summary>
    /// I pezzi, dal più basso al più alto, e poi i segni sopra. Il gioco stende prima le caselle ancora da scoprire delle zone già viste, invisibili, e il
    /// disegno sotto non passa: una casella copre la sua zona e quelle che stanno più in basso (0x0039D2EC).
    /// </summary>
    /// <param name="size">Quanto è grande un ritaglio, dal suo numero.</param>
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
        // Nell'ordine del gioco: le righe, le stanze, i passaggi (0x0039D8E0). Il quarto tipo c'è nei dati ma non lo disegna.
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
                    if (f.Id == 0x8E && (x is 3 or 4) && (y is <= 2 or 5 or 6)) continue; // due buchi che il gioco lascia sempre aperti (0x0039E45C)
                    if (_known.Contains(first + x + across * y)) continue;
                    all.Add((f.Id, new Box(at.X + x * Side - wide, at.Y + y * Side - wide, at.X + (x + 1) * Side + wide, at.Y + (y + 1) * Side + wide)));
                }
            foreach (var p in _table.Patches.Where(p => p.Map == map && p.Floor == f.Id && !p.Until.Any(n => Seen(p.Floor, n))))
                all.Add((f.Id, new Box(p.At.X, p.At.Y, p.At.X + p.Size.X, p.At.Y + p.Size.Y)));
        }
        return all;
    }

    /// <summary>Quale delle otto frecce, per una direzione in gradi: 0 è in su, poi in senso antiorario (0x00231E38).</summary>
    public static int Arrow(float degrees) => ((4 - (int)MathF.Floor(((degrees % 360 + 360) % 360 + 22.5f) / 45)) % 8 + 8) % 8;
    /// <summary>La direzione da dare alla freccia: nelle zone specchiate si gira anche lei.</summary>
    public float Turned(float degrees) => Floor is { } f && Mirrored(f) ? -degrees : degrees;
}
