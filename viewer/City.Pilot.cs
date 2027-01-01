using System;
using System.Linq;
using Burroughs.Events;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>The city for the automatic player: it chooses the place or the person the pilot script says.</summary>
public partial class City
{
    private int _waited;
    private bool _back;
    internal string Told => $"schermata {_town.Map?.Number} {_town.Phase}, {_town.Place?.Name}, {_director.At}, testo {_director.Stage.Message?.Alpha} {_director.Stage.Choice?.Options.Count}, taverna {_tavern?.Phase}";

    internal void Drive(Pilot pilot)
    {
        if (Fights) { if (_battle is { Visible: true }) _battle.Drive(pilot); return; }
        if (pilot.Browses && (Camps || Chooses))
        {
            if (pilot.Beat(pilot.Pace) && pilot.Keys(_camp, Camp)) pilot.Done();
            return;
        }
        if (pilot.Verb == "sfida" && Chooses && !Camps) { if (pilot.Beat() && pilot.Tries(_director.Stage.Quests)) pilot.Done(); return; }
        if (pilot.Verb == "fondi" && (Camps || Chooses))
        {
            if (pilot.Beat(12) && pilot.Blends(_camp, Camp)) pilot.Done();
            return;
        }
        if (pilot.Verb == "incarichi" && _tavern?.Phase is Tavern.Phases.Choosing or Tavern.Phases.Reading)
        {
            // Y from K's menu; with `b` at the end it leaves on its own, otherwise running out of presses closes it.
            if (Camps ? pilot.Beat(12) && pilot.Keys(_camp, Compare) : pilot.Left()) pilot.Done();
            else if (_tavern.Phase == Tavern.Phases.Choosing && _director.Stage.Choice is { Ready: true } && pilot.Beat()) Compare();
            return;
        }
        if (Camps) { Hand(pilot); return; }
        if (_gone || pilot.Talk(_director)) { _waited = 0; return; }
        pilot.Look((_town.Map?.Number, _town.Phase, _tavern?.Phase), 40);
        if (!pilot.Beat()) return;
        if (_tavern != null) { Drink(pilot); return; }
        if (_counter != null) { Shop(pilot); return; }
        if (_town.Phase == Town.Phases.Meeting)
        {
            if (_director.Stage.Choice is not { Ready: true }) return;
            int at = pilot.Verb == "città" ? _town.People.ToList().FindIndex(p => Named(p[0].Procedure, pilot.Rest)) : -1;
            if (at < 0) No(); else if (at != _town.Facing) Next(); else { Yes(); pilot.Done(); }
            return;
        }
        if (_town.Phase != Town.Phases.Choosing || ++_waited < 3) return;
        if (AtHome) pilot.Outfit(8, System.IO.Path.Combine(_folder, "..")); // the Mikado armory
        if (pilot.Resting && Party.Squad.All(f => f.Astray || f.Hp == f.MaxHp && f.Mp == f.MaxMp)) (pilot.Resting, _back) = (false, true);
        if (pilot.Resting && _town.Toward(p => p.Kind == PlaceKind.Rest) == null && _town.Toward(_town.Tells) != null)
        {
            // The story first: until it has moved forward there is no sleeping here, and no leveling up while wounded. Sometimes it cannot even leave: then it goes to hear it.
            (pilot.Resting, _back) = (false, true);
            if (pilot.Verb == "livello" && Party.Squad.Any(f => !f.Standing)) pilot.Done();
        }
        if (pilot.Resting || _back && pilot.Verb is not ("evento" or "posto" or "città" or "taverna" or "viaggia"))
        {
            if ((_town.Toward(p => p.Kind == (pilot.Resting ? PlaceKind.Rest : PlaceKind.Dungeon)) ?? _town.Toward(_town.Tells)) is not { } bed) { pilot.Fail("non c'è un letto, o la strada per Naraku"); return; }
            if (bed != _town.Place) { Next(); return; }
            Yes();
            _waited = 0;
            return;
        }
        if (pilot.Verb is "evento" or "posto" or "taverna" or "viaggia")
        {
            bool Wanted(CityPlace p) => pilot.Verb == "taverna" ? p.Kind == PlaceKind.Tavern : pilot.Verb == "viaggia" ? p.Kind == PlaceKind.Terminal : pilot.Verb == "evento" ? _town.Tells(p) && !pilot.Heard.Contains(p.Name) : Named(p.Name, pilot.Rest);
            // A person first goes where they have never been: only someone who no longer knows where to go does the same place twice in a row.
            bool Fresh(CityPlace p) => Pilot.Human && pilot.Verb == "evento" && !pilot.Been.Contains(p.Name);
            if ((_town.Toward(p => Fresh(p) && Wanted(p)) ?? _town.Toward(p => Fresh(p) && p.Kind == PlaceKind.Dungeon) ?? _town.Toward(Wanted) ?? (pilot.Verb == "evento" ? _town.Toward(p => p.Kind == PlaceKind.Dungeon && !pilot.Heard.Contains(p.Name)) ?? _town.Toward(p => p.Kind == PlaceKind.Dungeon && Named(p.Name, "Naraku")) : null)) is not { } way) { pilot.Fail($"da qui non c'è niente così: {string.Join(", ", _town.Places.Select(p => $"{p.Name} {p.Kind}"))}"); return; }
            if (way != _town.Place) { Next(); return; }
            Yes();
            pilot.Been.Add(way.Name);
            if (pilot.Verb == "evento" && way.Kind == PlaceKind.Dungeon) pilot.Heard.Add(way.Name); // already been: somewhere else next time
            if (Wanted(way)) { Godot.GD.Print($"[pilota] in città: {way.Name}"); if (pilot.Verb == "evento") pilot.Heard.Add(way.Name); if (pilot.Verb is not ("taverna" or "viaggia")) pilot.Done(); }
            _waited = 0;
            return;
        }
        if (!_back && pilot.Verb is "livello" or "demoni" or "vinte" or "oggetto" or "fondi" or "fruga" or "vai") { _back = true; return; } // these verbs need the field: leave the city first
        if (pilot.Own) return;
        if (pilot.Verb != "città") { pilot.Fail($"qui siamo in città, schermata {_town.Map.Number}: {string.Join(", ", _town.Places.Select(p => p.Name))}"); return; }
        int place = _town.Places.ToList().FindIndex(p => Named(p.Name, pilot.Rest));
        bool far = place < 0 && _town.Toward(p => Named(p.Name, pilot.Rest)) is { } step && (place = _town.Places.ToList().IndexOf(step)) >= 0; // it is on another screen
        if (place < 0) { pilot.Fail($"questo posto non c'è: {string.Join(", ", _town.Places.Select(p => p.Name))}"); return; }
        if (place != _town.Chosen) { Next(); return; }
        Yes();
        if (!far) pilot.Done();
        _waited = 0;
    }

