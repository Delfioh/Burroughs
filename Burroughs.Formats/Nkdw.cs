using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Burroughs.Formats;

/// <summary>
/// A piece of the drawing: a rectangle of the texture and where it goes, in pixels of the upper screen (400x240).
/// </summary>
/// <param name="Alpha">From 0 to 100.</param>
/// <param name="Layer">Which piece of the body it is: the same number in every pose.</param>
/// <param name="Shadow">A shadow on the ground.</param>
public readonly record struct NkdwPart(float X, float Y, float Width, float Height, float U, float V, float SourceWidth,
    float SourceHeight, int Texture, int Alpha, int Layer, bool Shadow)
{
    /// <summary>If the drawing must be bent, where its nodes go; and how much, from 0 to 1 (<see cref="Morph"/>).</summary>
    public MorphGrid Bend { get; init; }
    public float Bent { get; init; }
    /// <summary>On which sides another piece begins right there: only known once the drawing went through <see cref="NkdwJoin"/>, which repeats the edge in the margin.</summary>
    public NkdwSides Meets { get; init; }

    /// <summary>The same piece, sticking out a little on the sides where it meets another: on the move the two may part by a point.</summary>
    public NkdwPart Reaching(float by)
    {
        if (Meets == 0 || Width <= 0 || Height <= 0) return this;
        float left = Meets.HasFlag(NkdwSides.Left) ? by : 0, right = Meets.HasFlag(NkdwSides.Right) ? by : 0, top = Meets.HasFlag(NkdwSides.Top) ? by : 0, bottom = Meets.HasFlag(NkdwSides.Bottom) ? by : 0;
        float across = SourceWidth / Width, down = SourceHeight / Height;
        return this with { X = X - left, Y = Y - top, Width = Width + left + right, Height = Height + top + bottom, U = U - left * across, V = V - top * down,
            SourceWidth = SourceWidth + (left + right) * across, SourceHeight = SourceHeight + (top + bottom) * down };
    }
}

[Flags]
public enum NkdwSides { None, Left = 1, Right = 2, Top = 4, Bottom = 8 }

/// <summary>From <paramref name="Time"/> on, pose <paramref name="Pose"/> is shown. Scale as a percentage.</summary>
public readonly record struct NkdwKey(int Pose, int Time, float X, float Y, float ScaleX, float ScaleY);

/// <summary>
/// An enemy in battle (battle/devil/en*.bin): figures cut out and poses that alternate. A 40-byte header, then texture names (32), pieces (40), poses (4), keys
/// (24), animations (4). Order and sizes are those of the game's function 0x00295300.
/// </summary>
public sealed class NkdwFile
{
    private const int HeaderSize = 40;

    public IReadOnlyList<string> Textures { get; private init; } = Array.Empty<string>();
    public IReadOnlyList<NkdwPart[]> Poses { get; private init; } = Array.Empty<NkdwPart[]>();
    public IReadOnlyList<NkdwKey[]> Animations { get; private init; } = Array.Empty<NkdwKey[]>();
    /// <summary>The point on the ground under the enemy: it is placed by that point. Always at the same height, except for two drawings in six hundred.</summary>
    public (int X, int Y) Ground { get; private init; }
    /// <summary>The box that the figure takes, in the same coordinates as the pieces: its fall is measured on it (0x0023ABD4).</summary>
    public (int X, int Y, int Width, int Height) Frame { get; private init; }
    /// <summary>How high its chest and its feet are from the ground, in pixels: effects open there (0x0033E338, 0x0033E2DC).</summary>
    public (int Chest, int Feet) Heights { get; private init; }

    /// <summary>The same file with other pieces: see <see cref="NkdwJoin"/>.</summary>
    internal NkdwFile With(NkdwPart[][] poses) => new() { Textures = Textures, Poses = poses, Animations = Animations, Ground = Ground, Frame = Frame, Heights = Heights };

    public static bool IsNkdw(ReadOnlySpan<byte> data) => data.StartsWith("NKDW"u8);

