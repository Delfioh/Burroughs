using System;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>Who comes in and who goes out in the middle of a battle, and the battle that goes on by itself.</summary>
public partial class Battle
{
    /// <summary>The party panel, the same as the field menu's.</summary>
    private CampMenu _bench;
    private Fighter[] _posted = Array.Empty<Fighter>();
    /// <summary>The panel covers the commands: the game's ones leave the scene before it comes in.</summary>
    private bool _covered;

    private void Swap()
    {
        if (_bench == null) return; // it opens even when there is nobody in the stock: seen in the original
        var who = _menu.Actor;
        _posted = Party.Posts.ToArray();
        _menu.Open(BattleMenu.Page.Quiet);
        _bench.Relieve(who, swapped =>
        {
            if (swapped) Act(who, new BattleMenu.Order(Swap: true), Array.Empty<Fighter>());
            else _menu.Open(BattleMenu.Page.Commands);
        });
    }

    /// <summary>Two of the party, also from the stock, make one that comes in at once.</summary>
    private void Fuse()
    {
        if (_bench == null) return;
        var who = _menu.Actor;
        _posted = Party.Posts.ToArray();
        _menu.Open(BattleMenu.Page.Quiet);
        if (Party.Squad.Count(f => !f.Hero) < 2) _choices.Text = "A fusion needs two demons"; // the panel opens anyway
        _bench.Merge(done =>
        {
            if (done) Act(who, new BattleMenu.Order(Fuse: true), Array.Empty<Fighter>());
            else _menu.Open(BattleMenu.Page.Commands);
        });
    }

    /// <summary>
    /// What can be used also on those in the stock is chosen from the party panel: reviving a fallen one, and calling a demon with Sabbatma or Invitation, which is
    /// like Swap but costs an action (measured in the original; 0x0028D5C4).
    /// </summary>
    private void Summons(BattleMenu.Order order, string name)
    {
        if (_bench == null) return;
        var who = _menu.Actor;
        void Back() => _menu.Open(BattleMenu.Page.Skills);
        _menu.Open(BattleMenu.Page.Quiet);
        if (order.Skill is { Summons: true } call) _bench.Relieve(who, chosen => { if (chosen) Act(who, order, new[] { _bench.Called.Who }); else Back(); }, call);
        else _bench.Raise(name, order.Item, order.Skill, who, on => { if (on != null) Act(who, order, new[] { on }); else Back(); });
    }

    /// <summary>The pilot, as anyone would: with an empty seat and someone standing in the stock, Flynn uses Swap.</summary>
    private bool Fills()
    {
        if (!_menu.Actor.Hero || Party.Posts.ToList().IndexOf(null) is not (>= 0 and var seat) || Party.Squad.Where(f => !f.Hero && f.Standing && f.HpPercent > 30 && !Party.Posts.Contains(f)).MaxBy(f => f.Level) is not { } fresh) return false;
        var who = _menu.Actor;
        _posted = Party.Posts.ToArray();
        if (!Party.Post(fresh, seat)) return false;
        Act(who, new BattleMenu.Order(Swap: true), Array.Empty<Fighter>());
        return true;
    }

    /// <summary>One who is called by Sabbatma or Invitation takes their place: it looks like a Swap.</summary>
    private async System.Threading.Tasks.Task<Fighter> Answers(Fighter who, System.Collections.Generic.IReadOnlyList<Fighter> targets)
    {
        if (_bench?.Called is not { Who: { } fresh } call || !targets.Contains(fresh)) return who;
        var now = _posted = Party.Posts.ToArray();
        now = now.ToArray();
        now[call.Seat] = now[call.Seat] == fresh ? null : fresh; // whoever is already there goes back to the stock, and the seat stays empty
        return await Crosses(who, "chiamata", now, () => Party.Post(fresh, call.Seat)); // only then: Invitation has only just revived it
    }

    private const string SummonCircle = "summon_on"; // 0x004362D4, with its sounds

