using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Burroughs.Events;
using Burroughs.Play;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>Quest: gli incarichi ricevuti, con la scheda di quello scelto. I principali si leggono; degli altri uno alla volta si prende, e si può lasciare.</summary>
/// <remarks>Le funzioni del gioco: 0x00189B24 riempie l'elenco, 0x001AFB08 i tasti, 0x001A6C88 lo disegna, 0x001AF748 lo stato di ognuno, 0x00197D2C la scheda, 0x001955BC che cosa succede dopo una risposta.</remarks>
public partial class CampMenu
{
    // Ritagli di "quest"
    private const int QuestRows = 158, LitQuestRows = 181;
    private static readonly int[] QuestBack = Enumerable.Range(102, 24).Concat(new[] { 128, 129 }).ToArray();
    private static readonly Color Lively = new(0x72E027FF), Leafy = new(0x008400FF), Faded = new(0x787878FF);
    // Comandi, scritte di "buttonhelp" e suoni
    private const int MainQuests = 27, SideQuests = 28;
    private const int InfoWord = 90, NoteWord = 91, BriefWord = 92, TakeWord = 93, GiveWord = 94, AbandonWord = 95, SortWord = 41, OkWord = 23;
    private const int Accepts = 0x25C;
    /// <summary>Se una riga è rimasta scelta per più di questi passi, spostandosi non è più NEW (0x001AFCA4).</summary>
    private const int Glimpse = 2;

    /// <summary>Gli incarichi del gioco, le loro schede e i loro testi: li ha il regista. Senza, il comando resta spento.</summary>
    public EventStage Board { get; set; }
    public QuestView Papers { get; set; }

    private bool _main = true, _given;
    /// <summary>La linguetta aperta, fra quelle che l'incarico ha.</summary>
    private int _tab;
    private QuestLeaf[] Leaflets => Read is { } q ? Log.Leaves(q) : Array.Empty<QuestLeaf>();
    private Quest[] _quests = Array.Empty<Quest>();
    private DialoguePage _about;
    private string _task = "";
    private int _errand, _seen, _since;
    /// <summary>Dove si era nell'elenco lasciato per ultimo: riaprendolo si torna lì (misurato, col menu sempre aperto).</summary>
    private (bool Main, int Row, int Top) _place;
    private QuestDrop _drop;
    private SortMenu _sorting;
    private Quest Read => _row < _quests.Length ? _quests[_row] : null;
    private QuestLog Log => Story.Quests;

    /// <summary>Quest: se c'è solo la storia si apre subito l'elenco, se no si sceglie fra Main e Challenge.</summary>
    private void OpenErrands()
    {
        if (Menu(CampCommand.Quests).Length > 1) (_page, _errand) = (Page.Errands, First(CampCommand.Quests, _errand));
        else OpenQuests(main: true);
    }

    /// <summary>La schermata aperta da K, senza il resto del menu: B torna da lui. Se è per una consegna, A dice quale.</summary>
    private bool _guest;
    private Action<Quest> _hand;
    private bool _gives;

    /// <summary>Che cosa si può consegnare (0x00235614).</summary>
    public void Deliver(Quest[] ready, Action<Quest> then)
    {
        Visit(then);
        _gives = true;
        _quests = Story.Now.Sorts.TryGetValue(QuestLog.SortSlot, out int last) ? Log.Sorted(ready, (SortKey)(last & 0x7F), last < 0x80) : ready;
        (_page, _main, _row, _top, _seen, _tab) = (Page.Quests, false, 0, 0, 0, 0);
        Study();
    }

    /// <summary>Y nel menu di K: subito gli incarichi secondari.</summary>
    public void Challenges(Action<Quest> then) { Visit(then); (_gives, _place) = (false, default); OpenQuests(main: false); }

    /// <summary>Per chi gioca da solo: se la riga scelta è una consegna mai fatta, o se lo sono state tutte.</summary>
    internal bool Untold() => Read is { } q && (!Log.Is(q.Number, 3) || _quests.All(o => Log.Is(o.Number, 3)));

    /// <summary>Burroughs insegna a prendere un incarico: davanti all'elenco, e dopo averne preso uno (0x00195890, 0x001AFB08). La bandiera la abbassa lo script.</summary>
    private const int TeachesTaking = 533, TeachesTaken = 534;

