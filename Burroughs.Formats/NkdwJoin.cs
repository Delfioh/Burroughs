using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// Puts back together the drawings that the game keeps cut into tiles. Large bodies are stored as two or four rectangles side by side, with the same layer number. Drawn as
/// they are they match, but our midways (<see cref="Morph"/>) bent each tile by itself and the filter rounded every cut, so heads and bodies came apart at the seams. Here
/// tiles that touch become one piece, and every piece gets an empty margin in the picture, so that the filter never reads its neighbors. A still pose looks the same as before.
/// </summary>
public static class NkdwJoin
{
    private const int Margin = 2;

    /// <summary>A tile inside a joined piece, in points of the picture.</summary>
    internal readonly record struct Tile(int U, int V, int W, int H, int X, int Y);
    internal sealed class Region { internal Tile[] Tiles; public int W, H, X, Y; }

    /// <summary>Where each piece went, to lay out a larger version of the same picture in the same way.</summary>
    public sealed class Layout
    {
        internal List<Region> Regions; internal int Width, Height, From;

        /// <param name="rgba">The same picture, so many times larger.</param>
        /// <returns>The picture to cut from, as many times larger than the one of <see cref="Join"/>.</returns>
        public byte[] Enlarged(byte[] rgba, int times)
        {
            var (wide, high, row, rows) = (Width * times, Height * times, From * times, rgba.Length / 4 / (From * times));
            var to = new byte[wide * high * 4];
            foreach (var r in Regions)
                foreach (var t in r.Tiles)
                    for (int j = 0; j < t.H * times; j++)
                    {
                        int v = t.V * times + j, left = Math.Max(0, t.U * times), right = Math.Min(row, (t.U + t.W) * times);
                        if (v < 0 || v >= rows || right <= left) continue;
                        rgba.AsSpan((v * row + left) * 4, (right - left) * 4).CopyTo(to.AsSpan((((r.Y + t.Y) * times + j) * wide + (r.X + t.X) * times + left - t.U * times) * 4));
                    }
            return to;
        }
    }

    /// <returns>The same figure with whole pieces, and the picture that they are cut from.</returns>
    public static (NkdwFile File, byte[] Rgba, int Width, int Height) Join(NkdwFile file, byte[] rgba, int width, int height) => Join(file, rgba, width, height, out _);

