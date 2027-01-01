using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>Le comodità delle pagine di Mido: su chi dei tre si sta e le sue schede, le testate, i risultati a figurine, le condizioni a tendina.</summary>
/// <remarks>Le funzioni del gioco: 0x002D966C i risultati, 0x001EEEA0 le coppie, 0x001DDCD0 le condizioni, 0x001F1AD8 la tendina. Che cosa fanno i tasti è misurato in Pocky.</remarks>
public partial class CampMenu
{
    // Testi di unite.mbm
    private const int WillFuse = 16;
    // Ritagli di "fusion"
    private const int LimitText = 73, LimitDigits = 75, ChildRace = 78, ChildDigits = 80, ChildName = 82, NoOne = 114, Ring = 89, Ours = 91, Written = 90;
    private const int Tile = 210, TileBust = 218, Tiles = 227, TilesShown = 4, Glow = 13, TileFrame = 12;
    private const int LineSpots = 169, LinesShown = 8, DropSpots = 182, LitDropSpots = 200;
    private const int SwitchWord = 72;
    private static readonly Color InForce = new(0x008400FF), Earth = new(0x7A4C00FF), Warned = new(0xDC0F14FF), Dimmed = new(0x5A5A5AFF);

    // ---- su chi si sta

    /// <summary>In un consiglio o in una coppia: 0 chi nasce, 1 e 2 i genitori. Resta anche cambiando riga, o uscendo e rientrando (misurato).</summary>
    private int _face;

    /// <summary>Le schede del figlio non hanno la squadra: si parte dalle abilità.</summary>
    private static readonly int[] OfChild = { Lore, Past, Tale };

    /// <summary>Di chi L e R aprono le schede; niente se in questa pagina non le aprono.</summary>
    private Fighter Faced => _page switch
    {
        Page.Status or Page.Target => At(_seat),
        Page.Summon when _blend is not { Count: 2 } => At(_seat), // anche col primo già scelto e per chi si sta per lasciare (misurato in Pocky)
        Page.Cathedral or Page.Fuse or Page.Tome when _advice >= 0 => Among(_advised[_advice]),
        Page.Pairs when _row < _pairs.Length => Among(_pairs[_row]),
        Page.Parts => _face == 0 ? Unborn(_recipe.Child) : _parts[_face - 1].Who ?? Unborn(_parts[_face - 1].Demon),
        Page.Book when _row < _entries.Length => Leafed(_row),
        Page.Newborn => _face > 0 && Merges ? _blend[_face - 1] : _draft,
        Page.Study when _row < _studied.Length => _studied[_row],
        Page.Foes => Foe?.Who,
        Page.Skills => Picked?.Who,
        _ => null,
    };

    private Fighter Among(Union u) => _face switch { 1 => u.First, 2 => u.Second, _ => Unborn(u.Child) };

    private Fighter Unborn(int demon)
    {
        if (!_unborn.TryGetValue(demon, out var who)) _unborn[demon] = who = Story.Now.Roster.Follower(demon);
        return Story.Now.Tune(who); // le App possono essere cambiate da prima
    }
    private readonly Dictionary<int, Fighter> _unborn = new();

    /// <summary>Di chi si guarda non si sa ancora niente: nelle speciali, un ingrediente mai avuto o il figlio di chi ne ha.</summary>
    private bool Veiled => _page == Page.Foes && Foe is { Look.Known: false } || _page == Page.Parts && (_face == 0 ? !Known(_recipe) : _parts[_face - 1].Who == null);
    /// <summary>Su quanti si può stare: il figlio e chi lo fa.</summary>
    private int Faces => _page == Page.Parts ? 1 + _parts.Length : 3;
    private string FacedHelp => Veiled ? SkillBook.Stranger : SkillBook.StateOf(Faced);

    private static readonly int[] OfStranger = { All, Lore, Tale };
    private int[] Leaves => _page == Page.Newborn ? OfChild : _page == Page.Skills ? OfList : Veiled || _page is Page.Study or Page.Foes ? OfStranger : LeavesOf(Faced);

    /// <summary>Da Mido c'è una scheda aperta: copre la pagina, e B la chiude.</summary>
    private bool Paged => _page != Page.Status && _leafed != All && Faced != null;

    private void Shut()
    {
        if (_page == Page.Skills) _had = (Faced, _line);
        (_leafed, _line, _over) = (_page == Page.Newborn ? Lore : All, 0, 0);
    }

