using Burroughs.Formats;
using System;
using System.Collections.Generic;
using System.IO;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Quanti fotogrammi al secondo si disegnano. Il gioco conta trenta passi al secondo, e quelli non cambiano mai: velocità, attese e dadi sono i suoi. A 60, o a quanti ne fa lo schermo,
/// fra un passo e l'altro si disegna ciò che sta a metà strada; a 30 si vede quello che si vedeva sul 3DS. Si sceglie dal titolo e vale per tutte le partite.
///   -- --fotogrammi-al-secondo=30   per una volta sola: 30, 60, o 0 per quanti ne fa lo schermo
/// </summary>
public static class Pace
{
    private static readonly int[] Choices = { 60, 30, 0 };
    private static int _frames = 60;
    private static string Kept => Path.Combine(OS.GetUserDataDir(), "fotogrammi.txt");
    public static string Name => _frames == 0 ? "Frame Rate: Max" : $"Frame Rate: {_frames}";

    /// <summary>--fluido=1 wants the midways even when nobody is watching; 0 is the same as not writing it.</summary>
    private static readonly bool Asked = Viewer.Argument("fluido") is not (null or "0");

    /// <summary>Chi gioca da solo, chi fotografa e chi misura vuole i passi e basta, e senza limiti.</summary>
    private static readonly bool Tried = Viewer.Blind || Engine.GetWriteMoviePath() != "" && !Asked
        || new[] { "pilota", "scimmia", "giro", "foto", "misure", "scatti", "traccia", "tasti" }.AnyArgument() && !Asked;
    /// <summary>Non c'è nessuno davanti: si vede il gioco com'era.</summary>
    internal static bool Alone => Tried;
    private static bool AnyArgument(this string[] names) => Array.Exists(names, n => Viewer.Argument(n) != null);

    /// <summary>Se fra un passo e l'altro si disegna la via di mezzo.</summary>
    public static bool Smooth => !Tried && _frames != 30;

    /// <summary>
    /// Quanto tempo contare di un fotogramma. Dopo un caricamento il primo dura quanto il caricamento: contarlo tutto farebbe saltare metà della dissolvenza che dovrebbe coprirlo, e la scena spunterebbe a
    /// scatti. Vale un passo; un rallentamento, fino a cinque.
    /// </summary>
    public static double Lived(double delta) => delta > 0.12 ? 1 / 30.0 : Math.Min(delta, 5 / 30.0);

    /// <summary>All'avvio.</summary>
    public static void Begin()
    {
        try { if (int.TryParse(Viewer.Argument("fotogrammi-al-secondo") ?? (GameFiles.Exists(Kept) ? GameFiles.ReadAllText(Kept) : ""), out int kept) && Array.IndexOf(Choices, kept) >= 0) _frames = kept; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // si resta a 60
        if (!Tried) Engine.MaxFps = _frames;
    }

    /// <summary>La prossima scelta.</summary>
    public static void Turn()
    {
        _frames = Choices[(Array.IndexOf(Choices, _frames) + 1) % Choices.Length];
        if (!Tried) Engine.MaxFps = _frames;
        try { File.WriteAllText(Kept, _frames.ToString()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { GD.PrintErr($"The frame rate choice cannot be saved: {e.Message}"); }
    }
}

/// <summary>I valori che cambiano a ogni passo, a metà strada fra quello di prima e quello di adesso.</summary>
public sealed class Between
{
    private readonly Dictionary<(object Who, string What), (float Was, float Now, int Step)> _known = new();
    private int _step;
    private double _since;

    public void Step()
    {
        (_step, _since) = (_step + 1, 0);
        if (_known.Count > 256) _known.Clear();
    }

    public void Pass(double delta) => _since += delta;
    /// <summary>Quanto è passato dall'ultimo passo, in passi.</summary>
    public void At(double share) => _since = share / 30;

    /// <param name="most">Oltre, è un salto voluto e non un movimento: si va di colpo.</param>
    public float Of(object who, string what, float now, float most)
    {
        if (!Pace.Smooth) return now;
        (float Was, float Now, int Step) one = _known.GetValueOrDefault((who, what), (now, now, _step));
        one = one.Step == _step ? one with { Now = now } : (one.Step == _step - 1 ? one.Now : now, now, _step);
        _known[(who, what)] = one;
        return Math.Abs(one.Now - one.Was) > most ? now : Mathf.Lerp(one.Was, one.Now, (float)Math.Clamp(_since * 30, 0, 1));
    }
}