    public static NkdwFile Parse(ReadOnlySpan<byte> data)
    {
        if (!IsNkdw(data) || data.Length < HeaderSize) throw new InvalidDataException("Not a NKDW file.");
        int textures = U16(data, 4), poses = U16(data, 6), keys = U16(data, 12), animations = U16(data, 14);
        long parts = BinaryPrimitives.ReadUInt32LittleEndian(data[8..]);
        long need = HeaderSize + textures * 32L + parts * 40 + poses * 4L + keys * 24L + animations * 4L;
        if (need > data.Length) throw new InvalidDataException($"File of {data.Length} bytes, {need} needed.");

        int at = HeaderSize;
        var names = new string[textures];
        for (int i = 0; i < textures; i++, at += 32)
        {
            var name = data.Slice(at, 32);
            int end = name.IndexOf((byte)0);
            names[i] = Encoding.ASCII.GetString(end < 0 ? name : name[..end]);
        }
        var all = new NkdwPart[parts];
        for (int i = 0; i < parts; i++, at += 40)
        {
            var r = data.Slice(at, 40);
            all[i] = new NkdwPart(F32(r, 0), F32(r, 4), F32(r, 8), F32(r, 12), F32(r, 16), F32(r, 20), F32(r, 24), F32(r, 28),
                U16(r, 32), r[34], r[35], r[37] != 0);
        }
        var posed = new NkdwPart[poses][];
        for (int i = 0; i < poses; i++, at += 4) posed[i] = Range(all, U16(data, at), U16(data, at + 2), "pose", i);
        var keyed = new NkdwKey[keys];
        for (int i = 0; i < keys; i++, at += 24)
        {
            var r = data.Slice(at, 24);
            keyed[i] = new NkdwKey(U16(r, 0), U16(r, 4), F32(r, 8), F32(r, 12), F32(r, 16), F32(r, 20));
            if (keyed[i].Pose >= poses) throw new InvalidDataException($"Key {i} asks for pose {keyed[i].Pose}, which does not exist.");
        }
        var animated = new NkdwKey[animations][];
        for (int i = 0; i < animations; i++, at += 4) animated[i] = Range(keyed, U16(data, at), U16(data, at + 2), "animazione", i);
        return new NkdwFile
        {
            Textures = names, Poses = posed, Animations = animated,
            Ground = (S16(data, 18), 143 + S16(data, 20) - S16(data, 22)), // 0x0033ECB4
            Frame = (S16(data, 32), S16(data, 34), U16(data, 36), U16(data, 38)),
            Heights = (143 - S16(data, 20) - S16(data, 24), 143 - S16(data, 20) - S16(data, 26)),
        };
    }

    /// <summary>
    /// The key to show after <paramref name="ticks"/> ticks. A tick is a sixtieth of a second. The last key closes the loop and counts as the first.
    /// </summary>
    public NkdwKey At(int animation, double ticks)
    {
        var keys = Animations[animation];
        if (keys.Length == 0) throw new InvalidOperationException("Empty animation.");
        int length = keys[^1].Time;
        double now = length > 0 ? ticks % length : 0;
        var shown = keys[0];
        foreach (var k in keys) if (k.Time <= now) shown = k;
        return shown;
    }

    /// <summary>Beyond this, the same piece has not moved: it was put elsewhere, and it switches at once.</summary>
    private const float Leaps = 24;
    /// <summary>For two poses, which piece becomes which (-1 if it leaves) and how it bends.</summary>
    public sealed record Step(int[] To, (MorphGrid There, MorphGrid Back)?[] Ways)
    {
        /// <summary>For pieces that are swapped, leave or arrive: how far what is under them moves meanwhile, so that they go along with it. One list per pose.</summary>
        public (float X, float Y)[] Out { get; init; }
        public (float X, float Y)[] In { get; init; }
    }
    private readonly ConcurrentDictionary<(int, int), Step> _steps = new();

    /// <summary>
    /// Looks for the midways of the whole animation. It takes some tenths of a second: call it in the background, while <see cref="Tween(int, double,
    /// List{NkdwPart})"/> does without.
    /// </summary>
    public void Study(int animation, byte[] rgba, int width, int height)
    {
        var keys = Animations[animation];
        for (int i = 0; i + 1 < keys.Length; i++)
        {
            var step = (keys[i].Pose, keys[i + 1].Pose);
            if (step.Item1 == step.Item2 || _steps.ContainsKey(step)) continue;
            // the way back is the same, read from the other side
            _steps[step] = _steps.TryGetValue((step.Item2, step.Item1), out var back) ? Turned(back, Poses[step.Item1].Length) : Pair(Poses[step.Item1], Poses[step.Item2], rgba, width, height);
        }
    }

    private static Step Turned(Step way, int count)
    {
        var (to, ways) = (new int[count], new (MorphGrid, MorphGrid)?[count]);
        Array.Fill(to, -1);
        for (int i = 0; i < way.To.Length; i++) if (way.To[i] is >= 0 and var k) (to[k], ways[k]) = (i, way.Ways[i] is var (there, back) ? (back, there) : null);
        static (float, float)[] Back((float X, float Y)[] way) => Array.ConvertAll(way, d => (-d.X, -d.Y));
        return new Step(to, ways) { Out = Back(way.In), In = Back(way.Out) };
    }

