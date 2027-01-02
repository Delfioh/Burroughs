using System;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Field;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>
/// La mappina dei luoghi. Nel gioco riempie lo schermo di sotto; qui sta dove la mette Pocky a schermo singolo (`map` e `bigmap` in config/hud_layouts.txt):
/// in basso a sinistra a metà, e a richiesta grande in mezzo. Senza fondo, cornice e pulsanti dello zoom, come là.
/// </summary>
public partial class NaviView : Control
{
    /// <summary>La parte dello schermo di sotto che si vede, e dove sta Flynn: in mezzo allo schermo (0x00399BC0).</summary>
    private static readonly Rect2 Part = new(3, 16, 292, 206);
    private static readonly Vector2 Middle = new(160, 120);
    /// <summary>La zona in cui si è, e le altre (0x0039E788).</summary>
    private static readonly Color Here = new(0xb4ff83ff), Elsewhere = new(0xffffff99);
    /// <summary>Il cono di ciò che si guarda, e la freccia di Flynn: otto direzioni l'uno (0x00399C6C).</summary>
    private const int Cone = 3009, Arrow = 3001;
    /// <summary>Nello zoom lontano sono più piccoli, venti ritagli più in là (0x00399C98, 0x00399CD4).</summary>
    private const int Slight = 20;

    private readonly SpriteSheet _map, _icons, _panel;
    private readonly Mapper _mapper;
    private Mapper.Drawn[] _pieces = Array.Empty<Mapper.Drawn>(), _marks = Array.Empty<Mapper.Drawn>();
    private ((int X, int Y)[] Tiles, (System.Numerics.Vector2 At, int Picture)[] Dots) _world;
    private WorldSheet _sheet;
    private Vector2 _foot;
    private int _faces, _looks;

    private (Vector2 At, int Picture)[] _pins = Array.Empty<(Vector2, int)>();
    private string _name = "";
    private readonly GameText _text, _tall;

    public bool Big { get; private set; }
    /// <summary>Lo zoom piccolo: metà grandezza, coi suoi ritagli, e intorno se ne vede il doppio. Sulla mappa del mondo non c'è.</summary>
    public bool Far { get; private set; }
    private bool Shrunk => Far && Big && _sheet == null;

    public static bool Fits(string shared) => new[] { "automap", "icon", "mapnavi" }.All(n => GameFiles.Exists(Path.Combine(shared, n, "ritagli.ttd")) && GameFiles.List(Path.Combine(shared, n), "*.png").Any());

    public NaviView() { }
    public NaviView(string shared, Mapper mapper)
    {
        (_map, _icons, _panel, _mapper) = (new(Path.Combine(shared, "automap")), new(Path.Combine(shared, "icon")), new(Path.Combine(shared, "mapnavi")), mapper);
        string letters = Path.Combine(shared, "caratteri", "rodin_12_12.bcfnt");
        if (GameFiles.Exists(letters)) _text = new GameText(letters);
        if (GameFiles.Exists(letters = Path.Combine(shared, "caratteri", "rodin_16_16.bcfnt"))) _tall = new GameText(letters);
        (MouseFilter, ClipContents, Visible) = (MouseFilterEnum.Ignore, true, false);
    }

    public override void _Ready()
    {
        Lay();
        GetViewport().SizeChanged += Lay;
    }
    public override void _ExitTree() => GetViewport().SizeChanged -= Lay;

    /// <summary>Piccola, grande, grande e lontana, e da capo.</summary>
    public void Toggle()
    {
        if (Big && !Far && _sheet == null) { Shrink(true); return; }
        (Big, Far) = (!Big, false);
        if (!Big) (_drag, _glide) = (Vector2.Zero, Vector2.Zero);
        if (!Big && _mapper.Return()) Refresh(); // nostro: nel gioco c'è un pulsante, ma quella piccola non ne ha
        if (IsInsideTree()) Lay();
    }

    /// <summary>Lo zoom (0x0039B9F8, 0x0039BA80): il punto che si stava guardando resta in mezzo.</summary>
    private void Shrink(bool far)
    {
        if (Far == far) return;
        Far = far;
        _drag *= far ? 0.5f : 2;
        QueueRedraw();
    }

