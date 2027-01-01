using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;
using Touch;

namespace Burroughs.Viewer;

/// <summary>The battle for whoever plays on their own: negotiates if looking for companions, and otherwise does what the tactics say (<see cref="Tactician"/>).</summary>
public partial class Battle
{
    /// <summary>Where we are, as told by one who stops: turn, icons, who is left, what is being waited for.</summary>
    internal string Doing => _battle == null || _menu == null ? "battaglia che comincia"
        : $"battaglia: turno {_battle.Turn}, {(_menu.EnemyTurn ? "loro" : "nostro")}, icone {_icons.Total}, pagina {_menu.Now}{(_menu.Playing ? " in corso" : "")}, "
        + string.Join(", ", _foes.Concat(_party).Select(f => $"{f.Name} {f.Hp}/{f.MaxHp}")) + (_tale is { Running: true } ? $", racconto {_tale.At}" : "") + (_banner?.Speaks == true ? ", avviso" : "") + (_over ? ", finita" : "");

    internal void Drive(Pilot pilot)
    {
        if (!Visible || !pilot.Beat(Pilot.Filmed ? 14 : 4)) return;
        pilot.Moves();
        if (_menu != null) pilot.Look((_menu.Now, _menu.Actor?.Name), _menu.Now == BattleMenu.Page.Quiet ? 0 : 16);
        if (Fingers.Fake)
        {
            if (_bench is { Opened: true }) Fingers.Tap(PadPart.A); // revive Flynn: the cursor is already on him
            else if (_menu is { Now: BattleMenu.Page.Commands or BattleMenu.Page.Skills, Playing: false } && !_over && _tale is not { Running: true } && _result is not { Open: true })
                _menu.Decide(pilot.Scouts, pilot.Homeward);
            else if (_menu is { Playing: true }) { if (!Pilot.Filmed || _menu.Ready) _menu.Play(); }
            else if (Asking is { } asks && _answer != (asks.Hero ? 1 : 0)) Fingers.Tap(PadPart.Cross, Godot.Vector2.Left);
            else if (_tale is not { Running: true } && _result is { Open: true } && _result.Guess() is not "ui_accept" and var key) { if (key == "ui_y") Fingers.Tap(PadPart.Y); else Fingers.Tap(PadPart.Cross, Godot.Vector2.Down); }
            else if (_tale is { Running: true } || _result is { Open: true } || _over) Fingers.Tap(PadPart.A);
            else if (_menu is { Now: BattleMenu.Page.Target }) Fingers.Tap(PadPart.B); // one hit too many opened a page: go back
        }
        else if (_tale is { Running: true } && Pilot.Human) _tale.Read(pilot);
        else if (_tale is { Running: true }) _tale.Hear("ui_accept");
        else if (_result is { Open: true }) { if (!_result.Allot()) _result.Hear(_result.Guess()); }
        else if (Asking is { } who) Decide(who.Hero ? 1 : 0);
        else if (_over) { if (!_celebrates && _ending != Ending.Lost) Leave(); }
        else if (_menu is { Playing: true }) { if (!Pilot.Filmed || _menu.Ready) _menu.Play(); }
        else if (_menu is { Now: BattleMenu.Page.Commands or BattleMenu.Page.Skills })
            _menu.Decide(pilot.Scouts, pilot.Homeward); // left to its own choices it would not get far
    }
}

public partial class BattleMenu
{
    /// <summary>Decides by itself: runs away if it must, talks if looking for companions, otherwise the most valuable move.</summary>
    internal void Decide(bool scouts, bool homeward = false)
    {
        if ((Pilot.Flees > 0 || homeward) && FleeChance() != null && Actor.Hero) { if (Pilot.Flees > 0) Pilot.Flees--; Chosen?.Invoke(Actor, new Order(Flee: true), Array.Empty<Fighter>()); return; }
        if (Fills?.Invoke() == true) return;
        var open = (_bag, _talk);
        (_bag, _talk) = (false, false);
        var (command, choice, targets) = Weigh(scouts);
        (_bag, _talk) = open;
        Take(command, command == 3, choice, targets);
    }

    internal Func<bool> Fills;

