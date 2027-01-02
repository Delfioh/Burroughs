using Burroughs.Formats;
using System;
using System.IO;
using Godot;
using Burroughs.Battle;

namespace Burroughs.Viewer;

/// <summary>
/// La finestrella di chi si porta sano e salvo (GuestWin; 0x0011A9B4): la faccia, il nome e i PV, in basso a destra dietro il menu. Entra ed esce col riquadro del denaro (0x002993D4, 0x0026A7C4, le chiamano solo le
/// pagine del menu); mentre si cammina non c'è (visto in Pocky). Sta sullo schermo di sopra, che è 400×240: qui è attaccata all'angolo destro, quale che sia la larghezza.
/// In battaglia è la stessa, da un altro foglio (0x0025F8F0, da 0x002619D0): sullo schermo di sotto fra i ritratti e l'aiuto, a mezza luce mentre si sceglie. La disposizione a schermo solo di Pocky non la
/// prevede: sotto i quattro della squadra è il posto nostro.
/// </summary>
public partial class GuestPane : Control
{
    /// <summary>I ritagli: sette strati, le due barre, e i segnaposto di nome, faccia e finestra.</summary>
    private readonly record struct Cut(string Sheet, int First, int Bar, int Worn, int Name, int Face, int Spot);
    private static readonly Cut Walking = new("messagewindow", 201, 208, 209, 216, 217, 218), Fighting = new("battlelow", 0x5E, 0x66, 0x67, 0x6E, 0x6F, 0x70);
    private const int Layers = 7;
    /// <summary>In battaglia: sotto i riquadri della squadra, che sono grandi 0,9.</summary>
    private static readonly Vector2 Below = new(4, 188);
    private const float Beside = 0.9f;
    private readonly Cut _cut = Walking;
    private readonly bool _fights;
    private int _picture;
    private readonly SpriteSheet _panel, _faces;
    private readonly GameText _text;
    private Fighter _guest;
    private int _hp = -1, _was;
    private double _from = double.NegativeInfinity, _time;
    private const int Holds = 9, Drains = 10;
    public override void _Process(double delta)
    {
        _time += delta;
        if (_fights && (_time - _from) * 30 < Holds + Drains + 2) QueueRedraw();
    }

    /// <summary>La faccina di chi non è un demone; zero, la sua.</summary>
    public int Picture { set { if (_picture != value) (_picture, _hp) = (value, -1); } }

    public static bool Fits(string shared) => GameFiles.Exists(Path.Combine(shared, "messagewindow", "ritagli.ttd")) && GameFiles.Exists(Path.Combine(shared, "faceiconall", "ritagli.ttd"));

