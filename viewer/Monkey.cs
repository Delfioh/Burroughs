using System;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Prova di resistenza: dal titolo in poi preme i tasti del joypad a caso, per la strada vera degli eventi, come chi non sa giocare o preme nel momento sbagliato.
/// Trova i blocchi e i guasti che il pilota, che preme solo i tasti giusti, non può vedere. Non è del gioco.
///   -- --scimmia=7          il suo seme: stesso seme, stessi tasti
///   -- --scimmia-da=carica  comincia dal salvataggio più recente invece che da capo
///   -- --scimmia-passi=36000  dopo quanti fotogrammi smette
/// Si lancia con --fixed-fps 30, e con --salvataggi su una cartella sua: salva anche lei.
/// </summary>
public partial class Monkey : Node
{
    // quante volte su cento ogni tasto: conferma e croce più spesso, se no non si va da nessuna parte
    private static readonly (JoyButton Button, int Often)[] Taste =
    {
        (JoyButton.A, 38), (JoyButton.B, 10), (JoyButton.X, 5), (JoyButton.Y, 5), (JoyButton.LeftShoulder, 5), (JoyButton.RightShoulder, 5), (JoyButton.Start, 3), (JoyButton.Back, 1),
        (JoyButton.DpadUp, 7), (JoyButton.DpadDown, 9), (JoyButton.DpadLeft, 6), (JoyButton.DpadRight, 6),
    };
    private const int Still = 30 * 60 * 5;

    private Random _luck;
    private bool _resumes;
    private int _tick, _last, _next, _turns, _since, _scenes;
    private JoyButton? _held;
    private string _told = "", _where = "";

    public override void _Ready()
    {
        if (!int.TryParse(Viewer.Argument("scimmia"), out int seed)) { SetProcess(false); return; }
        _luck = new Random(seed);
        _resumes = Viewer.Argument("scimmia-da") != null;
        _last = int.TryParse(Viewer.Argument("scimmia-passi"), out int most) ? most : 36000;
        ProcessMode = ProcessModeEnum.Always;
    }

    public override void _Process(double delta)
    {
        var scene = GetTree().CurrentScene;
        string where = scene?.Name ?? "", told = where + " " + scene switch { Field f => f.Told, City c => c.Told, Event e => e.Director?.Scene, _ => "" };
        if (where != _where) { _where = where; _scenes++; }
        if (told != _told) (_told, _since) = (told, _tick);
        if (_tick % 1800 == 0) GD.Print($"[scimmia] {_tick} {told}");
        if (_tick - _since == Still) GD.Print($"[scimmia] FERMA da cinque minuti: {told}");
        if (++_tick > _last) { GD.Print($"[scimmia] FINE {_tick}, scene {_scenes}, {told}"); SetProcess(false); Viewer.Close(GetTree()); return; }
        // dal titolo si entra per la strada sicura: a caso prima o poi si sceglie Exit Game
        if (scene is Title title) { Lift(); if (_told != _atTitle) { Rest(); _atTitle = _told; } if (_tick % 10 == 0) title.Drive(_resumes); return; }
        _atTitle = null;
        if (_tick >= _turns) Lean();
        if (_tick < _next) return;
        if (_held != null) { Lift(); _next = _tick + _luck.Next(1, 12); return; }
        int pick = _luck.Next(100);
        foreach (var (button, often) in Taste) if ((pick -= often) < 0) { _held = button; break; }
        Press(_held.Value, true);
        _next = _tick + (_luck.Next(8) == 0 ? _luck.Next(10, 40) : _luck.Next(1, 4));
    }

    /// <summary>La levetta da una parte a caso, per un po'; una volta su quattro ferma.</summary>
    private void Lean()
    {
        _turns = _tick + _luck.Next(10, 90);
        double way = _luck.NextDouble() * Math.Tau, far = _luck.Next(4) == 0 ? 0 : 1;
        Lean(Math.Cos(way) * far, Math.Sin(way) * far);
    }

    private static void Lean(double x, double y)
    {
        foreach (var (axis, value) in new[] { (JoyAxis.LeftX, x), (JoyAxis.LeftY, y) }) Input.ParseInputEvent(new InputEventJoypadMotion { Axis = axis, AxisValue = (float)value });
    }

    /// <summary>Chi muore con la levetta inclinata al titolo farebbe scorrere le voci per sempre.</summary>
    private void Rest() { Lean(0, 0); _turns = 0; }
    private string _atTitle;

    private void Lift() { if (_held is { } button) Press(button, false); _held = null; }
    private static void Press(JoyButton button, bool down) => Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = down, Pressure = down ? 1 : 0 });
}
