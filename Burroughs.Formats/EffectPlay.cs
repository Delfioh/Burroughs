using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>A rectangle to draw: the picture's top left, bottom left, top right and bottom right corners, with y upwards.</summary>
public readonly record struct EffectQuad(string Picture, EffectBlend Blend, bool Over, int R, int G, int B, int A, Vector3 TopLeft, Vector3 BottomLeft, Vector3 TopRight, Vector3 BottomRight);

/// <summary>
/// An effect as it plays. Each step is a sixtieth of a second. The order is the game's: opening the layers (0x00200B38), the rectangles (0x001929BC), the three
/// ways of emitting them (0x001C2B70, 0x00193024, 0x00193334) and drawing (0x001AAC60). The oddities are the game's too: from one key to the next, a quantity stays
/// still for one step.
/// </summary>
public sealed class EffectPlay
{
    private const int Most = 50;
    private const float Cent = 0.01f, Tenth = 0.1f, Ahead = 9;

    private readonly EffectFile _file;
    private readonly Vector3 _origin;
    private readonly float _scale;
    private readonly Random _random;
    private readonly List<Runner> _running = new();
    private int _step;
    /// <summary>Which spoke of the circle has been reached, from 0 to 7: one counter for all effects, and nobody resets it (0x001C2E5C).</summary>
    public static int Spoke { get; set; }

    private readonly int _lasts;

    public EffectPlay(EffectFile file, Vector3 origin, float scale, Random? random = null) => (_file, _origin, _scale, _random, _lasts) = (file, origin, scale, random ?? new Random(), file.Lasts);

    public bool Over => _step > 0 && (_step > _lasts + 1 || _running.Count == 0 && _file.Cues.All(c => c.At < _step));
    public int Age => _step;
    /// <summary>
    /// Drawings in a sequence fade into each other instead of switching. Not in the game; the rest of the effect already runs at sixty steps a second.
    /// </summary>
    public bool Dissolves { get; set; }

    /// <summary>
    /// A single list, in order of birth: emitters and what they emit. Whoever is born in a step already moves in that step.
    /// </summary>
    /// <remarks>
    /// 0x00200B38: once the duration in the file has passed everything closes, even what would still be around because of its repeats (each one costs a step).
    /// </remarks>
    public void Step()
    {
        if (_step > _lasts) { _running.Clear(); _step++; return; }
        foreach (var cue in _file.Cues)
        {
            if (cue.At != _step) continue;
            var layer = _file.Layers[cue.Layer];
            var where = cue.Where * _scale + _origin;
            _running.Add(layer.Spray is null ? new Board(this, layer, where, Math.Max(1, cue.Times)) : new Spray(this, layer, where, Math.Max(1, cue.Times)));
        }
        _step++;
        for (int i = 0; i < _running.Count; i++) if (!_running[i].Gone) _running[i].Step();
        _running.RemoveAll(r => r.Gone);
    }

    /// <param name="camera">Where the camera is and how it is turned: for what always faces it and for what stays in front of it.</param>
    public IEnumerable<EffectQuad> Quads(Matrix4x4? camera = null) => _running.SelectMany(r => r.Quads(camera ?? Matrix4x4.Identity));

    /// <summary>A random integer from 0 to <paramref name="most"/> included, divided; with a random sign if <paramref name="either"/>.</summary>
    private float Whim(int most, float over = 1, bool either = false)
    {
        int sign = either && _random.Next(2) == 0 ? -1 : 1;
        return sign * _random.Next(Math.Min(0, most), Math.Max(0, most) + 1) / over;
    }

    private abstract class Runner
    {
        public bool Gone;
        public abstract void Step();
        public virtual IEnumerable<EffectQuad> Quads(Matrix4x4 camera) => Array.Empty<EffectQuad>();
    }

    /// <summary>A quantity going from one key to the next.</summary>
    private struct Track
    {
        private int _at, _count, _length;
        private float _rate, _target;
        public float Value;

        /// <returns>True if the stretch is over: <see cref="Begin"/> is next.</returns>
        public bool Step()
        {
            if (_at >= 3) { if (_length >= ++_count) Move(); return false; }
            if (++_count > _length) return true;
            Move();
            return false;
        }

