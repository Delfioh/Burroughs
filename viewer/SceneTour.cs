using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Events;
using Burroughs.Formats;
using Godot;
using Script = Burroughs.Events.Script;

namespace Burroughs.Viewer;

/// <summary>
/// Il giro delle scene: ogni procedura degli script parte da sola, più volte, con risposte e bandiere a caso fra quelle che guarda, finché tutti i suoi comandi sono stati
/// eseguiti. Dice quali si piantano, quali danno errore e quanti comandi non sono mai partiti. Non è una partita: chi manda contro un nemico o in un altro posto si ferma lì.
///   godot --headless --path viewer Event.tscn -- --giro=e0         i file che cominciano così: e0, m, l, taverna/, citta/, mapsys
///   -- --volte=12       quante prove al massimo per ognuna
///   -- --seme=1
///   -- --scatti=cartella   con --traccia=1 e senza --headless: una foto al penultimo passo di ogni attesa, SCENA-COMANDO-VOLTA.png, per attrezzi/confronta_foto.py
/// </summary>
public partial class SceneTour : Node
{
    private const int Most = 40000, Burst = 4000;

    private readonly string _all = Path.Combine(Where.Part("eventi"), "..");
    private readonly Queue<(string File, string Procedure)> _left = new();
    private readonly int _times = int.TryParse(Viewer.Argument("volte"), out int times) ? times : 10;
    private readonly Random _dice = new(int.TryParse(Viewer.Argument("seme"), out int seed) ? seed : 1);
    private readonly Dictionary<string, Flw0File> _files = new();
    private Director _director;
    private (string File, string Procedure) _now;
    private (string Name, int Index)[] _commands = Array.Empty<(string, int)>();
    private int[] _asked = Array.Empty<int>(), _wanted = Array.Empty<int>();
    private int _go, _steps, _ended, _stuck, _broken, _all_commands, _run_commands, _whole;
    private string _worst;
    private readonly string _shots = Viewer.Argument("scatti");

    public SceneTour() { }
    public SceneTour(string which)
    {
        Traced.Seen = new();
        foreach (string folder in new[] { "eventi", "luoghi", "taverna", "citta" })
            foreach (string file in Directory.Exists(Path.Combine(_all, folder)) ? GameFiles.List(Path.Combine(_all, folder), "*.bf").OrderBy(f => f).ToArray() : Array.Empty<string>())
            {
                string path = file[..^3], name = $"{folder}/{Path.GetFileName(path)}";
                if (!name.StartsWith(which) && !(folder is "eventi" or "luoghi" && Path.GetFileName(path).StartsWith(which))) continue;
                if (which is "eventi" or "eventi/" && Path.GetFileName(path).StartsWith("e9")) continue; // le prove di chi l'ha scritto, con cicli senza fine: si chiedono con --giro=e9
                foreach (var p in FileOf(path).Procedures) _left.Enqueue((path, p.Name));
            }
        GD.Print($"[giro] {_left.Count} procedure");
    }

    private Flw0File FileOf(string path) => _files.TryGetValue(path, out var file) ? file : _files[path] = Flw0File.Parse(GameFiles.ReadAllBytes(path + ".bf"));

    public override void _Process(double delta)
    {
        try
        {
            for (int i = 0; i < Burst; i++)
            {
                if (_director == null && !Next()) return;
                if (_weaves is { } whole) { _weaves = null; Weave(whole); return; }
                if (_shots != null && Traced.Still is { Time: <= 3 } still && _director.Passed >= still.At) { Traced.Still = null; Shoot($"{_now.Procedure}-{still.Index}-{still.Time}"); return; }
                if (!Advance()) Finish(null);
                if (_director == null) return; // un giro nuovo a ogni fotogramma: chi se ne va deve poter sparire
            }
        }
        catch (Exception e)
        {
            _broken++;
            GD.PrintErr($"[giro] GUASTO {Name(_now)} prova {_go}, {_director?.At}: {e.GetType().Name} {e.Message}\n{string.Join('\n', (e.StackTrace ?? "").Split('\n').Take(4))}");
            Finish("guasto");
        }
    }

    private Melt _woven;
    private bool? _weaves;
    private int _wove;