    public static (NkdwFile File, byte[] Rgba, int Width, int Height) Join(NkdwFile file, byte[] rgba, int width, int height, out Layout layout)
    {
        var regions = new List<Region>();
        var made = new List<(NkdwPart Part, Region Of, int U, int V)[]>();
        foreach (var pose in file.Poses)
        {
            var list = new List<(NkdwPart, Region, int, int)>();
            foreach (var group in Groups(pose))
            {
                var tiles = Lay(pose, group);
                if (tiles == null) // it cannot be joined: each tile by itself
                {
                    foreach (int i in group)
                    {
                        var p = pose[i];
                        int u = (int)MathF.Floor(MathF.Min(p.U, p.U + p.SourceWidth)), v = (int)MathF.Floor(MathF.Min(p.V, p.V + p.SourceHeight));
                        int w = (int)MathF.Ceiling(MathF.Max(p.U, p.U + p.SourceWidth)) - u, h = (int)MathF.Ceiling(MathF.Max(p.V, p.V + p.SourceHeight)) - v;
                        list.Add((p, Known(regions, new[] { new Tile(u, v, Math.Max(w, 1), Math.Max(h, 1), 0, 0) }), u, v));
                    }
                    continue;
                }
                float left = group.Min(i => pose[i].X), top = group.Min(i => pose[i].Y), right = group.Max(i => pose[i].X + pose[i].Width), bottom = group.Max(i => pose[i].Y + pose[i].Height);
                var whole = Known(regions, tiles);
                list.Add((pose[group[0]] with { X = left, Y = top, Width = right - left, Height = bottom - top, U = 0, V = 0, SourceWidth = whole.W, SourceHeight = whole.H }, whole, 0, 0));
            }
            made.Add(list.ToArray());
        }

        // Shelves, from the tallest: these are a few dozen pieces.
        double area = regions.Sum(r => (r.W + Margin) * (double)(r.H + Margin)) * 1.1;
        int wide = 64, x = Margin, y = Margin, shelf = 0;
        while (wide < 2048 && (wide * (double)wide < area || regions.Any(r => r.W + 2 * Margin > wide))) wide *= 2;
        foreach (var r in regions.OrderByDescending(r => r.H).ThenByDescending(r => r.W))
        {
            if (x + r.W + Margin > wide) (x, y, shelf) = (Margin, y + shelf + Margin, 0);
            (r.X, r.Y, x, shelf) = (x, y, x + r.W + Margin, Math.Max(shelf, r.H));
        }
        int high = (y + shelf + Margin + 3) / 4 * 4;
        var to = new byte[wide * high * 4];
        foreach (var r in regions)
            foreach (var t in r.Tiles)
                for (int j = 0; j < t.H; j++)
                    for (int i = 0; i < t.W; i++)
                    {
                        int u = t.U + i, v = t.V + j;
                        if (u < 0 || v < 0 || u >= width || v >= height) continue;
                        int from = (v * width + u) * 4, at = ((r.Y + t.Y + j) * wide + r.X + t.X + i) * 4;
                        if (rgba[from + 3] >= to[at + 3]) rgba.AsSpan(from, 4).CopyTo(to.AsSpan(at, 4));
                    }
        var poses = made.Select(pose => pose.Select(m => m.Part with { U = m.Part.U - m.U + m.Of.X, V = m.Part.V - m.V + m.Of.Y, Texture = 0 }).ToArray()).ToArray();
        layout = new Layout { Regions = regions, Width = wide, Height = high, From = width };
        return (file.With(poses), to, wide, high);
    }

    /// <summary>The same tiles in the same places are one region: a tile may sit a point off, where the pose squeezes the figure.</summary>
    private static Region Known(List<Region> all, Tile[] tiles)
    {
        foreach (var r in all)
        {
            if (r.Tiles.Length != tiles.Length) continue;
            bool same = true;
            for (int i = 0; i < tiles.Length && same; i++)
                same = (r.Tiles[i].U, r.Tiles[i].V, r.Tiles[i].W, r.Tiles[i].H) == (tiles[i].U, tiles[i].V, tiles[i].W, tiles[i].H) && Math.Abs(r.Tiles[i].X - tiles[i].X) + Math.Abs(r.Tiles[i].Y - tiles[i].Y) <= 0;
            if (same) return r;
        }
        var made = new Region { Tiles = tiles, W = tiles.Max(t => t.X + t.W), H = tiles.Max(t => t.Y + t.H) };
        all.Add(made);
        return made;
    }

    /// <summary>The pieces of a pose that touch, in the order in which they are drawn. Only neighbors in that order are joined, or something in between would change place.</summary>
    private static List<int[]> Groups(NkdwPart[] pose)
    {
        var (groups, run) = (new List<int[]>(), new List<int>());
        void Close()
        {
            // inside a run of the same layer, those that touch directly or through others
            while (run.Count > 0)
            {
                var one = new List<int> { run[0] };
                run.RemoveAt(0);
                for (int i = 0; i < one.Count; i++)
                    for (int k = run.Count - 1; k >= 0; k--)
                        if (Touch(pose[one[i]], pose[run[k]]) != default) { one.Add(run[k]); run.RemoveAt(k); }
                one.Sort();
                groups.Add(one.ToArray());
            }
        }
        for (int i = 0; i < pose.Length; i++)
        {
            if (run.Count > 0 && !(pose[i].Layer == pose[run[0]].Layer && pose[i].Alpha == pose[run[0]].Alpha && !pose[i].Shadow && !pose[run[0]].Shadow && pose[i].Texture == pose[run[0]].Texture)) Close();
            run.Add(i);
        }
        Close();
        return groups;
    }