        private void Move()
        {
            Value += _rate;
            if (_rate >= 0 ? Value > _target : Value < _target) Value = _target;
        }

        /// <param name="chosen">Called with the key that it is going to, before reading it.</param>
        public void Begin(Func<int, (int At, float Value)> key, Action<int>? chosen = null)
        {
            (_count, _rate) = (0, 0);
            for (int next = _at + 1; next < 4; next++)
            {
                _length = key(next).At - key(_at).At;
                if (_length <= 0) continue;
                chosen?.Invoke(next);
                var (from, to) = (key(_at), key(next));
                (_rate, _target, _at) = ((to.Value - from.Value) / _length, to.Value, next);
                return;
            }
            (_at, _target) = (3, Value);
        }
    }

    /// <summary>A rectangle: by itself, or emitted by another.</summary>
    private sealed class Board : Runner
    {
        // tint (three), opacity, size, turn, width, height, tilts; and for each, which time of the key applies
        private const int Red = 0, Alpha = 3, Size = 4, Turn = 5, Wide = 6, High = 7, Tilt = 8, Count = 11;
        private static readonly int[] Clock = { 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 };

        private readonly EffectPlay _all;
        private readonly EffectLayer _layer;
        private readonly Track[] _tracks = new Track[Count];
        /// <summary>
        /// The angles of the keys (turn and three tilts) as chance left them: the game writes them back in its copy of the layer (0x00203240), and starts from
        /// there when the layer repeats too (0x00192A50), so at each loop they bend a little more.
        /// </summary>
        private readonly int[,] _bends = new int[4, 4];
        private int _red, _green, _blue, _alpha; // color and opacity of the last step made: the step where the layer starts again does not touch them
        private int _age, _times, _picture, _shown;
        private float _larger = 1;
        private Vector3 _base, _was, _drift;
        private bool _drawn;

        public Vector3 At, Speed, Carry;
        public float SwayMost, SwaySpeed, SwayNow, RadiusWhim;
        public int Angle, Turned, Seen;

        public Board(EffectPlay all, EffectLayer layer, Vector3 at, int times)
        {
            (_all, _layer, At, _times) = (all, layer, at, times);
            for (int k = 0; k < 4; k++) for (int b = 0; b < 4; b++) _bends[k, b] = (int)Of(layer.Keys[k], Bent(b));
            _base = new Vector3(layer.BaseX, layer.BaseY, layer.BaseZ);
            Begin();
        }

        public void Grow(float by) { _larger *= by; _tracks[Size].Value *= by; }

        private float Of(EffectKey key, int track) => track switch
        {
            Red => key.R, Red + 1 => key.G, Red + 2 => key.B, Alpha => key.A, Size => key.Size * _all._scale, Turn => key.Turn, Wide => key.Wide, High => key.High,
            Tilt => key.TiltX, Tilt + 1 => key.TiltY, _ => key.TiltZ,
        };

        /// <summary>The four angles among the eleven quantities, and the reverse; -1 for the others.</summary>
        private static int Bent(int bend) => bend == 0 ? Turn : Tilt + bend - 1;
        private static int Bend(int track) => track == Turn ? 0 : track >= Tilt ? track - Tilt + 1 : -1;

        /// <summary>0x00193B64: first the randomness of the starting key, all four angles; then each quantity towards its second key.</summary>
        private void Begin()
        {
            int whim = _layer.Keys[0].Whim;
            for (int b = 0; b < 4 && whim != 0; b++)
            {
                if ((_bends[0, b] & 0xFFFF) == 0) continue;
                int value = _bends[0, b] = (short)(_bends[0, b] - (int)_all.Whim(whim, either: true));
                // the game writes the randomly drawn tilt over the layer's own too
                if (b == 1) _base.X = value; else if (b == 2) _base.Y = value; else if (b == 3) _base.Z = value;
            }
            for (int t = 0; t < Count; t++) { _tracks[t] = default; _tracks[t].Value = Key(0, t).Value; }
            for (int t = 0; t < Count; t++) Next(t);
        }

        private void Next(int track) => _tracks[track].Begin(k => Key(k, track), k =>
        {
            int bend = Bend(track), whim = _layer.Keys[k].Whim;
            if (bend >= 0 && whim > 0 && (_bends[k, bend] & 0xFFFF) != 0) _bends[k, bend] = (short)(_bends[k, bend] - (int)_all.Whim(whim, either: true));
        });

