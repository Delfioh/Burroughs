using System;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Le curve delle schermate (<see cref="Burroughs.Events.Beats"/>) hanno un valore per passo, e i passi sono trenta al secondo. Con "Smooth Animation" si legge anche ciò che sta fra uno e il prossimo;
/// senza, esce il valore del passo, come nel gioco. Chi decide qualcosa, e non solo come si vede, continua a contare i passi interi.
/// </summary>
public static class Fluent
{
    /// <param name="leap">Oltre questa differenza la curva ricomincia da capo: non si passa in mezzo.</param>
    private static float Mix(float now, float next, double step, float leap) => Math.Abs(next - now) > leap ? now : Mathf.Lerp(now, next, (float)(step - Math.Floor(step)));

    private static int Under(double step) => (int)Math.Floor(step);

    public static float Of(Func<int, float> curve, double step, float leap = float.MaxValue) =>
        Options.Fluid ? Mix(curve(Under(step)), curve(Under(step) + 1), step, leap) : curve((int)step);

    public static float Of(Func<int, int> curve, double step, float leap = float.MaxValue) =>
        Options.Fluid ? Mix(curve(Under(step)), curve(Under(step) + 1), step, leap) : curve((int)step);

    /// <summary>Il passo per una formula che è già una retta: intero, o con la sua parte.</summary>
    public static float Step(double step) => Options.Fluid ? (float)step : Under(step);

    public static (float, float, float) Of(Func<int, (float, float, float)> curve, double step, float leap = float.MaxValue)
    {
        var (now, next) = (curve(Under(step)), curve(Under(step) + 1));
        if (!Options.Fluid || Math.Abs(next.Item1 - now.Item1) > leap) return now;
        return (Mix(now.Item1, next.Item1, step, float.MaxValue), Mix(now.Item2, next.Item2, step, float.MaxValue), Mix(now.Item3, next.Item3, step, float.MaxValue));
    }

    /// <param name="leap">Se una delle due salta oltre, si aspetta: sparire e ricominciare non hanno una via di mezzo.</param>
    public static (float, float) Of(Func<int, (float, float)> curve, double step, float leap = float.MaxValue)
    {
        if (!Options.Fluid) return curve((int)step);
        var (now, next) = (curve(Under(step)), curve(Under(step) + 1));
        if (Math.Abs(next.Item1 - now.Item1) > leap || Math.Abs(next.Item2 - now.Item2) > leap) return now;
        return (Mix(now.Item1, next.Item1, step, float.MaxValue), Mix(now.Item2, next.Item2, step, float.MaxValue));
    }
}