    /// <summary>On which side the second starts where the first ends: (1, 0) right, (-1, 0) left, and so on; (0, 0) if they do not touch.</summary>
    private static (int X, int Y) Touch(NkdwPart p, NkdwPart q)
    {
        static float Shared(float a, float b, float c, float d) => (MathF.Min(a + b, c + d) - MathF.Max(a, c)) / MathF.Max(1, MathF.Min(b, d));
        const float Close = 0.6f, Enough = 0.5f;
        bool beside = Shared(p.Y, p.Height, q.Y, q.Height) >= Enough, above = Shared(p.X, p.Width, q.X, q.Width) >= Enough;
        if (beside && MathF.Abs(p.X + p.Width - q.X) < Close) return (1, 0);
        if (beside && MathF.Abs(q.X + q.Width - p.X) < Close) return (-1, 0);
        if (above && MathF.Abs(p.Y + p.Height - q.Y) < Close) return (0, 1);
        if (above && MathF.Abs(q.Y + q.Height - p.Y) < Close) return (0, -1);
        return default;
    }

    /// <summary>Where each tile goes in the whole piece; null if they are mirrored, or stretched each in its own way.</summary>
    private static Tile[] Lay(NkdwPart[] pose, int[] group)
    {
        if (group.Length == 1) return null;
        foreach (int i in group)
        {
            var p = pose[i];
            if (p.SourceWidth < 1 || p.SourceHeight < 1 || p.Width <= 0 || p.Height <= 0 || p.U != MathF.Floor(p.U) || p.V != MathF.Floor(p.V) || p.SourceWidth != MathF.Floor(p.SourceWidth) || p.SourceHeight != MathF.Floor(p.SourceHeight)) return null;
        }
        var first = pose[group[0]];
        var (sx, sy) = (first.Width / first.SourceWidth, first.Height / first.SourceHeight);
        bool even = true;
        foreach (int i in group)
        {
            float off = MathF.Max(MathF.Abs(pose[i].Width / sx - pose[i].SourceWidth), MathF.Abs(pose[i].Height / sy - pose[i].SourceHeight));
            if (off > 3) return null;
            even &= off < 0.6f;
        }
        var (at, done) = (new Dictionary<int, (int X, int Y)> { [group[0]] = (0, 0) }, new Queue<int>());
        done.Enqueue(group[0]);
        while (done.TryDequeue(out int i))
            foreach (int k in group)
            {
                var (p, q, from, side) = (pose[i], pose[k], at[i], Touch(pose[i], pose[k]));
                if (at.ContainsKey(k) || side == default) continue;
                // Most are side by side in the picture too, and there the distance is exact even when the pose squeezes the figure.
                var (right, down) = ((int)(q.U - p.U), (int)(q.V - p.V));
                if (MathF.Abs(right - (q.X - p.X) / sx) + MathF.Abs(down - (q.Y - p.Y) / sy) < 4) { at[k] = (from.X + right, from.Y + down); done.Enqueue(k); continue; }
                if (!even) return null;
                at[k] = side switch
                {
                    (1, 0) => (from.X + (int)p.SourceWidth, from.Y + (int)MathF.Round((q.Y - p.Y) / sy)),
                    (-1, 0) => (from.X - (int)q.SourceWidth, from.Y + (int)MathF.Round((q.Y - p.Y) / sy)),
                    (0, 1) => (from.X + (int)MathF.Round((q.X - p.X) / sx), from.Y + (int)p.SourceHeight),
                    _ => (from.X + (int)MathF.Round((q.X - p.X) / sx), from.Y - (int)q.SourceHeight),
                };
                done.Enqueue(k);
            }
        if (at.Count < group.Length) return null;
        int left = at.Values.Min(t => t.X), top = at.Values.Min(t => t.Y);
        return group.Select(i => new Tile((int)pose[i].U, (int)pose[i].V, (int)pose[i].SourceWidth, (int)pose[i].SourceHeight, at[i].X - left, at[i].Y - top)).ToArray();
    }
}
