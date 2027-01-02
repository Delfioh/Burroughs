using System.IO;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Burroughs.Field;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>La mappina dei luoghi sul campo: che cosa la fa scoprire, e quando si vede.</summary>
public partial class Field
{
    private Mapper _mapper;
    private NaviView _navi;
    private Quarters _quarters;

    private void Unfold(string folder, string shared, Node over)
    {
        string table = Path.Combine(folder, "MapNaviTable.tbb");
        if (!GameFiles.Exists(table)) return;
        _mapper = new Mapper(NaviTable.Read(TbcrFile.Parse(GameFiles.ReadAllBytes(table))), Story.Now.Charted);
        if (NaviView.Fits(shared)) over.AddChild(_navi = new NaviView(shared, _mapper));
        foreach (string app in (Viewer.Argument("app") ?? "").Split(',', System.StringSplitOptions.RemoveEmptyEntries)) Story.Now.Apps.Add(int.Parse(app));
        if (Viewer.Argument("mappina")?.Contains("grande") == true) _navi?.Toggle();
        if (Viewer.Argument("mappina")?.Contains("lontana") == true) _navi?.Toggle();
    }

    /// <summary>Il piano detto dal punto in cui si è appena arrivati, o dalla rampa appena passata (0x0049F924).</summary>
    private int? _storey;
    private int? Storey => _storey ?? _mapper?.Floor?.Id;

    /// <summary>Si è entrati in una zona e non la si è ancora segnata: finché c'è un evento il gioco non lo fa (0x002B89D4).</summary>
    private bool _uncharted;

    /// <summary>Si segna dove si è. Con una zona nuova, o qualcosa di appena scoperto, si ridisegna.</summary>
    private void Chart()
    {
        if (_mapper == null) return;
        bool anew = _uncharted;
        _uncharted = false;
        int? storey = _storey;
        _storey = null;
        if (anew) foreach (var given in Given.Where(g => g.Map == _map)) _mapper.Pass(given.Floor, given.Mark);
        if (anew && Viewer.Argument("mappina")?.Contains("tutta") == true) _mapper.Reveal(_map);
        if (Wide) { if (_mapper.Roam(_map, _walker.Body) | anew) _navi?.Renew(_map, Raised); return; }
        if (_mapper.Enter(Drawn.Map, Drawn.Zone, storey) | _mapper.Walk(_walker.Body) | anew) _navi?.Renew(Drawn.Map, Raised);
        if (anew && Viewer.Argument("mappina") is { } asked) foreach (string word in asked.Split(',')) if (word is "su" or "giu") _navi?.Turn(word == "su" ? 1 : -1);
    }

    /// <summary>Ciò che un passaggio fa scoprire: la scala, la zona di là, una stanza.</summary>
    /// <summary>Tre passaggi che il gioco dà per conosciuti appena si arriva, due anche sulla mappina (0x001B8850, 0x001B8880, 0x001D499C).</summary>
    private static readonly (int Map, uint Id, int Floor, int Mark)[] Given = { (10, 0x81001401, 0x43, 1), (18, 0x81801401, 0x59, 1), (101, 0x10101003, 0, 0) };
    private static Dictionary<uint, int> _rows;

    /// <summary>Un passaggio che si conosce (0x0027D67C): nel salvataggio va la sua riga nella tabella. Vale anche da una città, dove la mappa non è aperta.</summary>
    internal static void Acquaint(uint id)
    {
        string table = Path.Combine(Where.Part("luoghi"), "MapHaichiTable.tbb");
        _rows ??= !GameFiles.Exists(table) ? new() : Doorway.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(table))).GroupBy(d => d.Id).ToDictionary(g => g.Key, g => g.First().Row);
        if (id != 0 && _rows.TryGetValue(id, out int row)) Story.Now.Spotted.Add(row);
    }

    /// <summary>Passati di là, si conosce la porta da cui si è usciti e quella in cui ci si ritrova (0x002761FC).</summary>
    private static void Acquaint(Doorway door) { Acquaint(door.Id); Acquaint(door.Twin); }

    private void Learned(Doorway door)
    {
        if (door.Creaks && door.Creak is { } sound && !Dreads(door)) _swing = (4, sound);
        if (_mapper == null || door.Charts.Length == 0) return;
        _mapper.Pass(door);
        _navi?.Renew(Drawn.Map, Raised);
    }

    /// <summary>Il luogo sotto cui sta il disegno di questo.</summary>
    private (int Map, int Zone) Drawn => _maze != null && Mapper.Host(_maze.Number) is { } host ? host : (_map, _zone);
    private bool Baffled => Survey.Baffles(_map, _zone, _maze is { Number: 0 }, flag => !Story.Underway || Raised(flag));

    /// <summary>Serve l'App, e prima ancora il Guanto (0x0039F678); sulla mappa del mondo anche il primo arrivo a Tokyo. Dove il Guanto non ha ancora esaminato non si disegna niente (0x003999A4). Mentre qualcuno parla o la mappa è al buio non c'è.</summary>
    private bool Charted => _navi != null && Strolls && Party.Active(Mapper.App) && (!Story.Underway || Raised(Mapper.Gauntlet) && (!Wide || Raised(TokyoSeen))) && (Baffled || !Unknown);

    private void ShowNavi((Vector3 At, float Facing, Vector3 Eye, Vector3 Look) now)
    {
        if (_uncharted && Strolls) Chart();
        if (_navi == null) return;
        _navi.Scan = _director?.Stage.Scan;
        if (_director?.Stage.Scan is { Aside: not null } && Party.Active(Mapper.App)) { _navi.Visible = true; return; }
        _navi.Visible = Charted && !Studying && _sight == null && _dark.Color.A < 0.5f;
        if (!_navi.Visible) return;
        _navi.Baffled = Baffled;
        _navi.Follow(now.At, now.Facing, now.Eye, now.Look);
        if (_navi.Big) _navi.Called(Wide ? Story.Underway && Survey.Nameless(_map, Raised) ? Survey.Hidden : _quarters?.Name(_zone, _walker.Body) ?? "" : NameHere);
        if (!Wide) _navi.Pin(Pins());
    }

    /// <summary>Il cerchio di ciò che si è trovato, e quello di chi si cerca.</summary>
    private const int Found = 7015, Hunted = 7013;
    /// <summary>Il varco di Shinjuku: con la bandiera 239 il suo segno se ne va (0x0039DF8C).</summary>
    private const uint Lapsed = 0x103001;

    private IEnumerable<(System.Numerics.Vector2, int)> Pins()
    {
        foreach (var door in _allDoors.Where(d => d.Map == _map && (Den(d) != null ? _mapper.Knocked(d) && !(d.Id == Lapsed && Raised(239)) : _hoard?.Known(d) == true)))
            if (_mapper.Pin(door.Part, door.Charts.Length > 0 ? door.Charts[0].Floor : 0, door.At) is { } at) yield return (at, Found);
        foreach (var guard in _guards.Where(g => g.Stops.Count > 0 && g.Holds(Raised, Hunting)))
            if (Story.Now.Patrols.Current(guard) is var stop && stop.Map == _map && _mapper.Pin(stop.Part, 0, stop.At) is { } at) yield return (at, Hunted);
    }
}
