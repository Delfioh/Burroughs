using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Field;
using Burroughs.Formats;
using Godot;
using Point = System.Numerics.Vector3;

namespace Burroughs.Viewer;

/// <summary>
/// "compi N" per il pilota: un incarico secondario, saltando le strade. Si va dritti all'ingresso più vicino a ogni scena, persona o guardia dell'incarico, si fa ciò che c'è da fare, e
/// si riguarda da capo, perché ogni scena ne apre altre. Le strade le ha già provate il giro dei luoghi.
/// </summary>
public partial class Field
{
    private static readonly HashSet<string> _staged = new();
    private sealed record Task(int Map, int Part, Point At, string What, Doorway Door);

    private IEnumerable<Task> Tasks(int quest)
    {
        foreach (var d in _allDoors.Where(d => d.Map > 0 && Prepared(d.Map, Math.Max(1, d.Part))))
            if (_rules.FirstOrDefault(r => r.Id == d.Id && r.Holds(Raised, Taken)) is { } rule && Main(rule.Script) && _director.Knows(rule.Script)) yield return new(d.Map, d.Part, d.At, rule.Script, d);
        foreach (var p in _people.Where(p => p.Here(Raised) && Main(p.Script) && Prepared(p.Map, p.Part))) yield return new(p.Map, p.Part, p.At, p.Script, null);
        foreach (var s in _sentries.Where(s => s.Mission == quest && s.Holds(Raised, Hunting)))
        {
            var (map, part, at) = s.Stops.Count > 0 && Story.Now.Patrols.Current(s) is { } stop ? (stop.Map, stop.Part, stop.At) : (s.Map, s.Part, s.At); // chi gira va cercato dov'è adesso
            if (Prepared(map, part)) yield return new(map, part, at, $"guardia {s.Encounter}", null);
        }
        foreach (var a in _arrivals.Where(a => a.Holds(Raised) && Main(a.Script) && Prepared(a.Map, a.Part)))
            if (_landings.FirstOrDefault(l => l.Map == a.Map && l.Part == a.Part) is { } l) yield return new(a.Map, a.Part, l.At, "arrivo " + a.Script, null);
    }

    private (int Item, int Many)[] _needed = Array.Empty<(int, int)>();
    private bool _handed;
    private int[] _joining = Array.Empty<int>();
    private bool Has => _needed.All(w => Story.Bag.GetValueOrDefault(w.Item) >= w.Many) && _joining.All(_director.Stage.Follows);

    /// <summary>L'incarico si prende da sé, tranne quando lo dà una sua scena (comando 061): allora si comincia da quella.</summary>
    private void Undertake(int number)
    {
        if (!_director.Stage.Quests.TryGetValue(number, out var quest)) { GD.Print($"[pilota] l'incarico {number} non esiste"); return; }
        Story.Quests.Abandon();
        _needed = quest.Kind == QuestKind.Delivery ? quest.Needs.Where(n => n.What == QuestNeed.Item).Select(n => (n.Number, n.Many)).ToArray() : Array.Empty<(int, int)>();
        _joining = quest.Kind == QuestKind.Delivery ? quest.Needs.Where(n => n.What == QuestNeed.Foe).Select(n => n.Number).ToArray() : Array.Empty<int>();
        foreach (var (item, _) in _needed) Story.Bag.Remove(item); // per vedere se il gioco li dà davvero
        string file = ScenesOf(number);
        var code = GameFiles.Exists(file) ? Flw0File.Parse(GameFiles.ReadAllBytes(file)).Code : null;
        bool given = code != null && Enumerable.Range(1, code.Count - 1).Any(i => code[i].Op == Op.Comm && code[i].Operand == 0x61 && code[i - 1].Op == Op.PushIS && code[i - 1].Operand == number);
        if (!given) Story.Quests.Give(number, begins: false);
        GD.Print($"[pilota] incarico {number}, {quest.Name}: {(given ? "lo dà una sua scena" : Story.Quests.Begin(quest) ? "preso" : "NON preso")}");
    }

    /// <summary>L'incarico N ha lo script 500 + N; quelli nati dentro un altro (215 e 216 nel 156) stanno nel suo: è quello che li chiude, col comando 063.</summary>
    private string ScenesOf(int number)
    {
        if (_scenes.TryGetValue(number, out string known)) return known;
        string folder = Path.Combine(_folder, "..", "eventi"), own = Path.Combine(folder, $"e{500 + number}.bf");
        bool Ends(string file) => Flw0File.Parse(GameFiles.ReadAllBytes(file)).Code is var code && Enumerable.Range(1, code.Count - 1).Any(i => code[i] is { Op: Op.Comm, Operand: 0x63 } && code[i - 1] is { Op: Op.PushIS } n && n.Operand == number);
        return _scenes[number] = GameFiles.Exists(own) ? own : GameFiles.List(folder, "e6*.bf").Concat(GameFiles.List(folder, "e7*.bf")).Order().FirstOrDefault(Ends) ?? own;
    }
    private readonly System.Collections.Generic.Dictionary<int, string> _scenes = new();

