using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Field;
using Burroughs.Formats;
using Godot;
using Point = System.Numerics.Vector3;

namespace Burroughs.Viewer;

/// <summary>
/// Il giro dei luoghi: si entra in ogni zona da ogni suo ingresso, si cammina a caso, e si guarda che non si cada, che niente dia errore e che ogni porta si possa raggiungere da
/// almeno un ingresso. Tre passaggi: senza bandiere, con tutte, con metà a caso. Le scene che partono da sole si fermano lì: le prova <see cref="SceneTour"/>.
///   godot --headless --path viewer Field.tscn -- --giro-luoghi=tutti     oppure i numeri delle mappe: 22,23,101; domini: gli undici Dominii e venti piante per ogni ingresso a caso
///   -- --passi=400 --seme=1
/// </summary>
public partial class Field
{
    private sealed record Leg(int Map, int Part, int Place, Point At, float Facing, int How, StrayMaze Den = null);

    private Queue<Leg> _legs;
    private Leg _leg;
    private int _legged, _paced, _faults, _drops, _wayless;
    private Random _chance;
    private readonly Dictionary<uint, (string Told, bool Met)> _checked = new();
    private readonly HashSet<string> _led = new(), _aloft = new();
    private System.Numerics.Vector2 _bent;
    /// <summary>L'ultimo punto in piedi alla quota dell'arrivo o quasi.</summary>
    private Point _stood;
    private readonly List<Footpaths> _walks = new();
    private (int, int) _flooded;

    private bool Tours(string which)
    {
        if (which == null) return false;
        bool deep = which == "domini";
        var maps = which is "tutti" or "domini" ? null : which.Split(',').Select(int.Parse).ToHashSet();
        _chance = new Random(int.TryParse(Viewer.Argument("seme"), out int seed) ? seed : 1);
        // I Dominii: gli undici col loro numero, e venti piante per ognuno degli ingressi a caso. Qui un ingresso vuol dire una pianta.
        if (deep) _legs = new(_mazes.SelectMany(m => new[] { 0, 1, 2 }.Select(how => new Leg(Domains, m.Number, 0, Maze.Middle(m.Start.X, m.Start.Z), m.Facing, how)))
            .Concat(_dens.SelectMany(d => Enumerable.Range(0, 21).Select(n => new Leg(Domains, 0, n, default, 0, n % 3, d)))));
        else _legs = new(_landings.Where(l => (maps == null || maps.Contains(l.Map)) && Prepared(l.Map, l.Part)).OrderBy(l => (l.Map, l.Part, l.Number))
            .SelectMany(l => new[] { 0, 1, 2 }.Select(how => new Leg(l.Map, l.Part, l.Number, l.At, l.Facing, how))));
        GD.Print($"[luoghi] {_legs.Count / 3} ingressi in {_legs.Select(l => (l.Map, l.Part)).Distinct().Count()} zone");
        return true;
    }

    private void Tour()
    {
        try
        {
            if (_leg == null && !NextLeg()) return;
            int most = int.TryParse(Viewer.Argument("passi"), out int asked) ? asked : 400;
            for (int i = 0; i < 100; i++)
            {
                if (_paced % 25 == 0) _bent = System.Numerics.Vector2.Normalize(new((float)_chance.NextDouble() * 2 - 1.001f, (float)_chance.NextDouble() * 2 - 1.001f));
                if (_paced % 40 == 20) _press = Press.Act;
                _slash = _paced % 90 == 60;
                Step(_bent, _chance.Next(3) - 1);
                if (_walker.Standing && _walker.Body.Y > _leg.At.Y - 400) _stood = _walker.Body;
                if (_met != null) { _led.Add("nemici"); Done(); return; }
                if (_passage != null || _leaving != null) { _led.Add("passaggi"); Done(); return; }
                if (_due != null || _director is { Running: true }) { _led.Add("scene"); (_due, _asked) = (null, null); _director.Drop(); Done(); return; }
                if (_stood == _leg.At && _paced < 80 && _walker.Body.Y < _leg.At.Y - 400) { _aloft.Add($"{_leg.Map}/{_leg.Part}/{_leg.Place}"); Done(); return; } // un arrivo in aria: lo usa solo una scena
                if (_walker.Body.Y < _leg.At.Y - 4000 || !float.IsFinite(_walker.Body.X + _walker.Body.Y)) { _drops++; GD.PrintErr($"[luoghi] CADE in {Named(_leg)}: {_walker.Body}, l'ultima volta in piedi a {_stood}"); Done(); return; }
                if (++_paced >= most) { Done(); return; }
            }
            Draw(1);
        }
        catch (Exception e)
        {
            _faults++;
            GD.PrintErr($"[luoghi] GUASTO in {Named(_leg)}: {e.GetType().Name} {e.Message}\n{string.Join('\n', (e.StackTrace ?? "").Split('\n').Take(5))}");
            Done();
        }
        void Done() { _leg = null; (_met, _passage, _leaving, _finding, _lesson, _sight) = (null, null, null, null, null, null); }
    }