    /// <summary>
    /// The switch as it is seen (measured in the original): the one leaving the place goes down, the circle opens on the panel and the one arriving rises into it. Returns who counts as
    /// "the one who acted".
    /// </summary>
    private async System.Threading.Tasks.Task<Fighter> Crosses(Fighter who, string how, Fighter[] now, Action seats = null, bool sinks = false)
    {
        var battle = _battle;
        var before = _posted;
        var moved = Enumerable.Range(0, now.Length).Where(i => i < before.Length && now[i] != before[i]).ToArray();
        bool leaves = moved.Any(i => before[i] != null), comes = moved.Any(i => now[i] != null);
        foreach (int i in moved) if (before[i] == null) _menu.Crosses(i + 1, sinks ? BattleMenu.Crossing.Sinks : BattleMenu.Crossing.Blank);
        await Steps(Banners.LabelComes + (leaves ? Beats.SeatLeaves : sinks ? Beats.SinkCircle : Beats.CircleOpens));
        if (battle != _battle || !IsInsideTree()) return who;
        if (!comes) { seats?.Invoke(); who = Replace(who, how); }
        foreach (int i in moved) if (before[i] != null) _menu.Crosses(i + 1, comes ? BattleMenu.Crossing.Out : BattleMenu.Crossing.Empties);
        if (!comes) { await Steps(Beats.TurnAfterReturn); return who; }
        if (leaves) await Steps(Beats.CircleFollows);
        if (battle != _battle || !IsInsideTree()) return who;
        seats?.Invoke();
        who = Replace(who, how);
        foreach (int i in moved)
        {
            _menu.Crosses(i + 1, now[i] != null ? BattleMenu.Crossing.In : BattleMenu.Crossing.Empties);
            if (now[i] != null) StartOn(SummonCircle, now[i], false);
        }
        if (_book?.SoundsOf(SummonCircle) is { } heard) { Later(heard.FirstWaits, heard.First); Later(heard.SecondWaits, heard.Second); }
        await Steps(Beats.TurnFollows);
        return who;
    }

    /// <summary>Swap costs as much as passing (0x003D49C4: order 9, cost 11). The label says "Summon", or "Return" if the seat stays empty.</summary>
    private async System.Threading.Tasks.Task<Fighter> Changes(Fighter who)
    {
        var battle = _battle;
        await Wait(Banners.WeWait / 30.0);
        if (battle != _battle || !IsInsideTree()) return who;
        bool comes = Party.Posts.Where((f, i) => f != null && f != _posted[i]).Any();
        Later(Banners.LabelComes, () => _banner.Label(comes ? "Summon" : "Return", lasts: Banners.LabelStays));
        Later(Banners.LabelComes + Beats.SwapSpends, () => { Spend(Outcome.Passed); _rules.Acted(who); });
        return await Crosses(who, "cambio", Party.Posts.ToArray());
    }

    /// <summary>
    /// A fusion costs like any action (0x003D49C4: order 13). On the panel a green circle opens on one of the parents, the two vanish, and the child is called into the
    /// chosen seat with the "Summon" label; it also takes the turn of whoever was there (measured in the original). Returns who counts as "the one who acted".
    /// </summary>
    private async System.Threading.Tasks.Task<Fighter> Merges(Fighter who)
    {
        var battle = _battle;
        bool Gone() => battle != _battle || !IsInsideTree();
        _banner.ZIndex = 2; // on the 3DS it is on the other screen: here it sits above the panel
        Later(Beats.MeltLabel, () => _banner.Label("Demon Fusion", lasts: Banners.LabelStays));
        Later(Beats.MeltSpends, () => { Spend(Outcome.Normal); _rules.Acted(who); });
        await Steps(Beats.MeltCloses);
        if (IsInstanceValid(_banner)) _banner.ZIndex = 0;
        if (Gone()) return who;
        var before = _posted;
        if (_bench.Fulfil() is not { } union) return who;
        await Steps(Beats.ParentsFade - Beats.MeltCloses);
        if (Gone()) return who;
        var left = before.Select(f => union.Parents.Contains(f) ? null : f).ToArray();
        for (int i = 0; i < before.Length; i++)
        {
            if (before[i] == left[i]) continue;
            _menu.Melts(before[i]);
            _sounds?.Play(FoeFalls);
            _battle.Relieve(before[i], null);
            if (i != union.Seat) _rounds.Relieve(before[i], null);
        }
        GD.Print($"fusione: {string.Join(" + ", union.Parents.Select(p => p.Name))} -> {union.Child.Name}, {(union.Seat < 0 ? "in riserva" : $"posto {union.Seat + 1}")}");
        _party = Party.Afield;
        _menu.Party = _party;
        if (union.Seat < 0) { await Steps(Beats.MeltLeft - Beats.ParentsFade); return who; }
        await Steps(Beats.SeatSinks - Beats.ParentsFade);
        if (Gone()) return who;
        Later(Banners.LabelComes, () => _banner.Label("Summon", lasts: Banners.LabelStays));
        _posted = left;
        var now = left.ToArray();
        now[union.Seat] = union.Child;
        return await Crosses(who, "fusione", now, () =>
        {
            Party.Post(union.Child, union.Seat);
            if (left[union.Seat] == null && before[union.Seat] is { } old) _rounds.Relieve(old, union.Child);
        }, sinks: true);
    }

