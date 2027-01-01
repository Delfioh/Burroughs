using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>Un pezzo dello schermo inferiore (320x240) messo su quello superiore.</summary>
/// <param name="Across">A quale lato si aggancia: 0 sinistra o alto, 0,5 centro, 1 destra o basso.</param>
/// <param name="MoveX">Di quanto spostarlo dopo, in pixel dello schermo superiore.</param>
public sealed record HudPiece(int X, int Y, int Width, int Height, float Across, float Down, float MoveX, float MoveY, float Scale, string[] Words)
{
    /// <summary>Solo ciò che sta sotto i menu (la squadra), o solo i menu.</summary>
    public bool Under => Words.Contains("under");
    public bool Over => Words.Contains("over");
    public bool Fit => Words.Contains("fit");
}

/// <summary>
/// La disposizione a schermo singolo: legge lo stesso config/hud_layouts.txt del porting, così una correzione vale per
/// tutti e due. Qui servono solo le righe con un pezzo; il resto riguarda come il porting separa i disegni del gioco.
/// </summary>
public static class HudLayout
{
    public static Dictionary<string, List<HudPiece>> Parse(TextReader text)
    {
        var kinds = new Dictionary<string, List<HudPiece>>();
        while (text.ReadLine() is { } line)
        {
            int comment = line.IndexOf('#');
            var w = (comment < 0 ? line : line[..comment]).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length < 10) continue;
            var n = new float[9];
            if (!Enumerable.Range(0, 9).All(i => float.TryParse(w[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i]))) continue;
            if (!kinds.TryGetValue(w[0], out var pieces)) kinds[w[0]] = pieces = new List<HudPiece>();
            pieces.Add(new HudPiece((int)n[0], (int)n[1], (int)n[2], (int)n[3], n[4], n[5], n[6], n[7], n[8], w[10..]));
        }
        return kinds;
    }
}
