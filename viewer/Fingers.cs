using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Events;
using Godot;
using Touch;

namespace Burroughs.Viewer;

/// <summary>
/// Dice al controller a schermo quali pezzi mostrare, schermata per schermata, perché non copra riquadri e menu. Le posizioni sono nostre: nell'originale il
/// tocco era quello dello schermo di sotto, che qui non c'è.
///   -- --dita=1     il pilota non chiama più i metodi: preme i tasti del controller, con dita finte. Vuole --touch=1
/// </summary>
public partial class Fingers : Node
{
    // La levetta solo dove si cammina: davanti a un elenco lo farebbe scorrere a ogni tremito.
    private static readonly PadPiece[] Walking =
    {
        new(PadPart.Stick, false, 0.24f, 0.26f, 0.15f),
        new(PadPart.A, true, 0.21f, 0.14f, 0.075f), new(PadPart.B, true, 0.09f, 0.26f, 0.075f), new(PadPart.Y, true, 0.21f, 0.38f, 0.075f), new(PadPart.X, true, 0.33f, 0.26f, 0.075f),
        new(PadPart.L, false, 0.12f, 0.62f, 0.065f), new(PadPart.R, true, 0.12f, 0.62f, 0.065f),
        new(PadPart.Select, false, 0.12f, 0.93f, 0.045f), new(PadPart.Start, false, 0.24f, 0.93f, 0.045f),
        new(PadPart.Cross, false, 0.50f, 0.13f, 0.09f), // su e giù servono alle scale
    };
    // Con la seconda levetta sotto il pollice destro, i tasti salgono.
    private static readonly PadPiece[] Looking = Walking.Where(p => !p.Right).Concat(new PadPiece[]
    {
        new(PadPart.Look, true, 0.24f, 0.18f, 0.13f),
        new(PadPart.A, true, 0.21f, 0.41f, 0.075f), new(PadPart.B, true, 0.09f, 0.53f, 0.075f), new(PadPart.Y, true, 0.21f, 0.65f, 0.075f), new(PadPart.X, true, 0.33f, 0.53f, 0.075f),
        new(PadPart.R, true, 0.42f, 0.36f, 0.065f),
    }).ToArray();
    private static readonly PadPiece[] Talking =
    {
        new(PadPart.Cross, false, 0.17f, 0.42f, 0.14f),
        new(PadPart.A, true, 0.12f, 0.36f, 0.085f), new(PadPart.B, true, 0.12f, 0.56f, 0.07f), new(PadPart.Start, true, 0.10f, 0.93f, 0.045f),
        new(PadPart.X, true, 0.29f, 0.46f, 0.06f), new(PadPart.L, false, 0.12f, 0.66f, 0.055f), new(PadPart.R, true, 0.12f, 0.74f, 0.055f),
    };
    // A sinistra ci sono i PV, in basso a destra gli elenchi e la scheda del nemico: restano la striscia accanto ai riquadri e il fianco destro.
    private static readonly PadPiece[] Fighting =
    {
        new(PadPart.Cross, false, 0.60f, 0.26f, 0.14f),
        new(PadPart.A, true, 0.12f, 0.52f, 0.085f), new(PadPart.B, true, 0.12f, 0.70f, 0.07f), new(PadPart.X, true, 0.29f, 0.62f, 0.06f),
    };
    // Come sopra, coi tasti che servono all'elenco.
    private static readonly PadPiece[] Trading =
    {
        new(PadPart.Cross, false, 1.12f, 0.27f, 0.14f),
        new(PadPart.A, true, 0.12f, 0.30f, 0.085f), new(PadPart.B, true, 0.12f, 0.50f, 0.07f), new(PadPart.X, true, 0.29f, 0.42f, 0.06f), new(PadPart.Y, true, 0.29f, 0.24f, 0.06f),
        new(PadPart.L, true, 0.30f, 0.64f, 0.055f), new(PadPart.R, true, 0.12f, 0.64f, 0.055f),
    };
    // L'elenco dei posti e la sua figura stanno a sinistra.
    private static readonly PadPiece[] InTown =
    {
        new(PadPart.Cross, false, 1.12f, 0.27f, 0.14f),
        new(PadPart.A, true, 0.12f, 0.30f, 0.085f), new(PadPart.B, true, 0.12f, 0.50f, 0.07f), new(PadPart.X, true, 0.29f, 0.42f, 0.06f),
        new(PadPart.Select, true, 0.22f, 0.93f, 0.045f), new(PadPart.Start, true, 0.10f, 0.93f, 0.045f),
    };