    private static bool Named(string name, string wanted) => name.StartsWith(wanted, StringComparison.OrdinalIgnoreCase);

    /// <summary>The hand-in screen: always the one never done, if there is one; with `taverna` and another number, or once that row is done, it leaves.</summary>
    private void Hand(Pilot pilot)
    {
        if (!pilot.Beat(12) || !_camp.Listens) return;
        if (_tavern?.Phase != Tavern.Phases.Listing || _delivered) { _delivered = false; _camp.Back(); return; }
        if (_camp.Untold()) { _delivered = true; pilot.Snap("consegna"); _camp.Accept(); } else _camp.Move(0, 1);
    }
    private bool _delivered;

    /// <summary>Which menu entry gets to talk with whoever is there. The numbers are Mikado's everywhere: in Tokyo the healing comes first, which in the pilot script is `taverna -1`.</summary>
    private const int Talking = 1, Delivering = 2;

    /// <summary>In the tavern: the entry the pilot script says; any other line makes it leave.</summary>
    private void Drink(Pilot pilot)
    {
        if (pilot.Order == $"evento Bar {_tavern.Hall}") pilot.Done();
        if (_tavern.Phase == Tavern.Phases.Paying) { if (_director.Guess() is not "ui_accept" and var key) _director.Hear(key); else Yes(); return; } // a demon that whispers also wants Y and down
        if (_tavern.Phase == Tavern.Phases.Ranking) { if (pilot.Beat(25)) { pilot.Snap("lavagna"); Yes(); } return; }
        if (_director.Stage.Choice is not { Ready: true } choice) return;
        if (_tavern.Phase == Tavern.Phases.Proposing) { pilot.Snap("cura"); Yes(); return; }
        // What is in the bag and is awaited here gets handed in, as anyone would: once per list.
        string owed = $"consegna {_tavern.Hall} {string.Join(' ', _tavern.Ready.Select(q => q.Number))}";
        if (_tavern.Phase == Tavern.Phases.Choosing && _tavern.Ready.Length > 0 && !pilot.Heard.Contains(owed))
        {
            if (choice.Chosen != Delivering + _tavern.First) Next(); else { Yes(); pilot.Heard.Add(owed); Godot.GD.Print($"[pilota] {owed}"); }
            return;
        }
        if (pilot.Tells)
        {
            // When looking for the story it talks to everyone, once per flag.
            string Known(Patron who) => $"{_tavern.Hall}/{who.Procedure}";
            int next = Array.FindIndex(_tavern.People, p => !pilot.Heard.Contains(Known(p)));
            if (_tavern.Phase == Tavern.Phases.Picking)
            {
                if (next < 0) No(); else if (choice.Chosen != next) Next(); else { Godot.GD.Print($"[pilota] parla con {_tavern.People[next].Name} ({_tavern.People[next].Procedure})"); pilot.Heard.Add(Known(_tavern.People[next])); Yes(); }
                return;
            }
            if (_tavern.Phase != Tavern.Phases.Choosing) return;
            if (next < 0) No(); else if (choice.Chosen != Talking + _tavern.First) Next(); else Yes();
            return;
        }
        if (_tavern.Phase != Tavern.Phases.Choosing) return;
        // A real player, passing a counter with the party in pieces, pays for the healing.
        if (!Pilot.Filmed && _tavern.Heals && Story.Macca >= Tavern.Fee && Party.Squad.Count(f => !f.Hero && !f.Astray && !f.Standing) * 2 >= Party.Followers && Party.Followers > 0)
        {
            if (choice.Chosen != 0) Next(); else Yes();
            return;
        }
        if (pilot.Verb != "taverna") No();
        else if (choice.Chosen != pilot.Number + _tavern.First) Next();
        else { Yes(); pilot.Done(); }
    }

