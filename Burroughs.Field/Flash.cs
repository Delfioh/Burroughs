using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>A corner of a triangle: where it is, which point of the picture goes there, and its color, transparency included.</summary>
public readonly record struct FlashPoint(Vector3 At, Vector2 Uv, Vector4 Colour);

/// <summary>Triangles to draw together, three points at a time.</summary>
/// <param name="Picture">Which `be_NNNN` picture, counting from zero; -1 none.</param>
/// <param name="Turn">The position in the file: whoever comes later is drawn on top.</param>
/// <param name="Deep">Whatever is in front covers it. The other figures cover everything, even what is closer (0x002C5F7C).</param>
public sealed record FlashPatch(int Picture, bool Glows, List<FlashPoint> Points, int Turn = 0, bool Deep = false);

/// <summary>A disc at the center of the screen: solid in the middle, fading out to the rim (0x001F6704).</summary>
/// <param name="Radius">In points of the game's screen, 240 high.</param>
public readonly record struct FlashDisc(Vector4 Colour, float Radius, int Turn = 0)
{
    /// <summary>How many slices it is made of.</summary>
    public const int Slices = 18;
}

/// <summary>
/// An effect of the Atlus editor made of several figures, one step at a time: the flashes of the terminals. Each figure starts at its own step and ends by itself. The rules come from
/// 0x001F72D0 (boards), 0x002C7090 (screen), 0x00303AC8 (rings), 0x00313AAC, 0x0031FAB0 and 0x00319BBC (rays), 0x00304164 (arcs) and 0x00305AD8 (bands).
/// The trails of K-SPHRE are in <see cref="Wake"/>.
/// </summary>
public sealed class Flash
{
    private readonly List<(FlashNode Node, Shape? Shape, Plume? Plume, Wake? Wake)> _parts = new();
    /// <summary>The picture width, in points, that leaves boards and particles as they are: twice that doubles them (0x001F7768, 0x002DE554, 0x002DE608).</summary>
    public const float Unit = 32;

    private readonly Func<float> _dice;
    private readonly Func<int, Vector2>? _size;
    private readonly Vector3 _at;
    private readonly List<FlashPatch> _patches = new();
    private readonly List<FlashDisc> _discs = new();
    private int _time;

    /// <param name="at">Where the effect is.</param>
    /// <param name="dice">A random number, from 0 to 1 excluded.</param>
    /// <param name="size">How many points wide and high a picture is: boards are sized in proportion. Without it, they all count as <see cref="Unit"/>.</param>
    public Flash(IReadOnlyList<FlashNode> nodes, Vector3 at, Func<float> dice, Func<int, Vector2>? size = null)
    {
        (_dice, _at, _size) = (dice, at, size);
        foreach (var n in nodes)
        {
            var node = n with { At = n.At + at };
            if (node.Kind is FlashKind.Smoke or FlashKind.Spark) _parts.Add((node, null, new Plume(PlumeSheet.Read(node), node.At, dice), null));
            else if (node.Kind == FlashKind.Swirl) _parts.Add((node, null, null, new Wake(node, dice)));
            else if (Of(node) is { } shape) _parts.Add((node, shape, null, null));
        }
    }

    public IReadOnlyList<FlashPatch> Patches => _patches;
    /// <summary>The particles, which always turn toward the viewer.</summary>
    public IEnumerable<(FlashNode Node, Plume Plume, int Turn)> Plumes => _parts.SelectMany((p, i) => _time <= p.Node.Start ? Array.Empty<(FlashNode, Plume, int)>()
        : p.Plume != null ? new[] { (p.Node, p.Plume, i) } : p.Wake is { Over: false } ? p.Wake.Heads.Select(h => (h.Node, h.Plume, i)) : Array.Empty<(FlashNode, Plume, int)>());
    /// <summary>The discs of color laid over the screen, added to what is underneath.</summary>
    public IReadOnlyList<FlashDisc> Discs => _discs;
    /// <summary>How many figures it has, in file order.</summary>
    public int Parts => _parts.Count;
    public bool Over { get; private set; }

