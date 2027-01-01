using System;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>A drawing that moves according to a <see cref="MotionPack"/>: position, transparency and size each go on their own (0x002BF9F0).</summary>
public sealed class SpriteMover
{
    private readonly MotionPack _pack;
    private MotionBeat[] _move = Array.Empty<MotionBeat>();
    private Track _x, _y, _seen = new() { Value = 1 }, _scale = new() { Value = 1 };

    private struct Track
    {
        public float Value;
        public Stretch? On;
        public bool Back;
        public int Step, Beat;

        public void Take(Stretch on, bool back) => (On, Back, Step, Value) = (on, back, 0, back ? on.To : on.From);
        /// <returns>True when the stretch is over and wants another one. Getting there costs one more step.</returns>
        public bool Goes()
        {
            if (On is not { } on) return false;
            if (Step < on.Steps) { Value += (on.To - on.From) * (Back ? -1 : 1) / on.Steps; Step++; return false; }
            if (on.Loops) { (Value, Step) = (Back ? on.To : on.From, 0); return false; }
            Value = Back ? on.From : on.To;
            return true;
        }
    }

    public SpriteMover(MotionPack pack) => _pack = pack;

    /// <summary>In whole points: the game keeps the position in 4096ths and draws with the integer part only (0x002BEF70, 0x002BEF7C, 0x003883C0).</summary>
    public Vector2 At => new(Whole(_x.Value), Whole(_y.Value));
    private static float Whole(float v) => MathF.Floor(v + 0.001f); // its steps are truncated, and stay a hair above
    public float Seen { get => _seen.Value; set => _seen.Value = value; }
    public float Scale => _scale.Value;
    /// <summary>It has nothing left to do.</summary>
    public bool Rests => _x.On == null && _seen.On == null && _scale.On == null;

    /// <summary>Starts a motion. What the motion does not touch stays as it is, and a stretch already under way goes to its end.</summary>
    public void Plays(int move)
    {
        _move = _pack.Moves[move];
        (_x.Beat, _y.Beat, _seen.Beat, _scale.Beat) = (0, 0, 0, 0);
        var first = _move[0];
        if (first.Place >= 0) (_x, _y) = (Of(_x, _pack.Places[first.Place].X, first.PlaceBack), Of(_y, _pack.Places[first.Place].Y, first.PlaceBack));
        if (first.Seen >= 0) _seen = Of(_seen, _pack.Seen[first.Seen], first.SeenBack);
        if (first.Scale >= 0) _scale = Of(_scale, _pack.Scales[first.Scale], first.ScaleBack);
    }

    private static Track Of(Track track, Stretch on, bool back) { track.Take(on, back); return track; }

    public void Step()
    {
        if (_x.Goes() | _y.Goes())
        {
            if (Next(ref _x, b => b.Place) is { } b) { _x.Take(_pack.Places[b.Place].X, b.PlaceBack); _y.Take(_pack.Places[b.Place].Y, b.PlaceBack); }
            else _x.On = _y.On = null;
        }
        if (_seen.Goes()) { if (Next(ref _seen, b => b.Seen) is { } b) _seen.Take(_pack.Seen[b.Seen], b.SeenBack); else _seen.On = null; }
        if (_scale.Goes()) { if (Next(ref _scale, b => b.Scale) is { } b) _scale.Take(_pack.Scales[b.Scale], b.ScaleBack); else _scale.On = null; }
    }

    private MotionBeat? Next(ref Track track, Func<MotionBeat, int> which)
    {
        if (which(_move[track.Beat]) == -1) return null;
        int then = which(_move[++track.Beat]);
        if (then == -2) track.Beat = 0;
        return then is -1 or -3 ? null : _move[track.Beat];
    }
}