    /// <summary>I pulsanti a destra: sopra, avvicina, al proprio posto, allontana, sotto (0x0023239C, 0x0039B864). Avvicina e allontana stanno nello stesso posto, uno alla volta. Il ritaglio premuto è cinque più in là, per cinque passi.</summary>
    private const int Upper = 4021, Nearer = 4022, Home = 4023, Farther = 4024, Lower = 4025, Pushed = 5;
    private int _pushed;
    private double _until;
    private (int Map, Func<int, bool> Flag) _place;
    /// <summary>Lo spazio dei pulsanti.</summary>
    private float Side => Big ? 28 : 0;
    /// <summary>Quali ci sono: sulla mappa del mondo solo quello di mezzo (0x002323B0).</summary>
    private int[] Buttons => _sheet != null ? new[] { Home } : new[] { Upper, Far ? Nearer : Farther, Home, Lower };
    /// <summary>Le frecce dei piani si spengono se da quella parte non c'è niente.</summary>
    private bool Lit(int button) => button is not (Upper or Lower) || _place.Flag != null && _mapper.Turns(button == Upper ? 1 : -1, _place.Flag);
    private void Push(int button) { (_pushed, _until) = (button, Pushed / 30.0); QueueRedraw(); }

    private void Press(int button)
    {
        if (button is Upper or Lower) { Turn(button == Upper ? 1 : -1); return; }
        Push(button);
        if (button != Home) { Shrink(button == Farther); return; }
        (_drag, _glide) = (Vector2.Zero, Vector2.Zero);
        if (_mapper.Return()) Refresh();
    }

    /// <summary>Si guarda il piano di sopra (1) o di sotto (-1).</summary>
    public bool Turn(int way)
    {
        if (!Big || _sheet != null || _place.Flag == null) return false;
        if (_mapper.Turn(way, _place.Flag)) { Push(way > 0 ? Upper : Lower); Refresh(); }
        return true;
    }
    /// <summary>
    /// Di quanto si è trascinato il disegno col dito o col mouse: nel gioco si fa sullo schermo basso (0x0039B58C). Non c'è un limite, camminando resta spostato, e si torna al proprio
    /// posto cambiando zona o col pulsante di mezzo. Lasciandolo mentre si muove scivola ancora, ogni passo la metà di prima; tenuto fermo per tre passi, no.
    /// </summary>
    private Vector2 _drag, _glide, _last;
    private int _still;
    private bool _held;
    private double _beat;
    public override void _Input(InputEvent e)
    {
        if (!Visible || !Big || _baffled) { _held = false; return; }
        if (e is InputEventMouse && e.Device == InputEvent.DeviceIdEmulation) return; // un dito, che Godot manda una seconda volta come mouse
        var (spot, down) = e switch { InputEventScreenTouch t => (t.Position, t.Pressed), InputEventMouseButton { ButtonIndex: MouseButton.Left } m => (m.Position, m.Pressed), _ => (Vector2.Zero, false) };
        if (e is InputEventScreenTouch or InputEventMouseButton { ButtonIndex: MouseButton.Left })
        {
            if (!down) { if (_held && _still < 3) _glide = _last; _held = false; return; }
            if (!GetGlobalRect().HasPoint(spot)) return;
            GetViewport().SetInputAsHandled();
            var on = (spot - Position) / Zoom + Part.Position - new Vector2(0, Head);
            if (Buttons.FirstOrDefault(b => Spot(b) is { } box && box.HasPoint(on)) is not 0 and var button) { if (Lit(button)) Press(button); return; }
            (_held, _glide, _last, _still) = (true, Vector2.Zero, Vector2.Zero, 0);
            return;
        }
        if (!_held) return;
        var (at, by) = e switch { InputEventScreenDrag d => (d.Position, d.Relative), InputEventMouseMotion { ButtonMask: MouseButtonMask.Left } m => (m.Position, m.Relative), _ => (Vector2.Zero, Vector2.Zero) };
        if (by == Vector2.Zero || !GetGlobalRect().HasPoint(at)) return;
        _drag += by / Zoom;
        _now += by / Zoom;
        QueueRedraw();
        GetViewport().SetInputAsHandled();
    }
    private Vector2 _now;
    private Rect2? Spot(int button) => _panel.Numbered(button) is >= 0 and var id ? _panel.Place(id) : null;

    public override void _Process(double delta)
    {
        if (_pushed != 0 && (_until -= delta) <= 0) { _pushed = 0; QueueRedraw(); }
        for (_beat = Math.Min(_beat + delta, 0.2); _beat >= 1 / 30.0; _beat -= 1 / 30.0)
        {
            if (_held) { if (_now == Vector2.Zero) _still++; else (_last, _still) = (_now, 0); _now = Vector2.Zero; continue; }
            if (_glide.Abs() is { X: <= 0.5f, Y: <= 0.5f }) { _glide = Vector2.Zero; continue; }
            _glide /= 2;
            _drag += _glide;
            QueueRedraw();
        }
    }
    private void Refresh() => Renew(_place.Map, _place.Flag);

    /// <summary>Il nome del posto, che nel gioco sta in cima allo schermo di sotto (0x00231F80).</summary>
    public void Called(string name) { if (_name == name) return; (_name, _drag, _glide) = (name, Vector2.Zero, Vector2.Zero); QueueRedraw(); }

