using System;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// The finger on the battle menu, as on the bottom screen of the 3DS: putting it down moves the cursor there, a short tap decides (<see cref="Tapping"/>). Works with the mouse too.
/// Commands, rows, list arrows, party panels and the little square of the bar are the game's (0x0019AD5C, 0x0019C7F4, 0x002F171C). Ours: enemies are touched where they are, since on a single screen their
/// grid is not there, and another command can be touched even with the list open.
/// </summary>
public partial class BattleMenu
{
    private enum Spot { None, Command, Row, Up, Down, Bar, Close, Seat, Foe }
    private const int CloseSquare = 289, UpArrow = 123, DownArrow = 124, BarHandle = 128;

    /// <summary>Which enemy is under a point of the window.</summary>
    public Func<Vector2, Fighter> Struck = _ => null;

    private readonly Tapping _tapping = new();
    private (Spot What, int Which) _under;
    /// <summary>How far down the scroll bar the finger is, from 0 to 1.</summary>
    private float _depth;

    /// <summary>True if the finger (or the mouse) concerns the menu.</summary>
    private bool Touches(InputEvent e)
    {
        if (Fingers.Point(e) is not var (at, how)) return false;
        float x = at.X / Pixel, y = at.Y / Pixel;
        switch (how)
        {
            case Fingers.Touching.Down:
                if (Ready) _under = Under(at); else _under = default;
                if (_under.What == Spot.None) { _tapping.Forget(); return false; }
                _tapping.Press(x, y, Clock);
                Point();
                return true;
            case Fingers.Touching.Moves:
                if (!_tapping.Slide(x, y, Clock) && _under.What != Spot.Bar || !Ready) return _tapping.Down;
                if (Under(at) is var now && (now != _under || now.Item1 == Spot.Bar)) { _under = now; Point(); }
                return true;
            default:
                if (!_tapping.Down) return false;
                if (_tapping.Lift(Clock) && Ready) Decide();
                _under = default;
                return true;
        }
    }

    /// <summary>Holding the finger on an arrow the list keeps scrolling.</summary>
    private void Scrolls()
    {
        for (int many = _tapping.Beats(Clock); many > 0; many--) if (_under.What is Spot.Up or Spot.Down) Pull(_skill + (_under.What == Spot.Up ? -1 : 1));
    }

    /// <summary>The bar and the arrows move the list under the cursor (0x002892C0).</summary>
    private void Pull(int to)
    {
        if (Now != Page.Skills || !Ready || to < 0 || to >= Choices.Count || to == _skill) return;
        (_skill, _top) = Rolling.Jump(_skill, _top, to, Choices.Count, RowsShown);
        Heard?.Invoke(Shifts);
    }

    private (Spot, int) Under(Vector2 at)
    {
        foreach (var piece in _pieces.OrderBy(p => p.Seats).ThenBy(p => p.Lists ? 0 : 1))
        {
            if (!piece.Visible || !piece.GetGlobalRect().HasPoint(at)) continue;
            var on = piece.Space.AffineInverse() * at;
            if (piece.Lists) { if (Now == Page.Skills && InList(on) is { Item1: not Spot.None } row) return row; }
            else if (piece.Seats) { if (ToFriends && Seat(on) is >= 0 and var seat) return (Spot.Seat, seat); }
            else if (Now == Page.Target && Laid(CloseSquare, Vector2.Zero).Grow(6).HasPoint(on)) return (Spot.Close, 0);
            else if (Now is Page.Commands or Page.Skills && Button(on) is >= 0 and var command) return (Spot.Command, command);
        }
        if (Now == Page.Target && AtFoes && Struck(at) is { } foe && Enemies.ToList().IndexOf(foe) is >= 0 and var which) return (Spot.Foe, which);
        return default;

        Rect2 Laid(int id, Vector2 from) => new(from + _low.Laid(id).Position, _low.Laid(id).Size);
        int Seat(Vector2 on) => Enumerable.Range(0, Math.Min(4, Party.Count)).FirstOrDefault(i => _low.Place(PartySlots + Slot(i)).HasPoint(on), -1);
        int Button(Vector2 on)
        {
            int many = CommandsOf(Actor).Count, first = FirstButton(many);
            return Enumerable.Range(0, many).FirstOrDefault(i => _low.Place(first + i).HasPoint(on), -1);
        }
        (Spot, int) InList(Vector2 on)
        {
            int first = RowsBeside[Math.Min(Slot(Active), 3)], count = Choices.Count;
            if (count > RowsShown && _low.Place(first + RowsShown).Position is var rail)
            {
                if (Laid(UpArrow, rail).Grow(5).HasPoint(on)) return (Spot.Up, 0);
                if (Laid(DownArrow, rail).Grow(5).HasPoint(on)) return (Spot.Down, 0);
                var bed = Laid(BarHandle, rail).GrowIndividual(5, 0, 5, 0);
                if (bed.HasPoint(on)) { _depth = (on.Y - bed.Position.Y) / bed.Size.Y; return (Spot.Bar, 0); }
            }
            for (int i = 0; i < RowsShown && _top + i < count; i++) if (_low.Place(first + i).HasPoint(on)) return (Spot.Row, _top + i);
            return default;
        }
    }

    /// <summary>The cursor goes where the finger is.</summary>
    private void Point()
    {
        switch (_under.What)
        {
            case Spot.Command when Now == Page.Skills: if (_under.Which != _command) Leave(_under.Which - _command); break;
            case Spot.Command: _command = _under.Which; break;
            case Spot.Row: _skill = _under.Which; break;
            case Spot.Seat or Spot.Foe when !Wide: _target = _under.Which; break;
            case Spot.Bar: Pull((int)(_depth * Choices.Count)); break;
        }
    }

    private void Decide()
    {
        switch (_under.What)
        {
            case Spot.Command when Now == Page.Skills: Leave(0); break; // its own: the list closes, as with B
            case Spot.Command when Now == Page.Commands: Choose(CommandsOf(Actor)[_command]); break;
            case Spot.Row when Now == Page.Skills: Aim(); break;
            case Spot.Up or Spot.Down: Pull(_skill + (_under.What == Spot.Up ? -1 : 1)); break;
            case Spot.Seat or Spot.Foe when Now == Page.Target: Confirm(); break;
            case Spot.Close when Now == Page.Target: Now = Page.Skills; Arrange(); break;
        }
    }
}
