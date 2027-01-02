using System;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Play;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// The Party and Stock panel, large and shrunk. Y switches between them (0x0026D910) wherever the panel is, and the choice stays even with the menu closed (measured in the original); whether it ends up in the
/// save has not been read. The boxes change size at once and slide to the new place in eight steps (0x002939A4); those of the other pages come from the sides, or go there.
/// </summary>
public partial class CampMenu
{
    private const int ZoomOut = 37, ZoomIn = 38; // captions of the button sheet
    // Clips of "partypanel" for the small boxes (0x0025165C)
    private const int SmallSeats = 87, SmallEmpty = 77, SmallLit = 62, SmallFace = 81, SmallFrame = 64, SmallParty = 75, SmallLevel = 63, SmallDigit = 82, SmallCursor = 79, ActsFrame = 15, SmallActs = 78, TurnLeft = 36, TurnRight = 37, TurnLit = 2;
    private static readonly Color SmallInk = new(0x292929FF);

    private static bool _shrunk;
    private int _zoomed = -SquadGrid.Slides, _wasOn;

    /// <summary>When the Stock turned page, and which way.</summary>
    private int _leapt = -StageChoice.Opens, _way;

    /// <summary>The page comes in from the side it was turned to, as the answers of a question do, and meanwhile there is no cursor and the buttons do nothing (0x00293A84; measured in Pocky).</summary>
    private bool Leaps => Now - _leapt < StageChoice.Opens;

    private void Slip(int way)
    {
        (_leapt, _way) = (Now, way);
        _heard(BattleMenu.Tabs);
    }

    /// <summary>Where the page that is coming in is drawn: as wide as the game's screen, which cuts it.</summary>
    private Control _aside;
    private CanvasItem _pad;
    /// <summary>What the slots are being drawn on.</summary>
    private CanvasItem Pad => _pad ?? this;

    private void Widen()
    {
        AddChild(_aside = new Control { ClipContents = true, MouseFilter = Control.MouseFilterEnum.Ignore, TextureFilter = HdPack.Filter });
        _aside.Draw += () =>
        {
            if (!Leaps) return;
            _aside.DrawSetTransform(Vector2.Zero, 0, _aside.Size / Screen);
            _pad = _aside;
            try { foreach (int seat in Enumerable.Range(Grid.First(Sheet), Grid.Shown(Sheet))) { var spot = SpotOf(seat, _shrunk, Sheet); spot.Position += new Vector2(_way * Fluent.Of(k => StageChoice.Comes[Math.Clamp(k, 0, StageChoice.Opens)], Clock - _leapt), 0); DrawPlace(seat, spot, awake: true); } }
            finally { _pad = null; }
        };
    }
    private static readonly Vector2 Screen = new(320, 190); // down to the help line

    /// <summary>An arrow beside "Stock", touched: the other page, and the cursor at the same height if it was in the Stock (seen in Pocky). Held, it does nothing.</summary>
    private void Leap(int way)
    {
        var (seat, page) = Grid.Turn(_seat, Sheet, way);
        if (page == Sheet || !Reachable(seat)) return;
        (_seat, _sheet) = (seat, page);
        Slip(way);
    }

    private void Zoom()
    {
        _wasOn = Sheet;
        _shrunk = !_shrunk;
        _sheet = _seat < 4 + SquadGrid.PageSize ? 0 : 1;
        _zoomed = Now;
        _heard(BattleMenu.Decides);
    }

    /// <summary>Where a box is: at normal size those of the other pages are one screen further over (0x0023E590).</summary>
    private Rect2 SpotOf(int seat, bool small, int page)
    {
        var big = new SquadGrid(Grid.Capacity, small);
        int own = big.PageOf(seat, page);
        var spot = _panel.Place((small ? SmallSeats : Seats) + (seat < 4 ? seat : 4 + seat - big.First(own)));
        spot.Position += new Vector2(Math.Sign(own - page) * (small ? 0 : 400), 0);
        return spot;
    }

    private int _sheet;

    private static SquadGrid Grid => new(Math.Max(Story.Now.StockSize, Demons.Length), _shrunk);
    /// <summary>The Stock page: the cursor's, or the last one seen if the cursor is beside Flynn.</summary>
    private int Sheet => _sheet = Grid.PageOf(_seat, _sheet);

    /// <summary>Whether the panel is being looked at, and Y shrinks it.</summary>
    private bool Zooms => !Occupied && _sorting == null && !Paged && (_page is Page.Status or Page.Summon or Page.Target ? _page != Page.Status || _leafed == All : Strip != null && !OfCathedral(_page));