    private void Instruct(int flag, string procedure)
    {
        if (!Story.Flags.Contains(flag) || Teller?.Knows(procedure) != true) return;
        Teller.Start(procedure);
        Listen();
    }

    private void Visit(Action<Quest> then)
    {
        (_guest, _veiled, _hand, _time, Visible, _place) = (true, false, then, 0, true, default);
        Log.Glance();
    }

    private void Hand(Quest quest)
    {
        var then = _hand;
        (Visible, _guest, _gives, _hand) = (false, false, false, null);
        then?.Invoke(quest);
    }

    private void OpenQuests(bool main)
    {
        _quests = Log.Listed(Board.Quests.Values, _main = main);
        if (!main && Story.Now.Sorts.TryGetValue(QuestLog.SortSlot, out int last)) _quests = Log.Sorted(_quests, (SortKey)(last & 0x7F), last < 0x80);
        (_page, _row, _top, _seen, _tab) = (Page.Quests, 0, 0, 0, 0);
        if (_place.Main == main && _place.Row < _quests.Length) (_row, _top) = (_place.Row, _place.Top);
        Study();
        if (!main) Instruct(TeachesTaking, "e899_02");
    }

    private void Study()
    {
        (_about, _task) = Read is { } q ? (Board.About?.Invoke(q), Board.Asked?.Invoke(q) ?? q.Task) : (null, "");
        if (_tab >= Leaflets.Length) _tab = 0;
        _since = Now;
    }

    private void WalkQuests(int across, int down)
    {
        if (Now - _since > Glimpse && _seen != 0) Log.Look(_seen);
        (_row, _top) = down != 0 ? Rolling.Step(_row, _top, down, _quests.Length, RowsShown) : Leaf(_row, _top, across, _quests.Length, RowsShown);
        Study();
        _seen = Read.Number;
    }

    private void LeaveQuests()
    {
        if (_seen != 0) Log.Look(_seen);
        if (_guest) { Hand(null); return; }
        _place = (_main, _row, _top);
        _page = Menu(CampCommand.Quests).Length > 1 ? Page.Errands : Page.Commands;
    }

    /// <summary>La linguetta accanto: dall'ultima si torna alla prima (0x001968DC).</summary>
    private int Next(int by) => Turn(_tab, by, Leaflets.Length);

    /// <summary>L e R voltano la scheda, se quell'incarico ha più di una linguetta.</summary>
    private bool Flip(int by)
    {
        if (Leaflets.Length < 2) return false;
        (_side, _turned) = (by, 0);
        return true;
    }

    /// <summary>Da che parte si sta voltando la scheda, 0 se è ferma, e da quanti passi: il foglio esce a sinistra in cinque, quello nuovo entra come le finestre (misurato).</summary>
    private int _side, _turned;
    private const int Goes = 5;
    private float Slide => _side == 0 ? 0 : _turned < Goes ? -80 * _turned : StageChoice.Comes[Math.Min(_turned - Goes, StageChoice.Opens)];

    private void StepSheet()
    {
        if (_side == 0) return;
        if (++_turned == Goes) _tab = Next(_side);
        if (_turned >= Goes + StageChoice.Opens) _side = 0;
    }

    /// <summary>Il foglio, che scorre dentro il suo riquadro, e la fascia, che passa sopra a tutto: nodi a parte, perché il primo si ritaglia.</summary>
    private Control _leaf, _band;

    private void AddSheets()
    {
        AddChild(_leaf = new Control { ClipContents = true, MouseFilter = Control.MouseFilterEnum.Ignore });
        _leaf.Draw += DrawLeaf;
        AddChild(_band = new Control { MouseFilter = Control.MouseFilterEnum.Ignore });
        _band.Draw += () =>
        {
            var view = GetViewportRect().Size;
            float pixel = view.Y / 240;
            if (_page == Page.Quests && _drop != null) Papers.Drop(_band, _drop, pixel, (view.X / pixel - 400) / 2);
        };
    }

