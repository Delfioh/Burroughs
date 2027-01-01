using System;
using System.Collections.Generic;
using Burroughs.Events;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// I posti di una schermata che si toccano, col dito o col mouse. Li segna chi disegna, nel momento in cui disegna, così restano giusti comunque sia messa la schermata; l'ultimo segnato sta sopra.
/// Le regole sono di <see cref="Tapping"/>: appoggiando il dito ci si porta il cursore, con un tocco breve si decide.
/// </summary>
public sealed class Taps
{
    private readonly List<(Rect2 Box, int Kind, int Which)> _spots = new();
    private readonly Tapping _tapping = new();
    private (int Kind, int Which)? _under;

    public void Clear() => _spots.Clear();

    /// <param name="to">Come si passa da dove si sta disegnando alla finestra.</param>
    public void Put(Transform2D to, Rect2 box, int kind, int which = 0) => _spots.Add((to * box, kind, which));

    private (int Kind, int Which)? Under(Vector2 at)
    {
        for (int i = _spots.Count - 1; i >= 0; i--) if (_spots[i].Box.HasPoint(at)) return (_spots[i].Kind, _spots[i].Which);
        return null;
    }

    /// <summary>Vero se il dito è di questa schermata.</summary>
    /// <param name="point">Il cursore va lì.</param>
    /// <param name="decide">Un tocco: vale come A.</param>
    public bool Hear(InputEvent e, float pixel, Action<int, int> point, Action<int, int> decide)
    {
        if (Fingers.Point(e) is not var (at, how)) return false;
        float x = at.X / pixel, y = at.Y / pixel;
        switch (how)
        {
            case Fingers.Touching.Down:
                if ((_under = Under(at)) is not var (kind, which)) { _tapping.Forget(); return false; }
                _tapping.Press(x, y, Fingers.Clock);
                point(kind, which);
                return true;
            case Fingers.Touching.Moves:
                if (!_tapping.Slide(x, y, Fingers.Clock)) return _tapping.Down;
                if (Under(at) is { } now && now != _under) { _under = now; point(now.Kind, now.Which); }
                return true;
            default:
                if (!_tapping.Down) return false;
                if (_tapping.Lift(Fingers.Clock) && _under is var (what, one)) decide(what, one);
                return true;
        }
    }
}