    private void DrawSquad()
    {
        // Under the command strip headers and panels are at half strength, empty slots included (measured in the original: 165 against 206).
        bool awake = Strip == null;
        var tint = new Color(1, 1, 1, awake ? 1 : 0.5f);
        var grid = Grid;
        int page = Sheet;
        if (_shrunk) foreach (int k in new[] { 84, 85, 86 }) _panel.Draw(this, k, Vector2.Zero); // never dimmed: it comes first (0x00212588)
        else
        {
            foreach (int k in new[] { 30, 31, 32, 33, 34, 35 }) _panel.Draw(this, k, Vector2.Zero, tint);
            Number(Demons.Length, 43, 2, Vector2.Zero, Orange * tint);
            _panel.Draw(this, 40, Vector2.Zero, tint);
            Number(grid.Capacity, grid.Capacity < 10 ? 42 : 41, 2, Vector2.Zero, Orange * tint);
            if (grid.Pages > 1)
                foreach (var (arrow, what) in new[] { (TurnLeft, Touchable.Before), (TurnRight, Touchable.After) })
                {
                    _panel.Draw(this, arrow + (awake && _taps.Touched == (int)what ? TurnLit : 0), Vector2.Zero, tint);
                    if (awake) Tappable(what, 0, _panel.Place(arrow).Grow(4));
                }
        }
        bool slides = Now - _zoomed < SquadGrid.Slides;
        for (int place = 0; place < 4 + (slides ? grid.Capacity : grid.Shown(page)); place++)
        {
            int seat = place < 4 || slides ? place : place - 4 + grid.First(page);
            var spot = SpotOf(seat, _shrunk, page);
            if (slides) spot.Position = SpotOf(seat, !_shrunk, _wasOn).Position.Lerp(spot.Position, (Now - _zoomed) / (float)SquadGrid.Slides);
            if (Leaps && place >= 4) continue;
            if (awake && !slides) Tappable(Touchable.Seat, seat, spot);
            DrawPlace(seat, spot, awake);
        }
        (_aside.Position, _aside.Size) = (_to.Origin, Screen * _to.Scale);
        if (_melting < 0) DrawActor();
    }

    private void DrawPlace(int seat, Rect2 spot, bool awake)
    {
        var at = spot.Position;
        bool aimed = awake && _sorting == null && !(Leaps && seat >= 4) && Now >= _shows && (_page == Page.Target && ForAll ? At(seat) != null && !Doubled(seat) : seat == _seat);
        var who = At(seat);
        float force = !awake || Dim(seat) ? 0.5f : 1;
        if (_shrunk)
        {
            DrawSmall(who, at, spot.Size, aimed, Marked(seat), who != null && Doubled(seat), seat < 4, force, _lodging && Weds(seat));
            return;
        }
        if (who == null)
        {
            DrawSeat(at, aimed || seat == _first && _page == Page.Summon, force);
            if (seat < 4) _panel.Draw(Pad, 14, at, new Color(1, 1, 1, force));
            if (aimed) _panel.Draw(Pad, Cursor, at, new Color(1, 1, 1, Fluent.Of(Beats.Seat, Clock)));
            return;
        }
        DrawMember(who, at, aimed, Marked(seat), Doubled(seat), _lodging && Weds(seat), force);
    }

    private const int Fuses = 148, SmallFuses = 149, MagicCircle = 152;

    private const int MeltSound = 0x1E1;
    private int _melted = -1;
    private void Melting()
    {
        if (_melting < 0 || _melted == _melting || Now - _melting < Beats.MeltCircle) return;
        _melted = _melting;
        _heard(MeltSound);
    }

    /// <summary>
    /// The panel goes dark and on one of the two, the first in Stock order, the green circle opens (0x001C7694): two layers of clip 152, one that keeps growing
    /// while it fades and one still.
    /// </summary>
    private void DrawMelting()
    {
        int step = Now - _melting;
        DrawRect(new Rect2(0, 0, 320, 221), new Color(0, 0, 0, 0.6f * Beats.MeltDark(step)));
        var (seen, first, second) = Beats.Melting(step - Beats.MeltCircle);
        int seat = Enumerable.Range(4, Demons.Length).FirstOrDefault(Weds);
        if (seen <= 0 || seat == 0) return;
        var (spot, laid) = (SpotOf(seat, _shrunk, Sheet), _panel.Laid(MagicCircle));
        var middle = spot.Position + spot.Size / 2;
        foreach (float grown in new[] { first, second })
            _panel.Draw(this, MagicCircle, new Rect2(middle + laid.Position * grown, laid.Size * grown), new Color(1, 1, 1, seen));
    }

