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
/// Un demone che cresce: com'è diventato, le sue abilità, quella nuova e i sussurri a Flynn. Sul 3DS il demone sta sopra e gli elenchi sotto (0x00187014 e
/// 0x003B4BC0); qui l'elenco sta in alto a sinistra, rimpicciolito, come lo mette Pocky (config/hud_layouts.txt, newskill e whisper).
/// </summary>
public partial class DemonPage : Node2D
{
    private enum Page { Closed, Level, Skills, Whisper }

    private const double Tick = 1 / 30.0;
    private const float Small = 0.625f;
    private const int Rows = StatusPages.Rows, Opens = 6;
    private static readonly Color New = new(0x008400FF), Dull = new(0x5A5A5AFF), Lime = new(0x72E027FF), Dark = new(0x323232FF);

    private readonly SpriteSheet _status, _result, _numbers, _icons, _keys;
    private readonly GameText _text, _name, _small;
    private readonly StatusSheet _card;
    private readonly StatusPages _sheet;
    private readonly Dictionary<int, int[]> _whispers;

    private Page _page;
    private Fighter _who, _was;
    private double _passed;
    private int _steps, _cursor = -1;
    private int[] _skills = Array.Empty<int>();
    private int? _offered;
    private bool _swaps; // in basso c'è l'abilità in cui una muterebbe, non una nuova
    private int _fresh = -1, _lost = -1;
    private Func<int, bool> _can;
    private TaskCompletionSource<int> _picked;
    public Action<int> Heard;
    /// <summary>Un brano comincia; con 0 quello che c'è si spegne.</summary>
    public Action<int> Hums;
    // Letti nel registro di Pocky: 0x001CB6F8 il cursore, 0x0018E19C sì e no, 0x0018EA04 Y.
    private const int Moves = 0x16C, Accepts = 0x16D, Refuses = 0x16E, Backs = 0x16E;

    public bool Open => _page != Page.Closed;
    /// <summary>Si aspetta una scelta di chi gioca.</summary>
    public bool Asks => _picked is { Task.IsCompleted: false };

