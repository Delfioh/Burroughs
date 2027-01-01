using System;
using Godot;
using Burroughs.Battle;

namespace Burroughs.Viewer;

/// <summary>Le scritte sopra la battaglia: la fascia di chi ha il turno, l'etichetta dell'azione, l'avviso in basso, il bordo rosso.</summary>
public partial class BattleBanner : Node2D
{
    private const int Players = 41, Enemies = 42, PlayerWords = 43, EnemyWords = 44, LeftBlack = 45, RightBlack = 46, PlayerGlow = 47, EnemyGlow = 49, Edge = 126;
    private const int SmallLine = 221;
    private static readonly int[] LabelParts = { 16, 17, 18, 19, 20, 21 };
    private static readonly Rect2 LabelPlace = new(105, 184, 192, 28);
    private const double Tick = 1 / 30.0;

    private readonly SpriteSheet _up, _window, _icons, _numbers;
    private readonly GameText _text, _small;
    private readonly Node2D _glow = new() { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } };
    private readonly Node2D _words = new();

    private double _passed;
    private int _band = Banners.BandLasts + 1, _alarm = -1, _calm, _shown, _left, _lasts;
    private bool _theirs;
    private (string Text, int? Icon)? _label;
    private string _notice;
    private readonly WindowBits _bits;
    private Burroughs.Events.SideTag _purse;
    private int _taken, _ahead;
    public Action<int> Heard;

    public BattleBanner() { }
    public BattleBanner(string folder)
    {
        SpriteSheet Sheet(string name) => new(System.IO.Path.Combine(folder, name));
        (_up, _window, _icons, _numbers) = (Sheet("buttleup"), Sheet("messagewindow"), Sheet("icon"), Sheet("NUMBERFONT"));
        _text = new GameText(System.IO.Path.Combine(folder, "caratteri", "rodin_16_16.bcfnt"));
        _small = new GameText(System.IO.Path.Combine(folder, "caratteri", "rodin_14_14.bcfnt"));
        _bits = new WindowBits(folder);
        AddChild(_glow);
        AddChild(_words);
        _glow.Draw += Glow;
        _words.Draw += Words;
    }

    /// <summary>La fascia PLAYER TURN o ENEMY TURN. Restituisce i secondi da aspettare: mentre svanisce si va già avanti.</summary>
    public double Turn(bool theirs) { (_band, _theirs) = (0, theirs); return (theirs ? Banners.TheyWait : Banners.BandHolds) * Tick; }

    /// <summary>Che cosa sta facendo chi agisce.</summary>
    /// <param name="lasts">Se va via da sola, dopo quanti passi (0x0019E0E0).</param>
    /// <param name="who">Chi la fa: se è Flynn il segno dice anche a che livello è l'abilità (0x0011A8E4).</param>
    public void Label(string text, int? icon = null, int lasts = int.MaxValue, Burroughs.Battle.Fighter who = null, int skill = 0) => (_label, _shown, _left, _lasts, _whose) = ((text, icon), 0, 0, lasts, (who, skill));
    private (Burroughs.Battle.Fighter Who, int Skill) _whose;
    /// <summary>L'App che sta aiutando in una trattativa, col segno della sua categoria (0x0033B2E0, 0x002B6ECC).</summary>
    public void Credit(string app, int kind, int lasts) => Label(app, _icons.Numbered(FirstApp + kind), lasts);
    private const int FirstApp = 1041;
    public void Unlabel() { if (_label != null && _left == 0) _left = 1; }

    /// <summary>I nemici cominciano per primi: il bordo dello schermo si fa rosso finché non hanno colpito.</summary>
    public void Alarm() => (_alarm, _calm) = (0, 0);
    public void Calm() { if (_alarm >= 0 && _calm == 0) _calm = 1; }

    /// <summary>
    /// La striscia "info" in fondo allo schermo, per un secondo e mezzo. Un avviso alla volta: gli altri fanno la fila (0x001B5398), e finché ce n'è una fissa
    /// non se ne aggiungono (0x0022A76C: battaglia automatica).
    /// </summary>
    public void Info(string text)
    {
        if (_stays || string.IsNullOrEmpty(text)) return;
        if (_notice == null) Say(text, Burroughs.Events.InfoStrip.Usual); else _next.Enqueue(text);
    }
    /// <summary>Se c'è un avviso in vista, o uno in fila.</summary>
    public bool Speaks => _notice != null && !_stays;
    private readonly System.Collections.Generic.Queue<string> _next = new();
    /// <summary>Quella di Burroughs sulla mappa: subito, al posto di ciò che c'era.</summary>
    protected void Tell(string text) { _notice = text; _strip.Speak(); }

    /// <summary>La stessa, finché non la si toglie: allora sparisce di colpo.</summary>
    public void Keep(string text) { _stays = text != null; _next.Clear(); if (_stays) Say(text, Burroughs.Events.InfoStrip.Stays); else { _notice = null; _strip.Drown(); } }
    private void Say(string text, int lasts) { _notice = text; _strip.Show(lasts); }
    private readonly Burroughs.Events.InfoStrip _strip = new();
    private bool _stays;

    /// <summary>
    /// Un colpo porta via dei soldi (0x003DDC4C): al posto del numero del danno entra la targhetta della macca, scende in dieci passi e se ne va. Tempi misurati in Pocky.
    /// Lì sta in cima allo schermo basso; da noi sotto le icone del turno, che quell'angolo ce l'hanno già.
    /// </summary>
    /// <param name="ahead">Fra quanti passi entra.</param>
    public void Robbed(int had, int taken, int ahead) => (_purse, _taken, _ahead) = (new Burroughs.Events.SideTag(null, had), taken, Math.Max(0, ahead));
    /// <summary>Per quanti passi si vede: poi il gioco va avanti.</summary>
    public const int PurseLasts = PurseRuns + 21 + 5;
    /// <summary>Quando si legge "Some of your Macca is gone!": il riquadro sta uscendo (misurato).</summary>
    public const int PurseTold = 33;
    private const int PurseRuns = 8, PurseDown = 44;

    private void CountPurse()
    {
        if (_purse == null || _ahead-- > 0) return;
        if (_ahead == -1 - PurseRuns) _purse.Run(-_taken);
        if (_ahead < -1 - PurseRuns && !_purse.Busy) _purse.Leave();
        if (_purse.Tick() is > 0 and var sound) Heard?.Invoke(sound);
        if (_purse.Gone) _purse = null;
    }

    /// <summary>Per ricominciare da capo.</summary>
    public void Clear() { (_band, _alarm, _calm, _label, _notice) = (Banners.BandLasts + 1, -1, 0, null, null); _next.Clear(); _strip.Drown(); _purse = null; }

    /// <summary>Quanto manca al prossimo passo, se si disegna anche in mezzo.</summary>
    private float Part => Options.Fluid ? (float)Math.Clamp(_passed / Tick, 0, 1) : 0;
    private float _dropped, _shifted;

    public override void _Process(double delta)
    {
        for (_passed = Math.Min(_passed + delta, Tick * 5); _passed >= Tick; _passed -= Tick)
        {
            if (_band <= Banners.BandLasts) _band++;
            CountPurse();
            if (_alarm >= 0) _alarm++;
            if (_calm > 0 && ++_calm > Banners.AlarmLeaves) (_alarm, _calm) = (-1, 0);
            if (_label != null) { if (++_shown > _lasts) Unlabel(); if (_left > 0 && ++_left > Banners.LabelLeaves + 1) _label = null; }
            (_dropped, _shifted) = (_strip.Drop, _strip.Shift);
            _strip.Step();
            if (_notice != null && !_strip.Open) { if (_next.TryDequeue(out string next)) Say(next, Burroughs.Events.InfoStrip.Usual); else _notice = null; }
        }
        QueueRedraw();
        foreach (var part in new[] { _glow, _words }) part.QueueRedraw();
    }

    /// <summary>I disegni sono per uno schermo largo 400: le fasce si stirano fino ai bordi, il resto sta nel mezzo.</summary>
    private (float Zoom, float Left, float Beyond) Screen(CanvasItem on)
    {
        var size = GetViewportRect().Size;
        float zoom = size.Y / 240, left = (size.X - 400 * zoom) / 2;
        on.DrawSetTransform(new Vector2(left, 0), 0, new Vector2(zoom, zoom));
        return (zoom, left, left / zoom);
    }

    public override void _Draw()
    {
        if (_up == null) return;
        var (_, _, beyond) = Screen(this);
        var wide = new Rect2(-beyond - 25, 0, 450 + beyond * 2, 240);
        if (_alarm >= 0) _up.Draw(this, Edge, wide, new Color(1, 1, 1, Fluent.Of(Banners.AlarmIn, _alarm + (double)Part).Item1 * Calming));
        if (Banners.BandBetween(_band, Part) is not { } band) return;
        float half = 32 * band.Height;
        _up.Draw(this, _theirs ? Enemies : Players, new Rect2(-beyond, 120 - half, 400 + beyond * 2, half * 2), new Color(1, 1, 1, band.Alpha));
    }

    /// <summary>Ciò che non si sa dove andrà si disegna un passo dopo, venendo da dov'era.</summary>
    private float Late(float was, float now) => Options.Fluid && Math.Abs(now - was) < 60 ? Mathf.Lerp(was, now, Part) : now;

    private float Calming => _calm > 0 ? 1 - Math.Min(_calm + Part, Banners.AlarmLeaves + 1) / (float)(Banners.AlarmLeaves + 1) : 1;

    /// <summary>Ciò che si somma, sotto la striscia nera: il lampo si vede anche attraverso le lettere.</summary>
    private void Glow()
    {
        if (_up == null) return;
        var (_, _, beyond) = Screen(_glow);
        if (_alarm >= 0) _up.Draw(_glow, Edge, new Rect2(-beyond - 25, 0, 450 + beyond * 2, 240), new Color(1, 1, 1, Fluent.Of(Banners.AlarmIn, _alarm + (double)Part).Item2 * Calming));
        if (Banners.BandBetween(_band, Part) is not { Glow: { } glow } band) return;
        int part = _theirs ? EnemyGlow : PlayerGlow;
        float reach = 94 * glow.Wide;
        _up.Draw(_glow, part, new Rect2(glow.At - reach, 88, reach, 64));
        _up.Draw(_glow, part + 1, new Rect2(glow.At, 88, reach, 64));
    }

    private void Words()
    {
        if (_up == null) return;
        var (zoom, left, beyond) = Screen(_words);
        if (_purse != null && _ahead < 0)
        {
            _words.DrawSetTransform(new Vector2(left, PurseDown * zoom), 0, new Vector2(zoom, zoom));
            _bits.Tag(_words, _purse, null, null, null, beyond);
            Screen(_words);
        }
        if (Banners.BandBetween(_band, Part) is { Words: { Alpha: > 0 } words })
        {
            var tint = new Color(1, 1, 1, words.Alpha);
            float half = 16 * words.Height;
            _up.Draw(_words, _theirs ? EnemyWords : PlayerWords, new Rect2(90 + words.Shift, 120 - half, 220, half * 2), tint);
            _up.Draw(_words, LeftBlack, new Rect2(-24 - beyond + words.Shift, 120 - half, 114 + beyond, half * 2), tint);
            _up.Draw(_words, RightBlack, new Rect2(310 + words.Shift, 120 - half, 114 + beyond, half * 2), tint);
        }
        if (_notice != null)
        {
            _words.DrawSetTransform(new Vector2(0, Late(_dropped, _strip.Drop) * zoom), 0, new Vector2(zoom, zoom));
            _bits.Strip(_words, 400 + beyond * 2);
            _small.Draw(_words, _notice, new Vector2(68 + beyond + Late(_shifted, _strip.Shift) * (1 + beyond / 200), SmallLine), Colors.White);
            Screen(_words);
        }
        if (_label is { } label) Label(_words, label.Text, label.Icon);
    }

    private void Label(Node2D on, string text, int? icon)
    {
        var (scale, alpha) = _left > 0 ? Fluent.Of(Banners.LabelOut, _left + (double)Part, 0.7f) : Fluent.Of(Banners.LabelIn, _shown + (double)Part, 0.7f);
        if (alpha <= 0) return;
        var (zoom, left, _) = Screen(on);
        var middle = LabelPlace.GetCenter();
        on.DrawSetTransform(new Vector2(left, 0) + middle * (1 - scale) * zoom, 0, new Vector2(zoom, zoom) * scale);
        var tint = new Color(1, 1, 1, alpha);
        foreach (int part in LabelParts) _window.Draw(on, part, new Rect2(LabelPlace.Position + _window.Laid(part).Position, _window.Laid(part).Size), tint);
        var pen = new Vector2(middle.X - _text.Width(text) / 2, middle.Y - 8.5f); // al centro ci va la scritta: il segno resta fuori, a sinistra
        if (icon is { } i) _icons.Draw(on, i, new Rect2(pen + new Vector2(-13, 2.5f), 12, 12), tint);
        if (icon != null) { _numbers.Seen = alpha; SkillBook.Grade(on, _icons, _numbers, _whose.Who, _whose.Skill, pen + new Vector2(-13, 2.5f)); }
        _text.Draw(on, text, pen, new Color(0, 0, 0, alpha));
    }
}
