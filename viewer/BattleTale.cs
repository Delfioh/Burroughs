using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Events;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>
/// Lo script di una battaglia della storia: chi si fa avanti a parlare, le istruzioni, ciò che succede a un certo punto. La battaglia lo
/// chiama nei momenti che dice ProTable e aspetta che abbia finito.
/// </summary>
public partial class BattleTale : Node
{
    private readonly string _folder;
    private readonly Director _director;
    private readonly ColorRect _shade = new() { Color = Colors.Transparent, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly ColorRect _veil = new() { Color = Colors.Transparent, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly NearFace _face;
    private const double Tick = 1 / 30.0;
    /// <summary>Con un demone in primo piano la scena resta al 46%, dietro alle istruzioni all'80%, e le icone restano accese (misurato).</summary>
    private const float Darkest = 0.54f, Dimmed = 0.2f;

    private string _name;
    private BattleHook[] _hooks = Array.Empty<BattleHook>();
    private double _passed;
    private Press _press;
    private Action _done;

    [Flags]
    private enum Press { None = 0, Act = 1, Up = 2, Down = 4 }

    public BattleCues Cues { get; } = new();
    /// <summary>I disegni dei demoni per numero: lo stesso della battaglia.</summary>
    public Func<int, int> PictureOf { get; set; } = d => d;
    public bool Running => _done != null;
    /// <summary>C'è una frase a schermo.</summary>
    public bool Says => _director.Stage.Message != null;
    /// <summary>Per le prove: a quale passo fermarsi, contando solo quelli in cui lo script comanda; e se premere A da solo.</summary>
    public int Passed { get; private set; }
    public static int? Until => int.TryParse(Viewer.Argument("fermo"), out int n) ? n : null;
    public string At => _director.At;
    /// <summary>Chi gli script mettono in piedi sul campo.</summary>
    public System.Collections.Generic.IEnumerable<StageFigure> Front => _director.Stage.Shown.Where(f => f.Kind == FigureKind.InWorld);

    public BattleTale() { }
    /// <param name="all">La cartella uscita.</param>
    public BattleTale(string all)
    {
        _folder = Path.Combine(all, "battaglia", "storia");
        _director = new Director(all, cues: Cues);
        Cues.Cry = Cry;
        _face = new NearFace(all, () => Cues, d => PictureOf(d), () => _director.Stage.Cleared);
        _storm = Storm.Of(Path.Combine(all, "interfaccia"));
    }

    public static bool Known(string all, string script) => script != null && File.Exists(Path.Combine(all, "battaglia", "storia", script + ".bf")) && File.Exists(Path.Combine(all, "eventi", "comandi.txt"));

    public override void _Ready() => AddChild(_director);

    /// <summary>Ciò che sta fra i nemici, bagliore compreso, e il menu.</summary>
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

    /// <summary>Chi sta davanti si trasforma: la luce, e quando si riapre c'è l'altro.</summary>
    public System.Threading.Tasks.Task Transforms(int into) => _becoming.Shine(() => Cues.Becomes(into));

    /// <summary>Un demone insegna: attorno gli si alza il vortice.</summary>
    public void Whispers(bool on)
    {
        if (_storm == null) return;
        _storm.Leans = Aside;
        if (on) _storm.Rise(); else _storm.Fall();
    }
    /// <summary>Il vortice c'è ancora: dopo la fine ci mette tredici passi a svanire.</summary>
    public bool Whispering => _storm is { Turns: true };
    private const float Aside = 110;

    /// <summary>Uno della squadra si fa avanti, e ci resta anche se ha altro da dire; nessuno: se ne va.</summary>
    /// <param name="aside">Accanto c'è un elenco: si fa più in là, come in Pocky.</param>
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
        _hooks = BattleHook.ReadAll(TbcrFile.Parse(File.ReadAllBytes(Path.Combine(_folder, $"ProTable_{script}.tbb")))).ToArray();
        var code = Flw0File.Parse(File.ReadAllBytes(Path.Combine(_folder, script + ".bf")));
        _knows = code.Procedures.Select(p => p.Name).ToHashSet();
        Cues.Forget(absent: code.Calls(EnemiesEnter));
    }
    private const int EnemiesEnter = 0x241;

    /// <summary>Esegue la procedura di quel momento, se ce n'è una.</summary>
    public bool Has(BattleMoment when, int? fallen = null) => Hooks(when, fallen).Any();

    /// <summary>
    /// Lo script ha qualcosa da dire quando cade lui: allora il colpo non lo fa cadere, resta in piedi col lampo bianco e la morte tocca allo script (0x003DE10C chiede a 0x0027E658
    /// se c'è un momento 5 per quel demone, con una procedura che esiste). Vale anche per i ventiquattro incontri in cui la morte in 3D (249) non la chiede nessuno.
    /// </summary>
    public bool Mourns(int demon) => Hooks(BattleMoment.Fallen, demon).Any(h => _knows.Contains(h.Procedure));
    private HashSet<string> _knows = new();

    private IEnumerable<BattleHook> Hooks(BattleMoment when, int? fallen) => _hooks.Where(h => h.When == when && (fallen == null || h.Demon == null || h.Demon == fallen));

    /// <param name="fallen">Chi è appena caduto: le procedure scritte per un altro non lo riguardano.</param>
    public async System.Threading.Tasks.Task Play(BattleMoment when, int? fallen = null)
    {
        foreach (var hook in Hooks(when, fallen).ToArray()) await Play(hook.Procedure);
    }

    public System.Threading.Tasks.Task Play(string procedure)
    {
        // La tabella ne nomina qualcuna che nello script non c'è (gli incontri 180 e 186 e uno di prova): il gioco non la trova e va avanti (0x00291018, 0x002971E4).
        if (!_knows.Contains(procedure)) return System.Threading.Tasks.Task.CompletedTask;
        _director.StartInBattle(Path.Combine(_folder, _name), procedure);
        var ended = new System.Threading.Tasks.TaskCompletionSource();
        _done = ended.SetResult;
        return ended.Task;
    }

    /// <summary>Una procedura della schermata dei risultati; restituisce ciò che risponde.</summary>
    /// <param name="value">Il numero che i testi dicono.</param>
    public async System.Threading.Tasks.Task<int> Tell(string path, string procedure, int value = 0, bool aside = false, string lines = null, Func<int, int, string> fill = null)
    {
        _director.Aside = aside;
        _director.StartInBattle(path, procedure, value, lines, fill);
        var ended = new System.Threading.Tasks.TaskCompletionSource();
        _done = ended.SetResult;
        await ended.Task;
        if (_director.Stage.Message == null) _director.Aside = false; // se una frase resta, resta anche dov'è
        return _director.Answered;
    }

    /// <summary>Il riquadro dei soldi se ne va, prima che la scena si spenga: se no resterebbe fermo dov'è, sopra alla mappa.</summary>
    public async System.Threading.Tasks.Task Purse()
    {
        for (int i = 0; i < 60 && IsInsideTree() && _director.Stage.Tag != null; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    /// <summary>Ciò che era rimasto scritto se ne va.</summary>
    public void Hush() { _director.Stage.Settle(); _director.Aside = false; _director.Redraw(); }
    /// <summary>La battaglia va a dormire, questa finestra no: il bianco in cui svanisce un signore di un Dominio restava sopra alla mappa e alle scene dopo. Da lì in poi lo apre la mappa.</summary>
    public void Uncover() { _director.Stage.Cover(false); _director.Redraw(); }
    public string ThingName(int item) => _director.ThingName(item);
    /// <summary>L'oggetto che un demone porta: lo script lo chiede e lo dà.</summary>
    public int Present { set => _director.Stage.Offering = value; }

    private static DemonVoices _cries;
    // Il gioco tira dallo stesso caso delle regole; qui è a parte, perché un suono non deve cambiare una battaglia.
    private readonly Burroughs.Battle.GameRandom _throat = new(Viewer.Luck);

    /// <summary>Il verso di un demone, a caso fra quelli della sua razza (0x002954CC).</summary>
    public void Cry(int demon, int kind)
    {
        string file = Path.Combine(_folder, "..", "tabelle", "devilVoceTable.tbb");
        _cries ??= File.Exists(file) ? DemonVoices.Read(TbcrFile.Parse(File.ReadAllBytes(file))) : new DemonVoices();
        if (_cries.Pick(Party.Roster?.KinOf(demon) ?? 0, kind, _throat.UpTo) is > 0 and var voice) _director.Stage.Voice?.Invoke(voice, 1);
    }

    /// <summary>Una trattativa, dall'inizio alla fine.</summary>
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

    /// <summary>L'evento che lo script ha chiesto per quando si torna sulla mappa.</summary>
    public string Then() => _director.Stage.TakeArrival()?.Procedure;

    /// <summary>Il pilota legge e risponde come nelle scene.</summary>
    internal void Read(Pilot pilot) => pilot.Talk(_director, () => _press |= Press.Act, by => _press |= by > 0 ? Press.Down : Press.Up);

    /// <summary>Per le prove: un tasto dato da programma.</summary>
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
