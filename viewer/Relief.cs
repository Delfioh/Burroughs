using System.Collections.Generic;
using Burroughs.Field;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// A quanti punti si disegna il mondo in 3D; scritte, menu e nemici restano a quelli dello schermo. In automatico decide <see cref="Sharpness"/>, e ogni scena ha il suo.
/// </summary>
public static class Relief
{
    private const double Hitch = 0.1;
    private static double Aim => Engine.MaxFps == 30 ? 1 / 30.0 : 1 / 60.0;
    private const int Sample = 30, Settles = 8;

    private static readonly Dictionary<string, Sharpness> Known = new();
    private static string _where = "";
    private static int _count;
    private static double _sum;
    private static int _brief;
    private static bool _swift;

    /// <summary>Quanto si disegna adesso, da 0 a 1.</summary>
    public static float Now { get; private set; } = 1;

    /// <param name="where">La scena, e se dentro si combatte.</param>
    /// <param name="fixedAt">La misura scelta, o zero per l'automatico.</param>
    public static void Pass(Viewport view, string where, double delta, float fixedAt)
    {
        if (Watch.Cramped) { Set(view, 1); return; }
        Set(view, Now); // la levigatura può cambiare anche da sola
        if (fixedAt > 0) { Known.Clear(); _where = ""; Set(view, fixedAt); return; }
        if (!Known.TryGetValue(where, out var plan)) Known[where] = plan = new Sharpness(Options.Sized(where) ?? Now);
        if (where != _where) { (_where, _count, _sum) = (where, -Settles, 0); Set(view, plan.Size); return; }
        if (delta > Hitch || ++_count <= 0) return; // un caricamento non dice niente della scheda video
        _sum += delta;
        if (delta < Aim * 0.8) _brief++;
        if (_count < Sample) return;
        // Che lo schermo vada più svelto lo si crede solo se lo si è visto: c'è chi dice 120 e poi non passa i 60, e lì non si risalirebbe mai.
        _swift = _brief > Sample / 2;
        _brief = 0;
        float was = plan.Size;
        Set(view, plan.Next(_sum / _count, Aim, _swift));
        if (plan.Size != was) Options.Keep(where, plan.Size);
        (_count, _sum) = (-Settles, 0);
    }

    /// <summary>
    /// Su Android e sul web, con meno punti e i bordi levigati insieme, Godot 4.7 crea un framebuffer nuovo a ogni fotogramma e non lo libera mai (<c>_check_render_buffers</c>
    /// guarda <c>msaa3d.color</c>, che lì resta zero; corretto nel ramo principale). Dopo qualche minuto la scheda video non ne dà più, e il mondo finisce piccolo in un angolo.
    /// </summary>
    private static readonly bool Leaks = OS.HasFeature("android") || OS.HasFeature("web");

    /// <summary>
    /// Qui i bordi levigati non si possono avere nemmeno a punti interi. Una figura segnata nello stencil (il sogno, <see cref="Crowd.Shield"/>) obbliga Godot a disegnare la profondità a parte, cosa
    /// che sulle schede Adreno di suo evita; con la levigatura accesa la scheda spezza il fotogramma in due e fra un pezzo e l'altro ricarica la profondità di un fotogramma vecchio, quello
    /// dell'ultimo cambio di misura: ciò che allora stava davanti resta nero (0.1.20, 01/01). Dedotto dal sorgente e dalla foto, non riprodotto: sul computer non succede.
    /// </summary>
    public static bool Marked { private get; set; }

    /// <summary>Con meno punti si rinuncia anche a metà della levigatura dei bordi, o a tutta dove costerebbe la memoria.</summary>
    private static void Set(Viewport view, float to)
    {
        var edges = Leaks && (to < 1 || Marked) ? Viewport.Msaa.Disabled : to < 1 ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Msaa4X;
        if (edges != view.Msaa3D) view.Msaa3D = edges;
        if (to != Now) view.Scaling3DScale = Now = to;
    }
}
