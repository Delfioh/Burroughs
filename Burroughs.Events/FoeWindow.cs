using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Events;

/// <summary>
/// The battle's "Analyze" window: where each enemy's small figure goes (0x00198FCC). The places are clips of tex/battlelow: five per row if they are odd in number, four if even.
/// </summary>
public static class FoeWindow
{
    private const int Odd = 0, Even = 1;
    // A single row sits in the middle; with two, the back one is on top.
    private static readonly int[] Middle = { 417, 422 }, Behind = { 330, 357 }, Ahead = { 315, 345 };
    public const int StripMiddle = 416, StripBehind = 415, StripAhead = 414;

    /// <param name="Who">Which enemy, in the order given.</param>
    /// <param name="Spot">The clip that serves as its place.</param>
    /// <param name="Strip">Where the strip goes, if it is a horde; its five faces start from <paramref name="Faces"/>.</param>
    public readonly record struct Place(int Who, int Spot, int Strip, int Faces);

    /// <param name="foes">Where they are on the field: right and left, and how near they are.</param>
    public static Place[] Places(IReadOnlyList<(float X, float Z)> foes)
    {
        // The farthest first, then from the left (0x001D1C34): whole numbers are compared.
        var line = Enumerable.Range(0, foes.Count).OrderBy(i => (int)foes[i].Z).ThenBy(i => (int)foes[i].X).ToArray();
        // The second row begins with the first one that is nearer than the one before it, and takes all the others too.
        int far = Enumerable.Range(1, Math.Max(0, line.Length - 1)).FirstOrDefault(i => foes[line[i - 1]].Z < foes[line[i]].Z, line.Length);
        bool one = far == line.Length;
        return line.Select((who, i) =>
        {
            var (row, many, at, strip) = one ? (Middle, line.Length, i, StripMiddle) : i < far ? (Behind, far, i, StripBehind) : (Ahead, line.Length - far, i - far, StripAhead);
            return new Place(who, many % 2 == 1 ? row[Odd] + at + (5 - many) / 2 : row[Even] + at + (4 - many) / 2, strip, row[Odd]);
        }).ToArray();
    }

    /// <summary>The five faces of a horde: its drawings in turn, in file order. Measured in the original on a horde of two (153, 135, 153, 135, 153): I did not find what writes them.</summary>
    public static int[] Faces(IEnumerable<int> arts) => arts.Distinct().ToArray() is { Length: > 0 } some ? Enumerable.Range(0, 5).Select(i => some[i % some.Length]).ToArray() : Array.Empty<int>();
}
