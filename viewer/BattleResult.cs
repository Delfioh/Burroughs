using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>
/// La schermata "Battle Result" e la scheda LEVEL UP. I posti vengono dai ritagli del gioco (tex/levelupresult e tex/status, dove rettangoli vuoti
/// segnano cifre e ritratti); la scheda è disposta su uno schermo solo come in Pocky (config/hud_layouts.txt, sezione levelup). Che cosa succede e quando lo dice
/// <see cref="ResultCourse"/>; il disegno è 0x003B35A8 per lo schermo alto e 0x003B6150 per quello basso, dove sta la riserva.
/// </summary>
public partial class BattleResult : Node2D
{
    public const int AppPointsPerLevel = 10;
    /// <param name="Portrait">Il nome del ritratto in stbustup.</param>
    /// <param name="Risen">Come si annuncia che è salito.</param>
    /// <param name="Picture">Il ritratto per la faccina.</param>
    public sealed record Member(string Name, string Risen, string Portrait, ResultCard Card, Fighter Who, int Picture);
    /// <summary>Un oggetto trovato.</summary>
    /// <param name="Fresh">Non se ne era mai avuto uno.</param>
    public sealed record Found(string Name, int Icon, int Many, bool Fresh);

    private enum Page { Closed, Tally, Level, Points }

    private const double Tick = 1 / 30.0;
    private const int Title = 4, Obtained = 60, FirstCard = 48, FirstItem = 71, ItemBack = 62, ItemIcon = 66, ItemName = 67, ItemDigits = 68, FirstNew = 77, ItemFlash = 281;
    private const int FullBar = 20, Halo = 21, Band = 26, BandAt = 47, FirstDigit = 46, FirstState = 285, StatesShown = 6, StateBack = 9, StateLasts = 0x30;
    private const int SmallDigits = 0, Plus = 10, Comma = 12, Times = 13, Slash = 15, LevelDigits = 163, GainDigits = 153;
    private static readonly Color Lime = new(0.45f, 0.88f, 0.15f), Orange = new(0.96f, 0.6f, 0), Grey = new(0.35f, 0.35f, 0.35f), Green = new(0, 0.52f, 0);
    private static readonly int[] AffinityWords = { 80, 75, 79, 76, 77, 78 }; // normale, annulla, debole, riflette, assorbe, resiste