    /// <param name="eye">Where you look from.</param>
    public void Step(Vector3 eye = default)
    {
        var toEye = Facing(eye - _at);
        _patches.Clear();
        _discs.Clear();
        bool over = true;
        for (int turn = 0; turn < _parts.Count; turn++)
        {
            var (node, shape, plume, wake) = _parts[turn];
            int step = _time - node.Start;
            if (step < 0) { over = false; continue; }
            if (plume != null) { if (!plume.Over) { plume.Step(); over = false; } continue; }
            if (wake != null)
            {
                if (wake.Over) continue;
                over = false;
                var trails = new FlashPatch(-1, wake.Glows, new(), turn, wake.Deep);
                wake.Step(trails.Points);
                if (trails.Points.Count > 0) _patches.Add(trails);
                continue;
            }
            if (step > shape!.Life) continue;
            over = false;
            var colour = node.Tint(shape.Paint).Now(step, shape.Life);
            colour.W *= Shown(node, shape.Paint + 0x24, step, shape.Life);
            if (node.Kind == FlashKind.Screen) { _discs.Add(new(colour, node.Span(0x8C).Now(step, shape.Life), turn)); continue; }
            var patch = new FlashPatch(shape.Pictured ? node.Picture : -1, node.Whole(shape.Paint + 0x28) == 2, new(), turn, Deep(node));
            var placed = node.Faces ? node with { Facing = toEye } : node;
            shape.Step(step, (at, uv, own) => patch.Points.Add(new(placed.Place(at), uv, own * colour)));
            if (patch.Points.Count > 0) _patches.Add(patch);
        }
        _time++;
        Over = over;
    }

    /// <summary>The figures lie flat: the ones that turn bring their top toward the viewer, keeping their right side level (0x0025CB28).</summary>
    private static Quaternion Facing(Vector3 toEye)
    {
        if (toEye == default) return Quaternion.Identity;
        var up = Vector3.Normalize(toEye);
        return Quaternion.CreateFromYawPitchRoll(MathF.Atan2(up.X, up.Z), MathF.Acos(up.Y), 0);
    }

    /// <summary>How visible it is: at most what is written, and it appears and fades in the stated parts of its life.</summary>
    private static float Shown(FlashNode n, int at, int step, int life) => n.Whole(at) / 255f * Swell(step, life, n.Real(at + 8), n.Real(at + 0xC));

    private static float Swell(int age, int life, float comes, float goes)
    {
        int up = (int)(life * comes), down = (int)(life * goes);
        return age < up ? age / (float)up : age > down ? (life - age) / (float)(life - down) : 1;
    }

    /// <summary>Each figure says it at its own spot in the data (0x001F7B50, 0x00319B48, 0x002F9E54, 0x003052A0, 0x00306A2C).</summary>
    private static bool Deep(FlashNode n) => n.Kind switch
    {
        FlashKind.Board => n.Yes(0x94),
        FlashKind.Rays or FlashKind.Beams or FlashKind.Shards => n.Yes(0x56),
        FlashKind.Ring or FlashKind.Crown => n.Yes(0x3C),
        FlashKind.Arcs => n.Yes(0x5C),
        FlashKind.Bands => n.Yes(0xB9),
        _ => false,
    };

    private delegate void Corner(Vector3 at, Vector2 uv, Vector4 colour);

    private Shape? Of(FlashNode n) => n.Kind switch
    {
        FlashKind.Screen => new Shape(n, _dice) { Life = n.Whole(0xB8) },
        FlashKind.Board => new Board(n, _dice, (_size?.Invoke(n.Picture) ?? new(Unit)) / Unit) { Life = n.Whole(0x8C), Pictured = true },
        FlashKind.Ring => new Ring(n, _dice, 0) { Life = n.Whole(0x34) },
        FlashKind.Crown => new Ring(n, _dice, 0x5C) { Life = n.Whole(0x34) },
        FlashKind.Rays => new Rays(n, _dice) { Life = n.Whole(0x34) },
        FlashKind.Beams or FlashKind.Shards => new Rays(n, _dice) { Life = n.Whole(0x34), Pictured = true },
        FlashKind.Arcs => new Arcs(n, _dice) { Life = n.Whole(0x34) },
        FlashKind.Bands => new Bands(n, _dice) { Life = n.Whole(0x34), Pictured = true },
        _ => null,
    };

    private class Shape
    {
        protected readonly FlashNode N;
        protected readonly Func<float> Dice;
        public Shape(FlashNode node, Func<float> dice) => (N, Dice) = (node, dice);
        public int Life { get; init; }
        public bool Pictured { get; init; }
        /// <summary>Where its color starts.</summary>
        public int Paint { get; init; }
        public virtual void Step(int step, Corner put) { }

