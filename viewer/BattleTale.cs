using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Events;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>
/// The script of a story battle: who steps forward to speak, the instructions, what happens at a certain point. The battle calls it
/// at the moments ProTable says and waits for it to finish.
/// </summary>
public partial class BattleTale : Node
{
    private readonly string _folder;
    private readonly Director _director;
    private readonly ColorRect _shade = new() { Color = Colors.Transparent, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly ColorRect _veil = new() { Color = Colors.Transparent, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly NearFace _face;
    private const double Tick = 1 / 30.0;
    /// <summary>With a demon in the foreground the scene stays at 46%, behind the instructions at 80%, and the icons stay lit (measured).</summary>
    private const float Darkest = 0.54f, Dimmed = 0.2f;

    private string _name;
    private BattleHook[] _hooks = Array.Empty<BattleHook>();
    private double _passed;
    private Press _press;
    private Action _done;

    [Flags]
    private enum Press { None = 0, Act = 1, Up = 2, Down = 4 }

    public BattleCues Cues { get; } = new();
    /// <summary>The demons' drawings by number: the same as the battle's.</summary>
    public Func<int, int> PictureOf { get; set; } = d => d;
    public bool Running => _done != null;
    /// <summary>There is a line of text on screen.</summary>
    public bool Says => _director.Stage.Message != null;
    /// <summary>For the tests: at which step to stop, counting only those in which the script is in charge; and whether to press A by itself.</summary>
    public int Passed { get; private set; }
    public static int? Until => int.TryParse(Viewer.Argument("fermo"), out int n) ? n : null;
    public string At => _director.At;
    /// <summary>Those the scripts stand up on the field.</summary>
    public System.Collections.Generic.IEnumerable<StageFigure> Front => _director.Stage.Shown.Where(f => f.Kind == FigureKind.InWorld);

    public BattleTale() { }
    /// <param name="all">The uscita folder.</param>
    public BattleTale(string all)
    {
        _folder = Path.Combine(all, "battaglia", "storia");
        _director = new Director(all, cues: Cues);
        Cues.Cry = Cry;
        _face = new NearFace(all, () => Cues, d => PictureOf(d), () => _director.Stage.Cleared);
        _storm = Storm.Of(Path.Combine(all, "interfaccia"));
    }

    public static bool Known(string all, string script) => script != null && GameFiles.Exists(Path.Combine(all, "battaglia", "storia", script + ".bf")) && GameFiles.Exists(Path.Combine(all, "eventi", "comandi.txt"));

    public override void _Ready() => AddChild(_director);

    /// <summary>What sits among the enemies, glow included, and the menu.</summary>
    public void Behind(CanvasLayer layer)
    {
        layer.AddChild(_shade);
        if (_storm != null) { layer.AddChild(_storm.Rings); layer.AddChild(_storm.Veils); }
        layer.AddChild(_face);
        if (_storm != null) layer.AddChild(_storm.Words);
        layer.AddChild(_veil);
        layer.AddChild(_becoming = new Becoming(Path.Combine(_folder, "..", "..", "interfaccia")));
    }
    private readonly Storm _storm;
    private Becoming _becoming;

    /// <summary>The one in front transforms: the light, and when it opens again there is the other one.</summary>
    public System.Threading.Tasks.Task Transforms(int into) => _becoming.Shine(() => Cues.Becomes(into));

    /// <summary>A demon teaches: the vortex rises around them.</summary>
    public void Whispers(bool on)
    {
        if (_storm == null) return;
        _storm.Leans = Aside;
        if (on) _storm.Rise(); else _storm.Fall();
    }
    /// <summary>The vortex is still there: after the end it takes thirteen steps to fade.</summary>
    public bool Whispering => _storm is { Turns: true };
    private const float Aside = 110;

    /// <summary>One of the party steps forward, and stays even if they have more to say; nobody: they leave.</summary>
    /// <param name="aside">There is a list beside: they move further over, as in the original.</param>
    public void Steps(int? demon, bool aside = false)
    {
        if (demon != null) _face.Leans = aside ? Aside : 0;
        if (demon == null || Cues.Speaker != demon || _left) Cues.Comes(demon);
        _left = demon == null;
    }
    private bool _left = true;

    public void Open(string script)
    {
        (_name, Passed) = (script, 0);
        _hooks = BattleHook.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(_folder, $"ProTable_{script}.tbb")))).ToArray();
        var code = Flw0File.Parse(GameFiles.ReadAllBytes(Path.Combine(_folder, script + ".bf")));
        _knows = code.Procedures.Select(p => p.Name).ToHashSet();
        // Only if a procedure tied to the start brings them in. Encounter 24 has one that nobody calls, and there the enemy is on the field at once (measured in the original)
        Cues.Forget(absent: Hooks(BattleMoment.Start, null).Any(h => code.Calls(h.Procedure, EnemiesEnter)));
    }
    private const int EnemiesEnter = 0x241;

    /// <summary>Runs the procedure of that moment, if there is one.</summary>
    public bool Has(BattleMoment when, int? fallen = null) => Hooks(when, fallen).Any();

    /// <summary>
    /// The script has something to say when this one falls: then the hit does not make them fall, they stay standing with the white flash and their death is up to the script (0x003DE10C asks 0x0027E658
    /// whether there is a moment 5 for that demon, with a procedure that exists). It applies also to the twenty-four encounters in which nobody asks for the 3D death (249).
    /// </summary>
    public bool Mourns(int demon) => Hooks(BattleMoment.Fallen, demon).Any(h => _knows.Contains(h.Procedure));
    private HashSet<string> _knows = new();

    private IEnumerable<BattleHook> Hooks(BattleMoment when, int? fallen) => _hooks.Where(h => h.When == when && (fallen == null || h.Demon == null || h.Demon == fallen));

    /// <param name="fallen">Who has just fallen: the procedures written for another do not concern them.</param>
    public async System.Threading.Tasks.Task Play(BattleMoment when, int? fallen = null)
    {
        foreach (var hook in Hooks(when, fallen).ToArray()) await Play(hook.Procedure);
    }

    public System.Threading.Tasks.Task Play(string procedure)
    {
        // The table names some that are not in the script (encounters 180 and 186 and a test one): the game does not find them and goes on (0x00291018, 0x002971E4).
        if (!_knows.Contains(procedure)) return System.Threading.Tasks.Task.CompletedTask;
        _director.StartInBattle(Path.Combine(_folder, _name), procedure);
        var ended = new System.Threading.Tasks.TaskCompletionSource();
        _done = ended.SetResult;
        return ended.Task;
    }

    /// <summary>A procedure of the results screen; returns what it answers.</summary>
    /// <param name="value">The number the texts say.</param>
    public async System.Threading.Tasks.Task<int> Tell(string path, string procedure, int value = 0, bool aside = false, string lines = null, Func<int, int, string> fill = null)
    {
        _director.Aside = aside;
        _director.StartInBattle(path, procedure, value, lines, fill);
        var ended = new System.Threading.Tasks.TaskCompletionSource();
        _done = ended.SetResult;
        await ended.Task;
        if (_director.Stage.Message == null) _director.Aside = false; // if a line stays, it also stays where it is
        return _director.Answered;
    }

    /// <summary>The money panel leaves before the scene switches off: otherwise it would stay still where it is, over the map.</summary>
    public async System.Threading.Tasks.Task Purse()
    {
        for (int i = 0; i < 60 && IsInsideTree() && _director.Stage.Tag != null; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    /// <summary>What was left written goes away.</summary>
    public void Hush() { _director.Stage.Settle(); _director.Aside = false; _director.Redraw(); }
    /// <summary>The battle goes to sleep, this window does not: the white into which a Domain lord fades stayed over the map and the scenes after. From there on the map opens it.</summary>
    public void Uncover() { _director.Stage.Cover(false); _director.Redraw(); }
    public string ThingName(int item) => _director.ThingName(item);
    /// <summary>The item a demon carries: the script asks for it and gives it.</summary>
    public int Present { set => _director.Stage.Offering = value; }

    private static DemonVoices _cries;
    // The game draws from the same randomness as the rules; here it is separate, because a sound must not change a battle.
    private readonly Burroughs.Battle.GameRandom _throat = new(Viewer.Luck);

    /// <summary>A demon's cry, at random among those of its race (0x002954CC).</summary>
    public void Cry(int demon, int kind)
    {
        string file = Path.Combine(_folder, "..", "tabelle", "devilVoceTable.tbb");
        _cries ??= GameFiles.Exists(file) ? DemonVoices.Read(TbcrFile.Parse(GameFiles.ReadAllBytes(file))) : new DemonVoices();
        if (_cries.Pick(Party.Roster?.KinOf(demon) ?? 0, kind, _throat.UpTo) is > 0 and var voice) _director.Stage.Voice?.Invoke(voice, 1);
    }

    /// <summary>A negotiation, from start to end.</summary>
    public async System.Threading.Tasks.Task Talk(Negotiation with, string folder, string procedure = Negotiation.Procedure)
    {
        with.Cry = Cry;
        _director.Stage.Parley = with;
        _director.StartInBattle(Path.Combine(folder, "talk"), procedure);
        var ended = new System.Threading.Tasks.TaskCompletionSource();
        _done = ended.SetResult;
        await ended.Task;
        _director.Stage.Parley = null;
        _director.Stage.Settle();
    }

    /// <summary>The event the script has asked for, for when we are back on the map.</summary>
    public string Then() => _director.Stage.TakeArrival()?.Procedure;

    /// <summary>The pilot reads and answers as in the scenes.</summary>
    internal void Read(Pilot pilot) => pilot.Talk(_director, () => _press |= Press.Act, by => _press |= by > 0 ? Press.Down : Press.Up);

    /// <summary>For the tests: a key given by program.</summary>
    public void Hear(string action) => _press |= action switch { "ui_accept" => Press.Act, "ui_up" => Press.Up, "ui_down" => Press.Down, _ => Press.None };

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Running) return;
        if (e.IsActionPressed("ui_accept")) _press |= Press.Act;
        else if (e.IsActionPressed("ui_up")) _press |= Press.Up;
        else if (e.IsActionPressed("ui_down")) _press |= Press.Down;
        else return;
        GetViewport().SetInputAsHandled();
    }

    public override void _Process(double delta)
    {
        _storm?.Pass(delta);
        _passed = Math.Min(_passed + delta, Tick * 5);
        while (_passed >= Tick)
        {
            _passed -= Tick;
            if (Until <= Passed) break;
            Step();
        }
        Show();
    }

    private void Step()
    {
        if (!Running) { _director.Step(); return; }
        Passed++;
        var stage = _director.Stage;
        if (_press.HasFlag(Press.Up)) _director.Choose(-1);
        if (_press.HasFlag(Press.Down)) _director.Choose(1);
        if (_press.HasFlag(Press.Act) || Viewer.Argument("legge") != null && (stage.Message is { Written: true } || stage.Choice != null)) _director.Press();
        _press = Press.None;
        if (_director.Step()) return;
        var done = _done;
        _done = null;
        done();
    }

    private void Show()
    {
        var size = GetViewport().GetVisibleRect().Size;
        
        (_shade.Size, _shade.Color) = (size, new Color(0, 0, 0, Math.Max(Darkest * Cues.Dim, _director.Stage.Message is { Explains: true } m ? Dimmed * m.Alpha : 0)));
        var (r, g, b) = Cues.VeilTint;
        (_veil.Size, _veil.Color) = (size, new Color(r / 255f, g / 255f, b / 255f, Cues.Veil));
    }
}
