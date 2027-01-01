using Godot;
using Burroughs.Events;

namespace Burroughs.Viewer;

/// <summary>La finestra del Guanto che cerca (0x001ACCD4), coi ritagli di "messagewindow": il fondo, le luci che si sommano, la scritta e i nove quadretti.</summary>
public partial class EventView
{
    private const int SearchBack = 356, SearchBackLast = 358, SearchGlow = 359, SearchGlowLast = 366, SearchWord = 367, SearchDot = 368, SearchDots = 9;
    private static readonly Color Amber = new(0xf49800ff);
    private Control _seek, _seekGlow, _seekWord;

    private void Seeks()
    {
        AddChild(_seek = new Control { MouseFilter = MouseFilterEnum.Ignore });
        _seek.Draw += () => Seek(_seek, SearchBack, SearchBackLast);
        AddChild(_seekGlow = new Control { Material = Sum, MouseFilter = MouseFilterEnum.Ignore });
        _seekGlow.Draw += () => Seek(_seekGlow, SearchGlow, SearchGlowLast);
        AddChild(_seekWord = new Control { MouseFilter = MouseFilterEnum.Ignore });
        _seekWord.Draw += () =>
        {
            if (_stage?.Search is not { } search) return;
            var (origin, zoom) = Slides(search);
            _seekWord.DrawSetTransform(origin + _window.Place(SearchWord).Position * zoom, 0, Vector2.One * zoom);
            _text.Draw(_seekWord, search.Text, Vector2.Zero, Amber with { A = search.Alpha });
            _seekWord.DrawSetTransform(origin, 0, Vector2.One * zoom);
            for (int i = 0; i < SearchDots; i++)
            {
                int look = search.At(i) switch { SearchWindow.Dot.Bright => 341, SearchWindow.Dot.Trail => 342, _ => 340 };
                _window.Draw(_seekWord, look, new Rect2(_window.Place(SearchDot + i).Position, _window.Laid(look).Size), new Color(1, 1, 1, search.Alpha));
            }
        };
    }

    private (Vector2 Origin, float Zoom) Slides(SearchWindow search)
    {
        var (_, zoom, left) = Screen();
        return (new Vector2(left + search.Aside * zoom, 0), zoom);
    }

    private void Seek(Control on, int first, int last)
    {
        if (_stage?.Search is not { } search) return;
        var (origin, zoom) = Slides(search);
        on.DrawSetTransform(origin, 0, Vector2.One * zoom);
        for (int id = first; id <= last; id++) _window.Draw(on, id, _window.Laid(id), new Color(1, 1, 1, search.Alpha));
    }
}