    private void DrawLeaf()
    {
        if (_page != Page.Quests || Read is not { } read) return;
        var view = GetViewportRect().Size;
        float pixel = view.Y / 240, wide = view.X / pixel;
        // Dall'elenco al bordo dello schermo.
        (_leaf.Position, _leaf.Size) = (new Vector2(ListWide, 85) * pixel, new Vector2(wide - ListWide, 155) * pixel);
        bool done = Log.Is(read.Number, 3);
        int? stamp = !read.Main && Log.Active == read.Number && Log.Takes(read, Story.Flags.Contains, Deep) ? QuestView.Accepted : done ? QuestView.Completed : null;
        _leaf.DrawSetTransform(new Vector2(wide - 5 - 396 * 0.55f - ListWide, -82 * 0.55f) * pixel, 0, new Vector2(pixel, pixel) * 0.55f);
        var leaves = Leaflets;
        var leaf = leaves[_tab];
        var page = leaf switch { QuestLeaf.Brief => Brief(read), QuestLeaf.Note => Board.Noted?.Invoke(read, Log.StepOf(read.Number)), _ => _about } ?? new DialoguePage("", "", 0);
        Papers.Body(_leaf, page, Vector2.Zero, stamp,
            (page, at, pitch) => EventView.Write(_leaf, _text, page, page.Text.Length, at, pitch, leaf == QuestLeaf.Brief ? Brown : Ink), leaves, _tab, Slide, _side);
    }
    private const float ListWide = 5 + 320 * 0.61f;

    /// <summary>Una frase del gioco, col nome dell'incarico di cui parla.</summary>
    private DialoguePage[] Phrase(QuestTalk talk, Quest about) =>
        Board.Notices.TryGetValue((int)talk, out var pages) ? pages.Select(p => p.Put("{0}", about?.Name)).ToArray() : Array.Empty<DialoguePage>();

    /// <summary>Sotto una domanda degli incarichi non c'è "Auto" (riga 0xE2, 0x00195EFC e 0x001AFF30); sotto un avviso e a incarico preso sì (0xB0 e 0x9E).</summary>
    private bool _posed;
    private void Pose(QuestTalk talk, Quest about, Action yes = null)
    {
        _posed = yes != null;
        Ask(Phrase(talk, about), yes == null ? Array.Empty<string>() : Board.Notices[(int)QuestTalk.YesNo][0].Text.Split('\n'), 0,
            answer => { _posed = false; if (answer == 0) yes?.Invoke(); }, waits: true);
    }

    /// <summary>A su un incarico: solo quelli secondari rispondono (0x001AFEE0).</summary>
    private bool AcceptQuest()
    {
        if (_main || Read is not { } q) return false;
        if (_gives) { Hand(q); return true; }
        var (warns, talk) = Log.Talks(q, Story.Flags.Contains, Party.Hero?.Level ?? 1, Deep);
        void Really() => Pose(talk, q, talk switch { QuestTalk.Abandon => () => Abandon(null), QuestTalk.Accept => () => { _heard(Accepts); Commit(q); }, QuestTalk.Replace => () => Abandon(q), _ => null });
        if (warns) Pose(QuestTalk.Dangerous, q, Really); else Really();
        return true;
    }

    /// <summary>
    /// Una sfida avverte che si combatte subito, dopo il suono (0x00195CB4; prendendola al posto di un'altra il suono non c'è, 0x0019678C). Il tipo 9, che porta altrove (frasi 57 e 64),
    /// ce l'hanno solo gli incarichi scaricati.
    /// </summary>
    private void Commit(Quest q)
    {
        if (q.Kind == QuestKind.Challenge) Pose(QuestTalk.Battles, q, () => Take(q)); else Take(q);
    }

    /// <summary>0x00198F1C.</summary>
    private void Take(Quest q)
    {
        if (!Log.Begin(q)) return;
        GD.Print($"[menu] preso l'incarico {q.Number} {q.Name}");
        Study();
        _given = true;
        Ask(Phrase(QuestTalk.Taken, q), Array.Empty<string>(), 0, _ => { (_given, _musters) = (false, q.Kind == QuestKind.Challenge); Instruct(TeachesTaken, "e899_03"); });
    }

    /// <summary>Presa una sfida, detto tutto, il menu si chiude da solo (0x0019603C).</summary>
    private bool _musters;
    private void StepMuster()
    {
        if (!_musters || _lectures || Occupied) return;
        _musters = false;
        if (_seen != 0) Log.Look(_seen);
        if (_guest) Hand(null); else Visible = false;
    }