        protected float Some(int at, int spread) => N.Real(at) * (1 - N.Real(spread) + Dice() * N.Real(spread));
        protected float Either() => (Dice() - 0.5f) * 2;
        protected bool Heads => Dice() < 0.5f;
        /// <summary>How much it has turned in so many steps: the speed moves away from zero, in the direction it is already going.</summary>
        protected static float Turned(float speed, float gains, int age) => (speed + (speed > 0 ? gains : -gains) * age / 2) * age;
        protected static Vector3 Way(float angle) => new(MathF.Cos(angle), 0, MathF.Sin(angle));
        protected static void Quad(Corner put, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector4 ca, Vector4 cb, Vector4 cc, Vector4 cd)
        {
            put(a, ua, ca); put(b, ub, cb); put(c, uc, cc);
            put(b, ub, cb); put(d, ud, cd); put(c, uc, cc);
        }
    }

    /// <summary>T-BOARD: a flat picture, which grows and turns.</summary>
    private sealed class Board : Shape
    {
        private readonly Vector2 _wide;
        public Board(FlashNode n, Func<float> dice, Vector2 wide) : base(n, dice) => _wide = wide;

        public override void Step(int step, Corner put)
        {
            float half = N.Span(0x34).Now(step, Life) * N.Real(0x90), angle = N.Span(0x60).Now(step, Life);
            Vector3 x = Way(angle) * half, z = new Vector3(-x.Z, 0, x.X) * _wide.Y;
            x *= _wide.X;
            Quad(put, -x - z, x - z, -x + z, x + z, new(0, 1), new(1, 1), new(0, 0), new(1, 0), Vector4.One, Vector4.One, Vector4.One, Vector4.One);
        }
    }

    /// <summary>
    /// R-NOMAL and R-TRACK: three bands one inside the other, which widen while slowing down; the other way round if the type is not zero. R-TRACK, if it widens, also has one point per slice, which from the edge
    /// of the first band goes toward the center and lengthens until the end (0x002F9914, 0x0030EFB0).
    /// </summary>
    private sealed class Ring : Shape
    {
        private readonly int _from;
        private readonly float[] _spikes = Array.Empty<float>();
        public Ring(FlashNode n, Func<float> dice, int from) : base(n, dice)
        {
            (_from, Paint) = (from, from);
            if (from > 0 && !N.Yes(0xC4)) _spikes = Enumerable.Range(0, Math.Max(3, N.Whole(0x38))).Select(_ => Some(0xC8, 0xCC)).ToArray();
        }

        public override void Step(int step, Corner put)
        {
            int split = Math.Max(3, N.Whole(_from + 0x38));
            float speed = MathF.Abs(N.Real(_from + 0x60)), gains = N.Real(_from + 0x64), t = N.Yes(_from + 0x68) ? Life - step : step;
            if (gains < 0) t = MathF.Min(t, -speed / gains);
            float inner = N.Real(_from + 0x40) + (speed + gains * t / 2) * t;
            var rims = new[] { inner, inner + N.Real(_from + 0x50), 0, 0 };
            rims[2] = rims[1] + N.Real(_from + 0x54);
            rims[3] = rims[2] + N.Real(_from + 0x58);
            var hues = new[] { N.Colour(_from + 0x44), N.Colour(_from + 0x48), N.Colour(_from + 0x48), N.Colour(_from + 0x4C) };
            for (int i = 0; i < split; i++)
            {
                Vector3 a = Way(MathF.Tau * i / split), b = Way(MathF.Tau * (i + 1) / split);
                for (int k = 0; k < 3; k++) Quad(put, a * rims[k], b * rims[k], a * rims[k + 1], b * rims[k + 1], default, default, default, default, hues[k], hues[k], hues[k + 1], hues[k + 1]);
            }
            for (int i = 0; i < _spikes.Length; i++)
            {
                Vector3 On(int k) => Way(MathF.Tau * k / split) * rims[1];
                var tip = On(i) * (1 - _spikes[i] * step / Life / rims[1]);
                var root = (hues[0] + hues[1]) / 2;
                put(tip, default, hues[0]); put(On(i + 1), default, hues[0]); put(On(i), default, root);
                put(tip, default, hues[0]); put(On(i), default, root); put(On(i - 1), default, hues[0]);
            }
        }
    }