    /// <summary>Destra e sinistra: gli altri due della fusione, o il vicino nel compendio.</summary>
    private bool Neighbour(int by)
    {
        if (_page == Page.Newborn && !Merges || _page == Page.Skills) return false;
        if (_page == Page.Book)
        {
            if (_entries.Length < 2) return false;
            (_row, _top) = Rolling.Step(_row, _top, by, _entries.Length, RowsShown);
        }
        else if (_page == Page.Foes)
        {
            if (_foes.Length < 2) return false;
            _row = Turn(_row, by, _foes.Length);
        }
        else if (_page == Page.Study)
        {
            if (_studied.Length < 2) return false;
            (_row, _top) = Rolling.Step(_row, _top, by, _studied.Length, RowsShown);
        }
        else _face = Turn(_face, by, Faces);
        if (!Leaves.Contains(_leafed)) _leafed = Lore;
        (_line, _over) = (0, 0);
        return true;
    }

    /// <summary>Quali abilità del figlio vengono dai genitori: sono in verde.</summary>
    private bool Handed(int skill) => _page == Page.Newborn && (_face == 0 || !Merges) && !Native.Contains(skill);

    private void DrawOpened(Vector2 view, float pixel)
    {
        var who = Faced;
        _card.Draw(this, pixel, view.X / pixel, who, Foe?.Race ?? Party.RaceOf(who), Foe != null ? 0 : Party.Lacks(who), Before, foe: Foe != null ? Foe.Look : Veiled ? new StatusSheet.Foe(Party.PortraitOf(who), false, true) : _page == Page.Study ? Studied(who) : null,
            dark: Merges && who == _draft && _draft.Level > Limit); // chi è troppo forte è in ombra (0x001C7018)
        if (_page is Page.Cathedral or Page.Fuse or Page.Tome or Page.Pairs or Page.Parts or Page.Newborn) _card.Turn(this, pixel, view.X / pixel, _page == Page.Newborn && !Merges ? 0 : _face, _page != Page.Newborn || Merges);
        DrawSetTransform(new Vector2(4, 79.5f) * pixel, 0, new Vector2(pixel, pixel) * 0.625f);
        DrawLeaf(who);
        if (_leafed != Tale) DrawHelp();
        DrawSetTransform(new Vector2(4, 221 - 221 * 0.7f) * pixel, 0, new Vector2(pixel, pixel) * 0.7f);
        _back.Draw(this, 0, new Rect2(0, 221, 320, 19), null, new Rect2(0, 221, 320, 19));
        DrawKeys();
    }

    // ---- le testate

    private static int Limit => Math.Min(99, Cathedral.Ceiling(Story.Now.Progress.HeroLevel, Story.Now.Apps.Contains));

    /// <summary>"Fusion Possible": il livello più alto che si può fare.</summary>
    private void DrawLimit()
    {
        const string said = "Fusion Possible:";
        _small.Draw(this, said, Spot(LimitText, Vector2.Zero), Colors.White);
        Part(74, Vector2.Zero);
        Digits(Limit, LimitDigits, 2, Vector2.Zero);
    }

    /// <summary>Chi nascerebbe, in alto a destra; con la freccia e la riga verde se il cursore sta su di lui.</summary>
    private void DrawChild(int child, bool chosen = false, bool known = true)
    {
        int level = Party.Cathedral.Sheet(child)!.Level;
        bool strong = level > Limit;
        Part(79, Vector2.Zero);
        Digits(level, ChildDigits, 2, Vector2.Zero, strong ? Warned : null);
        _small.Draw(this, Party.RaceNamed(child), Spot(ChildRace, Vector2.Zero), Orange);
        _small.Draw(this, known ? Party.NameOf(child) : "???", Spot(ChildName, Vector2.Zero), strong || Mine(child) != null ? Dimmed : chosen ? Lively : Colors.White);
        if (!chosen) return;
        Part(489, Vector2.Zero);
        Part(490, Vector2.Zero, new Color(1, 1, 1, Fluent.Of(Beats.Cursor, Clock)));
    }

    /// <summary>Un viso con la sua pallina: verde se il demone è con noi, viola se è solo nel compendio (0x00258308).</summary>
    private void DrawMember(int demon, Vector2 at, bool chosen = false, bool known = true)
    {
        if (known) DrawFace(false, demon, true, at); else DrawStranger(at);
        if (chosen) Part(Ring, at, new Color(1, 1, 1, Fluent.Of(Beats.Cursor, Clock)));
        if (!known) return;
        if (Mine(demon) != null) Part(Ours, at);
        else if (Story.Registered.Contains(demon)) Part(Written, at);
    }