    private Quest _next;
    /// <summary>Si lascia l'incarico preso; per prenderne un altro, la fascia di quello vecchio passa comunque (0x00196204).</summary>
    private void Abandon(Quest next)
    {
        if (!Board.Quests.TryGetValue(Log.Active, out var old)) return;
        (_drop, _next) = (new QuestDrop(old), next);
        if (Array.IndexOf(_quests, old) is >= 0 and var row) { (_row, _top) = (row, Math.Clamp(_top, Math.Max(0, row - RowsShown + 1), row)); Study(); }
        _heard(QuestDrop.Sound);
    }

    private void StepDrop()
    {
        _drop.Step();
        if (_drop.Lands) { GD.Print($"[menu] lasciato l'incarico {_drop.Quest.Number} {_drop.Quest.Name}"); Story.Now.Upset = Log.Quitting(_drop.Quest); Log.Abandon(); Study(); }
        if (!_drop.Gone) return;
        var next = _next;
        (_drop, _next) = (null, null);
        if (next == null) return;
        _row = Math.Max(0, Array.IndexOf(_quests, next));
        _top = Math.Clamp(_top, Math.Max(0, _row - RowsShown + 1), _row);
        if (next.Kind != QuestKind.Challenge) _heard(Accepts);
        Commit(next);
    }

    /// <summary>X, sui secondari e nel compendio.</summary>
    public void Arrange()
    {
        if (_rite != null) { _rite.Skip(); return; }
        if (_page == Page.Sound) { ResetTone(); return; }
        if (_page == Page.Heirs && !Occupied) { Recommend(); return; }
        if (_page == Page.Search && !Occupied) { Unask(); return; }
        if (_page == Page.Newborn) { if (_ready && _leafed == Lore && !Occupied) Unready(); return; }
        if ((Traced || Stacked) && !Occupied)
        {
            if (_sorting != null || _sort == null) return;
            _sorting = Traced ? new SortMenu(Playthrough.LineageSorts, Story.Now.Sorts, Playthrough.LineageSlot) : new SortMenu(Playthrough.StockSorts, Story.Now.Sorts, Playthrough.StockSlot);
            _heard(BattleMenu.Decides);
            return;
        }
        if (Paged) return;
        if (Rack is { } shelf)
        {
            if (Occupied || _sorting != null || _sort == null) return;
            _sorting = new SortMenu(Shelving.KeysOf(shelf), Story.Now.Sorts, shelf);
            _heard(BattleMenu.Decides);
            return;
        }
        if (Rewrites && _page == Page.Book) { RegisterAll(); return; }
        if (Sortable && !Occupied && _sorting == null && _sort != null)
        {
            var (keys, slot, many) = _page switch
            {
                Page.Book => (Playthrough.BookSorts, Playthrough.BookSlot, _entries.Length), Page.Pairs => (Playthrough.PairSorts, Playthrough.PairSlot, _pairs.Length),
                Page.Study => (Playthrough.StudySorts, Playthrough.StudySlot, _studied.Length), Page.Specials => (Playthrough.ResultSorts, Playthrough.SpecialSlot, _recipes.Length), _ => (Playthrough.ResultSorts, Playthrough.ResultSlot, _results.Length),
            };
            if (many == 0) return;
            _sorting = new SortMenu(keys, Story.Now.Sorts, slot);
            _heard(BattleMenu.Decides);
            return;
        }
        if (Occupied || _page != Page.Quests || _main || _sorting != null || _sort == null || _quests.Length == 0) return;
        _sorting = new SortMenu(QuestLog.Sorts, Story.Now.Sorts, QuestLog.SortSlot);
        _heard(BattleMenu.Decides);
    }