    public void Pin(System.Collections.Generic.IEnumerable<(System.Numerics.Vector2 At, int Picture)> pins)
    {
        var all = pins.Select(p => (new Vector2(p.At.X, p.At.Y), p.Picture)).ToArray();
        if (all.SequenceEqual(_pins)) return;
        _pins = all;
        QueueRedraw();
    }

    /// <summary>In cima a quella grande c'è posto per il nome.</summary>
    private float Head => Big ? Header : 0;
    private const float Header = 14;

    private float Zoom => GetViewportRect().Size.Y / 240 * (Big ? 1 : 0.5f);

    private void Lay()
    {
        var all = GetViewportRect().Size;
        Size = (Part.Size + new Vector2(Side, Head)) * Zoom;
        Position = Big ? (all - Size) / 2 : new Vector2(6 * all.Y / 240, all.Y - Size.Y - 6 * all.Y / 240);
        QueueRedraw();
    }

    /// <summary>Che cosa si è scoperto è cambiato, o si è cambiata zona.</summary>
    public void Renew(int map, Func<int, bool> flag)
    {
        (_sheet, _place) = (WorldSheet.Of(map), (map, flag));
        if (_sheet != null) _world = _mapper.World(map, flag);
        (_pieces, _marks) = _mapper.Look(flag, n => _map.Numbered(n) is >= 0 and var id ? new(_map[id].Width, _map[id].Height) : default);
        if (IsInsideTree() && Big) Lay(); // un piano in più può far comparire le frecce
        QueueRedraw();
    }

    public void Follow(Vector3 at, float facing, Vector3 eye, Vector3 look)
    {
        var foot = _sheet?.Foot(new(at.X, at.Z)) ?? _mapper.Foot(new(at.X, at.Y, at.Z));
        int faces = Mapper.Arrow(_mapper.Turned(facing)), looks = Mapper.Arrow(_mapper.Turned(Mathf.RadToDeg(MathF.Atan2(look.X - eye.X, look.Z - eye.Z))));
        if (_foot == new Vector2(foot.X, foot.Y) && (faces, looks) == (_faces, _looks)) return;
        (_foot, _faces, _looks) = (new(foot.X, foot.Y), faces, looks);
        QueueRedraw();
    }

    private bool _baffled;
    /// <summary>L'analisi è fallita: niente disegno, frecce né pulsanti (0x0039BC48).</summary>
    public bool Baffled { set { if (_baffled == value) return; _baffled = value; QueueRedraw(); } }
    private Burroughs.Events.StageScan _scan;
    /// <summary>Il Guanto sta esaminando: per quel tempo al posto del disegno c'è il suo riquadro (0x0039BF20).</summary>
    public Burroughs.Events.StageScan Scan { set { if (_scan == null && value == null) return; _scan = value; QueueRedraw(); } }
    private const int Written = 0x111B, Working = 0x1120, Unlit = 0x1121, Soft = 0x1122, Bright = 0x1123, Ring = 0x1124;
    private static readonly Color Amber = new(0xF49800FF); // 0x0044CDD0

    /// <summary>I tre ritagli del gruppo 29, i nove quadretti, e la scritta (0x0039C24C) quattordici punti a sinistra del suo posto.</summary>
    private void Work(int aside)
    {
        var by = new Vector2(aside, 0);
        void Put(int number, Vector2 at) { if (_panel.Numbered(number) is >= 0 and var part) _panel.Draw(this, part, at); }
        foreach (int k in new[] { 4381, 4382, 4383 }) Put(k, by);
        void Light(int number, int place) { if (Spot(Ring + place) is { } at && Spot(number) is { } own) Put(number, by + at.Position - own.Position); }
        for (int i = 0; i < 9; i++) Light(Unlit, i);
        foreach (var (bright, soft) in _scan.Lights) { Light(Bright, bright); Light(Soft, soft); }
        if (_tall != null && Spot(Working) is { } line) _tall.Draw(this, "Activating...", line.Position + by - new Vector2(14, 0), Amber);
    }

    private static readonly Color Alarm = new(0xDC0F14FF); // 0x0044CDD4

    /// <summary>I tre ritagli del gruppo 28 e la scritta in mezzo.</summary>
    private void Fail()
    {
        foreach (int k in new[] { 4376, 4377, 4378 }) if (_panel.Numbered(k) is >= 0 and var part) _panel.Draw(this, part, Vector2.Zero);
        if (_text == null || Spot(Written) is not { } line) return;
        _text.Draw(this, Burroughs.Formats.Survey.Baffled, line.Position + new Vector2((int)((line.Size.X - _text.Width(Burroughs.Formats.Survey.Baffled)) / 2), 0), Alarm);
    }