    /// <summary>Il viso di chi non si conosce: il primo del foglio.</summary>
    private void DrawStranger(Vector2 at) => _faces.Draw(this, 0, new Rect2(at, 32, 16), null, new Rect2(0, 0, 32, 16));

    /// <summary>Il fondo di una figurina: nel gioco si somma a ciò che copre, e su carta chiara viene quasi bianco.</summary>
    private static readonly Color Paper = new(2, 2, 2);

    /// <summary>In che pagina si è, per la scimmia: chi gira fra le pagine non è fermo.</summary>
    internal string Told => $"pagina {_page} {_row}{(Paged ? " scheda" : "")}{(_inquiry.Busy ? " domanda" : "")}";

    // ---- i risultati a figurine

    /// <summary>Come si guardano i risultati: a figurine, o in elenco dopo aver premuto Y. Vale finché si gioca (0x0043E2A8, +0x1EC30).</summary>
    private static bool _listed;
    private bool Tiled => !_listed && _page is Page.Results or Page.Specials && !_listed;
    private int Shown => Tiled ? TilesShown : ResultsShown;

    private void Switch()
    {
        _listed = !_listed;
        _top = Math.Clamp(_row - (_row - _top) % Shown, Math.Max(0, _row - Shown + 1), _row);
        _heard(BattleMenu.Decides);
    }

    /// <summary>Il ritratto di una figurina: 91x145 al ritaglio 218, tagliato dal riquadro (0x002D9BE8 e 0x00241118).</summary>
    private void DrawBust(string name, Vector2 at, float tall, Color? tint = null)
    {
        _busts ??= new SpriteSheet(System.IO.Path.Combine(_folder, "stbustup"));
        var (window, whole) = (_union.Laid(Tile), _union.Laid(TileBust).Position);
        _busts.DrawPortrait(this, name, new Rect2(at + window.Position + new Vector2(0, whole.Y), window.Size.X, tall - whole.Y), tint, new Vector2(-whole.X, 0));
    }

    private void DrawTiles(int title, int[] children, Func<int, bool> able, Func<int, bool> known)
    {
        Group(0);
        Part(title, Vector2.Zero);
        DrawLimit();
        for (int i = 0; i < TilesShown && _top + i < children.Length; i++)
        {
            int child = children[_top + i];
            var at = Spot(Tiles + i, Vector2.Zero);
            Tappable(Touchable.Line, _top + i, new Rect2(at, _union.Laid(Tile).Size));
            bool seen = known(child), strong = Party.Cathedral.Sheet(child)!.Level > Limit;
            Part(Tile, at, Paper);
            DrawBust(Party.PortraitOf(child), at, _union.Laid(Tile).Size.Y, !seen ? new Color(0, 0, 0, 0.3f) : strong ? Dimmed : null);
            if (!seen) Part(217, at);
            DrawNameplate(at, seen ? Party.NameOf(child) : "???", Party.RaceNamed(child), Party.Cathedral.Sheet(child)!.Level, able(child) ? Colors.White : Dimmed, strong ? Warned : null);
        }
        if (_row - _top is >= 0 and < TilesShown and var on)
            Gleam(Spot(Tiles + on, Vector2.Zero), Fluent.Of(Beats.Cursor, Clock));
        for (int i = 0; i < TilesShown && _top + i < children.Length; i++)
            if (!Story.Registered.Contains(children[_top + i]) && Spot(219, Spot(Tiles + i, Vector2.Zero)) is var fresh) _overs.Add(() => Fresh(fresh, _above));
        Part(231, Vector2.Zero);
        Part(232, Vector2.Zero);
        Part(Input.IsActionPressed("ui_right") ? 235 : 233, Vector2.Zero);
        Part(Input.IsActionPressed("ui_left") ? 236 : 234, Vector2.Zero);
        Part(237, Vector2.Zero);
        var track = _union.Laid(238);
        if (children.Length > TilesShown)
        {
            float part = track.Size.X * TilesShown / children.Length;
            track = new Rect2(track.Position + new Vector2((track.Size.X - part) * _top / (children.Length - TilesShown), 0), part, track.Size.Y);
        }
        _union.Draw(this, 238, track);
    }

    private SpriteSheet _busts;

    /// <summary>
    /// La cornice verde si somma a ciò che copre, tutto il resto copre (0x002D9F5C nei risultati, 0x002413F0 nel rito): vuole un foglio suo, e un altro sopra ciò che le
    /// viene dopo. Ognuno disegna ciò che il menu gli ha lasciato in questo fotogramma, dove stanno le figurine.
    /// </summary>
    private Node2D _gleam, _above;
    private readonly List<Action> _gleams = new(), _overs = new();
    private (Vector2 At, float Scale) _tilesAt;

