using System;
using System.Linq;
using Burroughs.Events;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>La città per chi gioca da solo: sceglie il posto o la persona che dice il copione.</summary>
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
            // Y dal menu di K; con `b` in fondo si esce da sé, se no la chiude la fine dei tasti.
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
        if (AtHome) pilot.Outfit(8, System.IO.Path.Combine(_folder, "..")); // il fabbro di Mikado
        if (pilot.Resting && Party.Squad.All(f => f.Astray || f.Hp == f.MaxHp && f.Mp == f.MaxMp)) (pilot.Resting, _back) = (false, true);
        if (pilot.Resting && _town.Toward(p => p.Kind == PlaceKind.Rest) == null && _town.Toward(_town.Tells) != null)
        {
            // Prima la storia: finché non è andata avanti qui non si dorme, e feriti non si cresce. Certe volte nemmeno si esce: allora si va a sentirla.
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
            // Una persona va prima dove non è mai stata: lo stesso posto due volte di fila lo rifà solo chi non sa più dove andare.
            bool Fresh(CityPlace p) => Pilot.Human && pilot.Verb == "evento" && !pilot.Been.Contains(p.Name);
            if ((_town.Toward(p => Fresh(p) && Wanted(p)) ?? _town.Toward(p => Fresh(p) && p.Kind == PlaceKind.Dungeon) ?? _town.Toward(Wanted) ?? (pilot.Verb == "evento" ? _town.Toward(p => p.Kind == PlaceKind.Dungeon && !pilot.Heard.Contains(p.Name)) ?? _town.Toward(p => p.Kind == PlaceKind.Dungeon && Named(p.Name, "Naraku")) : null)) is not { } way) { pilot.Fail($"da qui non c'è niente così: {string.Join(", ", _town.Places.Select(p => $"{p.Name} {p.Kind}"))}"); return; }
            if (way != _town.Place) { Next(); return; }
            Yes();
            pilot.Been.Add(way.Name);
            if (pilot.Verb == "evento" && way.Kind == PlaceKind.Dungeon) pilot.Heard.Add(way.Name); // già stati: la prossima volta altrove
            if (Wanted(way)) { Godot.GD.Print($"[pilota] in città: {way.Name}"); if (pilot.Verb == "evento") pilot.Heard.Add(way.Name); if (pilot.Verb is not ("taverna" or "viaggia")) pilot.Done(); }
            _waited = 0;
            return;
        }
        if (!_back && pilot.Verb is "livello" or "demoni" or "vinte" or "oggetto" or "fondi" or "fruga" or "vai") { _back = true; return; } // si fanno fuori
        if (pilot.Own) return;
        if (pilot.Verb != "città") { pilot.Fail($"qui siamo in città, schermata {_town.Map.Number}: {string.Join(", ", _town.Places.Select(p => p.Name))}"); return; }
        int place = _town.Places.ToList().FindIndex(p => Named(p.Name, pilot.Rest));
        bool far = place < 0 && _town.Toward(p => Named(p.Name, pilot.Rest)) is { } step && (place = _town.Places.ToList().IndexOf(step)) >= 0; // sta in un'altra schermata
        if (place < 0) { pilot.Fail($"questo posto non c'è: {string.Join(", ", _town.Places.Select(p => p.Name))}"); return; }
        if (place != _town.Chosen) { Next(); return; }
        Yes();
        if (!far) pilot.Done();
        _waited = 0;
    }

    private static bool Named(string name, string wanted) => name.StartsWith(wanted, StringComparison.OrdinalIgnoreCase);

    /// <summary>La schermata delle consegne: sempre quella che non è mai stata fatta, se c'è; con `taverna` e un altro numero, o finita quella riga, si esce.</summary>
    private void Hand(Pilot pilot)
    {
        if (!pilot.Beat(12) || !_camp.Listens) return;
        if (_tavern?.Phase != Tavern.Phases.Listing || _delivered) { _delivered = false; _camp.Back(); return; }
        if (_camp.Untold()) { _delivered = true; pilot.Snap("consegna"); _camp.Accept(); } else _camp.Move(0, 1);
    }
    private bool _delivered;

    /// <summary>Quale voce del menu fa parlare con chi c'è. I numeri sono quelli di Mikado dappertutto: a Tokyo c'è prima la cura, che nel copione è `taverna -1`.</summary>
    private const int Talking = 1, Delivering = 2;

    /// <summary>In taverna: la voce che dice il copione; qualunque altra riga fa uscire.</summary>
    private void Drink(Pilot pilot)
    {
        if (pilot.Order == $"evento Bar {_tavern.Hall}") pilot.Done();
        if (_tavern.Phase == Tavern.Phases.Paying) { if (_director.Guess() is not "ui_accept" and var key) _director.Hear(key); else Yes(); return; } // un demone che sussurra vuole anche Y e giù
        if (_tavern.Phase == Tavern.Phases.Ranking) { if (pilot.Beat(25)) { pilot.Snap("lavagna"); Yes(); } return; }
        if (_director.Stage.Choice is not { Ready: true } choice) return;
        if (_tavern.Phase == Tavern.Phases.Proposing) { pilot.Snap("cura"); Yes(); return; }
        // Ciò che si ha in borsa e qui aspettano si consegna, come farebbe chiunque: una volta per elenco.
        string owed = $"consegna {_tavern.Hall} {string.Join(' ', _tavern.Ready.Select(q => q.Number))}";
        if (_tavern.Phase == Tavern.Phases.Choosing && _tavern.Ready.Length > 0 && !pilot.Heard.Contains(owed))
        {
            if (choice.Chosen != Delivering + _tavern.First) Next(); else { Yes(); pilot.Heard.Add(owed); Godot.GD.Print($"[pilota] {owed}"); }
            return;
        }
        if (pilot.Tells)
        {
            // Cercando la storia si parla con tutti, una volta per bandiera.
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
        // Chi gioca sul serio, passando da un banco con la squadra a pezzi, la cura la paga.
        if (!Pilot.Filmed && _tavern.Heals && Story.Macca >= Tavern.Fee && Party.Squad.Count(f => !f.Hero && !f.Astray && !f.Standing) * 2 >= Party.Followers && Party.Followers > 0)
        {
            if (choice.Chosen != 0) Next(); else Yes();
            return;
        }
        if (pilot.Verb != "taverna") No();
        else if (choice.Chosen != pilot.Number + _tavern.First) Next();
        else { Yes(); pilot.Done(); }
    }

    /// <summary>Al banco: `compra COSA N`, fra ciò che sta sotto la prima voce; qualunque altra riga fa uscire.</summary>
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

    // Con le dita, se si gioca così; se no direttamente.
    private void Yes() { if (!Fingers.Tap(Touch.PadPart.A)) Accept(); }
    private void No() { if (!Fingers.Tap(Touch.PadPart.B)) Back(); }
    private void Next() { if (!Fingers.Tap(1)) Move(1); }
}