    /// <summary>At the counter: `compra THING N`, among what is under the first entry; any other line makes it leave.</summary>
    private void Shop(Pilot pilot)
    {
        var (c, wanted) = (_counter, pilot.Rest);
        int space = wanted.LastIndexOf(' ');
        if (c.Answered || c.Phase is Counter.Phases.Choosing or Counter.Phases.Sorting or Counter.Phases.Confirming or Counter.Phases.Fitting && _director.Stage.Choice is not { Ready: true }) return;
        if (c.Phase is Counter.Phases.Admiring or Counter.Phases.Appraising or Counter.Phases.Paying or Counter.Phases.Thanking or Counter.Phases.Parting) Yes();
        else if (pilot.Verb != "compra") No();
        else if (space < 0 || !int.TryParse(wanted[(space + 1)..], out int many)) pilot.Fail("compra vuole un nome e un numero");
        else if (c.Phase is Counter.Phases.Choosing or Counter.Phases.Sorting) Yes();
        else if (c.Phase == Counter.Phases.Browsing)
        {
            int at = c.Rows.ToList().FindIndex(r => Named(r.What.Name, wanted[..space]));
            if (at < 0 || c.Rows[at].Most < many) pilot.Fail(at < 0 ? $"qui non c'è: {string.Join(", ", c.Rows.Select(r => r.What.Name))}" : $"al massimo {c.Rows[at].Most}");
            else if (at != c.Row) Next();
            else Yes();
        }
        else if (c.Phase == Counter.Phases.Counting) { if (c.Count != many) { if (!Fingers.Tap(-1)) Move(-1); } else Yes(); }
        else if (c.Phase == Counter.Phases.Confirming) { Yes(); if (c.Answered || c.Phase != Counter.Phases.Confirming) pilot.Done(); }
        else if (c.Phase == Counter.Phases.Fitting) No();
    }

    // With fingers, if the game is played that way; otherwise directly.
    private void Yes() { if (!Fingers.Tap(Touch.PadPart.A)) Accept(); }
    private void No() { if (!Fingers.Tap(Touch.PadPart.B)) Back(); }
    private void Next() { if (!Fingers.Tap(1)) Move(1); }
}