    /// <summary>Those who changed in the three seats compared with before also enter and leave the battle.</summary>
    private Fighter Replace(Fighter who, string how)
    {
        var now = Party.Posts.ToArray();
        for (int i = 0; i < now.Length; i++)
        {
            var old = i < _posted.Length ? _posted[i] : null;
            var fresh = now[i];
            if (fresh == old) continue;
            _battle.Relieve(old, fresh);
            _rounds.Relieve(old, fresh);
            if (fresh != null) _choices.Text = old == null ? $"{fresh.Name} comes in" : $"{fresh.Name} takes the place of {old.Name}";
            GD.Print($"{how}: {old?.Name ?? "vuoto"} -> {fresh?.Name ?? "vuoto"}");
            if (who == old && fresh != null) who = fresh;
        }
        _party = Party.Afield;
        _menu.Party = _party;
        return who;
    }

    // ---- who arrives in the middle of a battle

    /// <summary>One more enemy. null if we do not have its figure.</summary>
    private Fighter Enters(int demon, Func<EnemySprite, Vector3> where)
    {
        if (demon <= 0 || demon >= _sheets.Length || !GameFiles.Exists(ArtOf(demon))) return null;
        var f = Fighter.From(_sheets[demon], _names[demon].Name).Knowing(_passives);
        var sprite = EnemySprite.Load(ArtOf(demon));
        var at = where(sprite);
        _battle.Join(new[] { f });
        _foes.Add(f);
        _stage.AddChild(sprite);
        _field.Add(new Stander(sprite, at, f));
        _menu.AllEnemies = _foes.ToArray();
        return f;
    }

    /// <summary>Who is called by the acting enemy, when the hit starts.</summary>
    private int _called;

    /// <summary>
    /// Reinforcements (skill 141, 0x003D1600, 0x003C1470 and 0x0034417C): only one, in the first gap, with the same green blot as those arriving at the start, and at once
    /// in line. Seven steps after the hit (0x00439A38).
    /// </summary>
    private void Reinforce()
    {
        const int After = 7;
        int demon = _called;
        _called = 0;
        if (demon == 0) return;
        float unit = BattleCamera.UnitsPerPixel(0);
        var here = _field.Where(e => e.Who.Standing).Select(e => (e.At.X, (int)e.Sprite.Frame.Position.X, UnitOf(e))).ToArray();
        if (Enters(demon, s => new Vector3(Arrangement.Gap(here, (int)s.Frame.Position.X, (int)s.Frame.Size.X, unit), 0, 0)) is not { } fresh) { GD.PrintErr($"rinforzo {demon}: manca il disegno"); return; }
        _rounds.Joins(fresh);
        Arrive(fresh, After);
        GD.Print($"rinforzo: {fresh.Name} a {_field[^1].At.X:0.0}, in campo {_battle.Side(true).Count()}");
        Traced.Note($"rinforzo {fresh.Name}");
    }

    /// <summary>
    /// Skill 127 (0x003D0F48): all the demons on the field leave and the three highest-level ones among those standing come in, including those that were on the field; on a tie, the
    /// race with the lowest number first. Returns who counts as "the one who acted".
    /// </summary>
    private Fighter Recall(Fighter who)
    {
        var before = Party.Posts.ToArray();
        var best = BattleRules.Strongest(Party.Squad, before.Length);
        for (int i = 0; i < before.Length; i++) if (before[i] is { } old) Party.Post(old, i);
        for (int i = 0; i < best.Length; i++) Party.Post(best[i], i);
        var now = Party.Posts.ToArray();
        _battle.Relieve(before, now);
        _rounds.Relieve(before, now);
        GD.Print($"richiamo: {string.Join(", ", before.Select(f => f?.Name ?? "vuoto"))} -> {string.Join(", ", now.Select(f => f?.Name ?? "vuoto"))}");
        _party = Party.Afield;
        _menu.Party = _party;
        int at = Array.IndexOf(before, who);
        return at >= 0 && now[at] != null ? now[at] : who;
    }

