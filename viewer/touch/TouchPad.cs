using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace Touch;

/// <summary>
/// Un controller a schermo che finge di essere il joypad 0: chi ascolta tasti e assi non si accorge di niente. Basta questa cartella e una riga fra gli
/// autoload del progetto; quali pezzi mostrare lo dice il gioco con <see cref="Pieces"/>.
/// Compare al primo tocco e sparisce con la tastiera o un joypad vero. Dove lo schermo non si tocca resta spento.
///   -- --touch=1               acceso anche col mouse
///   -- --touch-mostra=1       già in vista, per le foto
///   -- --touch-grande=1.2      grandezza
///   -- --touch-chiaro=0.4      quanto si vede, da 0 a 1
/// Le stesse due misure si possono scrivere in user://touch.cfg, sezione [touch]: size e opacity.
/// </summary>
public partial class TouchPad : CanvasLayer
{
    internal const string Mine = "touchpad";

    /// <summary>Levetta e croce a sinistra, tasti a destra: va bene per cominciare.</summary>
    public static readonly PadPiece[] Usual =
    {
        new(PadPart.Stick, false, 0.24f, 0.24f, 0.15f), new(PadPart.Cross, false, 0.20f, 0.60f, 0.12f),
        new(PadPart.A, true, 0.20f, 0.14f, 0.075f), new(PadPart.B, true, 0.08f, 0.26f, 0.075f), new(PadPart.X, true, 0.32f, 0.26f, 0.075f), new(PadPart.Y, true, 0.20f, 0.38f, 0.075f),
        new(PadPart.L, false, 0.12f, 0.92f, 0.065f), new(PadPart.R, true, 0.12f, 0.92f, 0.065f),
        new(PadPart.Select, true, 0.52f, 0.06f, 0.045f), new(PadPart.Start, true, 0.40f, 0.06f, 0.045f),
    };

    private readonly TouchBoard _board = new();
    private readonly Face _face = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private IReadOnlyList<PadPiece> _pieces = Usual;
    private bool _works;

    public static TouchPad Now { get; private set; }

    /// <summary>Quanto è grande; 1 è la misura normale.</summary>
    public float Size { get; set; } = 1;
    /// <summary>Quanto si vede quando non lo si tocca.</summary>
    public float Opacity { get; set; } = 0.45f;
    /// <summary>I pezzi da mostrare adesso.</summary>
    public IReadOnlyList<PadPiece> Pieces { get => _pieces; set { if (_pieces == value) return; _board.Use(_pieces = value); Send(); } }
    public IReadOnlyList<PadPlace> Places => _board.Places;

    public override void _Ready()
    {
        Now = this;
        Layer = 110;
        Visible = false;
        ProcessMode = ProcessModeEnum.Always;
        var kept = new ConfigFile();
        if (kept.Load("user://touch.cfg") == Error.Ok) (Size, Opacity) = ((float)kept.GetValue("touch", "size", Size), (float)kept.GetValue("touch", "opacity", Opacity));
        (Size, Opacity) = (Asked("touch-grande") ?? Size, Asked("touch-chiaro") ?? Opacity);
        bool mouse = Asked("touch") > 0;
        _works = mouse || DisplayServer.IsTouchscreenAvailable();
        if (mouse) Input.EmulateTouchFromMouse = true;
        _face.Pad = this;
        AddChild(_face);
        _board.Use(_pieces);
        GetViewport().SizeChanged += Fit;
        Fit();
        Visible = Asked("touch-mostra") > 0;
        SetProcessInput(_works);
    }