    private void OnTiles(Node2D sheet, List<Action> what)
    {
        sheet.DrawSetTransform(_tilesAt.At, 0, new Vector2(_tilesAt.Scale, _tilesAt.Scale));
        foreach (var draw in what) draw();
    }

    private void Gleam(Vector2 at, float strength) => _gleams.Add(() => { foreach (int k in _unionGroups[Glow]) Part(_gleam, k, at, new Color(1, 1, 1, strength)); });

    // ---- i riquadri del rito

    /// <summary>Chi si fonde, nell'ordine dei riquadri.</summary>
    private Fighter[] _offered = Array.Empty<Fighter>();

    /// <summary>Da che passo a che passo del rito si legge ognuno (0x00403404 due, 0x00403414 tre, 0x00403424 quattro).</summary>
    private static readonly (int From, int To)[][] Scans =
    {
        new[] { (65, 160), (205, 285) }, new[] { (65, 160), (205, 285), (340, 415) }, new[] { (65, 160), (205, 280), (300, 360), (370, 430) },
    };
    /// <summary>Quando un incidente li fa diventare rossi, a quattro passi l'uno dall'altro.</summary>
    private static int Alarms(int many) => many == 2 ? 655 : 785;
    private const int ScanWindow = 139;

    /// <summary>
    /// Una riga verde sale su ogni genitore e se lo porta via; poi resta "Scanned" (0x00240EB8 li disegna, 0x00330CFC li dispone). Nel gioco stanno sullo schermo di sotto e
    /// scivolano al loro posto: qui sono in piccolo, fermi, in alto a destra.
    /// </summary>
    private void DrawScans(int step)
    {
        var times = Scans[Math.Clamp(_offered.Length, 2, 4) - 2];
        for (int i = 0; i < _offered.Length && i < times.Length; i++)
        {
            var at = Spot(Tiles + i, Vector2.Zero);
            var who = _offered[i];
            var (from, to) = times[i];
            bool now = step >= from - 5 && step <= to + 5;
            Part(Tile, at, Paper);
            Part(now ? 532 : 527, at);
            int line = Math.Clamp(ScanWindow * (step - from) / (to - from), 0, ScanWindow); // di quanto è salita
            if (line < ScanWindow)
                DrawBust(Party.PortraitOf(who), at, _union.Laid(Tile).Size.Y - line);
            DrawNameplate(at, who.Name, Party.RaceOf(who), who.Level, Colors.White, null);
            Part((now ? 533 : 528) + i, at);
            if (now)
            {
                float open = Math.Min(1, Math.Min(step - from + 5, to + 5 - step) / 5f), light = step % 11 * 0.1f;
                Gleam(at, 0.5f + light / 2);
                var beam = _union.Laid(523);
                float half = beam.Size.X * (1 - open) / 2;
                var up = at - new Vector2(0, line);
                _overs.Add(() =>
                {
                    Part(_above, 537, at + new Vector2(0, step % 10 < 5 ? 0 : 2));
                    _union.Draw(_above, 523, new Rect2(up + beam.Position + new Vector2(half, 0), beam.Size.X * open, beam.Size.Y));
                    Part(_above, 524, up + new Vector2(half, 0));
                    Part(_above, 525, up - new Vector2(half, 0));
                });
            }
            else if (step > to)
            {
                bool wrong = _birth.Stray && step >= Alarms(_offered.Length) + 4 * i;
                // sale di venti punti comparendo, in otto passi (moto 0 a 0x00403494), e da capo quando diventa rossa (0x0032A528)
                float shown = Math.Clamp((step - (wrong ? Alarms(_offered.Length) + 4 * i : to + 5)) / 8f, 0, 1);
                foreach (int k in _unionGroups[wrong ? 21 : 20]) Part(k, at + new Vector2(0, (int)(20 * (1 - shown))), new Color(1, 1, 1, shown));
            }
        }
    }

    /// <summary>La cornice di una figurina, con nome, razza e livello.</summary>
    private void DrawNameplate(Vector2 at, string name, string race, int level, Color named, Color? strong)
    {
        foreach (int k in _unionGroups[TileFrame]) Part(k, at);
        Part(216, at);
        var (top, right) = (_union.Laid(220), _union.Laid(221));
        _names.Draw(this, name, at + top.Position + new Vector2((int)(top.Size.X - _small.Width(name)) / 2, 0), named);
        _small.Draw(this, race, at + right.Position + new Vector2(right.Size.X - _small.Width(race), 0), Colors.White);
        Digits(level, 222, 2, at, strong);
    }