    /// <summary>S-RADI, S-RAD_T and S-SPK_T: rays around a center, on a plane. Each is born when its turn comes, turns on its own and fades.</summary>
    private sealed class Rays : Shape
    {
        private struct Ray { public int Age; public float Speed, Angle, Long, Grows, Wide, Outer, Away; }
        private readonly Ray[] _rays;
        private readonly bool _shards;

        public Rays(FlashNode n, Func<float> dice) : base(n, dice)
        {
            _rays = new Ray[n.Whole(0x38)];
            _shards = n.Kind == FlashKind.Shards;
            for (int i = 0; i < _rays.Length; i++) _rays[i].Age = -1;
        }

        public override void Step(int step, Corner put)
        {
            int span = N.Whole(0x4C);
            bool loops = N.Yes(0x54), all = N.Yes(0x55) && step == 0;
            int born = all ? _rays.Length : N.Whole(0x50);
            Vector4 near = N.Colour(0x58), far = N.Colour(0x5C);
            for (int i = 0; i < _rays.Length; i++)
            {
                ref var r = ref _rays[i];
                if (r.Age == -2) continue;
                if (r.Age == -1)
                {
                    if (born-- <= 0) continue;
                    r = Born(all ? (int)(Dice() * span) : 0);
                    continue;
                }
                if (r.Age >= span) { r.Age = loops ? -1 : -2; continue; }
                Draw(r, i, span, near, far, put);
                if (N.Kind == FlashKind.Beams && r.Age < N.Whole(0x70)) r.Long += r.Grows;
                r.Age++;
            }
        }

        private Ray Born(int age)
        {
            var r = new Ray { Age = age, Angle = Dice() * MathF.Tau };
            if (_shards) { (r.Long, r.Away, r.Speed, r.Wide) = (Some(0x68, 0x6C), Some(0x70, 0x74), Some(0x78, 0x7C), Some(0x60, 0x64)); return r; }
            r.Speed = Some(0x74, 0x78) * (Heads ? -1 : 1);
            if (N.Kind == FlashKind.Rays)
            {
                r.Long = Some(0x6C, 0x70);
                float share = 1 - N.Real(0x68) + Dice() * N.Real(0x68);
                (r.Wide, r.Outer) = (N.Real(0x60) * share, N.Real(0x64) * share);
                return r;
            }
            int ramp = Math.Max(1, N.Whole(0x70));
            r.Grows = Some(0x68, 0x6C) / ramp;
            r.Wide = Some(0x60, 0x64);
            r.Long = r.Grows * (Math.Min(age, ramp) + 1);
            return r;
        }

        private void Draw(in Ray r, int number, int span, Vector4 near, Vector4 far, Corner put)
        {
            float seen = Swell(r.Age, span, N.Real(0x44), N.Real(0x48));
            float angle = _shards ? r.Angle : r.Angle + Turned(r.Speed, N.Real(0x7C), r.Age);
            Vector3 way = Way(angle), side = new(-way.Z, 0, way.X);
            float left = number % 2 == 0 ? 0.5f : 0;
            Vector2 a = new(left + 0.5f, 0), b = new(left, 0), c = new(left + 0.5f, 1), d = new(left, 1);
            if (_shards)
            {
                int age = N.Yes(0x84) ? span - r.Age : r.Age;
                float gains = N.Real(0x80), t = gains < 0 ? MathF.Min(age, -r.Speed / gains) : age;
                var centre = way * (r.Away + (r.Speed + gains * t / 2) * t);
                Vector3 along = way * r.Long, across = side * r.Wide;
                Quad(put, centre + along + across, centre + along - across, centre - along + across, centre - along - across, a, b, c, d, far * seen, far * seen, near * seen, near * seen);
            }
            else if (N.Kind == FlashKind.Beams)
                Quad(put, way * r.Long + side * r.Wide, way * r.Long - side * r.Wide, side * r.Wide, side * -r.Wide, a, b, c, d, far * seen, far * seen, near * seen, near * seen);
            else
            {
                // No picture: the color in the middle, black fading out on both sides. Every other one is fainter.
                Vector3 tipA = way * r.Long + side * r.Outer, tipB = way * r.Long - side * r.Outer;
                var (heart, edge, tip) = (near * seen, new Vector4(0, 0, 0, seen * (number % 2 == 1 ? 0.5f : 1)), far * seen);
                heart.W = number % 2 == 1 ? 1 : MathF.Max(heart.W, 0.25f);
                put(tipA, default, tip); put(side * r.Wide, default, edge); put(default, default, heart);
                put(tipA, default, tip); put(default, default, heart); put(tipB, default, tip);
                put(tipB, default, tip); put(default, default, heart); put(side * -r.Wide, default, edge);
            }
        }
    }