    public override void _ExitTree() { GetViewport().SizeChanged -= Fit; if (Now == this) Now = null; }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut || what == NotificationApplicationPaused) { _board.Clear(); Send(); }
        if (what == NotificationApplicationResumed) Fit();
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventScreenTouch touch)
        {
            if (!Visible) { if (touch.Pressed) { Show(true); GetViewport().SetInputAsHandled(); } return; } // il primo tocco lo fa solo comparire
            if (touch.Pressed ? _board.Down(touch.Index, touch.Position.X, touch.Position.Y) : _board.Up(touch.Index)) Take();
        }
        else if (e is InputEventScreenDrag drag) { if (_board.Move(drag.Index, drag.Position.X, drag.Position.Y)) Take(); }
        else if (Visible && !e.HasMeta(Mine) && e is InputEventKey { Pressed: true } or InputEventJoypadButton { Pressed: true } or InputEventJoypadMotion { AxisValue: > 0.5f or < -0.5f }) { if (Visible && !e.HasMeta(Mine)) Show(false); }
    }

    private void Take() { Send(); GetViewport().SetInputAsHandled(); }

    private void Show(bool on)
    {
        Visible = on;
        if (!on) { _board.Clear(); Send(); }
    }

    private void Send()
    {
        var (keys, leans) = _board.Changes();
        foreach (var (key, pressed) in keys) Parse(new InputEventJoypadButton { ButtonIndex = Button(key), Pressed = pressed });
        if (leans)
        {
            Parse(new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = _board.Stick.X });
            Parse(new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = _board.Stick.Y });
            Parse(new InputEventJoypadMotion { Axis = JoyAxis.RightX, AxisValue = _board.Look.X });
            Parse(new InputEventJoypadMotion { Axis = JoyAxis.RightY, AxisValue = _board.Look.Y });
        }
        _face.QueueRedraw();
    }

    private static void Parse(InputEvent e)
    {
        e.Device = 0;
        e.SetMeta(Mine, true); // per riconoscere i nostri da quelli di un joypad vero
        Input.ParseInputEvent(e);
    }

    private static JoyButton Button(PadKey key) => key switch
    {
        PadKey.A => JoyButton.A, PadKey.B => JoyButton.B, PadKey.X => JoyButton.X, PadKey.Y => JoyButton.Y,
        PadKey.L => JoyButton.LeftShoulder, PadKey.R => JoyButton.RightShoulder, PadKey.Start => JoyButton.Start, PadKey.Select => JoyButton.Back,
        PadKey.Up => JoyButton.DpadUp, PadKey.Down => JoyButton.DpadDown, PadKey.Left => JoyButton.DpadLeft, _ => JoyButton.DpadRight,
    };

    private void Fit()
    {
        var size = GetViewport().GetVisibleRect().Size;
        var insets = default(PadInsets);
        if (OS.HasFeature("mobile"))
        {
            // La zona sicura è in punti del vetro, noi disegniamo in quelli del progetto.
            var (safe, glass) = (DisplayServer.GetDisplaySafeArea(), DisplayServer.WindowGetSize());
            if (safe.Size.X > 0 && glass.X > 0)
            {
                var by = size / glass;
                insets = new(safe.Position.X * by.X, safe.Position.Y * by.Y, Math.Max(0, glass.X - safe.End.X) * by.X, Math.Max(0, glass.Y - safe.End.Y) * by.Y);
            }
        }
        _face.Size = size;
        _board.Arrange(size.X, size.Y, insets, Size);
        Send();
    }

    private static float? Asked(string name) =>
        OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith($"--{name}=")) is { } said && float.TryParse(said[(name.Length + 3)..], NumberStyles.Float, CultureInfo.InvariantCulture, out float n) ? n : null;

    /// <summary>Cerchi e lettere, disegnati qui: nessuna immagine.</summary>
    private sealed partial class Face : Control
    {
        public TouchPad Pad;

        public override void _Draw()
        {
            foreach (var p in Pad._board.Places)
            {
                var at = new Vector2(p.X, p.Y);
                if (p.Part is PadPart.Stick or PadPart.Look)
                {
                    Disc(at, p.Radius, false);
                    var (x, y) = p.Part == PadPart.Look ? Pad._board.Look : Pad._board.Stick;
                    Disc(at + new Vector2(x, y) * p.Radius * 0.6f, p.Radius * 0.45f, x != 0 || y != 0);
                }
                else if (p.Part == PadPart.Cross)
                {
                    Disc(at, p.Radius, false);
                    foreach (var (key, way) in new[] { (PadKey.Up, Vector2.Up), (PadKey.Down, Vector2.Down), (PadKey.Left, Vector2.Left), (PadKey.Right, Vector2.Right) })
                    {
                        Vector2 tip = at + way * p.Radius * 0.82f, foot = at + way * p.Radius * 0.42f, side = way.Orthogonal() * p.Radius * 0.26f;
                        DrawColoredPolygon(new[] { tip, foot + side, foot - side }, Ink(Pad._board.Held.Contains(key)));
                    }
                }
                else
                {
                    bool held = Pad._board.Held.Contains(Enum.Parse<PadKey>(p.Part.ToString()));
                    Disc(at, p.Radius, held);
                    string said = p.Part.ToString();
                    int size = (int)(p.Radius * (said.Length > 1 ? 0.62f : 1.05f));
                    var font = ThemeDB.FallbackFont;
                    DrawString(font, at + new Vector2(-font.GetStringSize(said, fontSize: size).X / 2, size * 0.36f), said, fontSize: size, modulate: Ink(held));
                }
            }
        }

        private Color Ink(bool held) => new(1, 1, 1, held ? 1 : Math.Min(1, Pad.Opacity * 1.7f));

        private void Disc(Vector2 at, float radius, bool held)
        {
            DrawCircle(at, radius, new Color(0.08f, 0.09f, 0.12f, held ? 0.75f : Pad.Opacity * 0.6f));
            DrawArc(at, radius - 1, 0, Mathf.Tau, 40, new Color(1, 1, 1, held ? 0.95f : Pad.Opacity), 2, true);
        }
    }
}