    // ---- le condizioni

    /// <summary>Le righe delle condizioni, che la tendina lascia sotto di sé, e quando si è aperta.</summary>
    private Plain[] _under = Array.Empty<Plain>();
    private double _dropped;

    private void DrawConditions()
    {
        bool drops = _page == Page.Pick;
        var lines = drops ? _under : _plain;
        int row = drops ? _asked : _row, top = drops ? _askedTop : _top;
        Group(1);
        Part(138, Vector2.Zero);
        DrawLimit();
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < LinesShown && top + i < lines.Length; i++)
                if (pass == 0 && !drops) Tappable(Touchable.Line, top + i, _union.Place(LineSpots + i));
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < LinesShown && top + i < lines.Length; i++)
                if (top + i == row == (pass == 1)) DrawCondition(lines[top + i], Spot(LineSpots + i, Vector2.Zero), pass == 1);
        if (!drops) { Rail(lines.Length, LinesShown, top); return; }

        // La tendina si apre in quattro passi, dalla riga da cui viene.
        float open = Math.Clamp((float)(_time - _dropped) * 30 / 4, 0, 1);
        if (open >= 1) Part(181, Vector2.Zero);
        var from = Spot(DropSpots + row - top, Vector2.Zero);
        for (int i = 0; i < LinesShown; i++)
        {
            var at = from.Lerp(Spot(DropSpots + i, Vector2.Zero), open).Floor();
            Part(177, at);
            if (_top + i >= _plain.Length) continue;
            if (open >= 1) Tappable(Touchable.Line, _top + i, _union.Place(DropSpots + i));
            Offered(_plain[_top + i], at, 178, false);
        }
        if (_row - _top is >= 0 and < LinesShown and var on)
        {
            var at = Spot(LitDropSpots + row - top, Vector2.Zero).Lerp(Spot(LitDropSpots + on, Vector2.Zero), open).Floor();
            foreach (int k in new[] { 190, 191, 192, 193, 194 }) Part(k, at);
            _union.DrawShine(this, 196, 194, at, Fluent.Of(Beats.ShortShine, Clock, 60));
            Offered(_plain[_row], at, 197, true);
        }
        Rail(_plain.Length, LinesShown, _top);

        void Offered(Plain line, Vector2 at, int plain, bool lit)
        {
            (lit ? _text : _small).Draw(this, line.Name, Spot(plain, at), line.Now ? InForce : lit ? Colors.White : Ink);
        }
    }

    private void DrawCondition(Plain line, Vector2 at, bool lit)
    {
        void All(int group) { foreach (int k in _unionGroups[group]) Part(k, at); }
        void Middle(int place)
        {
            var box = _union.Laid(place);
            _small.Draw(this, line.Name, at + box.Position + new Vector2((int)(box.Size.X - _small.Width(line.Name)) / 2, 0), lit ? Colors.White : Ink);
        }
        if (line.Open is { } open)
        {
            All(lit ? 11 : open ? 10 : 9);
            Part(open ? 160 : 156, at);
            Middle(164);
            return;
        }
        bool toggles = line.On != null, set = line.On ?? line.Value != "";
        All(toggles ? lit ? 16 : 15 : lit ? 18 : 17);
        Part(lit ? 149 : 144, at);
        if (lit && !set) Part(150, at, new Color(1, 1, 1, Fluent.Of(Beats.Cursor, Clock)));
        if (set) Part(145, at);
        _small.Draw(this, line.Name, Spot(165, at), lit ? Colors.White : Ink);
        if (toggles) return;
        string value = line.Value != "" ? line.Value : Anything;
        _small.Draw(this, value, Spot(166, at), lit ? Colors.Black : Colors.White);
    }

    private const string Anything = "Don't specify", Nobody = "There are no candidates.";

    /// <summary>La barra di destra, che in queste pagine si vede anche quando non c'è niente da scorrere.</summary>
    private void Rail(int many, int shown, int top, int first = 24)
    {
        Part(Input.IsActionPressed("ui_up") ? first + 2 : first, Vector2.Zero);
        Part(Input.IsActionPressed("ui_down") ? first + 3 : first + 1, Vector2.Zero);
        Part(first + 4, Vector2.Zero);
        var track = _union.Laid(first + 5);
        if (many > shown)
        {
            float part = track.Size.Y * shown / many;
            track = new Rect2(track.Position + new Vector2(0, (track.Size.Y - part) * top / (many - shown)), track.Size.X, part);
        }
        _union.Draw(this, first + 5, track);
    }
}