    /// <summary>D-BUG: arcs that snake along circles placed at random around the center. At every step each one is different.</summary>
    private sealed class Arcs : Shape
    {
        private const float Yaw = 0.349066f;
        private struct Arc { public int Age; public float Radius, Grows, Lean, Swing, Speed, Angle, Lift; }
        private readonly Arc[] _arcs;

        public Arcs(FlashNode n, Func<float> dice) : base(n, dice)
        {
            _arcs = new Arc[n.Whole(0x38)];
            for (int i = 0; i < _arcs.Length; i++)
            {
                float from = Some(0x8C, 0x90), to = Some(0x94, 0x98);
                _arcs[i] = new Arc { Age = -1, Radius = from, Grows = (to - from) / Math.Max(1, n.Whole(0x34)) };
            }
        }

        public override void Step(int step, Corner put)
        {
            int split = Math.Max(4, N.Whole(0x3C) + 1), wait = Math.Max(1, N.Whole(0x40));
            float pace = N.Real(0x84) / N.Whole(0x3C), turn = MathF.PI * N.Whole(0x4C) / N.Whole(0x3C);
            int up = (int)(split * N.Real(0x68)), down = (int)(split * N.Real(0x6C));
            float[] rims = { 0, N.Real(0x7C), N.Real(0x7C) + N.Real(0x80) };
            Vector4 heart = N.Colour(0x70), body = N.Colour(0x74), skin = N.Colour(0x78);
            for (int i = 0; i < _arcs.Length; i++)
            {
                ref var a = ref _arcs[i];
                a.Radius += a.Grows;
                if (a.Age < 0) { a = a with { Age = (int)(Dice() * wait), Lean = Either() * (N.Yes(0x88) ? MathF.PI / 4 : MathF.PI), Swing = Either() * MathF.PI, Lift = N.Yes(0x88) ? Dice() * N.Real(0x9C) : 0, Speed = Some(0xA0, 0xA4) }; continue; }
                a.Age++;
                a.Angle += a.Speed + N.Real(0xA8) * a.Age / 2;
                var frame = Quaternion.CreateFromYawPitchRoll(a.Swing, a.Lean, 0);
                Vector3 Out(Vector3 v) => Vector3.Transform(v, frame);
                Vector3 at = Out(Way(a.Angle) * a.Radius) + new Vector3(0, a.Lift, 0), along = Out(new(-MathF.Sin(a.Angle), 0, MathF.Cos(a.Angle))), normal = Out(Way(a.Angle));
                var over = Vector3.Cross(along, normal);
                float phase = Dice() * MathF.PI, high = N.Real(0x50) * (0.05f + 0.95f * Dice()) * (Heads ? -1 : 1), was = MathF.Sin(phase) * high, yaw = Yaw * (0.3f + 0.7f * Dice());
                Vector3 before = at, wing = over;
                for (int k = 1; k < split; k++)
                {
                    phase += turn;
                    if (phase >= MathF.PI) (phase, high) = (phase - MathF.PI, -MathF.Sign(high) * N.Real(0x50) * (0.05f + 0.95f * Dice()));
                    float now = MathF.Sin(phase) * high;
                    along = Vector3.Transform(along, Quaternion.CreateFromAxisAngle(normal, Either() * yaw));
                    var next = before + Vector3.Normalize(along * pace + over * (now - was)) * pace;
                    var side = Vector3.Normalize(Vector3.Cross(next - before, normal));
                    float Share(int n) => n < up ? n / (float)up : n > down ? (split - 1 - n) / (float)Math.Max(1, split - 1 - down) : 1;
                    float s0 = Share(k - 1), s1 = Share(k);
                    foreach (int face in new[] { -1, 1 })
                        for (int w = 0; w < 2; w++)
                        {
                            var (inner, outer) = w == 0 ? (heart, body) : (body, skin);
                            Quad(put, before + wing * (rims[w] * face), next + side * (rims[w] * face), before + wing * (rims[w + 1] * face), next + side * (rims[w + 1] * face), default, default, default, default,
                                inner * s0, inner * s1, outer * s0, outer * s1);
                        }
                    (before, wing, was) = (next, side, now);
                }
                if (a.Age >= wait) a.Age = -1;
            }
        }
    }