    private const int OkWord = 23, ResetWord = 71, EqualWord = 127, AllotWord = 138;
    private readonly SpriteSheet _sheet, _status, _numbers, _portraits, _keys, _icons, _faces;
    private readonly WindowBits _bits;
    private readonly GameText _text, _small, _tiny;
    private readonly Glow _glow;
    private readonly Node2D _shine = new() { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } };
    private readonly string[] _helps = Array.Empty<string>();

    private Page _page;
    private double _passed;
    private int _steps, _leaving = -1;
    private Member[] _members = Array.Empty<Member>(); // per posto: uno vuoto è nullo
    private Member[] _reserve = Array.Empty<Member>(), _all = Array.Empty<Member>();
    private Found[] _items = Array.Empty<Found>();
    private ResultCourse _course;
    private Of _of;
    /// <summary>Da dove viene l'esperienza: cambiano i titoli, e solo dopo una battaglia la schermata suona quando compare.</summary>
    public enum Of { Battle, Quest, Fusion }
    private TaskCompletionSource _done;

    private Fighter _hero;
    private (int Hp, int Mp) _was;
    private int _next, _points, _added;
    private Allotment _allotment;
    private bool _allots;

    public bool Open => _page != Page.Closed || Demon is { Open: true };
    /// <summary>La pagina di un demone che cresce; niente se la sonda non ha preparato i suoi testi.</summary>
    public DemonPage Demon { get; private set; }
    public Action<int> Heard, Hums;
    /// <summary>Un suono che gira finché non lo si ferma: quello dei numeri che corrono.</summary>
    public Func<int, int> Rings;
    public Action<int> Silences;
    private int _ring;

    public BattleResult() { }
    public BattleResult(string folder)
    {
        SpriteSheet Sheet(string name) => new(Path.Combine(folder, name));
        (_sheet, _status, _numbers, _portraits) = (Sheet("levelupresult"), Sheet("status"), Sheet("NUMBERFONT"), Sheet("stbustup"));
        (_keys, _icons, _faces, _bits) = (Sheet("buttonhelp"), Sheet("icon"), Sheet("faceiconall"), new WindowBits(folder));
        _text = new GameText(Path.Combine(folder, "caratteri", "rodin_16_16.bcfnt"));
        _small = new GameText(Path.Combine(folder, "caratteri", "rodin_14_14.bcfnt"));
        _tiny = new GameText(Path.Combine(folder, "caratteri", "rodin_12_12.bcfnt"));
        AddChild(_glow = new Glow(this));
        AddChild(_shine);
        _shine.Draw += Shine;
        if (Ripening.Ready(Path.Combine(folder, ".."))) AddChild(Demon = new DemonPage(folder) { Heard = n => Heard?.Invoke(n), Hums = n => Hums?.Invoke(n) });
        string helps = Path.Combine(folder, "..", "battaglia", "risultati", "aiuti.tbb");
        if (!File.Exists(helps)) return;
        var table = TbcrFile.Parse(File.ReadAllBytes(helps)).Tables[1];
        _helps = Enumerable.Range(0, table.RowCount).Select(i => System.Text.Encoding.ASCII.GetString(table.Row(i)).TrimEnd('\0')).ToArray();
    }

    /// <summary>I risultati, finché chi gioca non li chiude.</summary>
    /// <param name="members">Chi è in campo, per posto: uno vuoto è nullo.</param>
    /// <param name="reserve">Gli altri demoni della lista.</param>
    /// <param name="order">Tutti, nell'ordine in cui li si annuncia.</param>
    /// <param name="purse">Il denaro di prima; il guadagno ci scorre dentro.</param>
    public Task Tally(Member[] members, Member[] reserve, Member[] order, Found[] items, int purse, int won, Of of = Of.Battle)
    {
        (_members, _reserve, _all, _items, _of) = (members, reserve, order, items, of);
        _course = new ResultCourse(order.Select(m => m.Card), items.Select(i => i.Fresh), purse, won);
        return Show(Page.Tally);
    }

    /// <summary>La scheda di Flynn: il gioco parla, poi si distribuiscono i punti e si conferma.</summary>
    /// <returns>Quanti punti a ogni caratteristica.</returns>
    public async Task<int[]> Rise(Fighter hero, (int Hp, int Mp) was, int next, int levels, Func<string, int, Task<int>> tell)
    {
        (_hero, _was, _next, _allotment, _allots) = (hero, was, next, new Allotment(hero.Stats, levels * Growth.PointsPerLevel), false);
        var shown = Show(Page.Level);
        await Until(Arrives);
        await tell("ProcPlayerLevelup", levels);
        do
        {
            _allots = true;
            _done = new TaskCompletionSource();
            await _done.Task;
            _allots = false;
        }
        while (await tell("ParamCheck", 0) != 0);
        return _allotment.Added;
    }

    /// <summary>I punti App, sopra alla stessa scheda, e poi via tutto.</summary>
    public async Task Points(int had, int added, Func<string, int, Task<int>> tell)
    {
        (_points, _added, _page, _steps) = (had, added, Page.Points, 0);
        await tell("ProcPlayerAppPointGet", added);
        _leaving = 0;
        _done = new TaskCompletionSource();
        await _done.Task;
    }

    /// <summary>A che passo è: continua a contare anche mentre se ne va.</summary>
    internal int Passed => _course == null ? 0 : _course.Passed + Math.Max(0, _course.Left);

    private Task Show(Page page)
    {
        (_page, _steps, _leaving, _passed) = (page, 0, -1, 0);
        _done = new TaskCompletionSource();
        return _done.Task;
    }

    private async Task Until(int step) { while (_steps < step && IsInsideTree()) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Open) return;
        foreach (string action in new[] { "ui_accept", "ui_cancel", "ui_up", "ui_down", "ui_left", "ui_right" })
            if (e.IsActionPressed(action, true)) { Hear(action); GetViewport().SetInputAsHandled(); return; }
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.X } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.X }) { Hear("ui_x"); GetViewport().SetInputAsHandled(); }
        if (Fingers.Compares(e)) { Hear("ui_y"); GetViewport().SetInputAsHandled(); }
    }

    /// <summary>Quanto conta ogni caratteristica per chi gioca da sé di spada: Forza e Agilità, e delle altre un po'.</summary>
    private static readonly float[] Weights = { 4, 1, 1, 3, 1 };
    /// <summary>Un tasto alla volta: i punti vanno a quella rimasta più indietro. Tutti nella Forza si picchia forte, ma si è colpiti sempre.</summary>
    /// <returns>Se c'erano punti da dare.</returns>
    internal bool Allot()
    {
        if (_page != Page.Level || !_allots || Demon is { Open: true } || _allotment.Left == 0) return false;
        int least = Enumerable.Range(0, Weights.Length).MinBy(i => _allotment.Now(i) / Weights[i]);
        Hear(_allotment.Row == least ? "ui_right" : _allotment.Row < least ? "ui_down" : "ui_up");
        return true;
    }

    /// <summary>Il tasto di chi vuole andare avanti senza guardare: per il pilota e le prove.</summary>
    public string Guess() => Demon is { Open: true } ? Demon.Guess() : "ui_accept";

    public void Hear(string action)
    {
        if (Demon is { Open: true }) { Demon.Hear(action); return; }
        if (_page == Page.Tally && action == "ui_accept") { Sound(_course.Press()); Hum(); }
        if (_page != Page.Level || !_allots) return;
        switch (action)
        {
            case "ui_accept" when _allotment.Left == 0: _done.TrySetResult(); break;
            case "ui_accept" or "ui_right": _allotment.Add(1); break;
            case "ui_left": _allotment.Add(-1); break;
            case "ui_up": _allotment.Move(-1); break;
            case "ui_down": _allotment.Move(1); break;
            case "ui_cancel": _allotment.Reset(); break;
            case "ui_x": _allotment.Even(); break;
        }
    }

    private void Sound(IReadOnlyList<int> all) { foreach (int one in all) Heard?.Invoke(one); }

    /// <summary>I numeri che corrono hanno un suono che gira: si ferma con loro.</summary>
    private void Hum()
    {
        bool runs = _page == Page.Tally && _course.Counting;
        if (runs == (_ring != 0)) return;
        if (runs) _ring = Rings?.Invoke(ResultCourse.Counts) is > 0 and var ring ? ring : -1; else { Silences?.Invoke(_ring); _ring = 0; }
    }

    public override void _ExitTree() { if (_ring != 0) Silences?.Invoke(_ring); _ring = 0; }

    public override void _Process(double delta)
    {
        if (_page == Page.Closed) return;
        for (_passed = Math.Min(_passed + delta, Tick * 5); _passed >= Tick; _passed -= Tick)
        {
            _steps++;
            if (_page == Page.Tally)
            {
                Sound(_course.Step());
                Hum();
                if (!_course.Gone) continue;
                _page = Page.Closed;
                _done.TrySetResult();
                break;
            }
            if (_leaving < 0 || ++_leaving <= Leaves) continue;
            (_page, _leaving) = (Page.Closed, -1);
            _done.TrySetResult();
            break;
        }
        QueueRedraw();
        _glow.QueueRedraw();
        _shine.QueueRedraw();
    }

    private const int Leaves = 5, Arrives = 32;

    public override void _Draw()
    {
        if (_page == Page.Closed) return;
        var size = GetViewportRect().Size;
        float zoom = size.Y / 240, beyond = (size.X / zoom - 400) / 2;
        void At(float x, float y, float scale = 1) => DrawSetTransform(new Vector2(beyond + x, y) * zoom, 0, new Vector2(zoom, zoom) * scale);
        if (_page == Page.Tally) Results(At, beyond);
        else Sheet(At, beyond);
    }

    private delegate void Placer(float x, float y, float scale = 1);

    /// <summary>Un ritaglio largo quanto lo schermo del 3DS, stirato fino ai bordi del nostro.</summary>
    private static Rect2 Wide(SpriteSheet sheet, int id, float beyond) => sheet.Laid(id) is var r ? new Rect2(-22 - beyond, r.Position.Y, 444 + beyond * 2, r.Size.Y) : default;

    /// <summary>Dove sta il pannello mentre entra ed esce.</summary>
    private float Shift(float beyond) => _course.Shift * (400 + beyond * 2) / 400;

    /// <summary>
    /// Lo sfondo dei ritratti si somma alla scena invece di coprirla (misurato). Sta sotto al pannello, che ne lascia passare metà: per questo è il doppio.
    /// </summary>
    private partial class Glow : Node2D
    {
        private readonly BattleResult _owner;
        public Glow() { }
        public Glow(BattleResult owner) => (_owner, ShowBehindParent, Material) = (owner, true, new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add });

        public override void _Draw()
        {
            if (_owner._page != Page.Tally) return;
            var size = GetViewportRect().Size;
            float zoom = size.Y / 240, beyond = (size.X / zoom - 400) / 2;
            DrawSetTransform(new Vector2(beyond + _owner.Shift(beyond), 0) * zoom, 0, new Vector2(zoom, zoom));
            for (int i = 0; i < _owner._members.Length && i < 4; i++) if (_owner._members[i] != null) DrawRect(new Rect2(_owner._sheet.Place(FirstCard + i).Position + new Vector2(1, 12), 75, 77), new Color(0.667f, 0.667f, 0.667f));
            _owner.EachReserve(this, zoom, beyond, (_, _) => _owner._sheet.Draw(this, ReserveBack, Vector2.Zero, new Color(2, 2, 2)));
        }
    }

    private void Results(Placer at, float beyond)
    {
        float wide = 400 + beyond * 2, shift = Shift(beyond);
        at(shift, 0);
        for (int id = 0; id < 4; id++) _sheet.Draw(this, id, Wide(_sheet, id, beyond));
        for (int id = 52; id < 60; id++) _sheet.Draw(this, id, _sheet.Laid(id).Size.X > 400 ? Wide(_sheet, id, beyond) : _sheet.Laid(id));
        _sheet.Draw(this, Title + (int)_of, Vector2.Zero);
        if (_of != Of.Fusion) _sheet.Draw(this, _of == Of.Quest ? Obtained + 1 : Obtained, Vector2.Zero);

        for (int i = 0; i < _members.Length && i < 4; i++)
        {
            if (_members[i] == null) continue;
            var place = _sheet.Place(FirstCard + i).Position;
            at(shift + place.X, place.Y);
            Card(_members[i]);
            at(shift + place.X, place.Y);
            Gain(at, shift + place.X, place.Y, _members[i].Card);
        }
        for (int i = 0; i < _items.Length && i < ResultCourse.Rows; i++)
        {
            var (late, seen) = _course.Row(i);
            if (seen <= 0) continue;
            var place = _sheet.Place(FirstItem + i).Position;
            at(shift + late * wide / 400 + place.X, place.Y);
            var tint = new Color(1, 1, 1, seen);
            _sheet.Draw(this, ItemBack, Vector2.Zero, tint);
            _icons.Draw(this, _items[i].Icon, _sheet.Laid(ItemIcon), tint);
            _tiny.Draw(this, _items[i].Name, _sheet.Place(ItemName).Position, Ink with { A = seen });
            Number(_items[i].Many, _sheet, ItemDigits, SmallDigits, Vector2.Zero, tint);
            _numbers.Draw(this, Times, _sheet.Place(ItemDigits + $"{_items[i].Many}".Length).Position, tint);
            if (_course.New(i) is not (> 0 and var lit)) continue;
            place = _sheet.Place(FirstNew + i).Position;
            at(shift + place.X, place.Y);
            foreach (int id in new[] { NewBack, NewBack + 1 }) _sheet.Draw(this, id, Vector2.Zero, new Color(1, 1, 1, lit));
        }
        float zoom = GetViewportRect().Size.Y / 240;
        EachReserve(this, zoom, beyond, Reserve);
        at(0, 0);
        var (away, there) = _course.PurseAt;
        if (there > 0) _bits.Money(this, _course.Purse.Amount, _course.Purse.Total ?? 0, true, _course.Purse.Total > 0 ? Earned : Nothing, away * wide / 400, there);
        if (!_course.Strip.Open) return;
        at(-beyond, _course.Strip.Drop);
        _bits.Strip(this, wide);
        _small.Draw(this, _all[_course.Told].Risen, new Vector2(68, 221), Colors.White);
    }

    private const int NewBack = 63;
    private static readonly Color Ink = new(0x323232FF), Earned = new(0x007800FF), Nothing = new(0x787878FF);

    // La riserva: sul 3DS sta nello schermo basso, quattro carte per riga. Pocky a schermo singolo ne prevede una striscia a metà grandezza (config/hud_layouts.txt, "results").
    // Nostra: la striscia sotto il titolo, dove non copre l'avviso; se le carte sono più di quante ce ne stanno, a pagine.
    private const int ReserveBack = 86, ReserveFace = 100, ReserveFrame = 91, ReserveNext = 92, ReserveBar = 95, ReserveFull = 96, ReserveHalo = 97, ReserveBand = 98, ReserveWords = 99, ReserveDigits = 101, ReserveState = 300;
    private const float ReserveSize = 0.5f, ReserveTop = 21, ReserveFrom = 4, ReserveTo = 256, ReservePitch = 38, ReservePage = 60;

    private void EachReserve(CanvasItem on, float zoom, float beyond, Action<CanvasItem, Member> draw)
    {
        int fit = Math.Max(1, (int)((ReserveTo - ReserveFrom + beyond + ReservePitch - 35) / ReservePitch)), pages = (_reserve.Length + fit - 1) / fit;
        if (pages == 0 || _course.Passed == 0) return;
        float shift = _course.ReserveShift() * (400 + beyond * 2) / 320;
        int first = (int)(_course.Passed / ReservePage) % pages * fit;
        for (int i = 0; i < fit && first + i < _reserve.Length; i++)
        {
            on.DrawSetTransform(new Vector2(ReserveFrom + ReservePitch * i + shift, ReserveTop) * zoom, 0, new Vector2(zoom, zoom) * ReserveSize);
            draw(on, _reserve[first + i]);
        }
    }

    /// <summary>La carta di chi è in riserva (0x003B6150).</summary>
    private void Reserve(CanvasItem on, Member m)
    {
        var card = m.Card;
        foreach (int id in new[] { card.Rose ? 88 : 87, card.Rose ? 90 : 89 }) _sheet.Draw(on, id, Vector2.Zero);
        var states = BattleMenu.StatesOf(m.Who).ToArray();
        EffectsPanel.Face(_faces, on, m.Who, false, m.Picture, _sheet.Laid(ReserveFace).Position, Worn(states));
        foreach (int id in new[] { ReserveFrame, ReserveNext, 93, 94 }) _sheet.Draw(on, id, _sheet.Laid(id));
        var ink = card.Rose ? Colors.Black : Colors.White;
        for (int i = 0, level = card.Level; i == 0 || level > 0; i++, level /= 10) _numbers.Draw(on, LevelDigits + level % 10, _sheet.Place(ReserveDigits + i).Position, ink);
        if (card.Flashing) _sheet.Draw(on, ReserveFull, _sheet.Laid(ReserveFull));
        else _sheet.Draw(on, ReserveBar, new Rect2(_sheet.Laid(ReserveBar).Position, _sheet.Laid(ReserveBar).Size * new Vector2(card.Filled, 1)));
        if (states.Length > 0) foreach (int icon in new[] { StateBack, CampMenu.Ails[states[Turn(states.Length)]] }) _icons.Draw(on, icon, _sheet.Place(ReserveState).Position);
        if (card.Light > 0) _sheet.Draw(on, ReserveWords, new Vector2(0, card.WordsDrop(12)), new Color(1, 1, 1, card.Light));
    }

    /// <summary>Chi ha più di uno stato li mostra a turno.</summary>
    private int Turn(int states) => states < 2 ? 0 : _course.Passed / StateLasts % states;
    private Color Worn(int[] states) => states.Length == 0 ? Colors.White : BattleMenu.TintOf(states[Turn(states.Length)]);

    /// <summary>Ciò che si somma: il lampo sulle righe, la fascia di chi sale, e nella riserva anche l'alone.</summary>
    private void Shine()
    {
        if (_page != Page.Tally) return;
        var size = GetViewportRect().Size;
        float zoom = size.Y / 240, beyond = (size.X / zoom - 400) / 2, shift = Shift(beyond);
        void At(Vector2 to) => _shine.DrawSetTransform(new Vector2(beyond + shift + to.X, to.Y) * zoom, 0, new Vector2(zoom, zoom));
        for (int i = 0; i < _members.Length && i < 4; i++)
        {
            if (_members[i]?.Card is not { Rose: true } card) continue;
            At(_sheet.Place(FirstCard + i).Position);
            Sweep(Band, BandAt, card, 2.5f, false);
        }
        for (int i = 0; i < _items.Length && i < ResultCourse.Rows; i++)
        {
            if (_course.Flash(i) is not { Seen: > 0 } flash) continue;
            At(_sheet.Place(FirstItem + i).Position);
            var row = _sheet.Laid(ItemFlash);
            _sheet.Draw(_shine, ItemFlash, new Rect2(row.Position.X, row.End.Y - row.Size.Y * flash.Height, row.Size.X, row.Size.Y * flash.Height), new Color(1, 1, 1, flash.Seen));
        }
        EachReserve(_shine, zoom, beyond, (_, m) =>
        {
            if (!m.Card.Flashing) return;
            for (int twice = 0; twice < 2; twice++) _sheet.Draw(_shine, ReserveHalo, _sheet.Laid(ReserveHalo), new Color(1, 1, 1, m.Card.Light));
            Sweep(ReserveBand, 103, m.Card, 1, true);
        });
    }

    /// <summary>La fascia verde, che si apre in verticale attorno al suo posto; sulle carte piccole non ne esce.</summary>
    private void Sweep(int band, int place, ResultCard card, float tall, bool inside)
    {
        var (height, seen) = card.Sweep;
        if (seen <= 0) return;
        var at = _sheet.Laid(place);
        float high = at.Size.Y * height * tall, top = at.GetCenter().Y - high / 2, bottom = top + high;
        if (!inside) { _sheet.Draw(_shine, band, new Rect2(at.Position.X, top, at.Size.X, high), new Color(1, 1, 1, seen)); return; }
        float from = Math.Max(top, 0), to = Math.Min(bottom, 30), each = _sheet[band].Height / high;
        _sheet.Draw(_shine, band, new Rect2(at.Position.X, from, at.Size.X, to - from), new Color(1, 1, 1, seen), new Rect2(0, (from - top) * each, _sheet[band].Width, (to - from) * each));
    }

    private void Card(Member m)
    {
        var card = m.Card;
        bool up = card.Rose;
        var states = BattleMenu.StatesOf(m.Who).ToArray();
        _portraits.DrawPortrait(this, m.Portrait, new Rect2(1, 12, 75, 77), Worn(states));
        for (int id = 8; id <= 16; id++) _sheet.Draw(this, id, Vector2.Zero);
        var bar = _sheet.Laid(17);
        float full = bar.Size.X * card.Filled;
        _sheet.Draw(this, 17, new Rect2(bar.Position, full, bar.Size.Y));
        if (card.Flashing)
        {
            _sheet.Draw(this, FullBar, _sheet.Laid(FullBar));
            _sheet.Draw(this, Halo, _sheet.Laid(Halo), new Color(1, 1, 1, card.Light));
        }
        else foreach (int id in new[] { 18, 19 }) _sheet.Draw(this, id, new Vector2(full, 0));
        _sheet.Draw(this, up ? 24 : 22, Vector2.Zero);
        _sheet.Draw(this, up ? 25 : 23, Vector2.Zero);
        Number(card.Level, _sheet, 38, LevelDigits, Vector2.Zero, Colors.Black);
        Number(card.Left, _sheet, 31, SmallDigits, Vector2.Zero, Lime);
        var name = _sheet.Place(30);
        _tiny.Draw(this, m.Name, new Vector2(name.Position.X + (int)(name.Size.X - _tiny.Width(m.Name)) / 2, name.Position.Y - 2), Colors.White);
        for (int i = 0; i < states.Length && i < StatesShown; i++)
            foreach (int icon in new[] { StateBack, CampMenu.Ails[states[i]] }) _icons.Draw(this, icon, _sheet.Place(FirstState + 2 * i).Position);
        if (card.Light <= 0) return;
        var drop = new Vector2(0, card.WordsDrop());
        _sheet.Draw(this, 27, drop, new Color(1, 1, 1, card.Light * Beats.Cursor(_course.Passed)));
        _sheet.Draw(this, 28, drop, new Color(1, 1, 1, card.Light));
    }

    /// <summary>Il guadagno: le cifre stanno al centro della carta e crescono dal loro mezzo.</summary>
    private void Gain(Placer at, float x, float y, ResultCard card)
    {
        var (scale, alpha) = card.GainAt();
        if (alpha <= 0) return;
        string digits = $"{card.Gain}";
        // Ognuna cresce attorno al suo centro.
        for (int i = 0; i < digits.Length; i++)
        {
            at(x + 38.5f + (i - (digits.Length - 1) / 2f) * 12, y + 27, scale);
            _numbers.Draw(this, GainDigits + digits[i] - '0', Vector2.Zero, new Color(1, 1, 1, alpha));
        }
    }

    /// <summary>Un numero nei suoi posti, da destra.</summary>
    private void Number(long value, SpriteSheet sheet, int firstPlace, int font, Vector2 at, Color ink)
    {
        for (int i = 0; i == 0 || value > 0; i++, value /= 10) _numbers.Draw(this, font + (int)(value % 10), at + sheet.Place(firstPlace + i).Position, ink);
    }

    private void Sheet(Placer at, float beyond)
    {
        // La scheda resta anche sotto ai punti App: lì i passi ricominciano, ma è già arrivata.
        int t = _page == Page.Points ? 1000 : _steps;
        float fade = _leaving >= 0 ? 1 - _leaving / (float)(Leaves + 1) : 1, haze = Math.Min(1, t / 10f) * fade;
        float In(int from) => Math.Clamp((from + 6 - t) / 6f, 0, 1) is var x ? x * x : 0;
        var seen = new Color(1, 1, 1, fade);
        at(0, 0);
        _status.Draw(this, 0, Wide(_status, 0, beyond), new Color(1, 1, 1, haze));
        foreach (int id in new[] { 1, 2, 187 }) _status.Draw(this, id, Wide(_status, id, beyond), new Color(1, 1, 1, haze));
        float wide = 400 + beyond * 2;
        at(beyond + wide * In(10), 0);
        _portraits.Draw(this, 0, Vector2.Zero, seen);
        at(-beyond - wide * In(12), 0);
        _small.Draw(this, "Samurai", _status.Place(29).Position, seen);
        _small.Draw(this, _hero.Name, _status.Place(30).Position, seen);

        // Livello, esperienza, PV e PM: rimpiccioliti in alto a sinistra; le resistenze accanto.
        const float small = 0.59f, tiny = 0.555f;
        at(-beyond - wide * In(14) + 4 - 4 * small, 38 - 37 * small, small);
        _status.Draw(this, 31, new Rect2(4, 38, 50, 17), seen, new Rect2(26, 0, 50, 17));
        Number(_hero.Level, _status, 32, LevelDigits, Vector2.Zero, Lime * seen);
        foreach (int id in new[] { 34, 35, 36, 45, 46, 56, 57 }) _status.Draw(this, id, _status.Laid(id), seen);
        Number(_next, _status, 37, SmallDigits, Vector2.Zero, Lime * seen);
        foreach (var (now, most, bar) in new[] { (_hero.Hp, 47, 67), (_hero.Mp, 58, 71) })
        {
            Number(now, _status, most, SmallDigits, Vector2.Zero, Lime * seen);
            _numbers.Draw(this, Slash, _status.Place(most + 4).Position, seen);
            Number(now, _status, most + 5, SmallDigits, Vector2.Zero, Lime * seen);
            _status.Draw(this, bar, _status.Laid(bar), seen);
        }
        at(-beyond - wide * In(14) + 117 - 7 * tiny, 39 - 82 * tiny, tiny);
        _status.Draw(this, 74, Vector2.Zero, seen);
        for (int i = 0; i < 8; i++) _status.Draw(this, AffinityWords[Math.Clamp(_hero.Resistances[i].Kind, 0, 5)], _status.Place(96 + i).Position, seen);

        if (_page == Page.Level) Stats(at, -beyond - wide * In(18));
        else
        {
            const float zoom = 0.8f;
            at(-beyond + 4 - 62 * zoom + 20, 110 - 90 * zoom + 8, zoom);
            var place = _sheet.Place(202).Position;
            for (int id = 194; id < 199; id++) _sheet.Draw(this, id, new Rect2(place + _sheet.Laid(id).Position, _sheet.Laid(id).Size), seen);
            long total = _points + Math.Min(_added, _steps / 2);
            foreach (int slot in new[] { 199, 200, 201, 203 })
            {
                _numbers.Draw(this, (int)(total % 10), place + _sheet.Place(slot).Position + new Vector2(3.5f, 1), Colors.Black * seen);
                if ((total /= 10) == 0) break;
            }
        }

        const float logo = 0.72f;
        at(-beyond + (400 + beyond * 2) * In(16), 239 - 240 * logo, logo);
        _status.Draw(this, 189, new Rect2(_status.Laid(189).Position + new Vector2(1.5f, 1), _status.Laid(189).Size), seen);
        _status.Draw(this, 188, _status.Laid(188), seen);
        if (_page != Page.Level || !_allots) return;
        // I tasti dello schermo di sotto, posti 3, 4 e 5 (righe 0x63 e 0xBC di ButtonHelpTable), senza riquadri e nell'angolo, come in Pocky a schermo singolo.
        const float keys = 0.75f;
        at(396 + beyond - 318 * keys, 236 - 239 * keys, keys);
        foreach (var (slot, letter, word) in new[] { (20, 13, EqualWord), (21, 12, ResetWord), (22, 11, _allotment.Left == 0 ? OkWord : AllotWord) })
            foreach (int id in new[] { 5, letter, word }) _keys.Draw(this, id, _keys.Place(slot).Position, seen);
    }

    /// <summary>L'elenco che sul 3DS sta nello schermo di sotto: ogni caratteristica prima e dopo, e che cosa fa quella scelta.</summary>
    private void Stats(Placer at, float x)
    {
        const float scale = 0.67f;
        void Down(float y) => at(x + 4, 68 + y * scale, scale);
        void FromLeft(int value, int place, Color ink) { foreach (char c in $"{value}") _numbers.Draw(this, SmallDigits + c - '0', _sheet.Place(place--).Position, ink); }
        Down(0);
        foreach (int id in new[] { 131, 132, 133 }) _sheet.Draw(this, id, _sheet.Laid(id));
        FromLeft(_allotment.Left, 138, Colors.Black);
        _numbers.Draw(this, Slash, _sheet.Place(136).Position, new Color(0.48f, 0.3f, 0));
        foreach (var (c, i) in $"{_allotment.Points}".Select((c, i) => (c, i))) _numbers.Draw(this, SmallDigits + c - '0', _sheet.Place(135).Position + new Vector2(7 * i, 0), new Color(0.48f, 0.3f, 0));
        foreach (var (word, was, now, y) in new[] { (143, _was.Hp, _hero.MaxHp, 20), (144, _was.Mp, _hero.MaxMp, 40) })
        {
            Down(y);
            foreach (int id in new[] { 139, 140, 141, 142, word, 145 }) _sheet.Draw(this, id, _sheet.Laid(id));
            Number(was, _sheet, 146, SmallDigits, Vector2.Zero, Colors.White);
            Number(now, _sheet, 150, SmallDigits, Vector2.Zero, Lime);
        }
        for (int i = 0; i < 5; i++)
        {
            Down(78 + 20 * i);
            bool lit = i == _allotment.Row, more = _allotment.Added[i] > 0;
            foreach (int id in lit ? new[] { 167, 168, 169, 170 + i, 175, 176, 177, 178, 179 } : new[] { 156, 157, 158 + i, more ? 164 : 163, 165, 166 }) _sheet.Draw(this, id, _sheet.Laid(id));
            Number(_allotment.Before(i), _sheet, 180, SmallDigits, Vector2.Zero, lit ? Colors.White : Grey);
            Number(_allotment.Now(i), _sheet, 183, SmallDigits, Vector2.Zero, more ? lit ? Lime : Green : lit ? Colors.White : Grey);
        }
        Down(0);
        DrawRect(new Rect2(4, 190, 312, 30), new Color(1, 1, 1, 0.75f));
        if (!_allots || _allotment.Row >= _helps.Length) return;
        int line = 0;
        foreach (string help in _helps[_allotment.Row].Split('\n')) _text.Draw(this, help, new Vector2(14, 188 + 14 * line++), new Color(0.2f, 0.2f, 0.2f));
    }
}