    public GuestPane() { }
    public GuestPane(string shared, GameText text, bool fights = false)
    {
        (_fights, _cut) = (fights, fights ? Fighting : Walking);
        (_panel, _faces, _text) = (new(Path.Combine(shared, _cut.Sheet)), new(Path.Combine(shared, "faceiconall")), text);
        (MouseFilter, Visible) = (MouseFilterEnum.Ignore, false);
        AddChild(_gleam);
        _gleam.Draw += () => { Seat(_gleam); _panel.Draw(_gleam, _cut.First, On(_cut.First)); };
        TextureFilter = HdPack.Filter;
        if (!fights) return;
        AddChild(_shine = new Node2D { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } });
        _shine.Draw += DrawShine;
    }

    // Solo in battaglia: l'alone verde di chi agisce (gruppo 12 di "battlelow") e il lampo di chi è colpito (0x00261EF0). I loro posti contano la finestrella 41 punti più in basso del suo segnaposto.
    private const int Halo = 447, HaloParts = 6, Lowered = 41;
    private Node2D _shine; // solo in battaglia
    private float _halo;
    private Color _flash;
    /// <summary>Quanto batte l'alone, e il colore del lampo.</summary>
    public void Shines(float halo, Color flash)
    {
        if (halo == _halo && flash == _flash) return;
        (_halo, _flash) = (halo, flash);
        _shine.QueueRedraw();
    }
    private void DrawShine()
    {
        Seat(_shine);
        if (_halo > 0) for (int id = Halo; id < Halo + HaloParts; id++) _panel.Draw(_shine, id, new Vector2(0, -Lowered), new Color(1, 1, 1, _halo));
        if (_flash.R + _flash.G + _flash.B > 0) _shine.DrawRect(new Rect2(_panel.Place(_cut.Spot).Position, _panel.Laid(_cut.Spot).Size), _flash);
    }

    /// <summary>Il suo centro nello schermo di sotto, e come da lì si passa alla finestra: ci si aprono gli effetti.</summary>
    public (Vector2 Centre, Transform2D Space) Middle()
    {
        var (corner, zoom) = Corner();
        return (_panel.Place(_cut.Spot).Position + _panel.Laid(_cut.Spot).Size / 2, new Transform2D(0, Vector2.One * zoom, 0, corner));
    }

    /// <summary>Il primo strato, che si somma alla scena; gli altri ci stanno sopra normali.</summary>
    private readonly Node2D _gleam = new() { ShowBehindParent = true, Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } };
    private Rect2 On(int id) => new(_panel.Place(_cut.Spot).Position + _panel.Laid(id).Position, _panel.Laid(id).Size);
    private (Vector2 Corner, float Zoom) Corner()
    {
        var view = GetViewportRect().Size;
        float pixel = view.Y / 240, zoom = _fights ? pixel * Beside : pixel;
        var corner = _fights ? Below * pixel - On(_cut.First + 1).Position * zoom : new Vector2(view.X - 400 * pixel, 0);
        return (corner, zoom);
    }
    private void Seat(CanvasItem on)
    {
        var (corner, zoom) = Corner();
        on.DrawSetTransform(corner, 0, Vector2.One * zoom);
    }

    /// <summary>Chi c'è adesso, o nessuno; quanto manca al suo posto, e quanto si vede.</summary>
    public void Follow(Fighter guest, float away, float seen)
    {
        Visible = guest != null && seen > 0;
        (Position, Modulate) = (new Vector2(away * GetViewportRect().Size.Y / 240, 0), new Color(1, 1, 1, seen));
        if (guest == null || guest.Demon == _guest?.Demon && guest.Hp == _hp) return;
        // i PV persi restano arancioni per dieci passi e in dieci se ne vanno, come sui riquadri della squadra (0x002BEAE4)
        (_was, _from) = _fights && _hp > guest.Hp && guest == _guest ? (_hp, _time) : (0, double.NegativeInfinity);
        (_guest, _hp) = (guest, guest.Hp);
        QueueRedraw();
        _gleam.QueueRedraw();
    }

    public override void _Draw()
    {
        if (_guest == null) return;
        var at = _panel.Place(_cut.Spot).Position;
        Seat(this);
        for (int id = _cut.First + 1; id < _cut.First + Layers; id++) _panel.Draw(this, id, On(id));
        // La barra si accorcia, mai del tutto finché è in piedi; sotto un quinto cambia colore (0x002BEAE4).
        var bar = _panel.Laid(_cut.Bar);
        int long_ = (int)(bar.Size.X * _guest.Hp / Math.Max(1, _guest.MaxHp));
        int old = (int)(bar.Size.X * _was / Math.Max(1, _guest.MaxHp)), gone = Math.Clamp((int)Math.Min(100, (_time - _from) * 30 + 0.01) - Holds, 0, Drains);
        if (old > long_) _panel.Draw(this, _cut.First + 10, new Rect2(at + bar.Position + new Vector2(long_, 0), old - (old - long_) * gone / Drains - long_, bar.Size.Y));
        if (_guest.Hp > 0) _panel.Draw(this, _guest.Hp * 5 <= _guest.MaxHp ? _cut.Worn : _cut.Bar, new Rect2(at + bar.Position, Math.Max(1, long_), bar.Size.Y));
        int picture = _picture > 0 ? _picture : Party.PictureOf(_guest.Demon);
        _faces.Draw(this, picture < 512 ? 0 : 3, new Rect2(at + _panel.Place(_cut.Face).Position, 32, 16), null, new Rect2(picture % 16 * 32, picture % 512 / 16 * 16, 32, 16));
        _text.Draw(this, _guest.Name, at + _panel.Place(_cut.Name).Position, Colors.Black); // il carattere da 12 (0x0011AD88, 0x00261DA4)
    }
}
