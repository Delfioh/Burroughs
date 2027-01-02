using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// Puts back together the drawings that the game keeps cut into tiles. Large bodies are stored as two or four rectangles side by side, with the same layer number. Drawn as
/// they are they match, but our midways (<see cref="Morph"/>) bent each tile by itself and the filter rounded every cut, so heads and bodies came apart at the seams. Here
/// tiles that touch become one piece, even when each has a transparency of its own, like the bands of a body that fades toward the ground. Every piece gets a margin in the
/// picture, so that the filter never reads its neighbors: empty, except where another piece begins right there. There it holds the first points of that piece, or a thin line
/// would show between the two. Pieces that meet along a slanted line, like a wing behind a head, overlap a little: the one below goes on for two points under the one above
/// (<see cref="Tuck"/>). A still pose looks the same as before.
/// </summary>
public static class NkdwJoin
{
    /// <summary>The points held for each piece around it. On the move a piece sticks out by a little more than a point (<see cref="NkdwPart.Reaching"/>), and the filter looks one further.</summary>
    private const int Held = 3;
    private const int Margin = 2 * Held;

    /// <summary>A tile inside a joined piece, in points of the picture.</summary>
    /// <param name="Alpha">How much of it shows, in hundredths of the most visible tile of the piece.</param>
    internal readonly record struct Tile(int U, int V, int W, int H, int X, int Y, int Alpha = 100);
    internal enum Side { Left, Right, Top, Bottom }
    /// <summary>A piece in the new picture, and the stretches of its edge where another one begins in some pose.</summary>
    internal sealed class Region { internal Tile[] Tiles; internal readonly HashSet<(Side Side, int From, int To)> Meets = new(); public int W, H, X, Y;
        /// <summary>The points added under another piece, each with the one that it takes its color from.</summary>
        internal List<(int X, int Y, int FromX, int FromY)> Tucked = new();
        /// <summary>The points of the margin that belong to the piece that begins there, and where they are in it.</summary>
        internal readonly Dictionary<(int X, int Y), (Region Of, int X, int Y)> Lent = new(); }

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
                        int at = (((r.Y + t.Y) * times + j) * wide + (r.X + t.X) * times + left - t.U * times) * 4;
                        rgba.AsSpan((v * row + left) * 4, (right - left) * 4).CopyTo(to.AsSpan(at));
                        if (t.Alpha < 100) for (int i = 0; i < right - left; i++) to[at + i * 4 + 3] = Seen(to[at + i * 4 + 3], t.Alpha);
                    }
            foreach (var r in Regions)
                foreach (var (x, y, fromX, fromY) in r.Tucked)
                {
                    int from = (((r.Y + fromY) * times + times / 2) * wide + (r.X + fromX) * times + times / 2) * 4;
                    for (int j = 0; j < times; j++)
                        for (int i = 0; i < times; i++)
                        {
                            int at = (((r.Y + y) * times + j) * wide + (r.X + x) * times + i) * 4;
                            if (to[at + 3] >= Solid || to[from + 3] < Solid) continue;
                            to.AsSpan(from, 3).CopyTo(to.AsSpan(at));
                            to[at + 3] = 255;
                        }
                }
            foreach (var r in Regions) Extend(to, wide, r, times);
            return to;
        }
    }

    private static byte Seen(byte alpha, int share) => (byte)((alpha * share + 50) / 100);

    /// <summary>Where another piece begins the margin holds its points, or repeats the edge if the two are not drawn alike.</summary>
    private static void Extend(byte[] dots, int wide, Region r, int times)
    {
        int left = r.X * times, top = r.Y * times, w = r.W * times, h = r.H * times, by = Held * times;
        void Copy(int x, int y, int fromX, int fromY) => dots.AsSpan((fromY * wide + fromX) * 4, 4).CopyTo(dots.AsSpan((y * wide + x) * 4));
        foreach (var (side, from, to) in r.Meets)
            for (int n = 1; n <= by; n++)
                for (int i = from * times; i < to * times; i++)
                    switch (side)
                    {
                        case Side.Left: Copy(left - n, top + i, left, top + i); break;
                        case Side.Right: Copy(left + w - 1 + n, top + i, left + w - 1, top + i); break;
                        case Side.Top: Copy(left + i, top - n, left + i, top); break;
                        default: Copy(left + i, top + h - 1 + n, left + i, top + h - 1); break;
                    }
        foreach (var ((x, y), (of, fromX, fromY)) in r.Lent)
            for (int j = 0; j < times; j++)
                for (int i = 0; i < times; i++) Copy(left + x * times + i, top + y * times + j, (of.X + fromX) * times + i, (of.Y + fromY) * times + j);
    }

    /// <summary>Notes where the pieces of a pose begin one where the other ends. A mirrored piece has its sides swapped in the picture.</summary>
    private static void Meet(List<(NkdwPart Part, Region Of, int U, int V)> pose)
    {
        const float Close = 0.6f;
        // the stretch that the two share, in points of the picture of the first
        static (int From, int To)? Along(float a, float b, float c, float d, float source, int most)
        {
            float from = MathF.Max(a, c) - a, to = MathF.Min(a + b, c + d) - a, by = MathF.Abs(source) / b;
            if (to - from < 1) return null;
            if (source < 0) (from, to) = (b - to, b - from);
            return (Math.Clamp((int)MathF.Floor(from * by), 0, most), Math.Clamp((int)MathF.Ceiling(to * by), 0, most));
        }
        for (int k = 0; k < pose.Count; k++)
        {
            var (p, of, u, v) = pose[k];
            NkdwSides sides = 0;
            foreach (var (q, other, qu, qv) in pose)
            {
                if (ReferenceEquals(of, other) || p.Shadow || q.Shadow || p.Width <= 0 || p.Height <= 0) continue;
                bool flat = p.SourceWidth < 0, upside = p.SourceHeight < 0;
                // the points just outside, on the side where the other begins, are the first of the other
                void Lend(Side side, int from, int to)
                {
                    if (p.Alpha != q.Alpha || flat != q.SourceWidth < 0 || upside != q.SourceHeight < 0) return;
                    for (int n = 1; n <= Held; n++)
                        for (int i = from; i < to; i++)
                        {
                            var (x, y) = side switch { Side.Left => (-n, i), Side.Right => (of.W - 1 + n, i), Side.Top => (i, -n), _ => (i, of.H - 1 + n) };
                            if (of.Lent.ContainsKey((x, y))) continue;
                            float sx = p.X + (x + 0.5f - (p.U - u)) / p.SourceWidth * p.Width, sy = p.Y + (y + 0.5f - (p.V - v)) / p.SourceHeight * p.Height;
                            int ox = (int)MathF.Floor(q.U - qu + (sx - q.X) / q.Width * q.SourceWidth), oy = (int)MathF.Floor(q.V - qv + (sy - q.Y) / q.Height * q.SourceHeight);
                            if (ox >= 0 && oy >= 0 && ox < other.W && oy < other.H) of.Lent[(x, y)] = (other, ox, oy);
                        }
                }
                void Joins(Side side, int from, int to) { of.Meets.Add((side, from, to)); Lend(side, from, to); }
                if (Along(p.Y, p.Height, q.Y, q.Height, p.SourceHeight, of.H) is var (top, bottom))
                {
                    if (MathF.Abs(q.X + q.Width - p.X) < Close) { Joins(flat ? Side.Right : Side.Left, top, bottom); sides |= NkdwSides.Left; }
                    if (MathF.Abs(p.X + p.Width - q.X) < Close) { Joins(flat ? Side.Left : Side.Right, top, bottom); sides |= NkdwSides.Right; }
                }
                if (Along(p.X, p.Width, q.X, q.Width, p.SourceWidth, of.W) is var (left, right))
                {
                    if (MathF.Abs(q.Y + q.Height - p.Y) < Close) { Joins(upside ? Side.Bottom : Side.Top, left, right); sides |= NkdwSides.Top; }
                    if (MathF.Abs(p.Y + p.Height - q.Y) < Close) { Joins(upside ? Side.Top : Side.Bottom, left, right); sides |= NkdwSides.Bottom; }
                }
            }
            pose[k] = (p with { Meets = sides }, of, u, v);
        }
    }

    private const byte Solid = 128;
    private const int Deep = 2;

    /// <summary>
    /// Two pieces can share a slanted border: each ends exactly where the other begins, and as long as points are square nothing shows. The filter rounds both borders, and the backdrop comes through
    /// (seen on Merkabah, between a wing and the head). So the piece drawn first goes on a little under the one that covers it, only where it is covered in every pose that uses it.
    /// </summary>
    private static void Tuck(List<Region> regions, List<(NkdwPart Part, Region Of, int U, int V)[]> poses, byte[] dots, int wide)
    {
        var uses = new Dictionary<Region, List<(int Pose, int At)>>();
        for (int n = 0; n < poses.Count; n++)
            for (int i = 0; i < poses[n].Length; i++)
            {
                if (!uses.TryGetValue(poses[n][i].Of, out var all)) uses[poses[n][i].Of] = all = new();
                all.Add((n, i));
            }

        bool Shows(Region r, int x, int y) => x >= 0 && y >= 0 && x < r.W && y < r.H && dots[((r.Y + y) * wide + r.X + x) * 4 + 3] >= Solid;
        // whether a later piece hides this point of the picture
        bool Hidden(int pose, int at, int x, int y)
        {
            var (p, _, u, v) = poses[pose][at];
            if (p.Shadow || p.Alpha < 100) return false;
            float sx = p.X + (x + 0.5f - (p.U - u)) / p.SourceWidth * p.Width, sy = p.Y + (y + 0.5f - (p.V - v)) / p.SourceHeight * p.Height;
            for (int k = at + 1; k < poses[pose].Length; k++)
            {
                var (q, over, qu, qv) = poses[pose][k];
                if (q.Shadow || q.Alpha < 100 || sx < q.X || sy < q.Y || sx >= q.X + q.Width || sy >= q.Y + q.Height) continue;
                if (Shows(over, (int)MathF.Floor(q.U - qu + (sx - q.X) / q.Width * q.SourceWidth), (int)MathF.Floor(q.V - qv + (sy - q.Y) / q.Height * q.SourceHeight))) return true;
            }
            return false;
        }

        // first all are looked for, then all are added: an added point must not hide another
        foreach (var (r, where) in uses)
        {
            var known = new HashSet<(int, int)>();
            bool Full(int x, int y) => Shows(r, x, y) || known.Contains((x, y));
            for (int deep = 0; deep < Deep; deep++)
            {
                var found = new List<(int X, int Y, int FromX, int FromY)>();
                for (int y = 0; y < r.H; y++)
                    for (int x = 0; x < r.W; x++)
                    {
                        if (Full(x, y)) continue;
                        foreach (var (dx, dy) in Around)
                            if (Full(x + dx, y + dy))
                            {
                                if (where.TrueForAll(w => Hidden(w.Pose, w.At, x, y))) found.Add((x, y, x + dx, y + dy));
                                break;
                            }
                    }
                foreach (var f in found)
                {
                    known.Add((f.X, f.Y));
                    // the second row takes its color from where the first took it
                    int first = r.Tucked.FindIndex(t => (t.X, t.Y) == (f.FromX, f.FromY));
                    r.Tucked.Add(first < 0 ? f : f with { FromX = r.Tucked[first].FromX, FromY = r.Tucked[first].FromY });
                }
            }
        }
        // A piece laid over another and cut straight, where the drawing below goes on: its margin holds what is seen there.
        foreach (var (r, where) in uses)
        {
            var (pose, at) = where[0];
            var (p, _, u, v) = poses[pose][at];
            if (p.Shadow || p.Width <= 0 || p.Height <= 0) continue;
            for (int y = -Held; y < r.H + Held; y++)
                for (int x = -Held; x < r.W + Held; x++)
                {
                    if (x >= 0 && y >= 0 && x < r.W && y < r.H) { x = r.W - 1; continue; }
                    if (r.Lent.ContainsKey((x, y)) || !Shows(r, Math.Clamp(x, 0, r.W - 1), Math.Clamp(y, 0, r.H - 1))) continue;
                    float sx = p.X + (x + 0.5f - (p.U - u)) / p.SourceWidth * p.Width, sy = p.Y + (y + 0.5f - (p.V - v)) / p.SourceHeight * p.Height;
                    for (int k = poses[pose].Length - 1; k >= 0; k--)
                    {
                        var (q, other, qu, qv) = poses[pose][k];
                        if (k == at || q.Shadow || q.Alpha != p.Alpha || sx < q.X || sy < q.Y || sx >= q.X + q.Width || sy >= q.Y + q.Height) continue;
                        int ox = (int)MathF.Floor(q.U - qu + (sx - q.X) / q.Width * q.SourceWidth), oy = (int)MathF.Floor(q.V - qv + (sy - q.Y) / q.Height * q.SourceHeight);
                        if (!Shows(other, ox, oy)) continue;
                        if (q.SourceWidth < 0 == p.SourceWidth < 0 && q.SourceHeight < 0 == p.SourceHeight < 0) r.Lent[(x, y)] = (other, ox, oy);
                        break;
                    }
                }
        }
        foreach (var r in regions)
            foreach (var (x, y, fromX, fromY) in r.Tucked)
            {
                int at = ((r.Y + y) * wide + r.X + x) * 4;
                dots.AsSpan(((r.Y + fromY) * wide + r.X + fromX) * 4, 3).CopyTo(dots.AsSpan(at));
                dots[at + 3] = 255;
            }
    }

    private static readonly (int X, int Y)[] Around = { (-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (1, -1), (-1, 1), (1, 1) };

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
                list.Add((pose[group[0]] with { X = left, Y = top, Width = right - left, Height = bottom - top, U = 0, V = 0, SourceWidth = whole.W, SourceHeight = whole.H, Alpha = group.Max(i => pose[i].Alpha) }, whole, 0, 0));
            }
            Meet(list);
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
                        byte alpha = Seen(rgba[from + 3], t.Alpha);
                        if (alpha < to[at + 3]) continue;
                        rgba.AsSpan(from, 4).CopyTo(to.AsSpan(at, 4));
                        to[at + 3] = alpha;
                    }
        Tuck(regions, made, to, wide);
        foreach (var r in regions) Extend(to, wide, r, 1);
        // Two pieces can also touch away from their edges, where one has a step: what was lent to the margin says so, and the piece may stick out there too.
        NkdwSides Lent(NkdwPart p, Region r)
        {
            NkdwSides sides = 0;
            foreach (var (x, y) in r.Lent.Keys)
            {
                if (x < 0 || x >= r.W) sides |= x < 0 == p.SourceWidth < 0 ? NkdwSides.Right : NkdwSides.Left;
                if (y < 0 || y >= r.H) sides |= y < 0 == p.SourceHeight < 0 ? NkdwSides.Bottom : NkdwSides.Top;
            }
            return sides;
        }
        var poses = made.Select(pose => pose.Select(m => m.Part with { Meets = m.Part.Meets | Lent(m.Part, m.Of), U = m.Part.U - m.U + m.Of.X, V = m.Part.V - m.V + m.Of.Y, Texture = 0 }).ToArray()).ToArray();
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
                same = (r.Tiles[i].U, r.Tiles[i].V, r.Tiles[i].W, r.Tiles[i].H, r.Tiles[i].Alpha) == (tiles[i].U, tiles[i].V, tiles[i].W, tiles[i].H, tiles[i].Alpha) && Math.Abs(r.Tiles[i].X - tiles[i].X) + Math.Abs(r.Tiles[i].Y - tiles[i].Y) <= 0;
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
            if (run.Count > 0 && !(pose[i].Layer == pose[run[0]].Layer && !pose[i].Shadow && !pose[run[0]].Shadow && pose[i].Texture == pose[run[0]].Texture)) Close();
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
        int left = at.Values.Min(t => t.X), top = at.Values.Min(t => t.Y), most = Math.Max(1, group.Max(i => pose[i].Alpha));
        return group.Select(i => new Tile((int)pose[i].U, (int)pose[i].V, (int)pose[i].SourceWidth, (int)pose[i].SourceHeight, at[i].X - left, at[i].Y - top, pose[i].Alpha * 100 / most)).ToArray();
    }
}
