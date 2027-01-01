using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>The conveniences of Mido's pages: which of the three the cursor is on and their cards, the headers, the results as tiles, the drop-down conditions.</summary>
/// <remarks>The game's functions: 0x002D966C the results, 0x001EEEA0 the pairs, 0x001DDCD0 the conditions, 0x001F1AD8 the drop-down. What the buttons do is measured in the original.</remarks>
public partial class CampMenu
{
    // Texts of unite.mbm
    private const int WillFuse = 16;
    // Clips of "fusion"
    private const int LimitText = 73, LimitDigits = 75, ChildRace = 78, ChildDigits = 80, ChildName = 82, NoOne = 114, Ring = 89, Ours = 91, Written = 90;
    private const int Tile = 210, TileBust = 218, Tiles = 227, TilesShown = 4, Glow = 13, TileFrame = 12;
    private const int LineSpots = 169, LinesShown = 8, DropSpots = 182, LitDropSpots = 200;
    private const int SwitchWord = 72;
    private static readonly Color InForce = new(0x008400FF), Earth = new(0x7A4C00FF), Warned = new(0xDC0F14FF), Dimmed = new(0x5A5A5AFF);

    // ---- who the cursor is on

    /// <summary>In a suggestion or a pair: 0 the resulting demon, 1 and 2 the parents. It stays when changing row too, or leaving and coming back (measured).</summary>
    private int _face;

    /// <summary>The child's cards have no party one: they start from the skills.</summary>
    private static readonly int[] OfChild = { Lore, Past, Tale };

    /// <summary>Whose cards L and R open; nothing if they do not open them on this page.</summary>
    private Fighter Faced => _page switch
    {
        Page.Status or Page.Target => At(_seat),
        Page.Summon when _blend is not { Count: 2 } => At(_seat), // also with the first already chosen and for the one about to be dismissed (measured in the original)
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
        return Story.Now.Tune(who); // the Apps may have changed since before
    }
    private readonly Dictionary<int, Fighter> _unborn = new();

    /// <summary>Nothing is known yet about the one being viewed: in the specials, an ingredient never owned or the child of one who has them.</summary>
    private bool Veiled => _page == Page.Foes && Foe is { Look.Known: false } || _page == Page.Parts && (_face == 0 ? !Known(_recipe) : _parts[_face - 1].Who == null);
    /// <summary>How many the cursor can be on: the child and whoever makes it.</summary>
    private int Faces => _page == Page.Parts ? 1 + _parts.Length : 3;
    private string FacedHelp => Veiled ? SkillBook.Stranger : SkillBook.StateOf(Faced);

    private static readonly int[] OfStranger = { All, Lore, Tale };
    private int[] Leaves => _page == Page.Newborn ? OfChild : _page == Page.Skills ? OfList : Veiled || _page is Page.Study or Page.Foes ? OfStranger : LeavesOf(Faced);

    /// <summary>A card is open at Mido's: it covers the page, and B closes it.</summary>
    private bool Paged => _page != Page.Status && _leafed != All && Faced != null;

    private void Shut()
    {
        if (_page == Page.Skills) _had = (Faced, _line);
        (_leafed, _line, _over) = (_page == Page.Newborn ? Lore : All, 0, 0);
    }

    /// <summary>Right and left: the other two of the fusion, or the neighbor in the compendium.</summary>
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

    /// <summary>Which of the child's skills come from the parents: they are in green.</summary>
    private bool Handed(int skill) => _page == Page.Newborn && (_face == 0 || !Merges) && !Native.Contains(skill);

    private void DrawOpened(Vector2 view, float pixel)
    {
        var who = Faced;
        _card.Draw(this, pixel, view.X / pixel, who, Foe?.Race ?? Party.RaceOf(who), Foe != null ? 0 : Party.Lacks(who), Before, foe: Foe != null ? Foe.Look : Veiled ? new StatusSheet.Foe(Party.PortraitOf(who), false, true) : _page == Page.Study ? Studied(who) : null,
            dark: Merges && who == _draft && _draft.Level > Limit); // whoever is too strong is in shadow (0x001C7018)
        if (_page is Page.Cathedral or Page.Fuse or Page.Tome or Page.Pairs or Page.Parts or Page.Newborn) _card.Turn(this, pixel, view.X / pixel, _page == Page.Newborn && !Merges ? 0 : _face, _page != Page.Newborn || Merges);
        DrawSetTransform(new Vector2(4, 79.5f) * pixel, 0, new Vector2(pixel, pixel) * 0.625f);
        DrawLeaf(who);
        if (_leafed != Tale) DrawHelp();
        DrawSetTransform(new Vector2(4, 221 - 221 * 0.7f) * pixel, 0, new Vector2(pixel, pixel) * 0.7f);
        _back.Draw(this, 0, new Rect2(0, 221, 320, 19), null, new Rect2(0, 221, 320, 19));
        DrawKeys();
    }

    // ---- the headers

    private static int Limit => Math.Min(99, Cathedral.Ceiling(Story.Now.Progress.HeroLevel, Story.Now.Apps.Contains));