    /// <summary>N-SPHRE: bands with a scrolling picture, laid over a widening sphere and each turned at random.</summary>
    private sealed class Bands : Shape
    {
        private static readonly Vector4 Rim = new(1, 1, 1, 0);
        private struct Band { public int Age; public float Yaw, Pitch, Radius, Grows, Speed, Phase, Wide, Long, Slide; }
        private readonly Band[] _bands;

        public Bands(FlashNode n, Func<float> dice) : base(n, dice)
        {
            _bands = new Band[n.Whole(0x38)];
            for (int i = 0; i < _bands.Length; i++) _bands[i].Age = -1;
        }

        public override void Step(int step, Corner put)
        {
            int span = N.Whole(0x80), split = Math.Max(3, N.Whole(0x8C));
            bool all = N.Yes(0xB8) && step == 0;
            int born = all ? _bands.Length : N.Whole(0x84);
            int comes = (int)(split * N.Real(0x78)), goes = (int)(split * N.Real(0x7C));
            var paint = N.Tint(0x3C);
            for (int i = 0; i < _bands.Length; i++)
            {
                ref var b = ref _bands[i];
                if (b.Age == -2) continue;
                if (b.Age == -1)
                {
                    if (born-- <= 0) continue;
                    float from = Some(0xBC, 0xC0), to = Some(0xC4, 0xC8);
                    b = new Band
                    {
                        Age = all ? (int)(Dice() * span) : 0, Yaw = Either() * MathF.PI, Pitch = Either() * MathF.PI, Radius = from, Grows = (to - from) / span, Phase = Dice() * MathF.Tau,
                        Speed = Some(0xCC, 0xD0), Wide = Some(0xB0, 0xB4), Long = Some(0xA8, 0xAC), Slide = Some(0x98, 0x9C),
                    };
                    b.Radius += b.Grows * b.Age;
                    continue;
                }
                if (b.Age >= span) { b.Age = N.Yes(0x88) ? -1 : -2; continue; }
                b.Radius += b.Grows;
                var hue = paint.Now(b.Age, span);
                hue.W = N.Whole(0x60) / 255f * Swell(b.Age, span, N.Real(0x68), N.Real(0x6C));
                var frame = Quaternion.CreateFromYawPitchRoll(b.Yaw, b.Pitch, 0);
                var up = Vector3.Transform(Vector3.UnitY, frame);
                float angle = b.Phase + Turned(b.Speed, N.Real(0xD4), b.Age), arc = -b.Long / split, reps = N.Real(0x90), rows = N.Real(0x98);
                float radius = b.Radius;
                for (int k = 0; k < split; k++)
                {
                    Vector3 On(int n) => Vector3.Transform(Way(angle + arc * n), frame) * radius;
                    // Four rows of points across: the two edges are not visible, nor are the two ends (0x00326BCC).
                    float Share(int n) => n < comes ? n / (float)comes : n > goes ? (split - n) / (float)(split - goes) : 1;
                    Vector3 a = On(k), c = On(k + 1), across = up * (b.Wide / 4);
                    float va = b.Slide + rows * k / split, vc = b.Slide + rows * (k + 1) / split;
                    Vector4 ha = hue * Share(k), hc = hue * Share(k + 1);
                    for (int w = 0; w < 3; w++)
                    {
                        float ua = reps * w / 3, ub = reps * (w + 1) / 3;
                        Vector4 l = w == 0 ? Rim : Vector4.One, r = w == 2 ? Rim : Vector4.One;
                        Quad(put, a + across * (2 - w), a + across * (1 - w), c + across * (2 - w), c + across * (1 - w), new(ua, va), new(ub, va), new(ua, vc), new(ub, vc), ha * l, ha * r, hc * l, hc * r);
                    }
                }
                b.Slide += N.Real(0xA4);
                b.Age++;
            }
        }
    }
}
