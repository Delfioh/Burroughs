using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Quanti fotogrammi al secondo, e il peggiore dell'ultimo secondo: la media da sola nasconde gli scatti. Spento di suo.
///   -- --fps=1       acceso; se no F3, o Start e Select insieme
///   -- --misure=file  scrive ogni fotogramma sopra i 20 ms, e ogni cinque secondi il riassunto: va lanciato senza --fixed-fps, con --disable-vsync
/// </summary>
public partial class Meter : CanvasLayer
{
    private readonly Queue<double> _last = new();
    private double _sum;
    private Label _label;
    private readonly List<double> _all = new();
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private System.IO.StreamWriter _log;
    private int _swept;
    private ulong _scene;
    private int _sweeps;
    private long _made;
    private string _where = "";

    public override void _Ready()
    {
        GetTree().AutoAcceptQuit = false;
        Pace.Begin();
        HdPack.Begin(Options.Pack);
#if DEVELOPER
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new DevMenu());
#endif
        Watch.Begin();
        GetTree().ProcessFrame += () => { double now = _clock.Elapsed.TotalMilliseconds; Share(2, now - _mark); _mark = now; };
        RenderingServer.FramePreDraw += () => { double now = _clock.Elapsed.TotalMilliseconds; Share(0, now - _mark); _mark = now; };
        RenderingServer.FramePostDraw += () => { double now = _clock.Elapsed.TotalMilliseconds; Share(1, now - _mark); _mark = now; };
        if (Viewer.Argument("misure") is { } file) _log = new System.IO.StreamWriter(file) { AutoFlush = true };
        (Layer, Visible, ProcessMode) = (115, Viewer.Argument("fps") != null, ProcessModeEnum.Always);
        AddChild(_label = new Label { HorizontalAlignment = HorizontalAlignment.Center });
        _label.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
        _label.AddThemeColorOverride("font_outline_color", Colors.Black);
        _label.AddThemeConstantOverride("outline_size", 6);
    }

    /// <summary>Come si divide un fotogramma, in media: il nostro codice, il motore che prepara i disegni, e il resto, che è attesa della scheda video o dello schermo.</summary>
    private readonly double[] _shares = new double[3];
    private double _mark;
    private void Share(int which, double took) => _shares[which] += (took - _shares[which]) * 0.05;
    private string Split => $"our code {_shares[0]:0.0} ms, engine {_shares[1]:0.0}, waiting {_shares[2]:0.0}";

    /// <summary>La X della finestra passa dalla stessa uscita del menu.</summary>
    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) Viewer.Close(GetTree());
    }

    public override void _ExitTree() => GlbScene.Clear();

    public override void _Input(InputEvent e)
    {
        if (Fingers.Counts(e)) Visible = !Visible;
    }

    public override void _Process(double delta)
    {
        Story.Elapse(delta);
        if (GetTree().CurrentScene is { } scene && scene.GetInstanceId() != _scene) (_scene, _sweeps) = (scene.GetInstanceId(), 1);
        else if (_sweeps > 0 && --_sweeps == 0) Memory.Sweep();
        Relief.Pass(GetViewport(), $"{GetTree().CurrentScene?.Name}{(GetTree().CurrentScene is Field { Fighting: true } ? ", battaglia" : "")}", delta, Options.Size);
        if (_log != null) Note(_clock.Elapsed.TotalMilliseconds);
        if (!Visible) return;
        _last.Enqueue(delta);
        _sum += delta;
        while (_sum > 1 && _last.Count > 1) _sum -= _last.Dequeue();
        _label.Text = $"{_last.Count / Math.Max(_sum, 1e-6):0} fps, worst {_last.Max() * 1000:0} ms{Late}\n{Split}\n{Options.Told}{Watch.Refused}";
    }

    /// <summary>Quanti metodi si sono compilati giocando, sul telefono: pochi se l'apk li porta già compilati (docs/android.md), migliaia se no, e ognuno è un piccolo inciampo.</summary>
    private static string Late => OS.HasFeature("android") ? $", {System.Runtime.JitInfo.GetCompiledMethodCount()} methods compiled on the fly" : "";

    private double _before, _span, _led;
    private void Note(double now)
    {
        double took = now - _before - (Pilot.Spent - _led);
        _led = Pilot.Spent;
        _before = now;
        string where = $"{GetTree().CurrentScene?.Name} {(GetTree().CurrentScene is Field { Fighting: true } ? "battaglia" : "")}";
        int swept = GC.CollectionCount(0) + GC.CollectionCount(1) + GC.CollectionCount(2);
        long made = GC.GetAllocatedBytesForCurrentThread();
        if (took > 20) _log.WriteLine($"lento {took:0.0} ms a {now / 1000:0.00} s, {where}, raccolte {swept - _swept}, creati {(made - _made) / 1024} KB, {Pilot.Now?.Order}");
        (_swept, _made) = (swept, made);
        _all.Add(took);
        _span += took;
        if (where == _where && _span < 5000) return;
        _all.Sort();
        _log.WriteLine($"riassunto {_where}: {_all.Count} fotogrammi, mediana {_all[_all.Count / 2]:0.00}, 99% {_all[_all.Count * 99 / 100]:0.00}, peggiore {_all[^1]:0.0} ms, {Split}, disegni {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):0}");
        (_where, _span) = (where, 0);
        _all.Clear();
    }
}