    /// <summary>
    /// First the pieces that keep their drawing, then the redrawn ones: the layer number is not enough, because in some figures it is only the order and goes to
    /// another piece from one pose to the next. Close pairs are tried, starting from the most alike.
    /// </summary>
    public static Step Pair(NkdwPart[] old, NkdwPart[] next, byte[] rgba, int width, int height)
    {
        var (to, ways, taken) = (new int[old.Length], new (MorphGrid, MorphGrid)?[old.Length], new bool[next.Length]);
        Array.Fill(to, -1);
        float Far(int i, int k) => MathF.Abs(old[i].X + old[i].Width / 2 - next[k].X - next[k].Width / 2) + MathF.Abs(old[i].Y + old[i].Height / 2 - next[k].Y - next[k].Height / 2);
        var close = new List<(double Cost, int Old, int Next)>();
        for (int i = 0; i < old.Length; i++) for (int k = 0; k < next.Length; k++) if (old[i].Shadow == next[k].Shadow && Same(old[i], next[k]) && Far(i, k) <= Leaps) close.Add((Far(i, k), i, k));
        close.Sort();
        foreach (var (_, i, k) in close) if (to[i] < 0 && !taken[k]) (to[i], taken[k]) = (k, true);

        close.Clear();
        var (seen, seenNext) = (new Morph.Cut[old.Length], new Morph.Cut[next.Length]);
        for (int i = 0; i < old.Length; i++)
            for (int k = 0; k < next.Length; k++)
            {
                if (to[i] >= 0 || taken[k] || old[i].Shadow || next[k].Shadow) continue;
                float wide = Math.Max(old[i].Width, old[i].Height) + Math.Max(next[k].Width, next[k].Height);
                if (Far(i, k) > 12 + wide * 0.35f) continue;
                double cost = Morph.Unlike(seen[i] ??= new(old[i], rgba, width, height), seenNext[k] ??= new(next[k], rgba, width, height)) - (old[i].Layer == next[k].Layer ? 0.1 : 0);
                if (cost < 1.2) close.Add((cost, i, k));
            }
        close.Sort();
        foreach (var (_, i, k) in close)
            if (to[i] < 0 && !taken[k] && Morph.Between(seen[i], seenNext[k]) is { } way) (to[i], ways[i], taken[k]) = (k, way, true);

        // those that look like nobody swap with the one of their layer, as before
        for (int i = 0; i < old.Length; i++) if (to[i] < 0 && Nearest(next, old[i], taken) is >= 0 and var k) (to[i], taken[k]) = (k, true);
        var (carriedOut, carriedIn) = (Carried(old, to, old, next, ways, false), Carried(next, to, old, next, ways, true));
        var of = new int[next.Length];
        Array.Fill(of, -1);
        for (int i = 0; i < old.Length; i++) if (to[i] >= 0) of[to[i]] = i;
        MorphWeld.Join(old, Array.ConvertAll(ways, w => w?.Item1), (i, a, b) => to[i] >= 0 && Slides(old[i], next[to[i]]) ? Towards(old[i], next[to[i]], a, b) : carriedOut[i]);
        MorphWeld.Join(next, Array.ConvertAll(of, i => i >= 0 ? ways[i]?.Item2 : null), (k, a, b) => of[k] >= 0 && Slides(old[of[k]], next[k]) ? Towards(next[k], old[of[k]], a, b) : (-carriedIn[k].X, -carriedIn[k].Y));
        return new Step(to, ways) { Out = carriedOut, In = carriedIn };
    }