    private (int Command, Choice Choice, IReadOnlyList<Fighter> Targets) Weigh(bool scouts)
    {
        var actor = Actor;
        // Recruiting needs Scout: a player buys it from the menu, the pilot as soon as it needs it.
        if (scouts && !Bought(FirstOffer) && Burroughs.Viewer.Party.Apps.FirstOrDefault(a => a.Id == FirstOffer) is { } scout && Story.Now.Buy(scout)) Godot.GD.Print($"[pilota] App {scout.Name}, restano {Story.Now.AppPoints} punti");
        if (Pilot.Offer >= 0 && Talks && actor.Hero && Offers.FirstOrDefault(o => (int?)o.Order.Talk == Pilot.Offer) is { } offer && Enemies.FirstOrDefault(e => !Deaf.Contains(e)) is { } heard) return (4, offer, new[] { heard });
        // Those already with us leave, and those above Flynn's level do not accept: with them it is wasted breath.
        if (scouts && Talks && Raised(TalkShown) && Offers.Length > 0 && actor.Hero && Enemies.Where(e => !Deaf.Contains(e) && e.Level <= actor.Level && (Pilot.Worthy(e.Level) || Burroughs.Viewer.Party.Followers < 2) && Burroughs.Viewer.Party.Squad.All(f => f.Name != e.Name)).MinBy(e => e.Hp) is { } wanted) return (4, Offers[0], new[] { wanted });
        // Everything else is decided by the tactics: Press Turn, healing, buffs. The best move, or in front of an audience one of the best: there one does not play perfectly.
        _bag = true;
        var items = actor.Handles() ? Items().Where(c => !c.Grey).ToArray() : Array.Empty<Choice>();
        _bag = false;
        var moves = Moves();
        var ploy = Tactics(actor, items.Select(c => (c.Order.Item, c.Order.Skill))).Where(p => p.Passes || p.Item != null || !Of(p, moves).Grey)
            .MaxBy(p => p.Worth * (Pilot.Human ? 0.95 + 0.1 * Pilot.Whim.NextDouble() : 1));
        return ploy.Passes ? (Passes, null, ploy.Targets) : ploy.Item != null ? (3, items.First(c => c.Order.Item == ploy.Item), ploy.Targets) : (1, Of(ploy, moves), ploy.Targets);
        static Choice Of(Ploy p, IEnumerable<Choice> all) => all.First(c => c.Order.Skill == p.Skill && c.Order.Gun == p.Gun);
    }

    /// <summary>What suits the one whose turn it is, with the items they can use: all the moves with their value (<see cref="Tactician"/>).</summary>
    internal Func<Fighter, IEnumerable<(Item, Skill)>, IReadOnlyList<Ploy>> Tactics;
    /// <summary>The command that hands the turn to the next one.</summary>
    private const int Passes = 8;

    /// <summary>Those it is useless to talk to: they said no without costing the turn, and would do so forever.</summary>
    internal HashSet<Fighter> Deaf { get; } = new();
    private readonly Queue<Action> _steps = new();
    internal bool Playing => _steps.Count > 0;
    internal void Play() { _steps.Dequeue()(); Refresh(); }

    /// <summary>Makes the chosen move: at once, or going through the menus if someone is watching.</summary>
    private void Take(int command, bool bag, Choice choice, IReadOnlyList<Fighter> targets)
    {
        var (actor, talk) = (Actor, command == 4);
        if (Fingers.Fake)
        {
            // One real move at a time, looking at where we are: a lost key press is pressed again.
            _steps.Clear();
            _steps.Enqueue(Press);
            return;
            void Press()
            {
                if (Now == Page.Quiet) return;
                bool done = false;
                if (Now == Page.Skills && CommandsOf(actor)[_command].Id != command) Fingers.Tap(PadPart.Cross, Godot.Vector2.Right); // from the list to the command next to it
                else if (Now == Page.Commands) { if (CommandsOf(actor)[_command].Id != command) Fingers.Tap(PadPart.Cross, Godot.Vector2.Right); else { Fingers.Tap(PadPart.A); done = command == Passes; } }
                else if (Now == Page.Skills) { if (Picked.Name != choice.Name) Fingers.Tap(1); else Fingers.Tap(PadPart.A); }
                else if (!Wide && Aimable[_target] != targets[0]) // one that hits everyone is just confirmed
                    Fingers.Tap(PadPart.Cross, Godot.Vector2.Right);
                else { Fingers.Tap(PadPart.A); done = true; }
                if (!done) _steps.Enqueue(Press);
            }
        }
        if (!Pilot.Filmed) { Chosen?.Invoke(actor, choice?.Order, targets); return; }
        var commands = CommandsOf(actor);
        var whim = Pilot.Whim;
        void Go(int at) => _steps.Enqueue(() => Leave(at - _command));
        // A player also looks at the rest: one command further and then back, one row past the one they want.
        if (Pilot.Human && whim.Next(4) == 0 && commands.Count > 1) { Go(1); if (whim.Next(2) == 0 && commands.Count > 2) { Go(2); Go(1); } Go(0); }
        for (int i = 1; i <= commands.TakeWhile(c => c.Id != command).Count(); i++) Go(i);
        if (command == Passes) { _steps.Enqueue(() => { }); _steps.Enqueue(() => Chosen?.Invoke(actor, null, targets)); return; }
        if (_steps.Count > 0 || Now != Page.Skills || (bag, talk) != (_bag, _talk)) _steps.Enqueue(() => List(bag, talk)); // it starts already inside Skill
        var list = talk ? Offers : bag ? Items() : Moves();
        int row = list.TakeWhile(c => c.Name != choice.Name).Count();
        int beyond = row + 1 < list.Count() && Pilot.Human && whim.Next(3) == 0 ? row + 1 : row;
        for (int i = 1; i <= beyond; i++) { int at = i; _steps.Enqueue(() => { _skill = at; _top = Math.Clamp(_top, Math.Max(0, at - RowsShown + 1), at); }); }
        if (beyond > row) _steps.Enqueue(() => { _skill = row; _top = Math.Clamp(_top, Math.Max(0, row - RowsShown + 1), row); });
        if (choice.Reach is Reach.OneFoe or Reach.OneAlly) _steps.Enqueue(() => { Now = Page.Target; _target = Math.Max(0, Aimable.ToList().IndexOf(targets[0])); Arrange(); });
        _steps.Enqueue(() => { });
        _steps.Enqueue(() => Chosen?.Invoke(actor, choice.Order, targets));
    }
}
