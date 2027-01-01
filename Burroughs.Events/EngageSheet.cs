using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Events;

/// <summary>
/// Com'è fatta la schermata del Guanto da toccare, un passo per volta (0x002ED5D0): quali ritagli di tex/event, dove e quanto si vedono. Le misure sono quelle
/// dello schermo basso, 320 per 240.
/// </summary>
public static class EngageSheet
{
    /// <summary>Sotto a tutto, la luce che si somma; poi i fondi; la luce sull'icona; e ciò che le sta davanti.</summary>
    public enum Layer { Glow, Ground, Light, Front }

    /// <param name="Part">Il ritaglio, per numero.</param>
    /// <param name="Right">Di quanto è spostato a destra.</param>
    /// <param name="Down">Di quanto è spostato in basso.</param>
    /// <param name="High">Quanto è alto, se non quanto vuole lui.</param>
    /// <param name="At">Il ritaglio di cui prende il posto, se non è il suo.</param>
    public readonly record struct Piece(Layer Layer, int Part, float Alpha = 1, int Right = 0, int Down = 0, int? High = null, int? At = null);

    /// <summary>Il posto della scritta che dice di toccare.</summary>
    public const int Prompt = 25;
    private const int Shell = 17, Halo = 18, Hand = 19, Name = 20, Dot = 31, FirstDot = 41, MiddleDot = 42, Rim = 46, Panel = 47, Done = 48, Flash = 49;
    private const int Slides = 320, Short = 8;
    private static readonly int[] Corners = { 5, 6, 7, 8 }, Band = { 11, 12 }, Outer = { 13, 16 }, Inner = { 14, 15 }, Foot = { 23, 24 }, Strip = { 28, 29, 30 };
    /// <summary>Le tinte degli otto punti che girano (0x0043DC2C), e di quanto trema l'icona (0x0043DC48).</summary>
    private static readonly int[] Tints = { 1, 2, 0, 0, 1, 2, 0, 0 }, Shakes = { 0, -1, -1, -2, -2, -3, -3, -3, -2, -2, -2, -1, -1, 0, -1 };

    /// <summary>Quanto si vede la scritta che dice di toccare: resta finché "Engaging" non le passa sopra.</summary>
    public static float Prompted(StageEngage glove) => (glove.Phase, glove.Opening) switch { (0, 4) => Rise(1, glove.Step), (1 or 2, _) => 1, _ => 0 };

    /// <param name="high">Quanto è alto un ritaglio.</param>
    public static List<Piece> At(StageEngage glove, Func<int, int> high)
    {
        var all = new List<Piece>();
        void Put(Layer layer, IEnumerable<int> parts, float alpha = 1, int right = 0) => all.AddRange(parts.Select(p => new Piece(layer, p, alpha, right)));
        // Cresce, o si chiude, intorno al suo mezzo.
        void Grow(Layer layer, IEnumerable<int> parts, int step) { foreach (int p in parts) { int now = (int)Rise(high(p), step); all.Add(new(layer, p, 1, 0, (high(p) - now) / 2, now)); } }
        int step = glove.Step;
        if (glove.Phase > 0) Put(Layer.Glow, Corners, Wave(40, 80, 60, glove.Age % 60));
        switch (glove.Phase)
        {
            case 0:
                if (glove.Opening == 1) Grow(Layer.Ground, Band, step);
                if (glove.Opening > 1) { Put(Layer.Ground, Band); Put(Layer.Ground, Outer, glove.Opening == 2 ? Rise(1, step) : 1); }
                if (glove.Opening > 2) Put(Layer.Ground, Inner, glove.Opening == 3 ? Rise(1, step) : 1);
                if (glove.Opening < 4) break;
                Put(Layer.Glow, Corners, 0.4f * Rise(1, step));
                Put(Layer.Ground, new[] { Shell }, Rise(1, step));
                Put(Layer.Front, new[] { Hand, Name }, Rise(1, step));
                Grow(Layer.Ground, Foot, step);
                break;
            case 1:
                int shake = Shakes[step % Shakes.Length], beat = step % 60;
                Icon(1, shake);
                all.Add(new(Layer.Light, Halo, beat < 20 ? 0.8f * beat / 20 : 0.8f * (1 - (beat - 20) / 40f), shake));
                Put(Layer.Ground, Foot);
                break;
            case 2:
                Icon(1);
                Put(Layer.Ground, Foot);
                Put(Layer.Front, Strip, right: (int)(Slides * (1 - Ease(step))));
                break;
            case 3:
                Icon(1);
                Put(Layer.Ground, Strip);
                for (int i = 0; i < Short; i++) all.Add(new(Layer.Front, Dot + Tints[(step / 5 % 4 + i) % Short], At: FirstDot - i));
                all.Add(new(Layer.Front, Dot, At: MiddleDot));
                break;
            case 4:
                float left = 1 - Rise(1, step), comes = Rise(1, step);
                Icon(left);
                Put(Layer.Ground, Strip, left);
                for (int i = 0; i <= Short; i++) all.Add(new(Layer.Front, Dot, left, At: i == Short ? MiddleDot : FirstDot - i));
                int open = (int)Rise(high(Panel), step), aside = (high(Panel) - open) / 2;
                all.Add(new(Layer.Front, Rim, comes, 0, aside, high(Rim) - high(Panel) + open));
                all.Add(new(Layer.Front, Panel, comes, 0, aside, open));
                break;
            default:
                Put(Layer.Ground, new[] { Rim, Panel });
                Put(Layer.Ground, new[] { Done }, right: glove.Phase > 5 ? 0 : (int)(Slides * (1 - Ease(step))));
                if (glove.Phase == 5) Put(Layer.Light, new[] { Flash }, Wave(0, 100, 12, Math.Max(0, step - Short) % 12));
                break;
        }
        return all;

        void Icon(float alpha, int shake = 0)
        {
            Put(Layer.Ground, Band, alpha);
            Put(Layer.Ground, new[] { Shell }, alpha, shake);
            Put(Layer.Ground, Outer.Concat(Inner), alpha);
            Put(Layer.Front, new[] { Hand }, alpha, shake);
            Put(Layer.Front, new[] { Name }, alpha);
        }
    }

    private static float Rise(float to, int step) => to * Math.Clamp(step / (float)Short, 0, 1); // 0x0026E97C
    private static float Ease(int step) => MathF.Sin(MathF.PI / 2 * Math.Clamp(step / (float)Short, 0, 1)); // 0x0024807C
    /// <summary>Su e giù fra due percentuali (0x0026E910).</summary>
    private static float Wave(int low, int high, int period, int step) => (high - Math.Abs((step - period / 2) * (high - low) / (period / 2))) / 100f;
}