    /// <summary>How far each piece of a pose is carried: by its own partner if it has one, otherwise by the piece with a partner that covers it most.</summary>
    private static (float X, float Y)[] Carried(NkdwPart[] these, int[] to, NkdwPart[] old, NkdwPart[] next, (MorphGrid There, MorphGrid Back)?[] ways, bool later)
    {
        (float X, float Y) Way(int i)
        {
            var (p, q) = (old[i], next[to[i]]);
            if (ways[i] is var (there, _)) { int n = there.Down / 2 * there.Across + there.Across / 2; return (there.X[n], there.Y[n]); }
            return (q.X + q.Width / 2 - p.X - p.Width / 2, q.Y + q.Height / 2 - p.Y - p.Height / 2);
        }
        bool Sure(int i) => to[i] >= 0 && (ways[i] != null || Same(old[i], next[to[i]]));
        var carried = new (float X, float Y)[these.Length];
        for (int k = 0; k < these.Length; k++)
        {
            int own = later ? Array.IndexOf(to, k) : to[k] >= 0 ? k : -1, by = -1;
            float most = 0;
            if (own >= 0 && Sure(own)) continue; // these move by themselves
            for (int i = 0; i < old.Length; i++)
            {
                if (!Sure(i)) continue;
                var (p, q) = (later ? next[to[i]] : old[i], these[k]);
                float wide = MathF.Min(p.X + p.Width, q.X + q.Width) - MathF.Max(p.X, q.X), high = MathF.Min(p.Y + p.Height, q.Y + q.Height) - MathF.Max(p.Y, q.Y);
                if (wide > 0 && high > 0 && wide * high > most) (by, most) = (i, wide * high);
            }
            var far = by >= 0 ? Way(by) : own >= 0 ? Way(own) : default;
            if (MathF.Abs(far.X) + MathF.Abs(far.Y) <= Leaps) carried[k] = far;
        }
        return carried;
    }

    /// <summary>The same drawing in both poses, near enough: it moves and grows, and does not bend.</summary>
    private static bool Slides(NkdwPart p, NkdwPart q) => Same(p, q) && MathF.Abs(p.X - q.X) + MathF.Abs(p.Y - q.Y) <= Leaps;
    private static (float X, float Y) Towards(NkdwPart p, NkdwPart q, float a, float b) => (q.X + a * q.Width - p.X - a * p.Width, q.Y + b * q.Height - p.Y - b * p.Height);

    private static bool Same(NkdwPart p, NkdwPart q) => (p.U, p.V, p.SourceWidth, p.SourceHeight, p.Texture) == (q.U, q.V, q.SourceWidth, q.SourceHeight, q.Texture);

    /// <summary>How far a piece on the move sticks out under its neighbor, in points: less than what the margin repeats.</summary>
    private const float Reaches = 1.25f;

    /// <summary>Redrawn pieces swap in the last part of the wait: before that each stays as it is, otherwise the figure would always be slightly double.</summary>
    private const float Swaps = 0.5f;

    /// <summary>
    /// The midway between the current key and the next. Not in the game, which just switches pose, every five ticks on average. A layer's piece that keeps the same
    /// drawing moves, grows and fades little by little; a redrawn one comes in over the old one, which leaves only when the new one is there, so the figure never
    /// turns transparent.
    /// </summary>
    /// <returns>The pose, without a number of its own: where it is and how large.</returns>
    public NkdwKey Tween(int animation, double ticks, List<NkdwPart> parts)
    {
        parts.Clear();
        var keys = Animations[animation];
        int length = keys[^1].Time;
        double now = length > 0 ? ticks % length : 0;
        int at = 0;
        for (int i = 0; i < keys.Length; i++) if (keys[i].Time <= now) at = i;
        var (from, to) = (keys[at], keys[Math.Min(at + 1, keys.Length - 1)]);
        return Tween(from, to, Poses[from.Pose], Poses[to.Pose], to.Time > from.Time ? (float)((now - from.Time) / (to.Time - from.Time)) : 0, parts, _steps.GetValueOrDefault((from.Pose, to.Pose)));
    }

