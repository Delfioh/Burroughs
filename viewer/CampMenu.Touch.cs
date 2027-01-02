using System.Linq;
using Burroughs.Events;
using Burroughs.Formats;
using System;
using Godot;

namespace Burroughs.Viewer;

/// <summary>Touch in the field menu: command strips, list rows, party panels, save slots and the buttons at the bottom (<see cref="Taps"/>). Where it is not there yet, the buttons are used.</summary>
public partial class CampMenu
{
    private enum Touchable { Strip, Line, Seat, Slot, Key, Advice, Up, Down, Bar, Before, After, Panel }
    private readonly Taps _taps = new();
    private Transform2D _to = Transform2D.Identity;

    /// <summary>Like Godot's own, but it remembers how the sheet is placed: needed to know where a touch lands.</summary>
    private new void DrawSetTransform(Vector2 at, float turn = 0, Vector2? scale = null)
    {
        _to = new Transform2D(turn, scale ?? Vector2.One, 0, at);
        base.DrawSetTransform(at, turn, scale);
    }

    private void Tappable(Touchable what, int which, Rect2 box) => _taps.Put(_to, box, (int)what, which);

    private bool Touches(InputEvent e)
    {
        float pixel = GetViewportRect().Size.Y / 240;
        if (_inquiry.Busy && _window != null && _window.Taps.Hear(e, pixel, (kind, which) =>
            {
                if (kind == EventView.Answers && _inquiry.Stage.Choice is { } choice && which != choice.Chosen && _inquiry.Move(which - choice.Chosen)) _heard(BattleMenu.Shifts);
            }, (_, _) => Accept())) return true;
        return _taps.Hear(e, pixel, (kind, which) => Point((Touchable)kind, which), (kind, which) => Decide((Touchable)kind, which));
    }

    /// <summary>
    /// The party is behind a strip of commands: a short tap anywhere on it opens Status on whoever was looked at last, as choosing Status and then Party would, and the cursors stay there.
    /// Held, it does nothing. Measured in Pocky from all seven strips; function not found. The sound is that of the choice, not measured.
    /// </summary>
    private bool Behind => _page is Page.Commands or Page.Pockets or Page.Stock or Page.Pieces or Page.Views or Page.Errands or Page.Burroughs;

    private void Peek()
    {
        int status = Array.FindIndex(Menu(CampCommand.Main), c => c.Id == 5);
        if (Occupied || _sorting != null || !Behind || status < 0 || !Menu(CampCommand.Main)[status].Ready || _commands.Any(Shut)) return;
        (_command, _view) = (status, 0);
        OpenStatus();
        _heard(BattleMenu.Decides);
    }

    private (int Many, int Shown) _rail;

    private void Railing(SpriteSheet cells, int first, int many, int shown, int top)
    {
        _rail = (many, shown);
        Rail.Draw(this, _taps, _to, cells, first, many, shown, top, (int)Touchable.Up);
    }

    /// <summary>A step with the finger held on an arrow.</summary>
    private void StepRail()
    {
        for (int many = _taps.Beats; many > 0; many--) if (_taps.Touched is { } on && (Touchable)on is Touchable.Up or Touchable.Down) Pull(_row + (_taps.Touched == (int)Touchable.Up ? -1 : 1));
    }

    private void Pull(int to)
    {
        if (Occupied || !Settled || _sorting != null || to < 0 || to >= _rail.Many || to == _row) return;
        var before = Cursors;
        if (_page == Page.Quests && Now - _since > Glimpse && _seen != 0) Log.Look(_seen);
        (_row, _top) = Rolling.Jump(_row, _top, to, _rail.Many, _rail.Shown);
        if (_page == Page.Quests) { Study(); _seen = Read.Number; }
        _count = null;
        Forget();
        if (!Cursors.Equals(before)) _heard(BattleMenu.Shifts);
    }

    private void Point(Touchable what, int which)
    {
        if (what == Touchable.Bar) { Pull((int)(_taps.Depth * _rail.Many)); return; }
        if (what is Touchable.Key or Touchable.Panel || Occupied || _sorting != null) return;
        var before = Cursors;
        switch (what)
        {
            case Touchable.Strip when Strip is var (commands, chosen) && which < commands.Length && (commands[which].Ready || !_commands.Any(Shut)): PointStrip(which); break;
            case Touchable.Line: _row = which; _count = null; Forget(); break;
            case Touchable.Advice: _advice = which; break;
            case Touchable.Seat when Reachable(which) && !(_page == Page.Target && ForAll): _seat = which; break;
            case Touchable.Slot: _slot = which; break;
        }
        if (!Cursors.Equals(before)) _heard(BattleMenu.Shifts);
    }

    private void PointStrip(int to)
    {
        _advice = -1; // from Mido's suggestions it goes back to the commands
        switch (_page)
        {
            case Page.Commands: _command = to; break;
            case Page.Pockets: _pocket = to; break;
            case Page.Stock: _stock = to; break;
            case Page.Views: _view = to; break;
            case Page.Errands: _errand = to; break;
            case Page.Burroughs: _burroughs = to; break;
            case Page.Pieces: _piece = to; break;
            case Page.Cathedral: _mido = to; break;
            case Page.Fuse: _fuse = to; break;
            case Page.Tome: _tome = to; break;
        }
    }

    private void Decide(Touchable what, int which)
    {
        if (what is Touchable.Up or Touchable.Down) { Pull(_row + (what == Touchable.Up ? -1 : 1)); return; }
        if (what == Touchable.Bar) return;
        if (what == Touchable.Panel) { Peek(); return; }
        if (what is Touchable.Before or Touchable.After) { if (!Occupied && _sorting == null) Leap(what == Touchable.Before ? -1 : 1); return; }
        if (what != Touchable.Key)
        {
            if (Occupied || _sorting != null || what == Touchable.Strip && Strip?.Chosen != which || what == Touchable.Seat && (_page == Page.Status || _page != Page.Target && _seat != which)) return; // in Status A leads to the Stock: touching someone just looks at them
            Accept();
            return;
        }
        switch (which)
        {
            case 0 or 1: Leaf(which == 0 ? -1 : 1); break;
            case 2: Second(); break;
            case 3: Arrange(); break;
            case 4: Back(); break;
            default: Accept(); break;
        }
    }
}
