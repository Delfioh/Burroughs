using System;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// The scroll bar of a list with its two arrows, the same seven clips in a row on every sheet: the arrows, the arrows lit, the bed, the handle, the handle lit. They light up under the finger only. Touching the bed
/// anywhere takes the list there, and it follows the finger (0x0026ADCC); the arrows move it by one with a tap and, held, by one at every step (<see cref="Burroughs.Events.Tapping.Beats"/>). Seen in Pocky too, in
/// battle, in the menu and in a shop. Ours: how much wider than the drawing they are to the touch.
/// </summary>
public static class Rail
{
    /// <param name="up">The <see cref="Taps"/> number of the upper arrow; the lower one and the bar have the next two.</param>
    public static void Draw(CanvasItem on, Taps taps, Transform2D to, SpriteSheet cells, int first, int many, int shown, int top, int up, bool live = true)
    {
        int held = live && taps.Touched is { } kind ? kind - up : -1;
        cells.Draw(on, first + 4, cells.Laid(first + 4));
        var track = cells.Laid(first + 5);
        float part = track.Size.Y * Math.Min(shown, many) / Math.Max(many, 1);
        cells.Draw(on, first + (held == 2 ? 6 : 5), new Rect2(track.Position + new Vector2(0, (track.Size.Y - part) * top / Math.Max(many - shown, 1)), track.Size.X, part));
        for (int i = 0; i < 2; i++) cells.Draw(on, first + i + (held == i ? 2 : 0), cells.Laid(first + i + (held == i ? 2 : 0)));
        if (!live) return;
        taps.Put(to, track.GrowIndividual(5, 0, 5, 0), up + 2, Taps.Follows);
        for (int i = 0; i < 2; i++) taps.Put(to, cells.Laid(first + i).Grow(4), up + i);
    }
}