    /// <summary>One of ours goes back to the stock and their seat stays empty, as for one carried off by the wind (0x002465C0, which serves both).</summary>
    private void Send(Fighter demon)
    {
        int seat = Party.Posts.ToList().IndexOf(demon);
        if (seat < 0) return;
        var seen = _party.ElementAtOrDefault(_beside);
        Party.Post(demon, seat);
        _battle.Relieve(demon, null);
        _rounds.Relieve(demon, null);
        _party = Party.Afield;
        _menu.Party = _party;
        if (seen != null && seen != demon) _beside = Array.IndexOf(_party, seen);
        GD.Print($"in riserva: {demon.Name}; in campo {string.Join(", ", _party.Select(f => f.Name))}");
    }

    /// <summary>
    /// Our fallen go to the stock, dead, and the seat stays empty; Flynn stays on the ground (measured in the original). On the panel the cross and the fade go their own way.
    /// </summary>
    private void Bury()
    {
        Mourn();
        foreach (var f in _party.Where(f => f is { Hero: false, Guest: false, Fallen: true }).ToArray()) Send(f);
    }

    /// <summary>From the hit that made them fall, the panel counts the steps up to the cross.</summary>
    /// <param name="late">How long after the first hit theirs arrived.</param>
    private void Mourn(int after = Beats.CrossComes, Func<Fighter, int> late = null) { foreach (var f in _party) if (f is { Fallen: true }) _menu?.Falls(f, after + (late?.Invoke(f) ?? 0)); }

    // ---- by itself

    private AutoMode _auto;

    /// <summary>
    /// R starts it, L does the same looking for weak points if the Auto-Pinpoint App is there, B stops it (0x001B5054: keys 8 and 7, tried in the original). With flag 1317 it is not possible (0x003ADCD8).
    /// </summary>
    private bool Automates(InputEvent e)
    {
        if (_auto != AutoMode.Off && !_over)
        {
            if (!e.IsActionPressed("ui_cancel")) return false;
            Automate(AutoMode.Off);
            _sounds?.Play(BattleMenu.Leaves);
            GetViewport().SetInputAsHandled();
            return true;
        }
        if (!Spare || Fingers.Leafs(e) is not (not 0 and var side)) return false;
        GetViewport().SetInputAsHandled();
        return Automate(side > 0 ? AutoMode.Plain : AutoMode.Pinpoint);
    }

    /// <summary>The App that makes it look for weak points.</summary>
    private const int AutoPinpoint = 16;
    private const int NoAuto = 1317;

    internal bool Automate(AutoMode mode)
    {
        if (mode == AutoMode.Pinpoint && !Party.Active(AutoPinpoint) || mode != AutoMode.Off && Story.Flags.Contains(NoAuto)) return true;
        _auto = mode;
        _menu.Auto = mode;
        _banner.Keep(mode switch { AutoMode.Plain => "Auto-Battle on. Press B to stop.", AutoMode.Pinpoint => "Auto-Pinpoint on. Press B to stop.", _ => null });
        if (mode == AutoMode.Off) return true;
        _sounds?.Play(BattleMenu.Decides);
        var who = _menu.Actor;
        _menu.Open(BattleMenu.Page.Quiet);
        Trouble.Watch(ActAlone(who));
        return true;
    }

    /// <summary>A breath, and B has time to stop it; then it acts.</summary>
    private async System.Threading.Tasks.Task ActAlone(Fighter who)
    {
        var battle = _battle;
        await Steps(Banners.BriefWaits);
        if (battle != _battle || !IsInsideTree() || _over) return;
        if (_auto == AutoMode.Off) { _menu.Begin(!_chose); _chose = true; return; }
        var move = AutoPlay.Choose(_auto, who, _battle.Team(true), SkillOf, f => f.Demon < _sheets.Length && Story.Now.Knows(_sheets[f.Demon]));
        Act(who, move.Targets.Count == 0 ? null : new BattleMenu.Order(move.Skill, Gun: move.Gun), move.Targets);
    }
}