    /// <param name="t">How far along the way from the first to the second, from 0 to 1.</param>
    public static NkdwKey Tween(NkdwKey from, NkdwKey to, NkdwPart[] old, NkdwPart[] next, float t, List<NkdwPart> parts,
        Step step = null)
    {
        if (t <= 0) { parts.AddRange(old); return from; }
        float swap = Math.Clamp((t - (1 - Swaps)) / Swaps, 0, 1);
        float Mix(float a, float b) => a + (b - a) * t;
        NkdwPart Seen(NkdwPart p, float much) => p with { Alpha = (int)MathF.Round(p.Alpha * Math.Clamp(much, 0, 1)) };
        // who each piece of the second pose belongs to
        Span<int> goes = stackalloc int[old.Length], of = stackalloc int[next.Length];
        of.Fill(-1);
        for (int i = 0; i < old.Length; i++) if ((goes[i] = step?.To[i] ?? Beside(old, i, next)) is >= 0 and var k) of[k] = i;

        NkdwPart Going(int i) => step?.Out is { } far ? old[i] with { X = old[i].X + far[i].X * t, Y = old[i].Y + far[i].Y * t } : old[i];
        NkdwPart Coming(int k) => step?.In is { } far ? next[k] with { X = next[k].X - far[k].X * (1 - t), Y = next[k].Y - far[k].Y * (1 - t) } : next[k];

        void Both(int i, int k, (MorphGrid There, MorphGrid Back)? way)
        {
            var (p, q) = (old[i], next[k]);
            if (Slides(p, q))
                parts.Add(p with { X = Mix(p.X, q.X), Y = Mix(p.Y, q.Y), Width = Mix(p.Width, q.Width), Height = Mix(p.Height, q.Height), Alpha = (int)MathF.Round(Mix(p.Alpha, q.Alpha)) });
            else if (way is var (there, back))
            {
                // when bent they coincide: the new one comes in over the old one halfway, and the old one leaves when covered
                parts.Add(Seen(p, (1 - t) / 0.3f) with { Bend = there, Bent = t });
                if (t > 0.3f) parts.Add(Seen(q, (t - 0.3f) / 0.4f) with { Bend = back, Bent = 1 - t });
            }
            else
            {
                if (swap < 1) parts.Add(Seen(Going(i), 2 - 2 * swap));
                if (swap > 0) parts.Add(Seen(Coming(k), 2 * swap));
            }
        }
        void Leaves(int i) { if (swap < 1) parts.Add(Seen(Going(i), 2 - 2 * swap)); }
        void Comes(int k) { if (swap > 0) parts.Add(Seen(Coming(k), 2 * swap)); }

        // The closest pose decides who is in front of whom; what is only in the other one goes right above what it has under it there.
        if (t < 0.5f)
        {
            for (int k = 0; k < next.Length && of[k] < 0; k++) Comes(k);
            for (int i = 0; i < old.Length; i++)
            {
                if (goes[i] < 0) { Leaves(i); continue; }
                Both(i, goes[i], step?.Ways[i]);
                for (int k = goes[i] + 1; k < next.Length && of[k] < 0; k++) Comes(k);
            }
        }
        else
        {
            for (int i = 0; i < old.Length && goes[i] < 0; i++) Leaves(i);
            for (int k = 0; k < next.Length; k++)
            {
                if (of[k] < 0) { Comes(k); continue; }
                Both(of[k], k, step?.Ways[of[k]]);
                for (int i = of[k] + 1; i < old.Length && goes[i] < 0; i++) Leaves(i);
            }
        }
        for (int i = 0; i < parts.Count; i++) parts[i] = parts[i].Reaching(Reaches);
        return @from with { X = Mix(from.X, to.X), Y = Mix(from.Y, to.Y), ScaleX = Mix(from.ScaleX, to.ScaleX), ScaleY = Mix(from.ScaleY, to.ScaleY) };
    }

    /// <summary>Until the two poses have been studied: the one of the same layer that comes at the same place.</summary>
    private static int Beside(NkdwPart[] from, int one, NkdwPart[] all)
    {
        int nth = 0;
        for (int i = 0; i < one; i++) if (from[i].Layer == from[one].Layer && from[i].Shadow == from[one].Shadow) nth++;
        for (int i = 0; i < all.Length; i++) if (all[i].Layer == from[one].Layer && all[i].Shadow == from[one].Shadow && nth-- == 0) return i;
        return -1;
    }

    private static int Nearest(NkdwPart[] all, NkdwPart one, bool[] taken)
    {
        var (best, least) = (-1, float.MaxValue);
        for (int i = 0; i < all.Length; i++)
        {
            var p = all[i];
            if (taken[i] || p.Layer != one.Layer || p.Shadow != one.Shadow) continue;
            float far = MathF.Abs(p.X + p.Width / 2 - one.X - one.Width / 2) + MathF.Abs(p.Y + p.Height / 2 - one.Y - one.Height / 2) + MathF.Abs(p.Width - one.Width) + MathF.Abs(p.Height - one.Height) - (Same(p, one) ? 8 : 0);
            if (far < least) (best, least) = (i, far);
        }
        return best;
    }

    /// <summary>Quanti battiti dura un giro dell'animazione.</summary>
    public int Duration(int animation) => Animations[animation] is { Length: > 0 } keys ? keys[^1].Time : 0;

    private static T[] Range<T>(T[] from, int start, int count, string what, int index)
    {
        if (start + count > from.Length) throw new InvalidDataException($"The {what} {index} is outside the table.");
        return from.AsSpan(start, count).ToArray();
    }

    private static ushort U16(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadUInt16LittleEndian(s[at..]);
    private static short S16(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadInt16LittleEndian(s[at..]);
    private static float F32(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadSingleLittleEndian(s[at..]);
}