    /// <summary>In un Dominio si deve arrivare al varco in fondo, al forziere e a ogni cella segnata.</summary>
    private void Dared(Leg leg)
    {
        var maze = MazeOf(leg.Map, leg.Part);
        var paths = new Footpaths(_ground, leg.At, null, false);
        var cells = Enumerable.Range(0, maze.Depth).SelectMany(z => Enumerable.Range(0, maze.Width).Select(x => (X: x, Z: z))).Where(c => maze[c.X, c.Z] is MazeCell.Marked or MazeCell.Goal).Select(c => ("cella segnata", c))
            .Append(("fondo", maze.Onward)).Concat(maze.Chest is { } chest ? new[] { ("forziere", chest) } : Array.Empty<(string, (int X, int Z))>());
        foreach (var (what, cell) in cells.Where(c => c.Item2 != default))
        {
            _reaches++;
            if (paths.Route(leg.At, Maze.Middle(cell.Item1, cell.Item2), 300) == null) { _faults++; GD.PrintErr($"[luoghi] NON SI ARRIVA in {Named(leg)}: {what} {cell}, da {maze.Start}"); }
        }
    }

    private int _reaches;

    private static string Named(Leg l) => $"mappa {l.Map}, zona {l.Part}, ingresso {l.Place}, {(l.How == 0 ? "senza bandiere" : l.How == 1 ? "con tutte" : "a caso")}";

    private bool NextLeg()
    {
        if (!_legs.TryDequeue(out var leg))
        {
            foreach (var (id, (told, met)) in _checked.Where(c => !c.Value.Met).OrderBy(c => c.Value.Told)) { _wayless++; GD.Print($"[luoghi] senza strada: {told} ({id:x8})"); }
            GD.Print($"[luoghi] FINE: {_legged} entrate, {_faults} guasti, {_drops} cadute, porte {_checked.Count}, senza strada {_wayless}{(_reaches > 0 ? $", celle raggiunte {_reaches}" : "")}; incontrati {string.Join(", ", _led)}; arrivi in aria {string.Join(" ", _aloft)}");
            _legs = null;
            SetProcess(false);
            Viewer.Close(GetTree(), _faults + _drops > 0 ? 1 : 0);
            return false;
        }
        _leg = leg;
        _paced = 0;
        _director.Drop();
        _legged++;
        Story.Flags.Clear();
        if (leg.How > 0) foreach (int flag in Enumerable.Range(1, 2100)) if (leg.How == 1 || _chance.Next(2) == 0) Story.Flags.Add(flag);
        if (leg.Den != null)
        {
            _mouth = (_landings[0].Map, _landings[0].Part, _landings[0].At, 0);
            (_den, _dug) = (leg.Den, Maze.Dig(leg.Den, _mazes[0], upTo => _chance.Next(upTo + 1)));
            _hoard?.Leave(_box = Box(StrayMaze.Chest(Raised, upTo => _chance.Next(upTo + 1))));
            _leg = leg = leg with { At = Maze.Middle(_dug.Start.X, _dug.Start.Z), Facing = _dug.Facing };
        }
        if (_map != leg.Map || _zone != leg.Part || leg.How == 0 || leg.Den != null) Move(leg.Map, leg.Part); else Refresh();
        Settle(leg.At, leg.Facing);
        if (leg.Map == Domains) Dared(leg);
        _stood = leg.At;
        if (leg.How == 0 || leg.How == 2) return true;
        // Le strade si guardano con tutte le bandiere: i muri della storia sono quelli di fine partita, e le porte che non ci sono non contano.
        // Una mappa dei passi basta per tutti gli ingressi da cui ci si arriva.
        if (_flooded != (leg.Map, leg.Part)) { _walks.Clear(); _flooded = (leg.Map, leg.Part); }
        var paths = _walks.FirstOrDefault(w => w.Route(leg.At, leg.At, 100) != null);
        if (paths != null) return true;
        _walks.Add(paths = Paths());
        foreach (var door in _doors.All)
        {
            bool met = paths.Route(leg.At, door.At, 260 + Math.Max(door.Extent.Width, door.Extent.Depth) / 2) != null;
            _checked[door.Id] = ($"{door.Kind} {Script(door)} verso {door.ToMap}/{door.ToPart} in mappa {leg.Map}, zona {leg.Part}, a {door.At}", met || _checked.GetValueOrDefault(door.Id).Met);
        }
        return true;
    }
}