    private void Reorder()
    {
        if (Stacked)
        {
            bool done = false;
            Restack(() => done = _sorting.Press() != null);
            if (done) _heard(BattleMenu.Decides);
            return;
        }
        if (_sorting.Press() is not var (by, rising)) return;
        if (Rack != null)
        {
            _lines = _page switch { Page.Skills => Spells(), Page.Gear => Closet(_kind), Page.Apps => Shelf(), _ => Carried(Pouch) }; // il cursore resta sulla riga, qualunque cosa ci finisca (misurato in Pocky)
            Forget();
            _heard(BattleMenu.Decides);
            return;
        }
        if (Traced) { _heard(BattleMenu.Decides); return; } // la pagina legge da sé l'ultima scelta
        if (Sortable)
        {
            if (_page == Page.Book) _entries = Story.Now.Leafed(_entries);
            else if (_page == Page.Study) _studied = Story.Now.Analyzed();
            else if (_page == Page.Pairs) _pairs = Story.Now.Paired(_pairs);
            else if (_page == Page.Specials) _recipes = Story.Now.Ranked(_recipes, r => r.Child, Playthrough.SpecialSlot);
            else _results = Story.Now.Ranked(_results, d => d, Playthrough.ResultSlot);
            _heard(BattleMenu.Decides);
            return;
        }
        _quests = Log.Sorted(_quests, by, rising);
        Study();
        _heard(BattleMenu.Decides);
    }

    /// <summary>Se il menu è aperto in un Dominio.</summary>
    public bool Deep { get; set; }

    private string QuestHelp => _sorting != null ? _sort.HelpOf(_sorting) : _inquiry.Busy || _drop != null || Read is not { } q ? "" : _papers.ElementAtOrDefault(Log.HelpOf(q, Story.Flags.Contains, Deep));

    private static bool With(int demon) => Party.Squad.Any(f => !f.Hero && f.Demon == demon);

    /// <summary>Brief (0x001989CC): quanto si ha di ogni cosa chiesta, e a chi portarla quando c'è tutto.</summary>
    private DialoguePage Brief(Quest q) => Brief(q, _things, _papers);
    internal static DialoguePage Brief(Quest q, IReadOnlyDictionary<int, Thing> things, string[] papers)
    {
        var log = Story.Quests;
        const int ToTavern = 7, ToHunters = 8, ToPlace = 9;
        int Has(int i) => q.Has(i, Story.Now.Have, log.Foes(q, With));
        var lines = q.Needs.Select((n, i) => $"{(n.What == QuestNeed.Foe ? Party.Roster?.NameOf(n.Number) : things.TryGetValue(n.Number, out var thing) ? thing.Name : null) ?? ""} {Has(i)}/{n.Many}").ToList();
        if (q.Kind == QuestKind.Delivery && Enumerable.Range(0, q.Needs.Length).All(i => Has(i) >= q.Needs[i].Many) && (q.Number < 350 || log.Open(q, Story.Flags.Contains)))
            lines.Add(papers.ElementAtOrDefault(!q.Main && q.Number >= 350 || q.Hall == 0 ? ToPlace : q.Hall == 1 ? ToTavern : ToHunters) ?? "");
        return new DialoguePage("", string.Join('\n', lines), 0);
    }

    internal static readonly Color Brown = new(0x320202FF);

    private void DrawQuests()
    {
        var view = GetViewportRect().Size;
        float pixel = view.Y / 240, wide = view.X / pixel, beyond = (wide - 400) / 2;
        // I posti sono quelli di Pocky a schermo singolo (config/hud_layouts.txt, "quest").
        if (Read is { } read)
        {
            bool done = Log.Is(read.Number, 3);
            DrawSetTransform(new Vector2(beyond, 0) * pixel, 0, new Vector2(pixel, pixel));
            Papers.Head(this, read, read.Pay(done), _task, beyond, Vector2.Zero, done);
        }
        DrawSetTransform(new Vector2(5, 85) * pixel, 0, new Vector2(pixel, pixel) * 0.61f);
        DrawQuestList();
        if (_sorting != null) _sort.Draw(this, _sorting, _keys.Laid(0).Position.Y);
        DrawHelp();
        DrawSetTransform(new Vector2(wide - 2 - 320 * 0.8f, 221 - 221 * 0.8f) * pixel, 0, new Vector2(pixel, pixel) * 0.8f);
        _back.Draw(this, 0, new Rect2(0, 221, 320, 19), null, new Rect2(0, 221, 320, 19));
        DrawKeys();
    }

    /// <summary>
    /// Che cosa c'è scritto su L e R (0x00290878). Con due linguette il gioco non guarda quale sia la seconda: dice "Note" nei principali e "Brief" negli altri, anche se è l'altra.
    /// </summary>
    private int LeafWord(QuestLeaf[] leaves, int by) =>
        leaves[Next(by)] == QuestLeaf.Info ? InfoWord : leaves.Length == 2 ? _main ? NoteWord : BriefWord : leaves[Next(by)] == QuestLeaf.Brief ? BriefWord : NoteWord;