    public override void _Draw()
    {
        if (_mapper == null || _mapper.Floor == null && _sheet == null && !_baffled && _scan == null) return;
        float zoom = Zoom;
        if (Big && _scan == null) DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.45f)); // come il `plate` di Pocky, senza sfumare i bordi
        DrawSetTransform((new Vector2(0, Head) - Part.Position) * zoom, 0, new Vector2(zoom, zoom));
        if (_scan != null) { if (_scan.Aside is { } aside) Work(aside); return; }
        var shift = Middle + _drag.Round() - (Shrunk ? (_foot / 2).Floor() : _foot);
        if (_baffled) Fail();
        else if (_sheet != null) DrawWorld(shift);
        else DrawPlace(shift);
        foreach (int number in _baffled || _sheet == null && _mapper.Away ? Array.Empty<int>() : new[] { Cone + _looks + (Shrunk ? Slight : 0), Arrow + _faces + (Shrunk ? Slight : 0) })
            if (_panel.Numbered(number) is >= 0 and var id) _panel.Draw(this, id, Middle + _drag.Round());
        if (Side > 0 && !_baffled)
        {
            DrawSetTransform((new Vector2(0, Head) - Part.Position) * zoom, 0, new Vector2(zoom, zoom));
            DrawRect(new Rect2(Part.End.X, Part.Position.Y, Side, Part.Size.Y), new Color(0, 0, 0, 0.45f)); // copre ciò che del disegno esce di lì
            foreach (int button in Buttons)
                if (_panel.Numbered(_pushed == button ? button + Pushed : button) is >= 0 and var drawn)
                    _panel.Draw(this, drawn, Vector2.Zero, Lit(button) || _pushed == button ? Colors.White : new Color(1, 1, 1, 0.5f));
        }
        if (Big && _text != null && !(_baffled && _sheet != null)) // sui mondi in rovina non c'è nemmeno il nome
        {
            DrawSetTransform(Vector2.Zero, 0, new Vector2(zoom, zoom));
            DrawRect(new Rect2(0, 0, Part.Size.X, Header), new Color(0, 0, 0, 0.7f));
            _text.Draw(this, _name, new Vector2(MathF.Floor((Part.Size.X - _text.Width(_name)) / 2), 1), Colors.White);
        }
    }

    private void DrawWorld(Vector2 shift)
    {
        if (_panel.Numbered(_sheet.Picture) is >= 0 and var id)
            foreach (var (x, y) in _world.Tiles)
            {
                var from = new Rect2(x * WorldSheet.Tile, y * WorldSheet.Tile, WorldSheet.Tile, WorldSheet.Tile);
                _panel.Draw(this, id, new Rect2(from.Position + shift, from.Size), null, from);
            }
        foreach (var (at, picture) in _world.Dots)
            if (_icons.Numbered(picture) is >= 0 and var dot) _icons.Draw(this, dot, (new Vector2((int)at.X, (int)at.Y) - _icons.Place(dot).Size / 2).Floor() + shift);
    }

    private void DrawPlace(Vector2 shift)
    {
        float scale = Shrunk ? 0.5f : 1;
        int Picture(NaviMark m) => Shrunk ? m.Small : m.Big;
        Vector2 At(NaviMark m) => Shrunk ? new Vector2((int)(m.At.X / 2) + m.Nudge.X, (int)(m.At.Y / 2) + m.Nudge.Y) : new Vector2(m.At.X, m.At.Y);
        foreach (var piece in _pieces)
        {
            if (_map.Numbered(Picture(piece.Mark)) is not (>= 0 and var id)) continue;
            var at = At(piece.Mark);
            var whole = new Rect2(Vector2.Zero, _map[id].Width, _map[id].Height);
            foreach (var box in piece.Open)
            {
                var from = new Vector2(box.X0, box.Y0) * scale;
                var part = whole.Intersection(new Rect2(from - at, new Vector2(box.X1, box.Y1) * scale - from));
                if (part.Size.X > 0 && part.Size.Y > 0) _map.Draw(this, id, new Rect2(at + part.Position + shift, part.Size), piece.Here ? Here : Elsewhere, part);
            }
        }
        foreach (var mark in _marks)
        {
            var sheet = mark.Mark.Kind == NaviKind.Line ? _map : _icons;
            if (sheet.Numbered(Picture(mark.Mark)) is not (>= 0 and var id)) continue;
            var tint = mark.Mark.Kind != NaviKind.Room ? Colors.White : mark.Here ? Here : Elsewhere;
            sheet.Draw(this, id, At(mark.Mark) + shift, tint);
        }
        // I segni messi sui punti: il loro ritaglio piccolo sta quaranta numeri più in là (0x0039DB6C).
        foreach (var (at, picture) in _pins)
            if (_icons.Numbered(Shrunk ? picture + 40 : picture) is >= 0 and var pin) _icons.Draw(this, pin, (Shrunk ? ((at + new Vector2(7, 7)) / 2 - new Vector2(3, 3)).Floor() : at) + shift);
    }
}