    public DemonPage() { }
    public DemonPage(string folder)
    {
        SpriteSheet Sheet(string name) => new(Path.Combine(folder, name));
        (_status, _result, _numbers, _icons, _keys) = (Sheet("status"), Sheet("levelupresult"), Sheet("NUMBERFONT"), Sheet("icon"), Sheet("buttonhelp"));
        GameText Font(int size) => new(Path.Combine(folder, "caratteri", $"rodin_{size}_{size}.bcfnt"));
        (_text, _name, _small) = (Font(16), Font(14), Font(12));
        (_card, _sheet) = (new StatusSheet(folder), new StatusPages(folder, SkillBook.Of(folder)));
        _whispers = SpriteGroup.ReadAll(GameFiles.ReadAllBytes(Path.Combine(folder, "levelupresult", "gruppi.tgd"))).ToDictionary(g => g.Id, g => g.Numbers);
        _bits = new WindowBits(folder);
        // Il lampo si somma a ciò che copre: vuole un foglio suo.
        AddChild(_glow = new Node2D { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } });
        _glow.Draw += DrawGlow;
    }

    /// <summary>La scheda, con ciò che è cambiato.</summary>
    /// <param name="was">Com'era prima di salire.</param>
    public void Level(Fighter who, Fighter was) => Turn(Page.Level, who, was);

    /// <summary>Le sue abilità.</summary>
    /// <param name="fresh">La casella appena imparata, da mettere in evidenza.</param>
    /// <param name="offered">Un'abilità che aspetta un posto, in fondo.</param>
    /// <param name="lost">La casella che cambierebbe.</param>
    public void List(Fighter who, int fresh = -1, int? offered = null, int lost = -1)
    {
        Turn(Page.Skills, who, null);
        (_skills, _fresh, _offered, _lost, _swaps) = (who.Skills.ToArray(), fresh, offered, lost, lost >= 0);
        if (offered != null) _cursor = _swaps ? _skills.Length : 0;
    }

    /// <summary>Le sue abilità mentre ne arriva una: sotto, quelle ancora da imparare, col nome coperto.</summary>
    /// <param name="ahead">La prima è quella che arriva.</param>
    public void Learn(Fighter who, int[] knows, int[] ahead)
    {
        Turn(Page.Skills, who, null);
        (_skills, _fresh, _offered, _lost, _swaps, _ahead, _cursor) = (knows, -1, null, -1, false, ahead, 0);
    }

    /// <summary>
    /// L'abilità prende il suo posto (misurato in Pocky passo per passo): esce ciò che lascia, lei entra da destra rallentando, un lampo verde, e il cursore le si mette sopra.
    /// </summary>
    /// <param name="instead">Al posto di quale, -1 se il posto era libero.</param>
    /// <param name="rest">Che cosa le resta da imparare dopo, se arriva al posto di un'altra: compare sotto un passo prima del cursore.</param>
    public Task Arrive(int skill, int instead = -1, Action cries = null, int[] rest = null)
    {
        (_cries, _rest, _refuses) = (cries, rest, false);
        (_arrives, _instead, _since, _cursor, _offered) = (skill, instead, _steps, -1, instead < 0 ? null : skill);
        _settled = new TaskCompletionSource();
        if (instead < 0) Heard?.Invoke(Learns);
        return _settled.Task;
    }
    /// <summary>
    /// Si rinuncia alla nuova (0x0018E75C, 0x001CAFBC; misurato in Pocky passo per passo): al 9 il verso, dal 12 la casella esce a sinistra e il cursore non c'è più, al 20 ciò che resta da imparare, al 22 si va avanti.
    /// </summary>
    /// <param name="row">Su che riga era il cursore: l'aiuto resta il suo.</param>
    public Task Refuse(int skill, int row, int[] rest, Action cries)
    {
        (_cries, _rest, _refuses) = (cries, rest, true);
        (_arrives, _instead, _since, _offered) = (skill, row, _steps, skill);
        _settled = new TaskCompletionSource();
        return _settled.Task;
    }
    private const int Cries = 26, CriesNo = 9, Clears = 20, Goes = 22;
    private bool _refuses;
    private int[] _rest;
    private const int Learns = 0x179, Replaces = 0x17A;
    private const int Enters = 11, Glows = 10, Fades = 15, Rests = 42;
    private int[] _ahead;
    private Action _cries; // il verso, al passo 26; al 9 se si rinuncia
    private int _arrives, _instead, _since;
    private TaskCompletionSource _settled;
    private readonly Node2D _glow;
    private bool Arriving => _arrives != 0;
    /// <summary>Quanto è passato da quando l'abilità comincia a entrare: prima c'è chi le fa posto.</summary>
    private int Entered => _steps - _since - (_instead < 0 || _swaps ? 10 : 19);
    /// <summary>La nuova è in arrivo sulla sua riga.</summary>
    private bool Entering => Arriving && !_refuses && Entered >= 0;
    /// <summary>Da quanti passi si muove ciò che lascia il posto.</summary>
    private int Leaving => Arriving ? Math.Max(0, Entered + 8) : 0;
    private int Slot => _instead < 0 ? _skills.Length : _instead;

    private void Advance()
    {
        if (!Arriving) return;
        int past = _steps - _since;
        if (past == (_refuses ? CriesNo : Cries)) _cries?.Invoke();
        if (_refuses)
        {
            if (Leaving == 1) _cursor = -1;
            if (past == Clears) (_offered, _ahead) = (null, _rest);
            if (past < Goes) return;
            (_arrives, _refuses) = (0, false);
            _settled.TrySetResult();
            return;
        }
        if (_instead >= 0 && past == (_swaps ? 1 : 17)) Heard?.Invoke(Replaces);
        if (_instead >= 0 && Entered == Rests - 1 && _rest != null) (_offered, _ahead) = (null, _rest);
        if (Entered < Rests) return;
        var after = _skills.ToList();
        if (_instead < 0) { after.Add(_arrives); _ahead = _ahead?.Skip(1).ToArray(); } else after[_instead] = _arrives;
        (_skills, _cursor, _arrives, _offered) = (after.ToArray(), Slot, 0, null);
        _settled.TrySetResult();
    }

    // ---- il sussurro (stato 17 dei risultati, 0x001CE98C)

    private enum Step { Rests, Theirs, Ours, Moves, Undoes, Ended }
    private Whispering _lesson;
    private Step _step;
    private int _row, _slot, _moved, _gone, _went; // la riga del demone, la casella di Flynn, da che passo si muove, che cosa se ne va e da quale casella
    private bool _teaches => _step != Step.Ours && _step != Step.Moves;
    private readonly HashSet<int> _lit = new(); // le abilità che lampeggiano, da tutte e due le parti
    private int _litSince = -1;
    private const int Flash = 12, Slides = 8, SlidesFrom = 200, FlashAfter = 6, Vanishes = 6;
    private readonly InfoStrip _strip = new();
    private string _notice;
    private TaskCompletionSource _over;

    /// <summary>Il demone insegna: a sinistra le abilità di Flynn, a destra le sue.</summary>
    /// <returns>Quando l'elenco è al suo posto: dieci passi, in Pocky.</returns>
    public Task Teach(Fighter from, Whispering lesson)
    {
        Turn(Page.Whisper, from, null);
        (_lesson, _step, _row, _slot, _skills, _fresh, _offered, _lost) = (lesson, Step.Rests, 0, 0, from.Skills.ToArray(), -1, null, -1);
        return (_over = new TaskCompletionSource()).Task;
    }
    private const int Settles = 10;

    /// <summary>Ciò che Flynn sa già sale da sé: lampeggia da tutte e due le parti, e sotto lo si dice (testo 202 di ResultMsg).</summary>
    public Task Strengthen(string notice)
    {
        Glint(Enumerable.Range(0, _lesson.Shown.Count).Where(_lesson.Grows).Select(i => _lesson.Shown[i]));
        _notice = notice;
        _strip.Show();
        return (_over = new TaskCompletionSource()).Task;
    }

    /// <summary>Chi gioca passa le abilità una per una, finché non preme Y.</summary>
    public Task Whispers()
    {
        _step = Step.Theirs;
        return (_over = new TaskCompletionSource()).Task;
    }

    private void Glint(IEnumerable<int> skills) { _lit.Clear(); _lit.UnionWith(skills); _litSince = _steps; }
    private float Glints(int skill) => _litSince < 0 || !_lit.Contains(skill) ? 0 : _steps - _litSince is var n && n < 8 ? n / 8f : Math.Max(0, 1 - (n - 8) / 4f); // moto 5
    private bool Bright => _litSince >= 0 && _steps - _litSince < Flash;

    private void Whisper(string action)
    {
        if (_step is not (Step.Theirs or Step.Ours)) return;
        bool theirs = _step == Step.Theirs;
        int many = theirs ? _skills.Length : _lesson.Shown.Count;
        ref int at = ref theirs ? ref _row : ref _slot;
        switch (action)
        {
            case "ui_up" or "ui_down": at = Mathf.PosMod(at + (action == "ui_up" ? -1 : 1), many); Heard?.Invoke(Moves); break;
            case "ui_accept" when theirs: // chi non si può dare tace
                if (!_lesson.Offers(_skills[_row])) break;
                Heard?.Invoke(Accepts);
                (_step, _slot) = (Step.Ours, _lesson.StartAt(_slot));
                break;
            case "ui_accept": Heard?.Invoke(Accepts); Go(Step.Moves, _slot); _lesson.Place(_skills[_row], _slot); break; // nessuna conferma
            case "ui_cancel" when !theirs: Heard?.Invoke(Refuses); _step = Step.Theirs; break;
            case "ui_cancel" when _lesson.Undoes: { Heard?.Invoke(Refuses); var before = _lesson.Shown.ToArray(); int slot = _lesson.Undo(); (_step, _moved, _went, _gone) = (Step.Undoes, _steps, slot, before[slot]); break; }
            case "ui_y": Heard?.Invoke(Backs); _step = Step.Ended; _over.TrySetResult(); break;
        }
        void Go(Step to, int slot) => (_step, _moved, _went, _gone) = (to, _steps, slot, _lesson.Shown[slot]);
    }

    /// <summary>Un passo del sussurro: abilità che entra, casella che si svuota, lampi e striscia.</summary>
    private void Hushes()
    {
        _strip.Step();
        if (_step == Step.Rests && _over is { Task.IsCompleted: false } && _steps >= Settles && !Bright && !_strip.Open) _over.TrySetResult();
        int n = _steps - _moved;
        if (_step == Step.Moves && n == FlashAfter) Glint(new[] { _lesson.Shown[_went] });
        if (_step == Step.Moves && n > FlashAfter && !Bright || _step == Step.Undoes && n >= Vanishes) _step = Step.Theirs;
    }

    /// <summary>Il tasto che premerebbe chi vuole imparare tutto ciò che ha posto, senza rinunciare a niente. Per il pilota e le prove.</summary>
    public string Guess()
    {
        if (_page != Page.Whisper || _step != Step.Theirs) return "ui_accept";
        int wanted = _lesson.Shown.Contains(0) ? Array.FindIndex(_skills, _lesson.Offers) : -1;
        return wanted < 0 ? "ui_y" : wanted == _row ? "ui_accept" : "ui_down";
    }

    private void Turn(Page page, Fighter who, Fighter was)
    {
        if (_page != page || _who != who) _steps = 0;
        (_page, _who, _was, _cursor, _ahead, _arrives, _picked) = (page, who, was, -1, null, 0, null);
    }

    public void Close() => _page = Page.Closed;

    /// <summary>Chi gioca sceglie una riga.</summary>
    /// <param name="many">Quante righe: con un'abilità che aspetta, l'ultima è lei.</param>
    /// <param name="ends">Si rinuncia con Y, e B non fa niente (visto in Pocky): la parola che il gioco scrive accanto a Y.</param>
    /// <returns>La riga, o -1 se si torna indietro.</returns>
    public Task<int> Pick(int many, Func<int, bool> can, int from = 0, int ends = 0)
    {
        _ends = ends;
        (_many, _can, _cursor) = (many, can, Math.Clamp(from, 0, Math.Max(0, many - 1)));
        _picked = new TaskCompletionSource<int>();
        return _picked.Task;
    }
    private int _many, _ends;
    public const int EndWord = 73, CancelWord = 76;

    public void Hear(string action)
    {
        if (_page == Page.Whisper) { Whisper(action); return; }
        if (!Asks) return;
        switch (action)
        {
            case "ui_up" or "ui_down": _cursor = Mathf.PosMod(_cursor + (action == "ui_up" ? -1 : 1), _many); Heard?.Invoke(Moves); break;
            case "ui_accept" when _can(_cursor): Heard?.Invoke(Accepts); Done(_cursor); break;
            case "ui_accept": Heard?.Invoke(Refuses); break;
            case "ui_cancel" when _ends > 0: break;
            case "ui_y" when _ends == 0: break;
            case "ui_cancel" or "ui_y": Heard?.Invoke(Backs); Done(-1); break;
        }
        void Done(int row) { var asked = _picked; asked.TrySetResult(row); }
    }

    public override void _Process(double delta)
    {
        if (!Open) { if (Visible) Visible = false; return; }
        Visible = true;
        for (_passed = Math.Min(_passed + delta, Tick * 5); _passed >= Tick; _passed -= Tick) { _steps++; Advance(); if (_page == Page.Whisper) Hushes(); }
        QueueRedraw();
        _glow.QueueRedraw();
    }

    public override void _Draw()
    {
        if (!Open) return;
        var size = GetViewportRect().Size;
        float zoom = size.Y / 240, wide = size.X / zoom, shown = Math.Min(1, _steps / (float)Opens);
        if (_page == Page.Level)
        {
            _card.Draw(this, zoom, wide, _who, Party.RaceOf(_who), Party.Lacks(_who), _was);
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            return;
        }
        DrawSetTransform(Vector2.Zero, 0, new Vector2(zoom, zoom));
        if (_page == Page.Whisper) DrawNotice(zoom, wide);
        DrawSetTransform(new Vector2(4 - 60 * (1 - shown), 14) * zoom, 0, new Vector2(zoom, zoom) * Small);
        if (_page == Page.Skills) DrawSkills(); else DrawWhispers();
        // La fascia dell'aiuto e i tasti stanno sotto l'elenco, sullo stesso foglio. Mentre si conferma l'aiuto se ne va.
        int seen = _page == Page.Whisper ? _teaches ? _skills.ElementAtOrDefault(_row) : _step == Step.Ours ? _lesson.Shown[_slot] : 0 : Arriving ? Entering || _swaps ? _arrives : _instead >= 0 ? _skills[_instead] : 0 : _ahead is { Length: > 0 } && _cursor == 0 ? 0
            : _cursor >= 0 ? RowSkill(_cursor) : _offered ?? (_fresh >= 0 ? RowSkill(_fresh) : 0);
        if ((_page == Page.Skills || _step != Step.Ended) && !(_ends > 0 && _picked is { Task.IsCompleted: true } && !Arriving))
        {
            _keys.Draw(this, 0, new Rect2(4, 190, 312, 30));
            _keys.Draw(this, 1, Vector2.Zero);
            int line = 0;
            if (seen != 0) foreach (string help in Look(seen).Help.Split('\n')) _name.Draw(this, help, _keys.Place(29).Position + new Vector2(0, 14 * line++), Dark);
        }
        bool whispers = _page == Page.Whisper && _step != Step.Ended, undoes = whispers && (_step != Step.Rests && !_teaches || _lesson.Undoes);
        if (Asks && _ends > 0 || whispers) for (int i = 0; i < 6; i++)
        {
            var at = _keys.Place(17 + i).Position;
            _keys.Draw(this, 2, new Rect2(at, _keys.Laid(3).Size));
            _keys.Draw(this, 3, new Rect2(at, _keys.Laid(3).Size));
            if (i is not (2 or 5) && !(i == 4 && undoes)) continue;
            _keys.Draw(this, 5, at);
            _keys.Draw(this, i switch { 2 => 14, 4 => 12, _ => 11 }, at);
            _keys.Draw(this, i switch { 2 => whispers ? EndWord : _ends, 4 => CancelWord, _ => 23 }, at);
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    private int RowSkill(int row) => row == _skills.Length && _offered is { } one ? one : _skills.ElementAtOrDefault(row);

    private (string Name, int Sign, int Cost, string Help) Look(int skill) => _sheet.Look(skill);

    // ---- le abilità: i numeri sono quelli del gioco, mille per foglio

    private int N(int number) => _status.Numbered(number);
    private Vector2 Spot(int number) => _sheet.Spot(number);
    private void Part(int number, Vector2 at, Color? tint = null) => _sheet.Part(this, number, at, tint);
    private void Lay(SpriteSheet sheet, int id, Vector2 at, Color? tint = null) { if (id >= 0) sheet.Draw(this, id, new Rect2(at + sheet.Laid(id).Position, sheet.Laid(id).Size), tint); }
    private void Group(int id, Vector2 at) => _sheet.Group(this, id, at);
    private void Digits(int value, Vector2 at, int font, Color? tint = null, int apart = 7) => _sheet.Digits(this, value, at, font, tint, apart);

    private void DrawSkills()
    {
        Group(4, Vector2.Zero);
        Group(6, Vector2.Zero);
        float away = -40 * Leaving; // ciò che lascia il posto
        for (int i = 0; i < Rows; i++)
        {
            if (i >= _skills.Length) { if (i >= _who.Slots) Part(0x54B + i, Vector2.Zero); continue; }
            Line(_skills[i], Spot(0x414 + i) + new Vector2(Arriving && !_refuses && i == _instead ? away : 0, 0), i == _fresh || i == _lost ? New : _swaps ? Dull : Colors.Black);
        }
        if (Entering) _sheet.Line(this, _arrives, Spot(0x414 + Slot) + new Vector2(320 * MathF.Pow(1 - Math.Min(1, Entered / (float)Enters), 2), 0), _instead < 0 || _swaps ? New : Colors.Black, edge: 320, who: _who);
        if (_offered is { } offered && _swaps)
        {
            var slides = new Vector2(away, 0); // chi muta lascia vuota la striscia: esce intera, a 40 per passo
            if (away > -320) foreach (int part in new[] { 0x4E3, 0x4E4, 0x4E5 }) Part(part, slides);
            Group(0x13, Vector2.Zero);
            if (away > -320) Line(offered, Spot(0x54A) + slides, New);
            if (Arriving && Leaving == 0) Chosen(offered, Spot(0x435));
        }
        else if (_offered is { } waits)
        {
            Group(Leaving > 0 ? 9 : 0x12, Vector2.Zero);
            away = -24 * Leaving; // la casella va più piano della riga
            if (away > -200)
            {
                var s = Look(waits);
                var at = new Vector2(away, 0);
                Group(s.Cost > 0 ? 21 : 20, at);
                _icons.Draw(this, s.Sign, at + Spot(0x4F6));
                _name.Draw(this, s.Name, at + Spot(0x4F7), Colors.Black);
                if (s.Cost > 0) Digits(s.Cost, at + Spot(0x4FB), SmallDigits, Colors.White);
            }
        }
        else if (_ahead != null)
        {
            Group(9, Vector2.Zero);
            // Il primo pulsa, e quando tocca a lui se ne va a sinistra.
            for (int i = 0; i < Math.Min(7, _ahead.Length); i++)
            {
                var at = Spot(0x43F + i) + new Vector2(i == 0 && Arriving ? -8 * Math.Max(0, _steps - _since - 2) : 0, 0);
                if (at.X < -41) continue;
                if (i == 0 && (_cursor == 0 || Arriving)) Part(0x50D, at, new Color(1, 1, 1, Beats.Cursor(_steps)));
                Group(10, at);
                _icons.Draw(this, Look(_ahead[i]).Sign, at + Spot(0x43E));
            }
            if (_ahead.Length == 0 || _ahead.Length == 1 && Arriving && _instead < 0 && Entered >= Rests - 1) // un passo prima del cursore
            {
                foreach (int part in new[] { 0x4E3, 0x4E4, 0x4E5 }) Part(part, Vector2.Zero);
                _name.Draw(this, "None", Spot(0x4E6), Dark);
            }
        }
        if (Arriving && _instead < 0 && _steps - _since < 3) Chosen(_skills[0], Spot(0x42C));
        if (_cursor < 0) return;
        bool last = _cursor == _skills.Length;
        Chosen(last ? _offered ?? 0 : _skills[_cursor], Spot(last ? 0x435 : 0x42C + _cursor));
    }

    /// <summary>Il lampo sulla riga: i pezzi sono quelli del gioco (0x4ED e gruppo 28), crescita e colore a occhio sui fotogrammi di Pocky.</summary>
    private void DrawGlow()
    {
        if (Open && _page == Page.Whisper) { DrawGlints(); return; }
        int lit = Entered - Glows;
        if (!Open || !Arriving || _refuses || lit < 0) return;
        float zoom = GetViewportRect().Size.Y / 240, grows = Math.Min(1, lit / 10f), fades = 1 - Math.Max(0, (lit - Fades) / (float)(Rests - Glows - Fades));
        _glow.DrawSetTransform(new Vector2(4, 14) * zoom, 0, new Vector2(zoom, zoom) * Small);
        var middle = new Vector2(160, Spot(0x414 + Slot).Y + 6);
        float top = Math.Max(9, middle.Y - 6 - 50 * grows), bottom = Math.Min(145, middle.Y + 6 + 50 * grows);
        var (full, none) = (new Color(0.6f, 0.95f, 0.3f, fades), new Color(0.45f, 0.88f, 0.15f, 0));
        foreach (var (edge, to) in new[] { (middle.Y - 4, top), (middle.Y + 4, bottom) })
            _glow.DrawPolygon(new[] { new Vector2(0, edge), new Vector2(320, edge), new Vector2(320, to), new Vector2(0, to) }, new[] { full, full, none, none });
        _glow.DrawRect(new Rect2(0, middle.Y - 4, 320, 8), full);
    }

    private void Line(int skill, Vector2 at, Color ink) => _sheet.Line(this, skill, at, ink, who: _who);
    private const int SmallDigits = 0, PlainDigits = 54;

    /// <summary>La riga su cui si sta (0x0029A520).</summary>
    private void Chosen(int skill, Vector2 at)
    {
        var s = Look(skill);
        _sheet.Lit(this, at, _steps);
        _icons.Draw(this, s.Sign, at + Spot(0x42A));
        _text.Draw(this, s.Name, at + Spot(0x42B), _swaps ? Lime : Colors.White);
        Part(0x423, at);
        Digits(Party.Roster?.SkillOf(skill) is { } known ? _who.CostOf(known) : 0, at + Spot(0x429), SmallDigits, Colors.White);
    }

    // ---- i sussurri

    private Vector2 Post(int id) => _result.Place(id).Position;

    private void DrawWhispers()
    {
        void Group(int id, Vector2 at) { foreach (int k in _whispers.GetValueOrDefault(id) ?? Array.Empty<int>()) Lay(_result, _result.Numbered(k), at); }
        if (Party.Hero is not { } hero) return;
        Group(11, Vector2.Zero);
        foreach (int id in new[] { 209, 210, 212, 213 }) Lay(_result, id, Vector2.Zero);
        _text.Draw(this, hero.Name, Post(211), Colors.Black);
        _text.Draw(this, _who.Name, Post(214), Colors.Black);
        int moves = _steps - _moved, cursor = _step switch { Step.Theirs or Step.Undoes => _row, Step.Ours => _slot, _ => -1 };
        bool mine = _step == Step.Ours;
        for (int i = 0; i < Rows; i++)
        {
            if (mine && i == cursor) continue;
            var at = Post(228 + i);
            Group(9, at);
            if (i >= _lesson.Shown.Count) { Lay(_result, 280, at); continue; }
            int skill = _lesson.Shown[i];
            if (_step == Step.Undoes && i == _went) { if (moves < Vanishes) Entry(_gone, at, Colors.Black, 1 - moves / (float)Vanishes); if (moves < Vanishes) continue; }
            if (_step == Step.Moves && i == _went)
            {
                float done = Math.Clamp((moves - 1) / (float)Slides, 0, 1);
                if (done > 0) Entry(skill, at + new Vector2(SlidesFrom * (1 - done), 0), New, done);
                continue;
            }
            Entry(skill, at, _lesson.Given(skill) ? New : Colors.Black);
        }
        for (int i = 0; i < Rows; i++)
        {
            if (!mine && i == cursor) continue;
            var at = Post(236 + i);
            Group(9, at);
            if (i >= Math.Max(_who.Slots, _skills.Length)) { Lay(_result, 280, at); continue; }
            int skill = _skills.ElementAtOrDefault(i);
            bool chosen = mine && i == _row; // quella che si sta per dare resta accesa
            if (chosen) Lay(_result, Lit, at);
            Entry(skill, at, chosen || skill == 0 || _lesson.Offers(skill) ? Colors.Black : Dull);
        }
        if (cursor >= 0) Picked(mine ? _lesson.Shown[cursor] : _skills.ElementAtOrDefault(cursor), Post((mine ? 259 : 267) + cursor), mine);

        // Il grado è quello che avrà, da tutte e due le parti; e anche quelle del demone hanno il prezzo che farebbe Flynn (0x003340DC).
        int More(int skill) => _lesson.Shown.ToList().IndexOf(skill) is >= 0 and var slot && _lesson.Grows(slot) ? 1 : 0;
        void Entry(int skill, Vector2 at, Color ink, float seen = 1)
        {
            if (seen < 1) (_result.Seen, _icons.Seen, _numbers.Seen) = (seen, seen, seen);
            if (skill != 0) foreach (int id in new[] { 219, 220, 221 }) Lay(_result, id, at);
            ink.A *= seen;
            if (skill == 0) _name.Draw(this, Empty, at + Post(223), ink);
            else
            {
                var s = Look(skill);
                _icons.Draw(this, s.Sign, at + Post(222));
                SkillBook.Grade(this, _icons, _numbers, hero, skill, at + Post(222), More(skill));
                _name.Draw(this, s.Name, at + Post(223), ink);
                if (s.Cost > 0) Digits(Price(skill, s.Cost), at + Post(227), PlainDigits, Colors.White, 4); // serie 1 (0x003B51F4)
            }
            (_result.Seen, _icons.Seen, _numbers.Seen) = (1, 1, 1);
        }
        void Picked(int skill, Vector2 at, bool own)
        {
            Group(10, at);
            foreach (int id in new[] { 247, 248 }) Lay(_result, id, at);
            Lay(_result, 250, at, new Color(1, 1, 1, Beats.Cursor(_steps)));
            foreach (int id in new[] { 251, 252 }) if (skill != 0) Lay(_result, id, at);
            if (skill == 0) { _text.Draw(this, Empty, at + Post(254), Colors.White); return; }
            var s = Look(skill);
            _icons.Draw(this, s.Sign, at + Post(253));
            SkillBook.Grade(this, _icons, _numbers, hero, skill, at + Post(253), More(skill));
            _text.Draw(this, s.Name, at + Post(254), own || _lesson.Offers(skill) ? Colors.White : Dull);
            if (s.Cost > 0) Digits(Price(skill, s.Cost), at + Post(258), PlainDigits, Colors.White, 4); // serie 1 (0x003B5740)
        }
        int Price(int skill, int cost) => Party.Roster?.SkillOf(skill) is { } known ? hero.CostOf(known, More(skill)) : cost;
    }
    private const string Empty = "- - -";
    private const int Lit = 218;

    /// <summary>I lampi del sussurro si sommano alle righe, da tutte e due le parti (ritaglio 218).</summary>
    private void DrawGlints()
    {
        if (!Bright) return;
        float zoom = GetViewportRect().Size.Y / 240;
        _glow.DrawSetTransform(new Vector2(4, 14) * zoom, 0, new Vector2(zoom, zoom) * Small);
        for (int i = 0; i < Rows; i++)
        {
            if (Glints(_lesson.Shown.ElementAtOrDefault(i)) is > 0 and var own) _result.Draw(_glow, Lit, Post(228 + i), new Color(1, 1, 1, own));
            if (Glints(_skills.ElementAtOrDefault(i)) is > 0 and var theirs && _step == Step.Rests) _result.Draw(_glow, Lit, Post(236 + i), new Color(1, 1, 1, theirs));
        }
    }

    /// <summary>La striscia "info" in fondo allo schermo.</summary>
    private void DrawNotice(float zoom, float wide)
    {
        if (!_strip.Open) return;
        DrawSetTransform(new Vector2(0, _strip.Drop) * zoom, 0, new Vector2(zoom, zoom));
        _bits.Strip(this, wide);
        _name.Draw(this, _notice, new Vector2((wide - 400) / 2 + 68, 221), Colors.White);
    }
    private readonly WindowBits _bits;
}