    /// <summary>L e R: anche Q ed E.</summary>
    public static int Leafs(InputEvent e) => e switch
    {
        InputEventKey { Pressed: true, Echo: false, Keycode: Key.E } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.RightShoulder } => 1,
        InputEventKey { Pressed: true, Echo: false, Keycode: Key.Q } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.LeftShoulder } => -1,
        _ => 0,
    };
    public static bool Sorts(InputEvent e) => e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.X } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.X };
    public static bool Compares(InputEvent e) => e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Y } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Y };

    /// <summary>Il menu del campo, tasto Y del 3DS: quello a sinistra del joypad, o M.</summary>
    public static bool Camps(InputEvent e) => e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.M } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.X };

    public static bool Fake { get; } = Viewer.Argument("dita") != null;
    private static readonly Dictionary<int, int> Lifts = new();
    private static bool _leans;

    /// <summary>Di suo Godot lega croce e levetta, ma non A e B: senza, nemmeno un joypad vero confermerebbe.</summary>
    public override void _Ready()
    {
        InputMap.ActionAddEvent("ui_accept", new InputEventJoypadButton { ButtonIndex = JoyButton.A, Device = -1 });
        InputMap.ActionAddEvent("ui_cancel", new InputEventJoypadButton { ButtonIndex = JoyButton.B, Device = -1 });
    }

    private static readonly (string Way, Key Key)[] Ways = { ("ui_up", Key.Up), ("ui_down", Key.Down), ("ui_left", Key.Left), ("ui_right", Key.Right) };
    private readonly double[] _downs = { -1, -1, -1, -1 };

    /// <summary>I passi del gioco da quando si è aperto: per i tocchi.</summary>
    public static double Clock { get; private set; }
    public enum Touching { Down, Moves, Up }
    private static int _finger = -1;

    /// <summary>Il dito che indica, o il mouse: dov'è nella finestra e che cosa fa. Null se è altro. Chi ascolta può essere più d'uno: la risposta non cambia. I tasti a schermo i loro tocchi se li sono già presi.</summary>
    public static (Vector2 At, Touching How)? Point(InputEvent e)
    {
        if (e is InputEventMouse && (e.Device == InputEvent.DeviceIdEmulation || Input.EmulateTouchFromMouse)) return null; // lo stesso dito, che Godot manda due volte
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } m: return (m.Position, m.Pressed ? Touching.Down : Touching.Up);
            case InputEventMouseMotion { ButtonMask: MouseButtonMask.Left } m: return (m.Position, Touching.Moves);
            case InputEventScreenTouch { Pressed: true } t: _finger = t.Index; return (t.Position, Touching.Down);
            case InputEventScreenTouch t when t.Index == _finger: return (t.Position, Touching.Up);
            case InputEventScreenDrag d when d.Index == _finger: return (d.Position, Touching.Moves);
            default: return null;
        }
    }

    /// <summary>Una freccia per i menu: il colpo, e le ripetizioni coi tempi del gioco (<see cref="Rolling"/>). Quelle di Windows non contano.</summary>
    public static bool Way(InputEvent e, string way) => !(e is InputEventJoypadMotion && Mannequin.Poses) && e.IsActionPressed(way, Rolling.Held);

    /// <summary>La levetta come quattro tasti, a destra e in su: quella vera, o W, A, S, D come quando si cammina.</summary>
    public static Vector2I Lever()
    {
        static int Pressed(Key key) => Input.IsKeyPressed(key) ? 1 : 0;
        var tilt = Tilt;
        return new(Math.Clamp(tilt.X + Pressed(Key.D) - Pressed(Key.A), -1, 1), Math.Clamp(tilt.Y + Pressed(Key.W) - Pressed(Key.S), -1, 1));
    }
    private const float Leans = 0.5f;
    private static Vector2I Tilt
    {
        get
        {
            static int Side(float v) => Math.Abs(v) < Leans ? 0 : Math.Sign(v);
            return new(Side(Input.GetJoyAxis(0, JoyAxis.LeftX)), -Side(Input.GetJoyAxis(0, JoyAxis.LeftY)));
        }
    }

    /// <summary>Start nei menu: anche V.</summary>
    public static bool Starts(InputEvent e) => e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.V } || Saves(e);

    /// <summary>Croce, levetta o tastiera: chi tiene giù una direzione la preme di nuovo ogni tanto.</summary>
    private void Repeat(double delta)
    {
        for (int i = 0; i < Ways.Length; i++)
        {
            if (!Input.IsActionPressed(Ways[i].Way) || Mannequin.Poses && Tilt != Vector2I.Zero) { _downs[i] = -1; continue; }
            if (_downs[i] < 0) { _downs[i] = 0; continue; }
            int before = (int)_downs[i];
            _downs[i] += delta * 30;
            for (int step = before + 1; step <= (int)_downs[i]; step++)
            {
                if (!Rolling.Repeats(step)) continue;
                var again = new InputEventKey { Keycode = Ways[i].Key, Pressed = true, Echo = true };
                again.SetMeta(TouchPad.Mine, true); // non viene da una tastiera vera: il pad a schermo resta
                Rolling.Held = true;
                try { GetViewport().PushInput(again); } finally { Rolling.Held = false; }
            }
        }
    }

    /// <summary>"--tastiera=W:30:10,V:60:2": tasti veri, ognuno dal suo fotogramma e per quanti; per provare ciò che il pilota chiama senza tastiera.</summary>
    private static readonly (Key Key, int From, int For)[] Typed = (Viewer.Argument("tastiera") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select(t => t.Split(':')).Select(t => (Enum.Parse<Key>(t[0]), int.Parse(t[1]), int.Parse(t[2]))).ToArray();
    /// <summary>"--tocchi=0.5:0.7:90:4,…": un dito dove (da 0 a 1 nella finestra), da quale fotogramma e per quanti; per provare i menu che si toccano. Con altri due numeri, "0.9:0.2:90:30:0.9:0.8", nel frattempo si trascina fin lì. "--col-mouse=1": col mouse invece che col dito.</summary>
    private static readonly (Vector2 At, int From, int For, Vector2 To)[] Touched = (Viewer.Argument("tocchi") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select(t => t.Split(':').Select(n => float.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).Select(t => (new Vector2(t[0], t[1]), (int)t[2], (int)t[3], t.Length > 5 ? new Vector2(t[4], t[5]) : new Vector2(t[0], t[1]))).ToArray();
    private int _frame;

    public override void _Process(double delta)
    {
        foreach (var (key, from, held) in Typed)
            if (_frame == from || _frame == from + held) Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = _frame == from });
        foreach (var (at, from, held, to) in Touched)
        {
            var size = GetViewport().GetVisibleRect().Size;
            bool mouse = Viewer.Argument("col-mouse") != null;
            if (_frame == from || _frame == from + held)
            {
                var spot = (_frame == from ? at : to) * size;
                if (mouse) Send(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = spot, GlobalPosition = spot, Pressed = _frame == from, ButtonMask = _frame == from ? MouseButtonMask.Left : 0 });
                else Touch(7, spot, _frame == from);
            }
            else if (at != to && _frame > from && _frame < from + held)
            {
                var spot = at.Lerp(to, (float)(_frame - from) / (held - 1)) * size;
                Send(mouse ? new InputEventMouseMotion { Position = spot, GlobalPosition = spot, ButtonMask = MouseButtonMask.Left } : new InputEventScreenDrag { Index = 7, Position = spot });
            }
        }
        _frame++;
        Clock += delta * 30;
        Repeat(delta);
        if (TouchPad.Now is not { } pad) return;
        pad.Pieces = GetTree().CurrentScene switch
        {
            Field { Fighting: true } or Battle => Fighting,
            Field { Camps: true } => Talking,
            Field { Strolls: true } => Options.Glides ? Looking : Walking,
            City { Camps: true } => Talking,
            City { Trades: true } => Trading,
            City { Picks: true } => InTown,
            _ => Talking,
        };
        foreach (var (finger, left) in Lifts.ToArray())
            if (left > 0) Lifts[finger] = left - 1;
            else { Lifts.Remove(finger); Touch(finger, Vector2.Zero, false); }
    }

    /// <summary>Un colpetto su un tasto. Falso se non si gioca con le dita: allora fa chi chiama.</summary>
    public static bool Tap(PadPart part, Vector2 way = default)
    {
        if (!Fake) return false;
        int finger = 1 + (int)part;
        if (Lifts.ContainsKey(finger)) return true; // è ancora giù
        if (!TouchPad.Now.Visible) { Touch(9, new(5, 5), true); Touch(9, new(5, 5), false); return true; }
        if (TouchPad.Now.Places.FirstOrDefault(p => p.Part == part) is not { Radius: > 0 } place) { GD.PrintErr($"[dita] qui {part} non c'è"); return true; }
        Touch(finger, new Vector2(place.X, place.Y) + way * place.Radius * 0.7f, true);
        Lifts[finger] = 2;
        return true;
    }

    /// <summary>Salvare, F5 o Start; la difficoltà, F6 o Select. Nell'originale stanno nei menu, che qui non ci sono ancora: tasti nostri.</summary>
    public static bool Saves(InputEvent e) => e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F5 } || Pair(e) == PadPair.Acts.First;
    public static bool Eases(InputEvent e) => e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F6 } || Pair(e) == PadPair.Acts.Second;
    /// <summary>Il contatore dei fotogrammi, F3 o Start e Select insieme.</summary>
    public static bool Counts(InputEvent e) => e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F3 } || Pair(e) == PadPair.Acts.Both;

    private static readonly PadPair StartSelect = new();
    private static ulong _heard;
    private static PadPair.Acts _said;

    /// <summary>Start e Select. Lo stesso evento lo chiedono in più d'uno: conta una volta sola, e la risposta è la stessa per tutti.</summary>
    private static PadPair.Acts Pair(InputEvent e)
    {
        if (e is not InputEventJoypadButton { ButtonIndex: JoyButton.Start or JoyButton.Back } b) return PadPair.Acts.None;
        if (_heard != b.GetInstanceId()) (_heard, _said) = (b.GetInstanceId(), StartSelect.Feed(b.ButtonIndex == JoyButton.Back, b.Pressed));
        return _said;
    }

    public static bool Tap(int step) => Tap(PadPart.Cross, step > 0 ? Vector2.Down : Vector2.Up);

    /// <summary>Il pollice sulla levetta; niente per alzarlo.</summary>
    public static bool Lean(System.Numerics.Vector2? way)
    {
        if (!Fake) return false;
        var place = TouchPad.Now.Places.FirstOrDefault(p => p.Part == PadPart.Stick);
        if (way is not { } to || place.Radius <= 0) { if (_leans) Touch(0, Vector2.Zero, false); _leans = false; return true; }
        if (!TouchPad.Now.Visible) { Touch(9, new(5, 5), true); Touch(9, new(5, 5), false); return true; }
        var at = new Vector2(place.X, place.Y) + new Vector2(to.X, -to.Y) * place.Radius;
        if (!_leans) Touch(0, at, true);
        else Send(new InputEventScreenDrag { Index = 0, Position = at });
        _leans = true;
        return true;
    }

    private static void Touch(int finger, Vector2 at, bool down) => Send(new InputEventScreenTouch { Index = finger, Position = at, Pressed = down });

    private static void Send(InputEvent e)
    {
        // Gli eventi veri arrivano in punti del vetro, e la finestra li porta in quelli del progetto.
        var glass = ((SceneTree)Engine.GetMainLoop()).Root.GetFinalTransform();
        if (e is InputEventScreenTouch t) t.Position = glass * t.Position;
        if (e is InputEventScreenDrag d) d.Position = glass * d.Position;
        if (e is InputEventMouse m) m.Position = glass * m.Position;
        Input.ParseInputEvent(e);
    }
}
