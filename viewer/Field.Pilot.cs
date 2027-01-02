using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Field;
using Touch;
using Burroughs.Formats;
using Point = System.Numerics.Vector3;

namespace Burroughs.Viewer;

/// <summary>La mappa per chi gioca da solo: sa per dove si passa, e ci cammina coi passi di Flynn.</summary>
public partial class Field
{
    private System.Numerics.Vector2? _steer;
    private Footpaths _paths;
    private IReadOnlyList<Point> _way;
    private int _step, _held;
    private Point _held_at;
    private Doorway _aim;

    /// <summary>Si cammina: niente eventi, niente battaglia.</summary>
    internal bool Strolls => _met == null && _retreat == null && _due == null && !_lost && _director is not { Running: true };
    internal bool Camps => _camp is { Opened: true };
    internal bool AtHome => _map == Home;
    internal bool Fighting => _met != null;

    internal void Drive(Pilot pilot)
    {
        if (_walker == null) { pilot.Fail($"la mappa {_map}, zona {_zone}, non si è caricata"); return; }
        _steer = null;
        if (pilot.Clock - _last > 1) _gaze = 0;
        var (heard, cuts) = (_press, _slash); // ciò che le dita hanno già premuto resta
        if (Fingers.Fake) { (_press, _slash) = (Press.None, false); Play(pilot); if (_steer is { } way) (_steer, _) = (null, Fingers.Lean(way)); else Fingers.Lean(null); } else Play(pilot);
        if (Blocked) _slash = true; else { Reconsider(); Flank(); }
        if (!Fingers.Fake) return;
        if (_slash) Fingers.Tap(PadPart.Y);
        if (_press.HasFlag(Press.Act)) Fingers.Tap(PadPart.A);
        if (_press.HasFlag(Press.Up)) Fingers.Tap(-1);
        (_press, _slash) = (heard, cuts);
    }

    private int _tried;