    /// <summary>Whoever cannot be chosen right now is at half strength. When healing, those who do not need it (measured in the original).</summary>
    private bool Dim(int seat) => At(seat) == null ? DimEmpty(seat) : Refused(seat);

    /// <summary>
    /// An empty slot: when summoning a demon it is off in the stock and on beside Flynn (0x0028AD34), when choosing whom to fuse always (0x0026CC2C), when healing beside Flynn always (0x0028B0A4).
    /// In the stock, instead, when healing it follows Flynn: the game asks whether the cure is useful to "nobody", and for it nobody and Flynn are the same number (0x0028B21C).
    /// </summary>
    private bool DimEmpty(int seat) => _page switch { Page.Summon => Merges || seat >= 4, Page.Target => seat < 4 || Refused(0), _ => false };

    private bool Refused(int seat) => At(seat) is { } who && (_page == Page.Target ? Doubled(seat) || Picked is { } line && !Serves(line, who) : _page == Page.Summon && (Lies(seat) || Calls(seat) || (Merges ? _lodging && seat >= 4 && !Weds(seat) : Doubled(seat) && !Returns(seat)) || seat == 0 && !_himself));

    /// <summary>The frame of whoever has the turn, under that of the cursor.</summary>
    private void DrawActor() { if (_acts >= 0 && _page is Page.Summon or Page.Target) _panel.Draw(this, _shrunk ? SmallActs : ActsFrame, _panel.Place((_shrunk ? SmallSeats : Seats) + _acts).Position); }

    /// <summary>The face, the level and the two bars, without name or numbers. The background is added to what is under it, and the chosen one also has the green under it (0x00251784, clips 61 and 62).</summary>
    private void DrawSmall(Fighter f, Vector2 at, Vector2 size, bool aimed, bool chosen, bool doubled, bool beside, float force, bool fuses = false)
    {
        var tint = new Color(1, 1, 1, force);
        DrawGround(new Rect2(at, size));
        if (aimed || chosen) _panel.Draw(this, SmallLit, at, tint);
        DrawRect(new Rect2(at, size), Upscale.Summed(SeatGrey, force));
        if (f == null) { if (beside) _panel.Draw(this, SmallEmpty, at, tint); }
        else
        {
            DrawFace(f, at + _panel.Place(SmallFace).Position, doubled ? 0.32f : force); // 0x0025193C
            _panel.Draw(this, SmallFrame, at, tint);
            if (fuses) _panel.Draw(this, SmallFuses, at, tint);
            else if (doubled) _panel.Draw(this, SmallParty, at, tint);
            else
            {
                _panel.Draw(this, SmallLevel, at, tint);
                for (int v = f.Level, k = 0; k < 2 && v > 0; k++, v /= 10) _numbers.Draw(this, Small + v % 10, at + _panel.Place(SmallDigit + k).Position, SmallInk * tint);
                foreach (int k in new[] { 65, 66, 67 }) _panel.Draw(this, k, at, tint);
                var (gain, cost) = Forecast(f, aimed);
                Bar(at, f.Low(Math.Min(f.MaxHp, f.Hp + gain)) ? 70 : 68, 71, f.Hp, Math.Min(f.MaxHp, f.Hp + gain), f.MaxHp, tint);
                Bar(at, 72, 73, Math.Max(0, f.Mp - cost), f.Mp, f.MaxMp, tint);
                DrawSign(f, at, SmallSign, tint);
                if (_healed.TryGetValue(f, out double when) && _time - when < 0.6) DrawRect(new Rect2(at, size), new Color(0.3f, 0.9f, 1, (float)(0.6 - (_time - when))));
            }
        }
        if (aimed && _melting < 0) _panel.Draw(this, SmallCursor, at, new Color(1, 1, 1, Fluent.Of(Beats.Seat, Clock)));
    }

    private void Bar(Vector2 at, int fill, int more, int now, int then, int most, Color tint)
    {
        var place = _panel.Laid(fill);
        if (most <= 0) return;
        float a = place.Size.X * now / most, b = place.Size.X * then / most;
        if (a > 0) _panel.Draw(Pad, fill, new Rect2(at + place.Position, a, place.Size.Y), tint);
        if (b > a) _panel.Draw(Pad, more, new Rect2(at + _panel.Laid(more).Position + new Vector2(a, 0), b - a, place.Size.Y), tint);
    }
}