    /// <summary>Che cosa c'è scritto su un tasto, 0 se lì non fa niente: L, R, Y, X, B, A.</summary>
    private int QuestWord(int key)
    {
        if (Occupied || Read is not { } q) return 0;
        bool side = !_main && _sorting == null;
        return key switch
        {
            0 or 1 when _sorting == null && Leaflets is { Length: > 1 } leaves => LeafWord(leaves, key == 0 ? -1 : 1),
            2 when side && !_gives && Log.Active != 0 => AbandonWord,
            3 when side && _sort != null => SortWord,
            5 when side && _gives => GiveWord,
            5 when side => Log.Active == q.Number ? AbandonWord : TakeWord,
            5 when _sorting != null => OkWord,
            _ => 0,
        };
    }

    private void DrawQuestList()
    {
        var sheet = Papers.Parts;
        void Part(int id, Vector2 at, Color? tint = null) => sheet.Draw(this, id, new Rect2(at + sheet.Laid(id).Position, sheet.Laid(id).Size), tint);
        foreach (int k in QuestBack) Part(k, Vector2.Zero);
        Part(_main ? 126 : 127, Vector2.Zero); // "Progress" per i principali, "Status" per gli altri
        Part(_main ? 130 : 131, Vector2.Zero);
        foreach (int k in new[] { 133, 134, 137 }) Part(k, Vector2.Zero); // coi tasti frecce e barra restano bianche, e ci sono anche con poche righe (visto in Pocky)
        var rod = sheet.Laid(138);
        if (_quests.Length <= RowsShown) Part(138, Vector2.Zero);
        else sheet.Draw(this, 138, new Rect2(rod.Position + new Vector2(0, rod.Size.Y * _top / _quests.Length), new Vector2(rod.Size.X, rod.Size.Y * RowsShown / _quests.Length)));
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < RowsShown && _top + i < _quests.Length; i++)
            {
                // Con la fascia, dopo averne preso uno e coi criteri davanti nessuna riga è scelta (visto in Pocky).
                bool lit = _top + i == _row && _drop == null && !_given && _side == 0 && _sorting == null;
                if (pass == 0) Tappable(Touchable.Line, _top + i, sheet.Place(QuestRows + i));
                if (lit == (pass == 1)) Row(_quests[_top + i], sheet.Place((lit ? LitQuestRows : QuestRows) + i).Position, lit);
            }

        void Row(Quest q, Vector2 at, bool lit)
        {
            var (badge, how) = Log.BadgeOf(q, Story.Flags.Contains, Story.Now.Have, With, Deep);
            if (lit)
            {
                foreach (int k in new[] { 170, 168, 169, 171, how == QuestInk.Lively ? 173 : 172 }) Part(k, at);
                sheet.DrawShine(this, 174, 172, at, Fluent.Of(Beats.Shine, Clock, 60));
            }
            var ink = how switch { QuestInk.Lively => lit ? Lively : Leafy, QuestInk.Faded => lit ? Faded : Grey, _ => lit ? Colors.White : Colors.Black };
            Papers.Mark(this, q, Log.Is(q.Number, 3), at + sheet.Place(lit ? 177 : 154).Position);
            (lit ? _text : _small).Draw(this, q.Name, at + sheet.Place(lit ? 178 : 155).Position, ink);
            foreach (int k in badge switch
            {
                QuestBadge.Active => new[] { 140, 142 }, QuestBadge.Taken => new[] { 140, 143 }, QuestBadge.Delivery => new[] { 141, 144 }, QuestBadge.Hold => new[] { 146 },
                QuestBadge.Done => new[] { 147 }, QuestBadge.Closed => new[] { 145 }, QuestBadge.Undeliverable => new[] { 194 }, _ => Array.Empty<int>(),
            }) Part(k, at + sheet.Place(lit ? 179 : 156).Position);
            if (Log.Fresh(q.Number)) foreach (int k in new[] { 148, 149, 150 }) Part(k, at + sheet.Place(lit ? 180 : 157).Position);
        }
    }
}