        private (int At, float Value) Key(int number, int track)
        {
            var key = _layer.Keys[number];
            int bend = Bend(track);
            return (key.Times[Clock[track]], bend >= 0 ? _bends[number, bend] : Of(key, track));
        }

        public override void Step()
        {
            if (_age == _layer.Lasts)
            {
                _age = _shown = 0; // the drawing stays the one already reached (0x001929EC)
                if (--_times <= 0) Gone = true; else Begin();
                return;
            }
            for (int t = 0; t < Count; t++) if (_tracks[t].Step()) Next(t);
            _was = At;
            if (_layer.Spray is { } spray) Fly(spray);
            if (_layer.Pictures.Length > 1 && _shown >= 0)
            {
                if (_layer.Pictures[_picture].Lasts <= _shown)
                {
                    _shown -= _layer.Pictures[_picture].Lasts;
                    if (++_picture >= _layer.Pictures.Length) (_picture, _shown) = _layer.Loops ? (0, _shown) : (_layer.Pictures.Length - 1, -1);
                }
                if (_shown >= 0) _shown++;
            }
            _age++;
            (_red, _green, _blue) = ((int)_tracks[Red].Value & 0xFF, (int)_tracks[Red + 1].Value & 0xFF, (int)_tracks[Red + 2].Value & 0xFF);
            _alpha = (_layer.Kind == EffectLayerKind.Spiral ? Seen : (int)_tracks[Alpha].Value) & 0xFF;
            _drawn = true;
        }

        private void Fly(EffectSpray p)
        {
            Vector3 move;
            if (_layer.Kind == EffectLayerKind.Spark)
            {
                float gain = (_all.Whim(p.ClimbWhim) + p.Climb) * Cent;
                float Axis(float at, ref float speed) { int side = at < 0 ? -1 : 1; speed += side * gain; return (side * _all.Whim(p.RiseWhim) + speed) * Cent; }
                var speed = Speed;
                move = new Vector3(Axis(At.X, ref speed.X), Axis(At.Y, ref speed.Y), Axis(At.Z, ref speed.Z)) * _all._scale;
                Speed = speed;
            }
            else
            {
                Speed.Y += (_all.Whim(p.ClimbWhim) + p.Climb) * Cent;
                move = new Vector3(Speed.X, _all.Whim(p.RiseWhim) + Speed.Y, Speed.Z) * Cent;
                if (_layer.Kind == EffectLayerKind.Spiral) move = _drift += move; // what spins goes back to its circle every time
                move *= _all._scale;
            }
            At += Tilted(move, p.TiltX, p.TiltY, p.TiltZ);
            if (_layer.Kind != EffectLayerKind.Spiral) At.Y -= p.Sinks * Cent * _all._scale;
            if (SwayNow + SwaySpeed > SwayMost || SwayNow + SwaySpeed < -SwayMost) SwaySpeed = -SwaySpeed;
            SwayNow += SwaySpeed;
            At.X += SwaySpeed;
        }

