using System.Linq;
using Burroughs.Events;
using Godot;

namespace Burroughs.Viewer;

/// <summary>Il dito nel menu del campo: strisce di comandi, righe degli elenchi, riquadri della squadra, posti dove si salva e i tasti in fondo (<see cref="Taps"/>). Dove non c'è ancora si usano i tasti.</summary>
public partial class CampMenu
{
    private enum Touchable { Strip, Line, Seat, Slot, Key, Advice }
    private readonly Taps _taps = new();
    private Transform2D _to = Transform2D.Identity;

    /// <summary>Come quella di Godot, ma ci si ricorda com'è messo il foglio: serve a sapere dove si tocca.</summary>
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

    private void Point(Touchable what, int which)
    {
        if (what == Touchable.Key || Occupied || _sorting != null) return;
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
        _advice = -1; // dai consigli di Mido si torna ai comandi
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
        if (what != Touchable.Key)
        {
            if (Occupied || _sorting != null || what == Touchable.Strip && Strip?.Chosen != which || what == Touchable.Seat && (_page == Page.Status || _page != Page.Target && _seat != which)) return; // in Status A porta nello Stock: toccando qualcuno lo si guarda e basta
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