    /// <summary>"Fusion Possible": the highest level that can be made.</summary>
    private void DrawLimit()
    {
        const string said = "Fusion Possible:";
        _small.Draw(this, said, Spot(LimitText, Vector2.Zero), Colors.White);
        Part(74, Vector2.Zero);
        Digits(Limit, LimitDigits, 2, Vector2.Zero);
    }

    /// <summary>The resulting demon, at the top right; with the arrow and the green line if the cursor is on it.</summary>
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

    /// <summary>A face with its dot: green if the demon is with us, purple if it is only in the compendium (0x00258308).</summary>
    private void DrawMember(int demon, Vector2 at, bool chosen = false, bool known = true)
    {
        if (known) DrawFace(false, demon, true, at); else DrawStranger(at);
        if (chosen) Part(Ring, at, new Color(1, 1, 1, Fluent.Of(Beats.Cursor, Clock)));
        if (!known) return;
        if (Mine(demon) != null) Part(Ours, at);
        else if (Story.Registered.Contains(demon)) Part(Written, at);
    }

    /// <summary>The face of an unknown one: the first of the sheet.</summary>
    private void DrawStranger(Vector2 at) => _faces.Draw(this, 0, new Rect2(at, 32, 16), null, new Rect2(0, 0, 32, 16));

    /// <summary>The background of a tile: in the game it is added to what it covers, and on light paper it comes out almost white.</summary>
    private static readonly Color Paper = new(2, 2, 2);

    /// <summary>Which page the player is on, for the random-input run: someone moving between pages is not stuck.</summary>
    internal string Told => $"pagina {_page} {_row}{(Paged ? " scheda" : "")}{(_inquiry.Busy ? " domanda" : "")}";

    // ---- the results as tiles

    /// <summary>How the results are viewed: as tiles, or as a list after pressing Y. It holds for as long as the game runs (0x0043E2A8, +0x1EC30).</summary>
    private static bool _listed;
    private bool Tiled => !_listed && _page is Page.Results or Page.Specials && !_listed;
    private int Shown => Tiled ? TilesShown : ResultsShown;

    private void Switch()
    {
        _listed = !_listed;
        _top = Math.Clamp(_row - (_row - _top) % Shown, Math.Max(0, _row - Shown + 1), _row);
        _heard(BattleMenu.Decides);
    }

    /// <summary>The portrait of a tile: 91x145 at clip 218, cut by the panel (0x002D9BE8 and 0x00241118).</summary>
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
    /// The green frame is added to what it covers, everything else covers (0x002D9F5C in the results, 0x002413F0 in the ritual): it needs a sheet of its own, and another above whatever
    /// comes after it. Each draws what the menu left it in this frame, where the tiles are.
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

    // ---- the panels of the ritual

    /// <summary>Who is being fused, in panel order.</summary>
    private Fighter[] _offered = Array.Empty<Fighter>();

    /// <summary>From which to which step of the ritual each one is scanned (0x00403404 two, 0x00403414 three, 0x00403424 four).</summary>
    private static readonly (int From, int To)[][] Scans =
    {
        new[] { (65, 160), (205, 285) }, new[] { (65, 160), (205, 285), (340, 415) }, new[] { (65, 160), (205, 280), (300, 360), (370, 430) },
    };
    /// <summary>When an accident turns them red, four steps apart from one another.</summary>
    private static int Alarms(int many) => many == 2 ? 655 : 785;
    private const int ScanWindow = 139;

    /// <summary>
    /// A green line rises over each parent and takes it away; then "Scanned" remains (0x00240EB8 draws them, 0x00330CFC lays them out). In the game they are on the lower screen and
    /// slide into place: here they are small, still, at the top right.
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
            int line = Math.Clamp(ScanWindow * (step - from) / (to - from), 0, ScanWindow); // by how much it has risen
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
                // it rises by twenty pixels as it appears, in eight steps (motion 0 at 0x00403494), and again when it turns red (0x0032A528)
                float shown = Math.Clamp((step - (wrong ? Alarms(_offered.Length) + 4 * i : to + 5)) / 8f, 0, 1);
                foreach (int k in _unionGroups[wrong ? 21 : 20]) Part(k, at + new Vector2(0, (int)(20 * (1 - shown))), new Color(1, 1, 1, shown));
            }
        }
    }

    /// <summary>The frame of a tile, with name, race and level.</summary>
    private void DrawNameplate(Vector2 at, string name, string race, int level, Color named, Color? strong)
    {
        foreach (int k in _unionGroups[TileFrame]) Part(k, at);
        Part(216, at);
        var (top, right) = (_union.Laid(220), _union.Laid(221));
        _names.Draw(this, name, at + top.Position + new Vector2((int)(top.Size.X - _small.Width(name)) / 2, 0), named);
        _small.Draw(this, race, at + right.Position + new Vector2(right.Size.X - _small.Width(race), 0), Colors.White);
        Digits(level, 222, 2, at, strong);
    }

    // ---- the conditions

    /// <summary>The condition rows, which the drop-down leaves under itself, and when it opened.</summary>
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

        // The drop-down opens in four steps, from the row it comes from.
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

    /// <summary>The right-hand bar, which on these pages is visible even when there is nothing to scroll.</summary>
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