    /// <param name="whole">Falso con 030, che ferma la mappa: qui la mappa non c'è, ed è nero.</param>
    private async void Weave(bool whole)
    {
        SetProcess(false);
        for (int i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        AddChild(_woven = new Melt(ImageTexture.CreateFromImage(whole ? GetViewport().GetTexture().GetImage() : Image.CreateEmpty(4, 4, false, Image.Format.Rgb8)), Path.Combine(_all, "interfaccia", "common")));
        _wove = _director.Passed - Melt.Scripted;
        SetProcess(true);
    }

    private async void Shoot(string name)
    {
        SetProcess(false);
        _woven?.Hold(_director.Passed - _wove);
        for (int i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var seen = GetViewport().GetTexture().GetImage();
        seen.Resize(400, 240, Image.Interpolation.Bilinear);
        seen.SavePng(Path.Combine(_shots, name + ".png"));
        SetProcess(true);
    }

    private static string Name((string File, string Procedure) what) => $"{Path.GetFileName(what.File)} {what.Procedure}";

    /// <summary>La prova dopo, o la procedura dopo; falso quando sono finite.</summary>
    private bool Next()
    {
        if (_go == 0)
        {
            if (!_left.TryDequeue(out _now))
            {
                GD.Print($"[giro] FINE: {_ended} prove finite, {_stuck} ferme, {_broken} guasti; comandi eseguiti {_run_commands} su {_all_commands}; procedure intere {_whole}");
                Viewer.Close(GetTree(), _broken > 0 ? 1 : 0);
                SetProcess(false);
                return false;
            }
            var file = FileOf(_now.File);
            int from = file.Procedures.First(p => p.Name == _now.Procedure).Index;
            int to = file.Procedures.Where(p => p.Index > from).Select(p => p.Index).DefaultIfEmpty(int.MaxValue).Min();
            _commands = file.Code.Where(c => c.Index >= from && c.Index < to && c.Op == Op.Comm).Select(c => (_now.Procedure, c.Index)).ToArray();
            _asked = file.Sent(_now.Procedure, 0x000, 1).Select(a => a[0]).Distinct().ToArray();
            _wanted = file.Sent(_now.Procedure, 0x064, 2).Select(a => a[0]).Where(q => q > 0).Distinct().ToArray();
            _worst = null;
        }
        Traced.Still = null;
        Story.Begin();
        Party.Gather();
        Story.Macca = _go % 3 == 1 ? 0 : 60000;
        foreach (int flag in _asked) if (_go > 0 && (_go == 1 || _dice.Next(2) == 0)) Story.Flags.Add(flag);
        if (_go > 1) foreach (int demon in new[] { 474, 249, 109 }) Story.Now.Enroll(Party.Follower(demon));
        if (_go > 1)
        {
            Story.Leaning = _dice.Next(-40, 41);
            Story.Now.Rise(_dice.Next(1, 100));
            foreach (int quest in Enumerable.Range(1, 260))
                switch (_dice.Next(6))
                {
                    case 0: Story.Quests.Give(quest, begins: false); break;
                    case 1: Story.Quests.Give(quest, begins: true); break;
                    case 2: Story.Quests.Give(quest, begins: true); Story.Quests.Active = quest; break;
                    case 3: Story.Quests.Give(quest, begins: true); Story.Quests.End(quest); break;
                }
            // dei secondari ne resta in corso uno solo (QuestLog.Settle): metà delle volte è fra quelli che lo script guarda, se no i loro rami non partono mai
            if (_wanted.Length > 0 && _dice.Next(2) == 0)
            {
                int mine = _wanted[_dice.Next(_wanted.Length)];
                Story.Quests.Give(mine, begins: true);
                Story.Quests.Active = mine;
            }
            if (_dice.Next(2) == 0) for (int item = 1; item < 1300; item++) Story.Give(item, _dice.Next(1, 30));
        }
        if (Traced.Wanted) GD.Print($"[scena] {Name(_now)}"); // per attrezzi/confronta_scene.py
        AddChild(_director = new Director(_all, Path.Combine(_all, "eventi"), white: false) { Silent = true });
        if (_shots != null) (_director.Stage.Weaves, _director.ProcessMode) = (whole => _weaves = whole, ProcessModeEnum.Disabled);
        if (_shots != null) _director.Stage.Cover(true); // chi manda qui ha già chiuso il sipario, e in Pocky queste scene partono così
        _steps = 0;
        if (_now.Procedure is ['e', >= '0' and <= '9', >= '0' and <= '9', >= '0' and <= '9', ..] && Path.GetFileName(_now.File) == _now.Procedure[..4]) _director.Start(_now.Procedure); else _director.StartFile(_now.File, _now.Procedure);
        return true;
    }

    /// <returns>Se c'è ancora da fare.</returns>
    private bool Advance()
    {
        var stage = _director.Stage;
        if (++_steps > Most) { _worst = _director.At; return Finish("ferma"); }
        if (stage.Choice is { Ready: true } choice)
        {
            int wanted = _go == 0 ? 0 : _go == 1 ? choice.Options.Count - 1 : _dice.Next(choice.Options.Count);
            for (int i = 0; i < 12 && choice.Chosen != wanted; i++) stage.Move(1);
            _director.Press();
        }
        else if (_steps % 3 == 0) _director.Press();
        // La scena che ne chiede un'altra è una prova a parte.
        bool more = _director.Step() && _director.Scene == _now.Procedure;
        if (_shots != null) Beat(_director);
        return more;
    }

    /// <summary>Con le foto il tempo è quello dei passi: ciò che da solo va coi fotogrammi (i busti che galleggiano, le fiamme) avanza di un trentesimo, come nel gioco.</summary>
    private static void Beat(Node of)
    {
        foreach (var child in of.GetChildren())
        {
            if (child.IsProcessing()) child._Process(1 / 30.0);
            Beat(child);
        }
    }

    private bool Finish(string how)
    {
        if (how == null) _ended++;
        else if (how == "ferma") { _stuck++; GD.Print($"[giro] ferma {Name(_now)} prova {_go}: {_worst}"); }
        _director?.QueueFree();
        _woven?.QueueFree();
        (_woven, _weaves) = (null, null);
        _director = null;
        int missing = _commands.Count(c => !Traced.Seen.Contains(c));
        if (missing > 0 && ++_go < _times) return true;
        _go = 0;
        _all_commands += _commands.Length;
        _run_commands += _commands.Length - missing;
        if (missing == 0) _whole++;
        else GD.Print($"[giro] {Name(_now)}: {missing} comandi su {_commands.Length} mai eseguiti, i primi a {string.Join(' ', _commands.Where(c => !Traced.Seen.Contains(c)).Take(4).Select(c => c.Index))}");
        return true;
    }
}
