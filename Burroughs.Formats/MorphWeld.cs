using System;
using System.Collections.Generic;

namespace Burroughs.Formats;

/// <summary>
/// Keeps together, halfway between two poses, the pieces that touch in one of them. A body can be cut across several layers, and each piece looks for its own way
/// (<see cref="Morph"/>): where one ends and the next begins they moved by a point or two more or less, and a line opened from side to side. Here the nodes on a shared
/// edge move alike: as the neighbor does if that one is not bent, otherwise halfway between the two. Ours, like the midways.
/// </summary>
internal static class MorphWeld
{
    /// <summary>Two edges this close, in points, are the same edge.</summary>
    private const float Close = 0.6f;
    /// <summary>Some figures are cut with a point or two in common: that is a shared edge too.</summary>
    private const float Common = 2.1f;
    /// <summary>How many rows of nodes share the correction of the edge, less and less going inwards.</summary>
    private const int Inwards = 3;
    private const int Rounds = 3;

    /// <param name="pose">The pieces of a pose.</param>
    /// <param name="grids">How each bends towards the other pose; null if it does not.</param>
    /// <param name="moves">For those that do not bend, how far the point at these fractions of the piece goes.</param>
    public static void Join(NkdwPart[] pose, MorphGrid?[] grids, Func<int, float, float, (float X, float Y)> moves)
    {
        static bool Edge(float ends, float begins) => ends - begins is > -Close and < Common;
        var seams = new List<(int One, int Other, bool Flat, bool Last)>();
        for (int i = 0; i < pose.Length; i++)
            for (int k = 0; grids[i] != null && k < pose.Length; k++)
            {
                var (p, q) = (pose[i], pose[k]);
                if (i == k || p.Shadow || q.Shadow || p.Width <= 0 || p.Height <= 0 || q.Width <= 0 || q.Height <= 0) continue;
                if (MathF.Min(p.X + p.Width, q.X + q.Width) - MathF.Max(p.X, q.X) >= 1)
                {
                    if (Edge(p.Y + p.Height, q.Y)) seams.Add((i, k, true, true));
                    if (Edge(q.Y + q.Height, p.Y)) seams.Add((i, k, true, false));
                }
                if (MathF.Min(p.Y + p.Height, q.Y + q.Height) - MathF.Max(p.Y, q.Y) >= 1)
                {
                    if (Edge(p.X + p.Width, q.X)) seams.Add((i, k, false, true));
                    if (Edge(q.X + q.Width, p.X)) seams.Add((i, k, false, false));
                }
            }
        if (seams.Count == 0) return;

        (float X, float Y) At(int i, float a, float b) => grids[i] is { } g ? g.At(a, b) : moves(i, a, b);
        for (int round = 0; round < Rounds; round++)
        {
            var fixes = new Dictionary<(int Piece, bool Flat, bool Last, int Node), (float X, float Y, int Many)>();
            foreach (var (i, k, flat, last) in seams)
            {
                var (p, q, g) = (pose[i], pose[k], grids[i]!);
                int nodes = flat ? g.Across : g.Down;
                var (at, wide, from, span) = flat ? (p.X, p.Width, q.X, q.Width) : (p.Y, p.Height, q.Y, q.Height);
                float cell = wide / (nodes - 1);
                for (int n = 0; n < nodes; n++)
                {
                    float place = at + n * cell;
                    if (place < from - cell || place > from + span + cell) continue;
                    float along = Math.Clamp((place - from) / span, 0, 1), own = Math.Clamp((from + along * span - at) / wide, 0, 1);
                    var mine = flat ? At(i, own, last ? 1 : 0) : At(i, last ? 1 : 0, own);
                    var (x, y) = flat ? At(k, along, last ? 0 : 1) : At(k, last ? 0 : 1, along);
                    float share = grids[k] == null ? 1 : 0.5f;
                    var was = fixes.GetValueOrDefault((i, flat, last, n));
                    fixes[(i, flat, last, n)] = (was.X + (x - mine.X) * share, was.Y + (y - mine.Y) * share, was.Many + 1);
                }
            }
            foreach (var ((i, flat, last, n), (x, y, many)) in fixes)
            {
                var g = grids[i]!;
                int deep = flat ? g.Down : g.Across;
                for (int m = 0; m < Math.Min(Inwards, deep - 1); m++)
                {
                    int row = last ? deep - 1 - m : m, node = flat ? row * g.Across + n : n * g.Across + row;
                    float much = (1 - m / (float)Inwards) / many;
                    g.X[node] += x * much;
                    g.Y[node] += y * much;
                }
            }
        }
    }
}