    /// <summary>Una caccia a nemici qualunque (105): si va dove ne girano di più, e si combatte finché bastano.</summary>
    private bool Stalks(Pilot pilot)
    {
        if (_director.Stage.Quests.GetValueOrDefault(pilot.Chore) is not { Kind: QuestKind.Hunt } quest || !Story.Quests.Is(quest.Number, 1) || Story.Quests.Caught(quest)) return false;
        var encounters = TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(_folder, "..", "battaglia", "tabelle", "EncountData.tbb")));
        var wanted = quest.Needs.Where(n => n.What == QuestNeed.Foe && Story.Quests.Beaten(quest.Number, n.Number) < n.Many).Select(n => n.Number).ToHashSet();
        bool Among(int group) => Formation.Read(group, encounters.Tables[2].Row(group)).Demons.Any(wanted.Contains);
        double Share(EncounterArea a) => (double)a.Groups.Where(g => Among(g.Group)).Sum(g => g.Weight) / a.Groups.Sum(g => g.Weight);
        var all = EncounterArea.ReadAll(encounters);
        var lair = all.Where(a => Prepared(a.Map, a.Part) && MazeOf(a.Map, a.Part) == null && _landings.Any(l => l.Map == a.Map && l.Part == a.Part) && EncounterArea.Choose(all, a.Map, a.Part, Raised) == a && Share(a) > 0).MaxBy(Share);
        if (lair == null) return false;
        if (_map == lair.Map && _zone == lair.Part) return true;
        GD.Print($"[pilota] caccia: {string.Join(", ", wanted)} in mappa {lair.Map}, zona {lair.Part} ({Share(lair):P0} degli incontri)");
        var landing = _landings.First(l => l.Map == lair.Map && l.Part == lair.Part);
        Move(landing.Map, landing.Part);
        Settle(landing.At, landing.Facing);
        return true;
    }

    /// <summary>Non c'è altro da fare. Se mancano gli oggetti si danno a mano, una volta, e si riguarda: qualcuno li può volere di persona. Se no, averli in borsa basta: al banco si portano.</summary>
    private void Wrap(Pilot pilot)
    {
        if (_needed.Length + _joining.Length > 0 && !_handed)
        {
            bool found = Has;
            _handed = true;
            foreach (var (item, many) in _needed) Story.Give(item, Math.Max(0, many - Story.Bag.GetValueOrDefault(item)));
            foreach (int demon in _joining) _director.Stage.Recruit(demon);
            GD.Print($"[pilota] incarico {pilot.Chore}: oggetti {(found ? "trovati" : "dati a mano")}");
            Afresh(pilot);
            return;
        }
        if (Before(pilot.Chore) is { Length: > 0 } first)
        {
            foreach (int quest in first) { Story.Quests.Give(quest, begins: true); Story.Quests.End(quest); }
            GD.Print($"[pilota] incarico {pilot.Chore}: chi lo dà guarda anche {string.Join(", ", first)}: si danno per fatti");
            Afresh(pilot);
            return;
        }
        bool enough = _needed.Length + _joining.Length > 0 && Has && _director.Stage.Quests[pilot.Chore].Hall != 0; // se no lo vuole una persona, e doveva riuscirci
        GD.Print($"[pilota] incarico {pilot.Chore}: niente più da fare{(enough ? ", c'è tutto: si porta al banco" : "")}; punto {Story.Quests.StepOf(pilot.Chore)}");
        if (enough && Viewer.Argument("salta") == null && _director.Stage.Quests[pilot.Chore].Hall > 0) pilot.Follow($"evento Bar {_director.Stage.Quests[pilot.Chore].Hall}");
        else pilot.Skip(enough);
    }

    /// <summary>Tutto si può riprovare, anche le scene già sentite: qualcosa è cambiato.</summary>
    private static void Afresh(Pilot pilot)
    {
        _staged.RemoveWhere(k => !k.StartsWith("preso "));
        pilot.Heard.Clear();
    }

    /// <summary>Gli incarichi che lo script di questo vuole già fatti (064, domanda 3) e non lo sono.</summary>
    private int[] Before(int number)
    {
        if (!GameFiles.Exists(ScenesOf(number)) || Story.Quests.Is(number, 3)) return Array.Empty<int>();
        var code = Flw0File.Parse(GameFiles.ReadAllBytes(ScenesOf(number))).Code;
        return Enumerable.Range(2, code.Count - 2).Where(i => code[i].Op == Op.Comm && code[i].Operand == 0x64 && code[i - 1].Op == Op.PushIS && code[i - 2] is { Op: Op.PushIS, Operand: 3 })
            .Select(i => (int)code[i - 1].Operand).Where(q => q != number && _director.Stage.Quests.ContainsKey(q) && !Story.Quests.Is(q, 3)).Distinct().ToArray();
    }

    /// <summary>Sulla mappa non c'è niente: la prossima scena la fa partire qualcuno in città, o alla taverna. Qui comincia da sé, nell'ordine del suo file; una volta per bandiere.</summary>
    private bool Tell(Pilot pilot)
    {
        string file = ScenesOf(pilot.Chore);
        if (!GameFiles.Exists(file)) return false;
        var quest = _director.Stage.Quests.GetValueOrDefault(pilot.Chore);
        foreach (string scene in Flw0File.Parse(GameFiles.ReadAllBytes(file)).Procedures.Select(p => p.Name).Where(_director.Knows))
        {
            if (scene == quest?.Mourns || scene == quest?.Quits) continue; // quelle di chi rinuncia: rimettono tutto da capo
            if (pilot.Heard.Contains(scene) || !_staged.Add($"{scene} {Story.Defeats}")) continue;
            GD.Print($"[pilota] compito: {scene}, fatta partire da qui");
            _director.Start(scene);
            return true;
        }
        return false;
    }

    /// <summary>Quante volte si torna da una guardia: per strada ci si imbatte in altri, e intanto lei si sposta.</summary>
    private const int Patient = 10;

    /// <returns>Falso se non c'è più niente da fare.</returns>
    private bool Leap(Pilot pilot)
    {
        int Tried(Task t) => Enumerable.Range(0, Patient).TakeWhile(n => _staged.Contains($"compito {t.What} {t.At} {Story.Flags.Count} {Story.Defeats} {n}")).Count();
        var next = Tasks(pilot.Chore).Where(t => Tried(t) < (t.What.StartsWith("guardia") ? Patient : 3)).OrderBy(Tried).ThenBy(t => t.Map == _map && (t.Part == _zone || t.Part == 0) ? 0 : 1).FirstOrDefault();
        if (next == null) return Tell(pilot);
        int times = Tried(next);
        _staged.Add($"compito {next.What} {next.At} {Story.Flags.Count} {Story.Defeats} {times}");
        // Una guardia con Flynn addosso non compare finché lui non si sposta (0x001F96A8): le si arriva sempre da lontano.
        bool guard = next.What.StartsWith("guardia"), here = (!guard || (next.At - _walker.Body).Length() > 600) && next.Map == _map && (next.Part == _zone || next.Part == 0);
        // Alla prima dall'ingresso più vicino, poi dagli altri: quello più vicino può stare dall'altra parte di un muro.
        var ways = _landings.Where(l => l.Map == next.Map && (next.Part == 0 || l.Part == next.Part) && Prepared(l.Map, l.Part)).OrderBy(l => guard && (l.At - next.At).Length() < 600 ? 1 : 0).ThenBy(l => (l.At - next.At).LengthSquared()).ToArray();
        IReadOnlyList<Point> way = here ? Paths().Route(_walker.Body, next.At, 300) : null;
        foreach (var l in ways.Skip(way == null ? 0 : ways.Length))
        {
            if (_map != l.Map || _zone != l.Part) Move(l.Map, l.Part);
            Settle(l.At, l.Facing);
            if ((way = Paths().Route(_walker.Body, next.At, 300)) != null) break;
        }
        // Dove si arriva solo in barca, o da un passaggio che la storia non ha aperto, lo si posa lì intorno.
        if (way == null && WorldRegion.Has(next.Map) && next.Part > 0 && (_map, _zone) != (next.Map, next.Part)) Move(next.Map, next.Part); // in una parte del mondo si entra anche dal bordo
        for (int turn = 0; way == null && Wide && turn < 24; turn++)
        {
            var beside = next.At + new Point(MathF.Sin(turn * MathF.PI / 4), 0, MathF.Cos(turn * MathF.PI / 4)) * (900 - 250 * (turn / 8));
            Settle(beside, 0);
            way = Paths().Route(_walker.Body, next.At, 300);
            if (way != null) GD.Print($"[pilota] posato accanto, a {beside}");
        }
        GD.Print($"[pilota] compito: {next.What} in mappa {next.Map}, zona {next.Part}, a {next.At}{(way == null ? ": non ci si arriva da nessun ingresso" : "")}");
        if (_director is { Running: true }) return true; // è partita la scena d'arrivo
        if (way != null) { Follow(way.Count > 0 ? way : new[] { next.At }, next.Door); if (next.Door == null) _mark = next.At; }
        return true;
    }
}