        public override IEnumerable<EffectQuad> Quads(Matrix4x4 camera)
        {
            int alpha = _alpha;
            if (alpha == 0 || !_drawn || _layer.Pictures.Length == 0) yield break;
            var spray = _layer.Spray;
            var turn = _base;
            if (_layer.Kind == EffectLayerKind.Spark) Aim(spray!.Facing, ref turn);

            // The last one written in the game is the first one applied: here it goes from the rectangle's corner to the scene.
            float size = _tracks[Size].Value;
            var pivot = new Vector3(_layer.Pivot.X, _layer.Pivot.Y, 0) * Tenth;
            var m = Matrix4x4.CreateTranslation(pivot) * Matrix4x4.CreateScale(size * _tracks[Wide].Value, size * _tracks[High].Value, 1) * Matrix4x4.CreateTranslation(-pivot * _all._scale);
            if (spray is not { Rigid: true })
            {
                m *= Matrix4x4.CreateTranslation(new Vector3(_layer.Shift.X, _layer.Shift.Y, 0) * Tenth);
                m *= Matrix4x4.CreateRotationZ(-Radians((int)_tracks[Turn].Value));
                m *= Turning((int)_tracks[Tilt].Value, (int)_tracks[Tilt + 1].Value, (int)_tracks[Tilt + 2].Value);
            }
            bool turned = spray != null && !_layer.Standing;
            if (turned) m *= Turning(0, 0, (int)turn.Z);
            else if (_layer.Kind == EffectLayerKind.Spiral)
                m *= Turning(spray!.LeanY, 90 - Angle, 0) * Turning(0, Turned, 0) * Turning((int)turn.X - spray.TiltX, (int)turn.Y - spray.TiltY, (int)turn.Z - spray.TiltZ);
            else m *= Turning((int)turn.X, (int)turn.Y, (int)turn.Z);
            m *= Matrix4x4.CreateTranslation(At + Carry);
            if (_layer.Carried) m *= Matrix4x4.CreateTranslation(0, 0, -Ahead) * camera;
            var facing = camera;
            facing.Translation = default;
            facing = Matrix4x4.Transpose(facing); // the view, not its inverse: measured in the original with the camera turned (0x001AB084)
            // The game's corners have y downwards, and it flips it only after turning them with the camera (0x001AB3FC).
            Vector3 Corner(float x, float y)
            {
                if (!turned) return Vector3.Transform(new Vector3(x, y, 0), m);
                var c = Vector3.Transform(new Vector3(x, -y, 0), facing);
                return Vector3.Transform(new Vector3(c.X, -c.Y, c.Z), m);
            }
            EffectQuad Of(int picture, float much) => new(_layer.Pictures[picture].Name, _layer.Blend, _layer.Over, _red, _green, _blue,
                (int)MathF.Round(alpha * Math.Clamp(much, 0, 1)), Corner(-0.5f, 0.5f), Corner(-0.5f, -0.5f), Corner(0.5f, 0.5f), Corner(0.5f, -0.5f));
            var (next, gone) = _all.Dissolves ? Coming() : (_picture, 0);
            if (next == _picture || gone <= 0) { yield return Of(_picture, 1); yield break; }
            // What is added to the scene changes in proportion, and the light stays the same; what covers it stays whole until the other is there.
            bool covers = _layer.Blend == EffectBlend.Mix;
            yield return Of(_picture, covers ? 2 - 2 * gone : 1 - gone);
            yield return Of(next, covers ? 2 * gone : gone);
        }

        /// <summary>The drawing that comes after this one, and how far along the way it is.</summary>
        private (int Next, float Gone) Coming()
        {
            if (_layer.Pictures.Length < 2 || _shown < 0 || _layer.Pictures[_picture].Lasts is var lasts && lasts < 2) return (_picture, 0);
            int next = _picture + 1 < _layer.Pictures.Length ? _picture + 1 : _layer.Loops ? 0 : _picture;
            return (next, Math.Clamp((_shown - 1) / (float)lasts, 0, 1));
        }

        /// <summary>Sparks point where they go (0x00195424): 2 along the way just covered, 1 by quadrant and speed.</summary>
        private void Aim(int how, ref Vector3 turn)
        {
            if (how == 2)
            {
                // 0x00195450: the arctangent in 65536ths of a turn, from zero up, minus a quarter; then whole truncated degrees, and the sign last
                float way = MathF.Atan2(At.Y - _was.Y, At.X - _was.X) * 32768 / MathF.PI;
                turn.Z = -((((int)(way < 0 ? way + 65536 : way) - 0x4000 & 0xFFFF) * 360) >> 16);
            }
            if (how != 1) return;
            int part = (int)Speed.Y == 0 ? 0 : 90 / (int)Speed.Y;
            turn.Z = At.Y > 0 ? At.X > 0 ? part : -part : At.X > 0 ? part + 90 : -part - 90;
            if (_layer.Standing) turn.X = At.Y > 0 ? At.Z > 0 ? -part : part : At.Z > 0 ? -part - 90 : part + 90;
        }
    }

    /// <summary>What emits the rectangles, fifty at most at a time.</summary>
    private sealed class Spray : Runner
    {
        private readonly EffectPlay _all;
        private readonly EffectLayer _layer;
        private readonly EffectSpray _p;
        private readonly Vector3 _at;
        private readonly List<Board> _boards = new();
        private readonly int _radius, _endRadius;
        private Track _count, _alpha, _turn;
        private int _age, _times, _thrown;
        private float _wider;

