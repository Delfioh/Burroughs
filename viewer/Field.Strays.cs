using System;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Field;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>
/// I Dominii a caso: undici ingressi, una pianta nuova ogni volta, un padrone di casa in fondo che custodisce una reliquia (0x001BAFE0 dentro i luoghi, 0x001D56B0 sulla
/// mappa del mondo). Nel motore sono la mappa 24, zona 0.
/// </summary>
public partial class Field
{
    private const int Domains = 24, ChestRow = 9000;
    private StrayMaze[] _dens = Array.Empty<StrayMaze>();
    // Rifatti da Story.Now.Den: chi perde in fondo e paga Caronte, o riapre una partita salvata qui, ritrova lo stesso labirinto.
    private StrayMaze _den;
    private Maze _dug;
    private Treasure? _box;
    private (int Map, int Part, System.Numerics.Vector3 At, float Facing) _mouth;
    /// <summary>Si combatte col padrone di casa; e, vinto, si sta dicendo che cosa custodiva.</summary>
    private bool _lordly;

    private StrayMaze Den(Doorway door) => _dens.FirstOrDefault(d => d.Door == door.Id);

    /// <summary>Le frasi di Burroughs che cerca ci sono solo con una sonda dal 30/12 in poi.</summary>
    private bool Searches => System.IO.File.Exists(System.IO.Path.Combine(_folder, "ibutu_scr.bf"));

    /// <summary>Qui si è già cercato: "non c'è traccia di reliquie" (scr_ibutu_not).</summary>
    private bool Barren()
    {
        if (_director == null || !Searches) return false;
        _director.StartOnMap(_folder, "scr_ibutu_not", search: true);
        return true;
    }

    private void Dive(StrayMaze den)
    {
        Story.Now.Deeds.Add(Deed.Domains); // 0x001E5D04
        var random = new GameRandom(uint.TryParse(Viewer.Argument("seme"), out uint seed) ? seed : (uint)System.Environment.TickCount);
        _mouth = (_map, _zone, _walker.Shown, Turn.Whole(_walker.Facing + 180));
        (_den, _dug) = (den, Maze.Dig(den, _mazes[0], random.UpTo));
        int lot = StrayMaze.Chest(Raised, random.UpTo);
        _box = Box(lot);
        Story.Now.Den = new(den.Row, _dug.Plan(), lot, den.Name, new(null, _mouth.Map, _mouth.Part, new[] { _mouth.At.X, _mouth.At.Y, _mouth.At.Z }, _mouth.Facing, _mouth.Facing));
        _hoard?.Leave(_box);
        GD.Print($"Dominio a caso {den.Row}: {den.Size} celle per lato, padrone {den.Lord}, in fondo {_dug.Onward}, forziere {_dug.Chest}");
        Move(Domains, 0);
        Settle(Maze.Middle(_dug.Start.X, _dug.Start.Z), _dug.Facing);
    }

    /// <summary>Non è un forziere ma un caduto da frugare (map/unit/u002, 0x002E0310), girato sempre allo stesso modo (0x002E02B8).</summary>
    private Treasure? Box(int lot) =>
        _dug.Chest is { } cell ? new Treasure(ChestRow, Domains, 0, Maze.Middle(cell.X, cell.Z), 0, TreasureKind.Body, 0, 0, 0, 0, lot, "") : null;

    /// <summary>Il labirinto in cui si era, se si riprende da lì.</summary>
    private void Unearth()
    {
        if ((_map, _zone) != (Domains, 0)) { Story.Now.Den = null; return; }
        if (Story.Now.Den is not { Mouth.At: { Length: 3 } at } was || _mazes.Length == 0 || _dens.FirstOrDefault(d => d.Row == was.Row) is not { } den) return;
        if (Maze.Rebuild(den, _mazes[0], was.Plan) is not { } dug) return;
        (_den, _dug, _mouth) = (den, dug, (was.Mouth.Map, was.Mouth.Part, new(at[0], at[1], at[2]), was.Mouth.Facing));
        _hoard?.Leave(_box = Box(was.Lot), again: true);
    }

    /// <summary>Di nuovo dove si era, davanti all'ingresso.</summary>
    private void Surface()
    {
        Move(_mouth.Map, _mouth.Part);
        Settle(_mouth.At, _mouth.Facing);
        if (Wide) Grow();
        _hoard?.Leave(null);
        (_den, _dug, _box, Story.Now.Den) = (null, null, null, null);
        Greet();
        Populate();
    }

    /// <summary>Battuto il padrone di casa il Dominio si dissolve: fuori, e la reliquia è di Flynn (`scr_randmaze_get_item`). La frase viene quando si è già fuori: la dà il controllo che gira sulla mappa (0x001A9024).</summary>
    private void Claim()
    {
        var den = _den;
        Surface();
        Story.Give(den.Prize, 1);
        Story.Now.Doze(den.Row, den.Minutes);
        Remember();
        GD.Print($"Dominio {den.Row} dissolto: {_director?.ThingName(den.Prize)}");
        _director?.StartOnMap(_folder, Wide ? "scr_randmaze_get_item2" : "scr_randmaze_get_item", _director.ThingName(den.Prize));
    }
}
