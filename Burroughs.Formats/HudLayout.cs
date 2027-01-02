using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// A piece of the lower screen (320x240) placed on the upper one.
/// </summary>
/// <param name="Across">Which side it is anchored to: 0 left or top, 0.5 center, 1 right or bottom.</param>
/// <param name="MoveX">How far to move it afterwards, in pixels of the upper screen.</param>
public sealed record HudPiece(int X, int Y, int Width, int Height, float Across, float Down, float MoveX, float MoveY, float Scale, string[] Words)
{
    /// <summary>Only what is under the menus (the party), or only the menus.</summary>
    public bool Under => Words.Contains("under");
    public bool Over => Words.Contains("over");
    public bool Fit => Words.Contains("fit");
}

/// <summary>
/// The single-screen layout, read from config/hud_layouts.txt. Only the rows with a piece are used here; the rest is about separating the original game's own
/// drawings.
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
