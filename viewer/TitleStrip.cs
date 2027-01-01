using System;
using Burroughs.Events;
using Godot;

namespace Burroughs.Viewer;

/// <summary>Il disegno di <see cref="TitleBar"/>: gruppo 14 di messagewindow, ritagli 263-267 (0x0032AA84). Tinte piatte, quindi niente immagini.</summary>
public static class TitleStrip
{
    private const float Solid = 150, End = 282, High = 22, Line = 19, Thick = 2;
    private static readonly Vector2 Words = new(18, 4);
    private static readonly Color Orange = new(0xF49800FF);

    public static void Draw(CanvasItem on, GameText font, string name, TitleBar bar, float left = 0)
    {
        if (bar.Shown) Draw(on, font, name, left + bar.Offset, bar.Light);
    }

    /// <param name="apart">I pixel in più fra una lettera e l'altra: uno nel nome del luogo (0x0021EE14) e in quello di dove si è cercato (0x002CA048).</param>
    public static void Draw(CanvasItem on, GameText font, string name, float x, float light, float apart = 0)
    {
        Strip(on, x, 0, High, Colors.Black with { A = light });
        Strip(on, x, Line, Thick, Orange with { A = light });
        font.Draw(on, name, new Vector2(x, 0) + Words, Colors.White with { A = light }, null, apart);
    }

    private static void Strip(CanvasItem on, float x, float y, float high, Color color)
    {
        on.DrawRect(new Rect2(x, y, Solid, high), color);
        var clear = color with { A = 0 };
        on.DrawPolygon(new[] { new Vector2(x + Solid, y), new Vector2(x + End, y), new Vector2(x + End, y + high), new Vector2(x + Solid, y + high) }, new[] { color, clear, clear, color });
    }
}
