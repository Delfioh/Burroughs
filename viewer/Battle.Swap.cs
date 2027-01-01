using System;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>Chi entra e chi esce a metà battaglia, e la battaglia che va avanti da sola.</summary>
public partial class Battle
{
    /// <summary>Il pannello della squadra, lo stesso del menu del campo.</summary>
    private CampMenu _bench;
    private Fighter[] _posted = Array.Empty<Fighter>();
    /// <summary>Il pannello copre i comandi: quelli del gioco escono di scena prima che entri.</summary>
    private bool _covered;

    private void Swap()
    {
        if (_bench == null) return; // si apre anche quando in riserva non c'è nessuno: visto in Pocky
        var who = _menu.Actor;
        _posted = Party.Posts.ToArray();
        _menu.Open(BattleMenu.Page.Quiet);
        _bench.Relieve(who, swapped =>
        {
            if (swapped) Act(who, new BattleMenu.Order(Swap: true), Array.Empty<Fighter>());
            else _menu.Open(BattleMenu.Page.Commands);
        });
    }

    /// <summary>Due della squadra, anche dalla riserva, ne fanno uno che entra subito.</summary>
    private void Fuse()
    {
        if (_bench == null) return;
        var who = _menu.Actor;
        _posted = Party.Posts.ToArray();
        _menu.Open(BattleMenu.Page.Quiet);
        if (Party.Squad.Count(f => !f.Hero) < 2) _choices.Text = "Per una fusione servono due demoni"; // il pannello si apre lo stesso
        _bench.Merge(done =>
        {
            if (done) Act(who, new BattleMenu.Order(Fuse: true), Array.Empty<Fighter>());
            else _menu.Open(BattleMenu.Page.Commands);
        });
    }

    /// <summary>
    /// Ciò che si può usare anche su chi sta in riserva si sceglie dal pannello della squadra: rialzare un caduto, e chiamare un demone con Sabbatma o Invitation, che è
    /// come Swap ma costa un'azione (misurato in Pocky; 0x0028D5C4).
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

    /// <summary>Il pilota, come farebbe chiunque: con un posto vuoto e qualcuno in piedi in riserva, Flynn usa Swap.</summary>
    private bool Fills()
    {
        if (!_menu.Actor.Hero || Party.Posts.ToList().IndexOf(null) is not (>= 0 and var seat) || Party.Squad.Where(f => !f.Hero && f.Standing && f.HpPercent > 30 && !Party.Posts.Contains(f)).MaxBy(f => f.Level) is not { } fresh) return false;
        var who = _menu.Actor;
        _posted = Party.Posts.ToArray();
        if (!Party.Post(fresh, seat)) return false;
        Act(who, new BattleMenu.Order(Swap: true), Array.Empty<Fighter>());
        return true;
    }

    /// <summary>Chi è chiamato da Sabbatma o Invitation prende il suo posto: si vede come uno Swap.</summary>
    private async System.Threading.Tasks.Task<Fighter> Answers(Fighter who, System.Collections.Generic.IReadOnlyList<Fighter> targets)
    {
        if (_bench?.Called is not { Who: { } fresh } call || !targets.Contains(fresh)) return who;
        var now = _posted = Party.Posts.ToArray();
        now = now.ToArray();
        now[call.Seat] = now[call.Seat] == fresh ? null : fresh; // chi sta già lì torna in riserva, e il posto resta vuoto
        return await Crosses(who, "chiamata", now, () => Party.Post(fresh, call.Seat)); // solo allora: Invitation lo ha appena rialzato
    }

    private const string SummonCircle = "summon_on"; // 0x004362D4, coi suoi suoni

    /// <summary>
    /// Il cambio come si vede (misurato in Pocky): chi lascia il posto scende, il cerchio si apre sul riquadro e chi arriva ci sale dentro. Restituisce chi conta come
    /// "quello che ha agito".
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

    /// <summary>Swap costa quanto passare (0x003D49C4: ordine 9, costo 11). L'etichetta dice "Summon", o "Return" se il posto resta vuoto.</summary>
    private async System.Threading.Tasks.Task<Fighter> Changes(Fighter who)
    {
        var battle = _battle;
        await Wait(Banners.WeWait / 30.0);
        if (battle != _battle || !IsInsideTree()) return who;
        bool comes = Party.Posts.Where((f, i) => f != null && f != _posted[i]).Any();
        Later(Banners.LabelComes, () => _banner.Label(comes ? "Summon" : "Return", lasts: Banners.LabelStays));
        Later(Banners.LabelComes + Beats.SwapSpends, () => Spend(Outcome.Passed));
        return await Crosses(who, "cambio", Party.Posts.ToArray());
    }