        public Spray(EffectPlay all, EffectLayer layer, Vector3 at, int times)
        {
            (_all, _layer, _p, _at, _times) = (all, layer, layer.Spray!, at, times);
            (_radius, _endRadius) = ((int)(_p.Radius * all._scale), (int)(_p.EndRadius * all._scale));
            Begin();
        }

        private void Begin()
        {
            (_count, _alpha, _turn, _age, _thrown, _wider) = (default, default, default, 0, 0, 0);
            _alpha.Value = _p.Emissions[0].Alpha;
        }

        public override void Step()
        {
            if (_age == _p.Lasts)
            {
                if (--_times > 0) { Begin(); return; }
                Gone = true;
                foreach (var b in _boards) b.Gone = true; // when it ends, what it emitted disappears too (0x00193080)
                return;
            }
            for (int due = (int)_count.Value - _thrown; due > 0; due--, _thrown++) Throw();
            Fill();
            if (_alpha.Step()) _alpha.Begin(k => (_p.Emissions[k].AlphaAt, _p.Emissions[k].Alpha));
            if (_turn.Step()) _turn.Begin(k => (_p.Emissions[k].TurnAt, _p.Emissions[k].Turn));
            if (_layer.Kind == EffectLayerKind.Spiral)
            {
                if (_p.Lasts != 0) _wider += (_endRadius - _radius) / (float)_p.Lasts * Cent;
                var carry = Ringed(new Vector3(_wider, 0, 0), _p.TiltX, _p.TiltY, _p.TiltZ);
                foreach (var b in _boards)
                {
                    b.Carry = Vector3.Transform(carry, Matrix4x4.CreateRotationY(-Radians(b.Angle - b.Turned)));
                    (b.Seen, b.Turned) = ((int)_alpha.Value, (int)_turn.Value);
                    var round = Vector3.Transform(new Vector3(b.RadiusWhim + _radius * Cent, 0, 0), Matrix4x4.CreateRotationY(Radians(b.Angle - b.Turned)));
                    b.At = Ringed(round, _p.TiltX, _p.TiltY, _p.TiltZ) + _at;
                }
            }
            _age++;
        }

        // The curve of how many says, stretch by stretch, how many to emit: the rise starts from zero and reaches the number of the key that it comes from.
        private int _part, _partAge = -1, _partLasts;
        private void Fill()
        {
            if (_age == 0) { (_part, _partAge) = (0, 0); Reach(); _count.Value = 0; }
            if (_part >= 4) return;
            if (++_partAge > _partLasts) { (_partAge, _thrown, _count.Value) = (0, 0, 0); Reach(); return; }
            float most = _p.Emissions[_from].Count;
            if (_partLasts > 0) _count.Value = Math.Min(most, _count.Value + most / _partLasts);
        }

        private int _from;
        private void Reach()
        {
            for (int next = _part + 1; next < 4; next++)
            {
                _partLasts = _p.Emissions[next].CountAt - _p.Emissions[_part].CountAt;
                if (_partLasts <= 0) continue;
                (_from, _part) = (_part, next);
                return;
            }
            (_part, _partLasts) = (4, 0);
        }