    private void Play(Pilot pilot)
    {
        pilot.Trodden.Add((_map, _zone));
        pilot.Maze = _maze != null;
        if (pilot.Browses && (Camps || Strolls && !Crossing))
        {
            if (pilot.Beat(pilot.Pace) && pilot.Keys(_camp, OpenCamp)) pilot.Done();
            return;
        }
        if (pilot.Verb == "incontro" && Strolls && !Crossing && !Camps && _met == null) // "incontro N": quello della storia, senza la sua scena
        {
            if (!pilot.Beat()) return;
            if (_tried == pilot.Number) { _tried = 0; pilot.Done(); return; }
            Story.Duel = _tried = pilot.Number;
            return;
        }
        if (pilot.Verb == "sfida" && Strolls && !Crossing && !Camps) { if (pilot.Beat() && pilot.Tries(_director.Stage.Quests)) pilot.Done(); return; }
        if (pilot.Verb == "fondi" && (Camps || Strolls && !Crossing))
        {
            if (pilot.Beat(12) && pilot.Blends(_camp, OpenCamp)) pilot.Done();
            return;
        }
        if (Camps && !pilot.Browses) { if (pilot.Beat(18)) _camp.Aid(); return; }
        if (_battle is { Visible: true }) { _battle.Drive(pilot); _way = null; return; }
        if (_lost || _director is { Running: true }) 
        {
            if (_way != null && !_lost && pilot.Verb is "evento" or "avanti" or "porta") 
            {
                string heard = _aim == null ? null : Script(_aim);
                if (heard != null) pilot.Heard.Add(_lastHeard = heard);
                if (pilot.Verb != "evento" || pilot.Tells || pilot.Rest == "" || pilot.Rest == heard || _director?.Scene == pilot.Rest) pilot.Done(); // per strada se ne sentono anche altri
            }
            // La scena può partire quando la strada è appena finita: quella chiesta dal copione vale lo stesso, se no la si cerca per mezza Tokyo.
            else if (!_lost && pilot.Verb == "evento" && !pilot.Tells && pilot.Rest != "" && _director?.Scene == pilot.Rest) pilot.Done();
            // Chi era già lì davanti non ha fatto strada, ma l'ha sentito lo stesso.
            else if (!_lost && pilot.Tells && _director?.Scene is { } scene && !pilot.Heard.Contains(scene) && _doors.All.Any(d => Speaks(d) && Script(d) == scene && (d.At - _walker.Body).Length() < 300)) pilot.Heard.Add(_lastHeard = scene);
            (_way, _aim) = (null, null);
            if (Wide && _director?.Stage.Tag is { Item: null, Total: < 0 and var price } purse && purse.Amount < -price) _toll = (_zone, Story.Flags.Count, -price);
            if (_talked == null && _doors.All.Where(d => Speaks(d) && (d.Calls || Wide && d.Kind == DoorwayKind.Scene) && _director?.Scene == Script(d) && (d.At - _walker.Body).Length() < 500).MinBy(d => (d.At - _walker.Body).LengthSquared()) is { } door) _talked = (door.Id, _zone, Story.Flags.Count);
            pilot.Talk(_director);
            return;
        }
        if (_flags != Stamp && _finding == null) { _way = null; return; } // chi ha in mano un oggetto prima preme A. Porte e muri sono ancora quelli di prima
        // Un evento che lascia tutto com'era, e Flynn nella stessa zona, è una barriera: si gira alla larga. Anche un traghetto che non è ancora in servizio (e531_04 prima della bandiera 1639).
        if (pilot.Unsure && _lastHeard != null)
        {
            pilot.Heard.Remove(_lastHeard);
            _lastHeard = null;
            pilot.Unsure = _talked != null; // si torna una volta: se poi non chiedono più niente, basta così
        }
        if (_toll is { } toll)
        {
            _toll = null;
            if ((toll.Zone, toll.Flags) == (_zone, Story.Flags.Count) && pilot.Earn(toll.Price)) { (_talked, _way, _aim, _paths) = (null, null, null, null); return; }
        }
        if (_talked is { } talk)
        {
            if (talk.Zone == _zone && talk.Flags == Story.Flags.Count && !pilot.Unsure && pilot.Shut.Add(talk.Door))
            {
                (_paths, _refused[talk.Door]) = (null, _refused.GetValueOrDefault(talk.Door) is var (count, times) && count == Story.Flags.Count ? (count, times + 1) : (Story.Flags.Count, 1));
                _elsewhere.Clear();
            }
            _talked = null;
        }
        pilot.Unsure = false;
        if (_leaving is { } gone && Leaves(gone)) pilot.Heard.Add($"uscita {gone.Id}");
        if (_leaving is { ToMap: > 0 } reached) pilot.Heard.Add($"arrivo {reached.ToMap}"); // la scena che comincia arrivando la si è vista: certe rimandano fuori
        if (_leaving is { Indoors: true } inside && pilot.Tells && pilot.Heard.Add(Script(inside))) pilot.Done();
        if (_leaving != null && (pilot.Verb == "uscita" || pilot.Verb == "porta" && (int)_leaving.Kind == pilot.Number)) pilot.Done();
        if (_met != null || _passage != null || _leaving != null || _due != null) { if (_passage != null && pilot.Beat()) _press |= Press.Act; _way = null; return; }
        if (_finding != null) { pilot.Look(_finding, 45); if (pilot.Beat()) _press |= Press.Act; (_way, _mark) = (null, null); return; } // presa: qui non c'è altro da fare
        // In campo i più forti che stanno in piedi, come farebbe chiunque da Summon: chi è a terra, o molto più indietro di uno in riserva, gli lascia il posto.
        for (int seat = 0; seat < Party.Posts.Count; seat++)
            if (Party.Squad.Where(f => !f.Hero && !f.Astray && f.Standing && f.HpPercent > 30 && !Party.Posts.Contains(f)).MaxBy(f => f.Level) is { } fresh
                && (Party.Posts[seat] is not { Standing: true } now || !pilot.Lifted && fresh.Level > now.Level + 3) && Party.Post(fresh, seat))
                GD.Print($"[pilota] {fresh.Name} prende il posto {seat + 1}");
        if (pilot.Verb == "livello" && !pilot.Lifted && CanKeep && Party.Hero is { } grown && grown.Level != pilot.Banked)
        {
            if (pilot.Banked != 0 && grown.Level > pilot.Banked) { Keep(Story.Kept); GD.Print($"[pilota] salva al livello {grown.Level}"); }
            pilot.Banked = grown.Level;
        }
        if (pilot.Chore > 0 && _staged.Add($"preso {pilot.Chore}")) Undertake(pilot.Chore);
        pilot.Prune();
        if (_doors.All.FirstOrDefault(d => d.Kind == DoorwayKind.Armoury) is { } smith) pilot.Outfit(smith.ToMap, Path.Combine(_folder, ".."));
        pilot.Resume();
        if (_map != Home && _maze == null) pilot.Retreat($"{_map}/{_zone}");
        // Prima ci si cura dal menu, se si può; se no si torna a dormire.
        if ((Pilot.Human || !Pilot.Filmed) && CampMenu.Wakes && _camp is { CanCure: true } && (_camp.CanPurge || Weary)) { if (pilot.Beat(20)) OpenCamp(); _way = null; return; }
        if (pilot.Verb is "demoni" or "livello" or "vinte" or "oggetto" or "evento" && (_map == Home || _maze != null && pilot.Verb == "livello") && Party.Squad.Length > 0 && Weary) (pilot.Resting, _way) = (true, null);
        switch (pilot.Verb)
        {
            case "riposo" or "viaggia" when _maze != null: Seek(pilot, (_, door) => door?.Kind == DoorwayKind.MazeBack); break; // in un Dominio non c'è né letto né terminale: si torna indietro
            case "riposo" or "taverna" or "posto" or "città": Seek(pilot, (_, door) => door?.Kind == DoorwayKind.Exit); break;
            case "vai":
                if (_zone == pilot.Number) { pilot.Done(); _way = null; return; }
                Seek(pilot, (zone, _) => zone == pilot.Number);
                break;
            case "evento" when pilot.Chore > 0:
                if (_way == null && !Leap(pilot)) { if (Stalks(pilot)) Prowl(pilot); else { Wrap(pilot); return; } }
                break;
            case "evento" when _maze != null && !_doors.All.Any(d => Speaks(d) && !pilot.Heard.Contains(Script(d))): Seek(pilot, (_, door) => door?.Kind == DoorwayKind.MazeOnward); break;
            case "evento":
                // Chi ha un incarico con delle guardie le batte tutte, anche nelle zone accanto, prima di badare alla scena che fa uscire.
                if (pilot.Tells && _way == null && _sentries.Any(g => g.Map == _map && g.Mission != 0 && g.Holds(Raised, Hunting)))
                    Seek(pilot, (_, _) => false, zone => _sentries.Where(g => g.Map == _map && g.Part == zone && g.Mission != 0 && g.Holds(Raised, Hunting)).Select(g => (g.At, g.At)), quiet: true);
                if (_way == null) Seek(pilot, (zone, door) => door != null && door.Kind is DoorwayKind.Bar or DoorwayKind.Room && (pilot.Tells ? !pilot.Heard.Contains(Script(door)) : Script(door) == pilot.Rest) || door != null && pilot.Tells && Sealed(door) && !pilot.Shut.Contains(door.Id) || door != null && Speaks(door) && !pilot.Shut.Contains(door.Id) && (!pilot.Tells || Main(Script(door)) || Inward(pilot, door)) && (pilot.Rest == "" || pilot.Tells ? !pilot.Heard.Contains(Script(door)) : Script(door) == pilot.Rest), pilot.Rest == "" || pilot.Tells ? Tales : null);
                if (_aim != null && Speaks(_aim) && !_told) { _told = true; GD.Print($"[pilota] verso {Script(_aim)} a {_aim.At}, strada fino a {(_way is { Count: > 0 } ? _way[^1] : _aim.At)}"); }
                break;
            case "viaggia": Seek(pilot, (_, door) => door != null && Bound(door)); break;
            case "luogo" when _maze != null: Seek(pilot, (_, door) => door?.Kind == DoorwayKind.MazeOnward); break; // da un Dominio si esce in fondo
            case "luogo": // un luogo qualunque, col numero della sua mappa: dal mondo ci si entra, da dentro si esce
                if (_map == pilot.Number) { pilot.Done(); _way = null; return; }
                bool there(Doorway d) => d.Kind is DoorwayKind.Place or DoorwayKind.Outside or DoorwayKind.Door && d.ToMap == pilot.Number && Prepared(d.ToMap, d.ToPart);
                var outs = Wide ? new() : _allDoors.Where(d => Leaves(d) && Present(d)).Select(d => d.Id).ToHashSet();
                if (_allDoors.Where(d => outs.Contains(d.Id) && WorldRegion.Has(d.ToMap)).Select(d => d.Id).ToHashSet() is { Count: > 0 } open) outs = open; // non in un luogo attaccato, se si può uscire all'aperto
                if (_allDoors.Where(d => outs.Contains(d.Id) && Promises(d, there)).Select(d => d.Id).ToHashSet() is { Count: > 0 } best) outs = best;
                if (_allDoors.Any(d => d.Map == _map && there(d) && Present(d))) outs.Clear(); // ci si passa da dentro
                Seek(pilot, (_, door) => door != null && (there(door) || outs.Contains(door.Id)));
                break;
            case "parte": // una parte della mappa del mondo, uscendo da qui
                if (Wide && _zone == pilot.Number) { pilot.Done(); _way = null; return; }
                Seek(pilot, (_, door) => door != null && WorldRegion.Has(door.ToMap) && door.ToPart == pilot.Number);
                break;
            case "porta": Seek(pilot, (_, door) => door != null && (int)door.Kind == pilot.Number); break;
            case "uscita": Seek(pilot, (_, door) => door?.Kind == DoorwayKind.Exit); break;
            case "barriera" when _maze != null: pilot.Done(); _way = null; return;
            case "barriera": Seek(pilot, (_, door) => door?.Kind == DoorwayKind.Barrier && _barriers.Any(b => b.Door == door.Id && b.Holds(Raised))); break;
            case "avanti": Seek(pilot, (_, door) => door?.Kind == DoorwayKind.MazeOnward); break;
            case "indietro": Seek(pilot, (_, door) => door?.Kind == DoorwayKind.MazeBack); if (_maze == null) pilot.Done(); break;
            case "punto":
                var to = pilot.Rest.Split(';').Select(n => float.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                if (new System.Numerics.Vector2(to[0] - _walker.Body.X, to[1] - _walker.Body.Z).Length() < 60) { pilot.Done(); _way = null; return; }
                if (_way == null) Follow(Paths().Route(_walker.Body, new(to[0], _walker.Body.Y, to[1]), 400) is { } way ? way.Append(new(to[0], _walker.Body.Y, to[1])).ToArray() : null, null);
                if (_way == null) { pilot.Fail("non ci si arriva"); return; }
                break;
            case "fruga": // tanti posti di reliquie, i più vicini
                if (Pilot.Combed >= pilot.Number) { Pilot.Combed = 0; pilot.Done(); _way = null; return; }
                Seek(pilot, (_, d) => d != null && _hoard?.Untouched(d) != null);
                break;
            case "demoni" or "livello" or "vinte" or "oggetto":
                if (pilot.Verb switch { "demoni" => Party.Followers >= pilot.Number, "livello" => Party.Standing.Level >= pilot.Number, "vinte" => pilot.WonEnough, _ => pilot.Owns }) { pilot.Done(); _way = null; return; }
                if (pilot.Verb == "oggetto" && _hoard != null && Lying(pilot.Item).Any()) Seek(pilot, (_, _) => false, zone => Lying(pilot.Item).Where(t => t.Part == zone).Select(t => (t.At, Hoard.Stand(t, t.At))));
                else Prowl(pilot);
                break;
            default: if (!pilot.Own) pilot.Fail($"qui siamo sulla mappa {_map}, zona {_zone}"); return;
        }
        Walk(pilot);
    }

    /// <summary>La squadra a pezzi, o Flynn da solo: se cade lui è finita anche con gli altri intatti.</summary>
    private static bool Weary => Party.Squad.Where(f => !f.Astray).Average(f => f.HpPercent) < 60 || Party.Squad.Any(f => f.Hero && f.HpPercent < 40);
    /// <summary>Naraku: dalle altre mappe non si torna a dormire a piedi.</summary>
    private const int Home = 10;
    private bool _settled;
    private bool _told, _lifted;
    private string _lastHeard;
    /// <summary>Che cosa c'è qui.</summary>
    internal string Around => _walker == null ? $"mappa {_map}, che non si è caricata" : $"mappa {_map}, zona {_zone}, Flynn a {_walker.Body}: {string.Join(", ", _doors.All.Select(d => $"{d.Kind} {d.ToMap}/{d.ToPart} a {d.At}{(Speaks(d) ? " " + Script(d) : "")}"))}";
    internal string Told => _walker == null ? $"mappa {_map}, che non si è caricata" : $"mappa {_map}, zona {_zone}, {_walker.Body}, evento {_director?.Running}, {_director?.At}, testo {_director?.Stage.Message?.Alpha}, via {_step}/{_way?.Count}"
        + (_camp is { Opened: true } ? $", {_camp.Told}" : "") + (_flags == Stamp ? "" : $", bandiere {_flags}/{Story.Flags.Version}") + (_finding == null ? "" : $", presa a {_finding.Time}") + (_passage == null ? "" : ", passaggio") + (_leaving == null ? "" : ", in uscita") + (_met == null ? "" : _battle is { Visible: true } fight ? ", " + fight.Doing : ", incontro") + (_lost ? ", perso" : "");

    /// <summary>Il gioco scrive il bersaglio qui: un evento che adesso parte.</summary>
    /// <summary>I cartelli da leggere no: la storia non passa di lì, e il pilota ci perderebbe la serata.</summary>
    private bool Speaks(Doorway door) => (door.Speaks || door.Calls) && door.Kind != DoorwayKind.Board
        && _rules.FirstOrDefault(r => r.Id == door.Id && r.Holds(Raised, Taken)) is { } rule && _director.Knows(rule.Script);

    /// <summary>Gli eventi della storia vanno fino al 499; dopo vengono gli incarichi (l'incarico N ha lo script 500 + N) e la gente che parla.</summary>
    private bool Main(string script) => Pilot.Now.Chore is > 0 and var chore ? script != null && (script.StartsWith($"e{500 + chore}_") || script == Pilot.Now.Errand) : script is ['e', >= '0' and <= '4', ..] || script != null && (script == Pilot.Now.Errand || script[0] == 'e' && _director?.Raises(script).Any(f => !Raised(f) && (f < Tale || Bars(f))) == true);

    /// <summary>Alzata questa bandiera qui cade un muro: la storia può aspettare là dietro (le due leve di Ikebukuro in rovina, 807).</summary>
    private bool Bars(int flag) => _fixtures.Any(f => f.Map == _map && f.Until == flag && f.Wall != null && f.Holds(Raised));

    /// <summary>Le bandiere della storia stanno tutte sotto: qualcuna la alza anche uno script col numero da incarico (la 180 è di e711).</summary>
    private const int Tale = 480;

    /// <summary>Una scena che, finita, porta dentro un luogo dove la storia aspetta: il tempio di Tsukiji.</summary>
    private bool Inward(Pilot pilot, Doorway door) => _allDoors.FirstOrDefault(d => d.Id == door.Id) is { ToMap: > 0 and < City } into && into.ToMap != _map && Waits(pilot, into, into.ToMap, into.ToPart);

    /// <summary>In quel luogo la storia ha qualcosa da dire, e qui lo si può caricare.</summary>
    private bool Waits(Pilot pilot, Doorway into, int map, int part) => !pilot.Heard.Contains(Toured(into)) && Prepared(map, part) && (Awaits(map) || _sentries.Any(s => s.Map == map && s.Mission != 0 && s.Holds(Raised, Hunting)) || _people.Any(p => p.Map == map && p.Here(Raised) && Main(p.Script) && !pilot.Heard.Contains(p.Script))) || !pilot.Heard.Contains(Toured(into)) && Prepared(map, part) && _allDoors.Any(d => d.Map == map && Prepared(d.Map, d.Part) && (Sealed(d) || (d.Speaks || d.Calls) && Present(d) && Script(d) is { } script && Main(script) && !pilot.Heard.Contains(script)));

    /// <summary>Una scena della storia parte appena si arriva lì. Le stesse scene hanno una riga anche fra le regole delle porte, più precisa: dice quando tocca a loro.</summary>
    private bool Awaits(int map) => !Pilot.Now.Heard.Contains($"arrivo {map}") && _arrivals.Any(a => a.Map == map && a.Holds(Raised) && Main(a.Script) && _director.Knows(a.Script) && !_rules.Any(r => r.Script == a.Script && !r.Holds(Raised)));

    /// <summary>Un ingresso di un luogo da cui si è già girato tutto il girabile. Un luogo può avere ingressi che non si parlano: sopra e sotto un viadotto.</summary>
    private static string Toured(Doorway into) => $"mappa {into.ToMap}, ingresso {into.ToPart}/{into.ToPlace}";
    private readonly List<(int Zone, Footpaths Paths)> _walked = new();

    /// <summary>La barriera di un Dominio che la storia prima o poi toglie: dietro c'è qualcosa da fare.</summary>
    private bool Sealed(Doorway door) => door.Kind == DoorwayKind.Barrier && _barriers.Any(b => b.Door == door.Id && b.Until != 0 && b.Holds(Raised) && Main(b.Script) && _director.Knows(b.Script));

    private string Script(Doorway door) => door.Kind == DoorwayKind.Lift ? _lifts.GetValueOrDefault(door.Id) : door.Kind is DoorwayKind.Bar or DoorwayKind.Room ? $"{door.Kind} {door.ToMap}" : _rules.FirstOrDefault(r => r.Id == door.Id && r.Holds(Raised, Taken))?.Script;

    /// <summary>Da scansare: chi non lascia passare e parte da solo. Ciò che aspetta un tasto si può attraversare.</summary>
    // Un teletrasporto prende chiunque ci passi sopra: per arrivare a un altro ci si gira attorno.
    // Chi oltrepassa un varco è già altrove: contare i passi oltre la soglia porta fuori dai muri, e da fuori si rientra dove non si può (la 2, zona 1: quarantamila passi nel vuoto).
    private static bool Fenced(Doorway d) => d.Kind == DoorwayKind.Warp || Doorways.Crossed(d.Kind) && (Leads(d) || d.Kind == DoorwayKind.Outside) || Pilot.Now?.Shut.Contains(d.Id) == true && (d.Calls || d.Kind == DoorwayKind.Barrier);

    private Footpaths Paths()
    {
        if (_paths != null) return _paths;
        ulong since = Time.GetTicksMsec();
        _paths = Trails(_ground, _zone, _walker.Body, new Doorways(_doors.All.Where(Fenced)));
        // A quadretti, due punti vicini possono non vedere le stesse salite (la 25, zona 3: appena usciti dalla porta la strada per fuori non si trovava). Se chi la guardava dall'altra parte ne sa di più, vale la sua; non coi mucchi in piedi, che di là si aprono e di qua no (la 2, zona 3).
        if (!Standing(_zone).Any() && _elsewhere.Where(e => e.Key.Item1 == _map && e.Key.Item2 == _zone && e.Value.Count > _paths.Count && e.Value.Route(_walker.Body, _walker.Body, 100) != null).Select(e => e.Value).MaxBy(p => p.Count) is { } wiser) _paths = wiser;
        GD.Print($"[pilota] mappa {_map}, zona {_zone}: {_paths.Count} passi raggiunti da {_walker.Body}, {Time.GetTicksMsec() - since} ms");
        return _paths;
    }

    private void Follow(IReadOnlyList<Point> way, Doorway aim)
    {
        (_way, _aim, _step, _held, _told, _mark, _deaf, _tight) = (way, aim, 0, 0, false, null, 0, false);
    }

    /// <summary>Lo script di un passaggio è partito. Alla quarta volta di fila che ci si ritrova di qua, la storia non lascia passare: si cerca altrove.</summary>
    private void Knock(Doorway door)
    {
        Pilot.Now.Floor = 0; // chi vuole passare dice di sì
        _knocks = _knocked == door.Id ? _knocks + 1 : 1;
        _knocked = door.Id;
        if (_knocks > 3) { Pilot.Now.Shut.Add(door.Id); (_paths, _way, _aim, _held, _lame) = (null, null, null, 0, 0); }
    }

    /// <summary>Dove si era quando il traghettatore ha chiesto più di quanto c'è nella borsa (e079_02 e e531: comandi 017 e 207, 500 o 200), e quanto voleva: si resta di qua.</summary>
    private (int Zone, int Flags, int Price)? _toll;
    private uint _knocked;
    private int _knocks;

    /// <summary>
    /// Dove porta un punto che lo decide il suo script: i piani di un ascensore, nell'ordine delle risposte, i varchi fra le parti di Tokyo (e531) e i montacarichi che sono eventi (e519). La stessa porta,
    /// ognuna che porta da una parte.
    /// </summary>
    private Doorway[] Floors(Doorway door)
    {
        bool lift = door.Kind == DoorwayKind.Lift;
        if (!lift && !Speaks(door) || Script(door) is not { } name || !lift && !Wide && (Main(name) && !Spent(name) || name[0] != 'e')) return Array.Empty<Doorway>();
        if (_storeys.TryGetValue((door.Id, name), out var known)) return known;
        string path = lift ? Path.Combine(_folder, "mapsys_scr.bf") : Path.Combine(_folder, "..", "eventi", name.Split('_')[0] + ".bf");
        // Quello che da Naraku 9 scende in fondo (e502_01) viaggia col comando 0C1.
        var script = GameFiles.Exists(path) ? Flw0File.Parse(GameFiles.ReadAllBytes(path)) : null;
        var ways = script == null ? Array.Empty<Doorway>()
            : (lift || !Wide ? script.Sent(name, 0x0CA, 3).Concat(lift ? Array.Empty<int[]>() : script.Sent(name, 0x0C1, 3)) : script.Sent(name, 0x0CC, 3)).Where(to => lift || to[0] == _map).Select(to => door with { ToMap = to[0], ToPart = to[1], ToPlace = to[2] }).ToArray();
        if (!lift && name[0] == 'l') ways = Flights(name).Select(to => door with { ToMap = _map, ToPart = to.Part, ToPlace = to.Place }).ToArray();
        // Quello in fondo a Naraku riporta in piazza (comando 0C6): vale un'uscita.
        if (lift && ways.Length == 0 && GameFiles.Exists(path) && Flw0File.Parse(GameFiles.ReadAllBytes(path)).Sent(name, 0x0C6, 1).Any()) ways = new[] { door with { Kind = DoorwayKind.Exit } };
        _rides.UnionWith(ways);
        return _storeys[(door.Id, name)] = ways;
    }

    /// <summary>Le traversate della mappa del mondo (l001.bf): dove si posa la pedina (0EB), o dove la porta l'evento che comincia lì (0C8), in una qualunque delle sue scene.</summary>
    private IEnumerable<(int Part, int Place)> Flights(string name)
    {
        string path = Path.Combine(_folder, name.Split('_')[0] + ".bf");
        if (!GameFiles.Exists(path)) yield break;
        var script = Flw0File.Parse(GameFiles.ReadAllBytes(path));
        foreach (var to in script.Sent(name, 0x0EB, 2)) yield return (to[0], to[1]);
        foreach (var call in script.Sent(name, 0x0C8, 1))
        {
            string scene = Path.Combine(_folder, "..", "eventi", $"e{call[0]:000}.bf");
            if (!GameFiles.Exists(scene)) continue;
            var tale = Flw0File.Parse(GameFiles.ReadAllBytes(scene));
            foreach (var to in tale.Procedures.SelectMany(p => tale.Sent(p.Name, 0x0CC, 3)).Where(to => to[0] == _map).Select(to => (to[1], to[2])).Distinct()) yield return to;
        }
    }

    /// <summary>Una scena della storia che ha già alzato tutto ciò che alza: se porta da qualche parte resta un passaggio (il corridoio nascosto di Tsukiji, e137).</summary>
    private bool Spent(string script) => _director?.Raises(script).All(Raised) == true;

    private static readonly Dictionary<(uint, string), Doorway[]> _storeys = new();
    private static readonly HashSet<Doorway> _rides = new();

    private static bool Leads(Doorway d) => _rides.Contains(d) || d.Kind is DoorwayKind.Along or DoorwayKind.Portal or DoorwayKind.Warp or DoorwayKind.Up or DoorwayKind.Down or DoorwayKind.Door or DoorwayKind.Seal or DoorwayKind.Drop or DoorwayKind.DropFar or DoorwayKind.Crawl or DoorwayKind.CrawlToo or DoorwayKind.Leap or DoorwayKind.Climb or DoorwayKind.ClimbFar
        || d.Kind == DoorwayKind.CrossingBack && d.ToMap == d.Map; // la condizione è solo sua

    private readonly SortedSet<int> _reached = new();

    /// <summary>Le strade delle altre zone. Restano anche uscendo e rientrando: rifarle costa secondi.</summary>
    private static readonly Dictionary<(int, int, int), Footpaths> _elsewhere = new();
    private static string _walls;

    private static bool Touches((int Zone, Footpaths Paths)[] walked, Doorway door) => walked.Any(w => (w.Zone == door.Part || door.Part == 0) && w.Paths.Route(door.At, door.At, 260) != null);

    /// <summary>Verso un terminale: quello di qui, se c'è; se no in città, che ne ha uno, o fuori, dove c'è un luogo che ne ha uno già acceso.</summary>
    private int _apart;
    /// <summary>I varchi che non hanno fatto passare: con quante bandiere, e quante volte.</summary>
    private static readonly Dictionary<uint, (int Flags, int Times)> _refused = new();
    private uint _outBy;
    private readonly HashSet<uint> _blind = new();
    private bool Bound(Doorway door)
    {
        bool lit(int map) => map != _apart && _allDoors.Any(d => d.Map == map && d.Kind == DoorwayKind.Terminal && Story.Terminals.Contains(d.ToMap));
        if (Wide) return door.Kind == DoorwayKind.Place && lit(door.ToMap) && Prepared(door.ToMap, door.ToPart);
        return door.Kind == DoorwayKind.Terminal || door.ToMap >= City || !lit(_map) && Leaves(door) && !_blind.Contains(door.Id) && (Promises(door, p => lit(p.ToMap)) || !_allDoors.Any(d => Leaves(d) && Present(d) && Promises(d, p => lit(p.ToMap))));
    }

    /// <summary>Porta fuori da questo luogo: sulla mappa del mondo, in città o dritto in un altro.</summary>
    private bool Leaves(Doorway d) => d.Map == _map && !Wide && (d.Kind is DoorwayKind.Outside or DoorwayKind.Away or DoorwayKind.DoorOut || Leads(d) && d.ToMap != _map && d.ToMap is > 0 and < City) && (d.ToMap >= City || Prepared(d.ToMap, d.ToPart));

    /// <summary>Quell'uscita dà sulla mappa del mondo in un punto da cui si arriva a un luogo che va bene.</summary>
    private bool Promises(Doorway door, Func<Doorway, bool> wanted)
    {
        // Un luogo attaccato va bene anche se è solo di passaggio: conta dove portano le sue uscite.
        if (!WorldRegion.Has(door.ToMap)) return door.ToMap < City && (wanted(door) || _allDoors.Any(d => d.Map == door.ToMap && WorldRegion.Has(d.ToMap) && d.Kind is DoorwayKind.Outside or DoorwayKind.Away or DoorwayKind.DoorOut && d.Map == door.ToMap && WorldRegion.Has(d.ToMap) && Present(d) && Promises(d, wanted)));
        if (Spot(door.ToMap, door.ToPart, door.ToPlace) is not { } spot || !WorldRegion.Has(spot.Map)) return false;
        var key = (spot.Map, spot.Part, spot.Number);
        if (!_outdoors.TryGetValue(key, out var paths))
            _outdoors[key] = paths = new Footpaths(new Ground(Map4File.Parse(GameFiles.ReadAllBytes(Path.Combine(_folder, $"a{spot.Map:000}_{spot.Part:00}.col")))), spot.At, world: true);
        return _allDoors.Any(p => p.Map == spot.Map && (p.Kind == DoorwayKind.Place ? wanted(p) : Pilot.Now.Tells && Speaks(p) && Main(Script(p)) && !Pilot.Now.Heard.Contains(Script(p))) && paths.Route(p.At, p.At, 260) != null);
    }

    private readonly Dictionary<(int, int, int), Footpaths> _outdoors = new();

    /// <summary>La strada verso ciò che si cerca, zona per zona: si cammina fino alla prima porta, e il resto si rifà dall'altra parte.</summary>
    private void Seek(Pilot pilot, Func<int, Doorway, bool> wanted, Func<int, IEnumerable<(Point, Point)>> goals = null, bool quiet = false)
    {
        if (_way != null) return;
        // I muri che la storia mette e toglie valgono anche per le strade delle altre zone.
        string walls = string.Join(' ', _fixtures.Where(f => f.Map == _map && f.Wall != null && f.Holds(Raised)).Select(f => $"{f.Part}:{f.At}"));
        if (_walls != walls) { _walls = walls; _elsewhere.Clear(); _paths = null; }
        var open = new Queue<(int Zone, Point At, Footpaths Paths, Doorway First, IReadOnlyList<Point> Way)>();
        var known = new HashSet<(int, int)>();
        _reached.Clear();
        _walked.Clear();
        open.Enqueue((_zone, _walker.Body, Paths(), null, null));
        while (open.TryDequeue(out var here))
        {
            _reached.Add(here.Zone);
            _walked.Add((here.Zone, here.Paths));
            var doors = here.Zone == _zone && here.First == null ? _doors.All : Doors(here.Zone).ToArray();
            foreach (var (at, stand) in goals?.Invoke(here.Zone) ?? Array.Empty<(Point, Point)>())
                if (here.Paths.Route(here.At, stand, 200) is { } there)
                {
                    if (here.First != null) Follow(here.Way, here.First); else { Follow(there, null); _mark = at; GD.Print($"[pilota] verso un forziere o una guardia, a {at}"); }
                    return;
                }
            foreach (var door in doors.SelectMany(d => Floors(d) is { Length: > 0 } floors ? floors : new[] { d }).OrderBy(d => wanted(-1, d) ? 0 : 1).ThenBy(d => (d.At - here.At).LengthSquared()))
            {
                bool sought = wanted(-1, door);
                if (!sought && (!Leads(door) || pilot.Shut.Contains(door.Id) || door.ToMap != _map || Behind(door) == null || known.Contains((door.ToPart, door.ToPlace)))) continue;
                // Un interruttore o una serratura si toccano solo da vicino: dall'altra parte della porta non vale.
                if (here.Paths.Route(here.At, door.At, sought && door.Kind == DoorwayKind.Notice ? 120 : door.Kind == DoorwayKind.Warp ? 260 + Math.Max(door.Extent.Width, door.Extent.Depth) / 2 : 260) is not { } way) continue;
                var (first, path) = here.First == null ? (door, way) : (here.First, here.Way);
                if (sought || wanted(door.ToPart, null)) { Follow(path, first); GD.Print($"[pilota] cerca {door.Kind} {Script(door)} a {door.At}, zona {here.Zone}, da {_walker.Body}, prima {first.Kind} a {first.At}, {path.Count} passi fino a {path.LastOrDefault()}"); return; }
                known.Add((door.ToPart, door.ToPlace));
                var landing = Behind(door);
                var key = (_map, door.ToPart, door.ToPlace);
                // Le strade fatte da un altro ingresso valgono, se passano anche di qui: rifarle in una zona grande costa secondi.
                if (!_elsewhere.TryGetValue(key, out var paths) && !Standing(door.ToPart).Any() && _elsewhere.FirstOrDefault(e => e.Key.Item1 == _map && e.Key.Item2 == door.ToPart && e.Value.Route(landing.At, landing.At, 100) != null).Value is { } same)
                    _elsewhere[key] = paths = same;
                if (paths == null)
                {
                    ulong since = Time.GetTicksMsec();
                    var ground = new Ground(Map4File.Parse(GameFiles.ReadAllBytes(Path.Combine(_folder, $"a{_map:000}_{door.ToPart:00}.col"))));
                    if (!Wide) Lay(ground, door.ToPart);
                    _elsewhere[key] = paths = Trails(ground, door.ToPart, landing.At, new Doorways(Doors(door.ToPart).Where(Fenced)), entering: true);
                    if (Time.GetTicksMsec() - since > 1000) GD.Print($"[pilota] mappa {_map}, zona {door.ToPart} da {landing.At}: {paths.Count} passi in {Time.GetTicksMsec() - since} ms");
                }
                open.Enqueue((door.ToPart, landing.At, paths, first, path));
            }
        }
        if (quiet) return;
        // Qui non c'è più niente da sentire: si prova con un ascensore, una volta sola per ogni bandiera, o uscendo sulla mappa del mondo, e da lì in un altro luogo; e poi in città.
        if (pilot.Verb == "evento" && !_lifted && _maze == null)
        {
            _lifted = true;
            var walked = _walked.ToArray();
            Doorway pick = null;
            if (Wide)
            {
                // Da qui non c'è un luogo che aspetta: si rientra in uno già girato, che magari ha un'altra uscita.
                var places = _doors.All.Where(d => d.Kind == DoorwayKind.Place && Touches(walked, d)).ToArray();
                var again = places.Where(d => d.ToMap != Home && Prepared(d.ToMap, d.ToPart) && !pilot.Heard.Contains($"rientro {d.Id}")).ToArray();
                Seek(pilot, (_, door) => door?.Kind == DoorwayKind.Place && Waits(pilot, door, door.ToMap, door.ToPart), quiet: true);
                foreach (var one in again)
                {
                    if (_way != null) break;
                    Seek(pilot, (_, door) => door?.Id == one.Id, quiet: true);
                    // Per strada si riparte più volte, a ogni passaggio: vale come provato quando ci si è entrati, o dopo un po' di volte.
                    if (_way == null || Often(pilot, $"rientro {one.Id}")) pilot.Heard.Add($"rientro {one.Id}");
                }
            }
            else
            {
                var outs = _allDoors.Where(d => Leaves(d) && (_map != Home || d.ToMap < City) && Present(d) && !pilot.Shut.Contains(d.Id) && Touches(walked, d)).ToArray();
                // Rientrare qui serve solo se si arriva dove non si è ancora stati.
                bool seen(Doorway d) => d.ToMap == _map && Spot(d.ToMap, d.ToPart, d.ToPlace) is { } spot && walked.Any(w => w.Zone == d.ToPart && w.Paths.Route(spot.At, spot.At, 200) != null);
                bool good(Doorway d) => Waits(pilot, d, d.ToMap, d.ToPart) && !seen(d);
                bool used(Doorway d) => pilot.Heard.Contains($"uscita {d.Id}");
                pick = outs.OrderBy(d => !WorldRegion.Has(d.ToMap) && (good(d) || !pilot.Trodden.Contains((d.ToMap, d.ToPart))) ? 0 : used(d) ? 4 : !Promises(d, good) ? 3 : WorldRegion.Has(d.ToMap) ? 1 : 2).ThenBy(d => pilot.Trodden.Contains((d.ToMap, d.ToPart))).FirstOrDefault();
                // Una porta che si apre da questa parte sola, o un interruttore: li apre uno script del luogo, che poi tace. Prima di andarsene si provano tutti.
                Seek(pilot, (_, door) => door != null && Speaks(door) && _rules.FirstOrDefault(r => r.Id == door.Id && r.Holds(Raised, Taken)) is { Until: > 0, Script: ['m', ..] latch } && !pilot.Heard.Contains(latch), quiet: true);
                if (_way == null) Seek(pilot, (_, door) => door?.Kind == DoorwayKind.Lift && !pilot.Heard.Contains(Script(door)) || door != null && door.Id == pick?.Id);
                if (_aim != null && _aim.Id == pick?.Id && Often(pilot, $"uscita {pick.Id}")) pilot.Heard.Add($"uscita {pick.Id}");
            }
            _lifted = false;
            if (_aim != null && Leaves(_aim)) // girata tutta: finché non cambia qualcosa non ci si torna
                foreach (var into in _allDoors.Where(d => d.Map != _map && d.ToMap == _map))
                    if (Spot(into.ToMap, into.ToPart, into.ToPlace) is { } spot && (into == _aim || walked.Any(w => w.Zone == into.ToPart && w.Paths.Route(spot.At, spot.At, 200) != null))) { pilot.Heard.Add(Toured(into)); pilot.Heard.Add($"rientro {into.Id}"); }
            if (!Wide || _way != null) return;
        }
        if (pilot.Verb == "evento" && _map == Home && _maze == null && !_home) { _home = true; Seek(pilot, (_, door) => door?.Kind == DoorwayKind.Exit); _home = false; return; }
        // Inseguendo un nemico si finisce anche dove i passi contati dall'ingresso non arrivano: si ricontano da qui, e si riaprono i varchi scartati.
        if (_lost_at != _walker.Body) { (_lost_at, _paths) = (_walker.Body, null); pilot.Shut.Clear(); _elsewhere.Clear();
            foreach (var (door, (count, times)) in _refused) if (times > 2 && count == Story.Flags.Count) pilot.Shut.Add(door); // chi ha detto di no tre volte dirà di no finché la storia non va avanti
            return;
        }
        // Il terminale c'è, ma da questa parte del luogo non ci si arriva: si esce e se ne cerca un altro.
        if (pilot.Verb == "viaggia" && !Wide && _apart != _map) { _apart = _map; _elsewhere.Clear(); return; }
        // Fuori si è finiti in un recinto da cui si può solo rientrare: quell'uscita non serve, dentro ce n'è un'altra.
        if (pilot.Verb == "viaggia" && Wide && _outBy != 0 && _blind.Add(_outBy)) { GD.Print($"[pilota] uscita cieca {_outBy:x8}: si rientra"); int inside = _allDoors.First(d => d.Id == _outBy).Map; Seek(pilot, (_, door) => door?.Kind == DoorwayKind.Place && door.ToMap == inside); if (_way != null) return; }
        if (pilot.Resting) { pilot.Resting = false; GD.Print("[pilota] da qui a un letto non ci si arriva: si va avanti così"); return; }
        GD.Print($"[pilota] zone viste da qui: {string.Join(' ', _reached)}");
        GD.Print($"[pilota] uscite: {string.Join("; ", _allDoors.Where(d => d.Map == _map && (d.Kind is DoorwayKind.Outside or DoorwayKind.Away or DoorwayKind.DoorOut || Leaves(d))).Select(d => $"{d.Id:x8} verso {d.ToMap}/{d.ToPart}{(Leaves(d) ? "" : ", non esce")}{(Present(d) ? "" : ", non c'è")}{(pilot.Shut.Contains(d.Id) ? ", chiusa" : "")}{(Touches(_walked.ToArray(), d) ? "" : ", lontana")}"))}; {pilot.Verb}, {(_maze == null ? "" : "in un Dominio, ")}{(_lifted ? "già provato" : "")}");
        pilot.Inn = !Wide ? 0 : _allDoors.FirstOrDefault(d => d.Map == _map && d.Kind == DoorwayKind.Place && _allDoors.Any(b => b.Map == d.ToMap && b.Kind == DoorwayKind.Bar))?.ToMap ?? 0;
        pilot.Fail("non c'è strada");
    }

    /// <summary>L'ottava volta che ci si avvia da quella parte: una battaglia per strada fa ripartire da capo, ma non all'infinito.</summary>
    private static bool Often(Pilot pilot, string what) => Enumerable.Range(1, 7).All(n => !pilot.Heard.Add($"{what}, volta {n}"));

    private IEnumerable<Doorway> Doors(int zone) => _allDoors.Where(d => d.Map == _map && (d.Part == zone || Wide) && Present(d)).Select(d => DoorwayRule.Now(d, _rules, Raised, Taken));

    /// <summary>Le guardie e i forzieri della storia: dove stanno, e dove mettersi.</summary>
    private IEnumerable<(Point At, Point Stand)> Tales(int zone) =>
        _sentries.Where(s => s.Map == _map && s.Part == zone && s.Holds(Raised, Hunting)).Select(s => (s.At, s.At))
            .Concat(_people.Where(p => p.Map == _map && p.Part == zone && p.Here(Raised) && Main(p.Script) && !Pilot.Now.Heard.Contains(p.Script)).Select(p => (p.At, p.At)))
            .Concat(_hoard == null ? Array.Empty<(Point, Point)>() : _hoard.Told(zone).Select(t => (t.At, Hoard.Stand(t, t.At))));

    /// <summary>Dove c'è per terra quell'oggetto.</summary>
    private IEnumerable<Treasure> Lying(int item) => Enumerable.Range(1, 12).SelectMany(_hoard.In).Where(t => t.Fixed == item && !(t.Once && _hoard.Opened(t)));

    /// <summary>Dove guardare, e provare A, arrivati in fondo alla strada.</summary>
    private Point? _mark;

    private (int Zone, int Steps) _calm;
    private const int Peace = 30 * 60;

    /// <summary>Verso il nemico più vicino, girandogli attorno se c'è un muro; con la spada quando è a tiro.</summary>
    private void Prowl(Pilot pilot)
    {
        if (Wide)
        {
            if (_wanderers?.All.Where(w => !w.Hidden && !w.Staged).MinBy(w => (w.At - _walker.Shown).LengthSquared()) is { } foe && (_way == null || pilot.Beat(20)))
                Follow(Paths().Route(_walker.Body, foe.At, 400) ?? new[] { foe.At }, null);
            return;
        }
        var prey = _prowlers?.All.Where(p => p.Visible && !p.Staged).OrderBy(p => (p.At - _walker.Shown).LengthSquared()).FirstOrDefault();
        if (_map == Home && _zone == 1) { Seek(pilot, (zone, _) => zone == 2); return; } // all'ingresso non c'è nessuno
        // Chi vuole crescere va dove i nemici sono alla sua altezza: come una persona, non contro quelli dell'ingresso.
        if (pilot.Verb == "livello" && Party.Standing.Level >= 15 && _map == Home && _maze == null && !_settled && _strengths?.Invoke() is { Count: > 1 } where)
        {
            int best = where.Where(w => w.Key != 1 && w.Value <= Party.Standing.Level + 1).OrderByDescending(w => w.Value).Select(w => w.Key).DefaultIfEmpty(_zone).First();
            _settled = best == _zone;
            if (!_settled) { Seek(pilot, (zone, _) => zone == best, quiet: true); if (_way != null) return; _settled = true; }
        }
        if (_mark != null && _way != null) return;
        if (_hoard != null && _hoard.In(_zone).Where(t => !(t.Once && _hoard.Opened(t)) && !_skip.Contains(t.Row)).MinBy(t => (t.At - _walker.Shown).LengthSquared()) is { } loot)
        {
            _skip.Add(loot.Row); // una prova sola: se non ci si arriva, pazienza
            if (Paths().Route(_walker.Body, Hoard.Stand(loot, loot.At), 150) is { } reach) { Follow(reach, null); _mark = loot.At; return; }
            _way = null;
            return;
        }
        if (prey != null || _calm.Zone != _zone) _calm = (_zone, 0);
        else if (++_calm.Steps == Peace) // un minuto senza vedere nessuno: qui non c'è chi combatte, si cambia posto
        {
            GD.Print($"[pilota] in zona {_zone} non c'è nessuno: si va altrove");
            _calm = (_zone, 0);
            _way = null; // la passeggiata finisce qui
            int here = _zone;
            Seek(pilot, (zone, _) => zone != here && zone != 0, quiet: true);
            if (_way != null) return;
        }
        if (prey == null && _way == null && (Pilot.Human || !Pilot.Filmed))
        {
            // Nessuno in vista: una persona non aspetta contro il muro, va a vedere più in là.
            var there = Enumerable.Range(0, 8).Select(_ => Paths().Some(Pilot.Whim.Next(1 << 20))).OrderBy(p => MathF.Abs((p - _walker.Body).Length() - 1500)).First();
            if (Paths().Route(_walker.Body, there, 150) is { } stroll) Follow(stroll, null);
            return;
        }
        if (prey == null || !pilot.Beat(20) && _way != null) return;
        // Uno sopra un gradino, o oltre un salto, si vede ma non ci si arriva: si va dal primo che si può raggiungere, e se non c'è si gira al largo.
        IReadOnlyList<Point> Reach(Prowler p) => (p.At - _walker.Shown).Length() < 220 && MathF.Abs(p.At.Y - _walker.Shown.Y) < 60 ? new[] { p.At } : Paths().Route(_walker.Body, p.At, 150);
        var near = _prowlers.All.Where(p => p.Visible && !p.Staged).OrderBy(p => (p.At - _walker.Shown).LengthSquared()).Take(4).Select(p => (Foe: p, Way: Reach(p))).FirstOrDefault(p => p.Way != null);
        if (near.Foe == null)
        {
            if (_way == null && Paths().Route(_walker.Body, Paths().Some(Pilot.Whim.Next(1 << 20)), 150) is { } away) Follow(away, null);
            return;
        }
        prey = near.Foe;
        Follow(near.Way, null);
        _slash = (prey.At - _walker.Shown).Length() < 200;
    }

    private void Walk(Pilot pilot)
    {
        if (_way == null) return;
        Point Flat(Point p) => p with { Y = 0 };
        if (_aim != null) _dodges = false;
        while (_step < _way.Count && (Flat(_way[_step]) - Flat(_walker.Body)).Length() < (!Wide || _tight ? 45 : 100)) _step++;
        if (Wide && _held == 45 && _step > 0) (_step, _tight) = (_step - 1, true); // tagliato un angolo troppo presto: si torna sul passo di prima, e fino in fondo
        if (_held == 60 && _aim != null && _step == _way.Count - 1 && (Flat(_aim.At) - Flat(_walker.Body)).Length() < 150) _step++; // l'ultimo passo è contro uno spigolo, e la meta è qui: ci si allinea a lei
        if ((_walker.Body - _held_at).Length() > 60) (_held_at, _held) = (_walker.Body, 0);
        else if (++_held > 150)
        {
            // Fermo da cinque secondi: da qui si riparte da capo, e il terzo giro è una resa.
            if (++_lame > (Wide ? 12 : 5)) { pilot.Fail($"fermo a {_walker.Body}, zona {_zone}, verso {_aim?.Kind} a {_aim?.At}; passo {_step}/{_way.Count} a {(_step < _way.Count ? _way[_step] : default)}, cammina {_walker.Moving}, colpo {_walker.Slash}, ascolta {_listens}, vicini {string.Join(' ', _crowd.Here.Where(c => (c.At - _walker.Body).Length() < 300).Select(c => c.At))}, nemici {string.Join(' ', _prowlers?.All.Where(c => (c.At - _walker.Body).Length() < 300).Select(c => c.At) ?? Array.Empty<Point>())}"); (_lame, _held, _dodges, _way, _paths) = (0, 0, false, null, null); return; }
            if (_dodges) { (_dodges, _way, _paths, _held) = (false, null, null, 0); return; } // neanche di lato si passa: la strada si rifà da qui
            _dodges = true;
            // Contro uno spigolo: due passi di lato, una volta da una parte e una dall'altra, e poi si ricalcola la strada da lì.
            var push = Point.Normalize(Flat(_step < _way.Count ? _way[_step] : _aim?.At ?? _walker.Body + Point.UnitX) - Flat(_walker.Body) + new Point(0.001f, 0, 0));
            int hand = _lame % 2 == 0 ? 1 : -1;
            Follow(new[] { _walker.Body + new Point(push.Z * hand - push.X * 0.5f, 0, -push.X * hand - push.Z * 0.5f) * (180 + 60 * (_lame / 2)) }, null);
            (_paths, _held) = (null, 0);
            return;
        }
        else if (_held == 0) _lame = 0;
        Point ahead;
        if (_step < _way.Count) ahead = Flat(_way[_step]) - Flat(_walker.Body);
        else if (_aim == null && _mark is { } mark) { ahead = Flat(mark) - Flat(_walker.Body); if (pilot.Beat()) _press |= Press.Act; if (_held > 90) (_way, _mark) = (null, null); }
        else if (_aim == null) { _way = null; return; }
        else
        {
            if (++_deaf > 240)
            {
                // Otto secondi davanti a qualcosa che non risponde: si cerca altro.
                GD.Print($"[pilota] {_aim.Kind} {Script(_aim)} a {_aim.At} non risponde, Flynn a {_walker.Body}");
                pilot.Shut.Add(_aim.Id);
                (_way, _paths, _deaf) = (null, null, 0);
                _elsewhere.Clear();
                return;
            }
            // Davanti alla porta: ci si allinea, e poi si va dalla parte opposta a quella da cui lei guarda.
            // Sulla mappa del mondo ci si ferma sopra: a tirare dritto si finisce in quello accanto.
            // In mezzo a una porta a due battenti può esserci un montante: al secondo tentativo si passa di fianco. Una scala di solito di fianco ha il muro, quindi solo al terzo: quella mobile di 1/11 ha un corrimano in mezzo.
            var beside = _lame == 0 || _aim.Kind is not (DoorwayKind.Door or DoorwayKind.DoorOut or DoorwayKind.Along) && !(_lame > 1 && _aim.Kind is (DoorwayKind.Up or DoorwayKind.Down)) ? Point.Zero : new Point(Turn.Forward(_aim.Facing).Z, 0, -Turn.Forward(_aim.Facing).X) * (_aim.Extent.Width / (_lame < 3 ? 6 : 4) * (_lame % 2 == 0 ? 1 : -1));
            var gap = Flat(_aim.At + beside) - Flat(_walker.Body);
            bool past = Doorways.AnyWay(_aim.Kind) && Point.Dot(gap, -Turn.Forward(_aim.Facing)) < 0; // già oltre, e lì conta da qualunque parte: indietro
            ahead = Wide || _held > 60 || past ? gap : -Turn.Forward(_aim.Facing) + (gap - Turn.Forward(_aim.Facing) * Point.Dot(gap, Turn.Forward(_aim.Facing))) / 60;
            if (pilot.Beat()) _press |= Press.Act | Press.Up | Press.Down;
        }
        float angle = Mathf.DegToRad(_eye.Angle) - MathF.Atan2(ahead.X, ahead.Z);
        _steer = Pilot.Human ? Stroll(pilot, angle) : new(MathF.Sin(angle), MathF.Cos(angle));
    }

    private float _lean, _push;
    private int _gaze, _rest, _pause, _mood = 90, _glance, _last;

    /// <summary>La levetta di una persona: si inclina a poco a poco, cambia direzione senza scatti, e la telecamera la si gira da sé verso dove si va. Ogni tanto ci si ferma
    /// a guardarsi intorno, o si dà un colpo di spada a vuoto.</summary>
    private System.Numerics.Vector2? Stroll(Pilot pilot, float angle)
    {
        var whim = Pilot.Whim;
        float eye = Mathf.DegToRad(_eye.Angle), way = eye - angle; // verso dove, nel mondo: girare la telecamera non deve far curvare chi cammina
        if (pilot.Clock - _last > 10) (_push, _lean) = (0, way); // si riparte da fermi
        _last = pilot.Clock;
        angle = MathF.IEEERemainder(angle, MathF.Tau);
        bool near = _aim != null && _step >= _way.Count || (_prowlers?.All.Any(p => (p.At - _walker.Shown).Length() < 700) ?? false);
        if (_rest > 0)
        {
            _rest--;
            _push = Math.Max(0, _push - 0.2f);
            // Uno sguardo di lato e ritorno, così si riparte guardando dove si andava.
            int half = _pause / 2;
            _gaze = _rest > half + 6 ? _glance : _rest < half - 2 && _rest > 4 ? -_glance : 0;
            return _push > 0 ? new(MathF.Sin(eye - _lean) * _push, MathF.Cos(eye - _lean) * _push) : null;
        }
        if (--_mood <= 0 && !near)
        {
            _mood = 420 + whim.Next(520);
            if (whim.Next(3) == 0) _slash = true;
            else (_rest, _glance) = (_pause = 44 + whim.Next(36), whim.Next(2) * 2 - 1);
        }
        float off = MathF.IEEERemainder(way - _lean, MathF.Tau);
        _lean += Math.Clamp(off * 0.4f, -0.3f, 0.3f);
        // Se la direzione è tutta un'altra si rallenta, come fa il pollice passando dal centro. Senza, corre più di quanto gira e orbita attorno al passo seguente.
        _push = Mathf.MoveToward(_push, MathF.Abs(off) > 0.8f ? 0.15f : 1, MathF.Abs(off) > 0.8f ? 0.4f : 0.12f);
        _gaze = _gaze != 0 ? MathF.Abs(angle) > 0.2f ? Math.Sign(angle) : 0 : MathF.Abs(angle) > 0.7f ? Math.Sign(angle) : 0;
        return new(MathF.Sin(eye - _lean) * _push, MathF.Cos(eye - _lean) * _push);
    }

    private int _lame, _deaf;
    private bool _dodges;
    private bool _tight;
    private Point? _lost_at;
    private bool _home;
    private readonly HashSet<int> _skip = new();
    private (uint Door, int Zone, int Flags)? _talked;
}