    /// <summary>
    /// La fusione costa come un'azione qualunque (0x003D49C4: ordine 13). Sul pannello un cerchio verde si apre su uno dei genitori, i due svaniscono, e il figlio è chiamato nel
    /// posto scelto con l'etichetta "Summon"; prende anche il turno di chi ci stava (misurato in Pocky). Restituisce chi conta come "quello che ha agito".
    /// </summary>
    private async System.Threading.Tasks.Task<Fighter> Merges(Fighter who)
    {
        var battle = _battle;
        bool Gone() => battle != _battle || !IsInsideTree();
        _banner.ZIndex = 2; // sul 3DS è sull'altro schermo: qui sta sopra al pannello
        Later(Beats.MeltLabel, () => _banner.Label("Demon Fusion", lasts: Banners.LabelStays));
        Later(Beats.MeltSpends, () => Spend(Outcome.Normal));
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

    /// <summary>Chi è cambiato nei tre posti rispetto a prima entra e esce anche dalla battaglia.</summary>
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
            if (fresh != null) _choices.Text = old == null ? $"Entra {fresh.Name}" : $"{fresh.Name} prende il posto di {old.Name}";
            GD.Print($"{how}: {old?.Name ?? "vuoto"} -> {fresh?.Name ?? "vuoto"}");
            if (who == old && fresh != null) who = fresh;
        }
        _party = Party.Afield;
        _menu.Party = _party;
        return who;
    }

    // ---- chi arriva a metà battaglia

    /// <summary>Un nemico in più. null se non ne abbiamo la figura.</summary>
    private Fighter Enters(int demon, Func<EnemySprite, Vector3> where)
    {
        if (demon <= 0 || demon >= _sheets.Length || !File.Exists(ArtOf(demon))) return null;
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

    /// <summary>Chi è chiamato dal nemico che sta agendo, quando parte il colpo.</summary>
    private int _called;

    /// <summary>
    /// I rinforzi (abilità 141, 0x003D1600, 0x003C1470 e 0x0034417C): uno solo, nel primo vuoto, con la stessa macchia verde di chi arriva all'inizio, e subito
    /// in fila. Sette passi dopo il colpo (0x00439A38).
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
    /// La 127 (0x003D0F48): escono tutti i demoni in campo ed entrano i tre di livello più alto fra quelli in piedi, chi era in campo compreso; a parità, prima la
    /// razza col numero più basso. Restituisce chi conta come "quello che ha agito".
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

    /// <summary>Uno dei nostri torna in riserva e il suo posto resta vuoto, come per chi è portato via dal vento (0x002465C0, che serve a tutti e due).</summary>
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
    /// I nostri caduti se ne vanno in riserva, morti, e il posto resta vuoto; Flynn resta a terra (misurato in Pocky). Sul riquadro la croce e la dissolvenza vanno per conto loro.
    /// </summary>
    private void Bury()
    {
        Mourn();
        foreach (var f in _party.Where(f => f is { Hero: false, Guest: false, Fallen: true }).ToArray()) Send(f);
    }

    /// <summary>Dal colpo che l'ha fatto cadere, il riquadro conta i passi fino alla croce.</summary>
    /// <param name="late">Quanto dopo il primo colpo gli è arrivato il suo.</param>
    private void Mourn(int after = Beats.CrossComes, Func<Fighter, int> late = null) { foreach (var f in _party) if (f is { Fallen: true }) _menu?.Falls(f, after + (late?.Invoke(f) ?? 0)); }

    // ---- da sola

    private AutoMode _auto;

    /// <summary>
    /// R la fa partire, L lo stesso cercando i punti deboli se c'è l'App Auto-Pinpoint, B la ferma (0x001B5054: tasti 8 e 7, provati in Pocky). Con la bandiera 1317 non si può (0x003ADCD8).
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

    /// <summary>L'App che fa cercare i punti deboli.</summary>
    private const int AutoPinpoint = 16;
    private const int NoAuto = 1317;

    internal bool Automate(AutoMode mode)
    {
        if (mode == AutoMode.Pinpoint && !Party.Active(AutoPinpoint) || mode != AutoMode.Off && Story.Flags.Contains(NoAuto)) return true;
        _auto = mode;
        _menu.Auto = mode;
        _banner.Keep(mode switch { AutoMode.Plain => "Switching to Auto-Battle. Cancel with the B Button.", AutoMode.Pinpoint => "Switching to Auto-Pinpoint. Cancel with the B Button.", _ => null });
        if (mode == AutoMode.Off) return true;
        _sounds?.Play(BattleMenu.Decides);
        var who = _menu.Actor;
        _menu.Open(BattleMenu.Page.Quiet);
        Trouble.Watch(ActAlone(who));
        return true;
    }

    /// <summary>Un respiro, e B fa in tempo a fermarla; poi agisce.</summary>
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