        private void Throw()
        {
            var one = new Board(_all, _layer, _at, 1);
            _boards.RemoveAll(b => b.Gone);
            if (_boards.Count >= Most) { _boards[0].Gone = true; _boards.RemoveAt(0); }
            _boards.Add(one);
            _all._running.Add(one);
            // The draws in the game's order: spirals sway before choosing the place, smoke and sparks after.
            if (_layer.Kind == EffectLayerKind.Smoke) one.At.X += _all.Whim(_radius, 100, either: true);
            int least = (int)(_p.Smallest * 10);
            one.Grow(_all._random.Next(Math.Min(least, 10), Math.Max(least, 10) + 1) / 10f);
            one.Speed = new Vector3(0, _p.Rise, 0);
            if (_layer.Kind == EffectLayerKind.Spiral) Sway(one);
            switch (_layer.Kind)
            {
                case EffectLayerKind.Spiral:
                    one.RadiusWhim = _all.Whim(_p.RadiusWhim, 100);
                    if (_p.Spread == 0) { one.Angle = Spoke * -45; Spoke = (Spoke + 1) % 8; }
                    else one.Angle = _p.Spread == 1 ? _all._random.Next(9) * -45 : _thrown * -45; // 0x001C2E38
                    break;
                case EffectLayerKind.Spark:
                    int speed = _p.Rise - _p.Slowest;
                    if (_p.ConeX == 180 && _p.ConeZ == 180)
                    {
                        var off = new Vector3(_all.Whim(_radius, 100, true), _all.Whim(_radius, 100, true), _all.Whim(_radius, 100, true));
                        one.At += off;
                        float Away(float side) => (side < 0 ? -1 : 1) * (_p.Slowest + _all.Whim(speed));
                        one.Speed = new Vector3(Away(off.X), Away(off.Y), Away(off.Z));
                    }
                    else
                    {
                        var (sinX, cosX) = Circle(_all.Whim(_p.ConeX, either: true));
                        var (sinZ, cosZ) = Circle(_all.Whim(_p.ConeZ, either: true));
                        var way = new Vector3(-sinZ * cosX, cosZ * cosX, sinX);
                        one.At += way * _all.Whim(_radius, 100);
                        one.Speed = way * (_p.Slowest + _all.Whim(speed));
                    }
                    break;
            }
            if (_layer.Kind != EffectLayerKind.Spiral) Sway(one);
        }

        private void Sway(Board one)
        {
            one.SwayMost = _all.Whim(_p.SwayWhim, 100) + _p.Sway * Cent;
            one.SwaySpeed = _p.SwaySpeed / 100f * (_all._random.Next(2) == 0 ? -1 : 1);
        }

    }

    // Sine and cosine as the game has them (table at 0x00407FC0, read by 0x00193658): 256 entries per turn, each with the step to the next one. The last bit
    // matters: at exactly 45 degrees it decides which whole degree a drawing that follows its motion is turned to, and at 90 zero is really zero, which decides
    // which way a spark goes.
    private static readonly (float Sin, float Cos, float SinStep, float CosStep)[] Round = Enumerable.Range(0, 256).Select(i =>
    {
        static double At(Func<double, double> wave, int i) => i % 64 == 0 ? Math.Round(wave(i * Math.PI / 128)) : wave(i * Math.PI / 128);
        return ((float)At(Math.Sin, i), (float)At(Math.Cos, i), (float)(At(Math.Sin, i + 1) - At(Math.Sin, i)), (float)(At(Math.Cos, i + 1) - At(Math.Cos, i)));
    }).ToArray();
    public static (float Sin, float Cos) Circle(float degrees)
    {
        float at = MathF.Abs(degrees) * (256 / 360f);
        int whole = (int)at, i = whole & 0xFF;
        var a = Round[i];
        float sin = a.Sin + (at - whole) * a.SinStep;
        return (degrees < 0 ? -sin : sin, a.Cos + (at - whole) * a.CosStep);
    }

    private static float Radians(float degrees) => degrees * MathF.PI / 180;

    /// <summary>Un vettore girato attorno a x, poi y, poi z (0x002916D8).</summary>
    private static Vector3 Tilted(Vector3 v, int x, int y, int z) =>
        Vector3.Transform(v, Matrix4x4.CreateRotationX(Radians(x)) * Matrix4x4.CreateRotationY(Radians(y)) * Matrix4x4.CreateRotationZ(Radians(z)));

    /// <summary>The same, but around z, then y, then x: this is how the circles of the spirals stand (0x0032AF68).</summary>
    private static Vector3 Ringed(Vector3 v, int x, int y, int z) =>
        Vector3.Transform(v, Matrix4x4.CreateRotationZ(Radians(z)) * Matrix4x4.CreateRotationY(Radians(y)) * Matrix4x4.CreateRotationX(Radians(x)));

    /// <summary>A rectangle's turns, in the opposite direction and in the order z, x, y (0x0028640C).</summary>
    private static Matrix4x4 Turning(int x, int y, int z) =>
        Matrix4x4.CreateRotationZ(-Radians(z)) * Matrix4x4.CreateRotationX(-Radians(x)) * Matrix4x4.CreateRotationY(-Radians(y));
}
