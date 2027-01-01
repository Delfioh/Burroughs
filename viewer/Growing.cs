using System;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>
/// Per le prove: la crescita di un demone da sola, senza doverla aspettare. Argomenti: --demone=N, --livello=N, --cresce=muta,sussurra,vicino,cambia,dono,
/// --sa=abilità del demone, --flynn=abilità di Flynn, --bandiere=accese (1030 toglie la lezione del sussurro), --app=N; --tasti= (a, b, s su, g giù, un punto aspetta mezzo secondo, f una foto) e --foto=file.png. Con --figlio il demone è appena nato da una fusione. Con --premi=esperienza di ognuno si vedono invece i risultati di una battaglia, con --cose=oggetti, --riserva=quanti, --macca=N, --veleno=1, --di=Quest o Fusion: --passi=N,N,… li fotografa a quei passi (vuole --fixed-fps 30) e --premuto=N,N,… preme A.
/// Con --menu si apre invece il menu del campo, coi tasti a lui (anche d e n, destra e sinistra, q ed e, le sue pagine): serve per le fusioni.
/// </summary>
public partial class Growing : Node3D
{
    private BattleResult _result;
    private BattleTale _tale;
    private Director _director;
    private bool _ended;

    public override void _Ready()
    {
        AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.25f, 0.3f, 0.4f) } });
        CanvasLayer over = new() { Layer = 10 }, face = new() { Layer = 9 };
        AddChild(face);
        AddChild(over);
        var sounds = Sounds.Of(this, Where.Part("suoni"));
        sounds.Music(0x3C);
        over.AddChild(_result = new BattleResult(Where.Part("interfaccia")) { Heard = n => sounds.Play(n), Rings = sounds.Ring, Silences = sounds.Silence, Hums = n => sounds.Music(n, falls: n == 0 ? Burroughs.Events.EventStage.MusicEnds : Burroughs.Events.EventStage.MusicYields) });
        AddChild(_tale = new BattleTale(Where.Data) { PictureOf = Party.PictureOf });
        _tale.Behind(face);
        if (Viewer.Argument("menu") != null) Camp(over); else if (Viewer.Argument("premi") != null) Trouble.Watch(Prizes()); else Trouble.Watch(Run());
        Trouble.Watch(Press());
    }

    private async System.Threading.Tasks.Task Prizes()
    {
        Story.Skip();
        Party.Gather();
        foreach (int demon in new[] { 109, 249, 474 }.Concat(Enumerable.Range(78, Said("riserva").FirstOrDefault()))) Story.Now.Enroll(Party.Follower(demon));
        var squad = Party.Squad;
        if (Viewer.Argument("veleno") != null) squad[1].Ailments |= 1 << (int)Ailment.Poison;
        var before = Rewards.Standing();
        var dice = new GameRandom(5);
        var gains = Said("premi").Zip(squad).Select(p => Party.Growth.Take(p.Second, p.First, dice)).ToArray();
        AddChild(_director = new Director(Where.Data));
        var items = Said("cose").Select((id, i) => Rewards.Of(id, _director.ThingOf(id), new[] { 1, 12, 3 }[i % 3], i != 1)).ToArray();
        var shown = new Rewards(Where.Data, _result, () => _tale, () => !IsInsideTree()).Show(Party.Afield, before, gains, items, 450, Said("macca").FirstOrDefault(), Enum.Parse<BattleResult.Of>(Viewer.Argument("di") ?? "Battle"));
        int[] photos = Said("passi"), pressed = Said("premuto");
        for (int step = 0; !shown.IsCompleted && step <= photos.Concat(pressed).DefaultIfEmpty(200).Max(); )
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (_result.Passed == step) continue;
            step = _result.Passed;
            if (photos.Contains(step)) GetViewport().GetTexture().GetImage().SavePng($"{(Viewer.Argument("foto") ?? "").Replace(".png", "")}-{step}.png");
            if (pressed.Contains(step)) _result.Hear("ui_accept");
        }
        GD.Print("FINE");
        Viewer.Close(GetTree());
    }

    private CampMenu _camp;

    private void Camp(CanvasLayer over)
    {
        Story.Skip();
        Party.Gather();
        foreach (int app in Said("app")) Story.Now.Apps.Add(app);
        foreach (int skill in Said("flynn")) Party.Hero.Hear(skill, 1);
        foreach (int demon in Said("demoni")) Story.Now.Enroll(Party.Follower(demon));
        var director = new Director(Where.Data);
        AddChild(director);
        over.AddChild(_camp = new CampMenu(Where.Data, _ => { }) { Board = director.Stage, Papers = director.Papers, Teller = director });
        _camp.Open();
    }

    /// <summary>Con "--menu=1" i tasti veri e il dito arrivano al menu come sulla mappa.</summary>
    public override void _UnhandledInput(InputEvent e) => _camp?.Handle(e);

    private static int[] Said(string name) => (Viewer.Argument(name) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();

    private async System.Threading.Tasks.Task Run()
    {
        if (_result.Demon == null || Party.Roster is not { } roster) { GD.PrintErr("Mancano i testi della crescita: serve la sonda."); return; }
        int demon = Said("demone").FirstOrDefault(1);
        Story.Skip();
        Party.Gather();
        foreach (int app in Said("app")) Story.Now.Apps.Add(app);
        foreach (int flag in Said("bandiere")) Story.Flags.Add(flag);
        var who = Party.Follower(demon);
        Story.Now.Enroll(who);
        if (Said("sa") is { Length: > 0 } knows) who.Skills = knows;
        foreach (int skill in Said("flynn")) Party.Hero.Hear(skill, 9);
        var before = roster.Again(who.Record());
        var was = Burroughs.Play.Before.Of(Party.Squad);
        int from = who.Level, to = Math.Max(from + 1, Said("livello").FirstOrDefault());
        var knew = who.Skills;
        who.Rise(to, roster.Growth, new GameRandom(5));
        var gain = new Gain(who, 0, from) { Learned = who.Skills.Except(knew).ToArray(), Knew = knew };
        var asked = (Viewer.Argument("cresce") ?? "").Split(',');
        var omens = new Omens(asked.Contains("muta"), asked.Contains("sussurra"), asked.Contains("cambia") ? Change.Ready : asked.Contains("vicino") ? Change.Near : Change.None, asked.Contains("dono"));
        if (Viewer.Argument("figlio") != null)
        {
            // come uno appena fuso: lo racconta il regista, e che cosa gli succede lo decide il caso
            AddChild(_director = new Director(Where.Data));
            await _director.Raise(new Birth(who, 0, false) { Gains = new[] { gain }, Was = was });
        }
        else await new Ripening(Where.Data, _result.Demon, () => _tale, () => !IsInsideTree()).Show(gain, before, omens);
        GD.Print($"squadra: {string.Join("; ", Party.Squad.Select(f => $"{f.Name} {f.Level} [{string.Join(",", f.Skills)}]"))}; borsa {string.Join(",", Story.Now.Bag.Where(b => b.Value > 0).Select(b => b.Key))}");
        _ended = true;
    }

    private async System.Threading.Tasks.Task Press()
    {
        string photo = Viewer.Argument("foto") ?? "";
        int shots = 0;
        async System.Threading.Tasks.Task Wait(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
        if (Viewer.Argument("tasti") is not { } keys) return;
        await Wait(1);
        foreach (char key in keys)
        {
            if (key == 'f') { await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); GetViewport().GetTexture().GetImage().SavePng($"{photo.Replace(".png", "")}-{shots++}.png"); continue; }
            string action = key switch { 'a' => "ui_accept", 'b' => "ui_cancel", 's' => "ui_up", 'g' => "ui_down", 'y' => "ui_y", _ => null };
            if (_camp != null)
            {
                if (key is 'd' or 'n') _camp.Move(key == 'd' ? 1 : -1, 0);
                else if (key == 'x') _camp.Arrange();
                else if (key is 'q' or 'e') _camp.Leaf(key == 'e' ? 1 : -1);
                else if (action == "ui_accept") _camp.Accept();
                else if (action == "ui_cancel") _camp.Back();
                else if (action != null) _camp.Move(0, action == "ui_down" ? 1 : -1);
            }
            else if (action != null && _director != null) _director.Hear(action);
            else if (action != null) { if (_tale.Running) _tale.Hear(action); else _result.Hear(action); }
            await Wait(key == 'f' ? 0.05 : action == null ? 0.5 : 0.15);
        }
        GD.Print(_ended ? "FINE" : "non è finita");
        Viewer.Close(GetTree());
    }
}
