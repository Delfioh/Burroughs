using System;
using System.Numerics;

namespace Burroughs.Field;

/// <summary>Where you look from: height of what is looked at, of the eye, distance. The game has eleven.</summary>
public readonly record struct FieldView(float Look, float Eye, float Distance, float Side = 0)
{
    /// <summary>Those of the dungeons, read from memory in Naraku: the third, fourth and fifth of the table at camera + 0xC8. The D-pad changes them.</summary>
    public static readonly FieldView[] Dungeons = { new(150, 170, 420), new(100, 220, 380), new(150, 160, 150, 40) };
    public static FieldView Dungeon => Dungeons[0];
    /// <summary>The second of the table (0x002DF584), over the shoulder: while Burroughs asks whether to go ahead.</summary>
    public static readonly FieldView Shoulder = new(145, 165, 130, 40);
    /// <summary>The world map one (0x001D4828): very high up, with the city below.</summary>
    public static readonly FieldView World = new(150, 2800, 2000);
}

/// <summary>
/// The camera of a dungeon: it turns with L and R, goes back behind the walker by itself (0x002D1DA0), and moves
/// closer when there is a wall in the way (0x00276CAC). One call at every step of the <see cref="Walker"/>, which goes between the two methods.
/// </summary>
public sealed class FieldCamera
{
    /// <summary>Degrees of field of view, vertical: read from memory.</summary>
    public const float FieldOfView = 42;

    /// <summary>And on the world map.</summary>
    public const float WorldFieldOfView = 40;

    private const float Closest = 45, Quickest = 7, Climb = 20, Swing = 12, Lowest = 5, Highest = 350;
    private const int Rests = 10, Listens = 6;

    public FieldView View { get; set; }
    public float Opening => _world ? WorldFieldOfView : _frame.Opening;
    private readonly bool _world;
    private readonly PlaceView _frame;
    /// <summary>The direction it looks in, in degrees.</summary>
    public float Angle { get; private set; }
    public Vector3 Eye { get; private set; }
    public Vector3 Look { get; private set; }

    private float _slope, _turn, _follow, _distance, _widen, _rise, _behind;

    // The second stick does not come from the game: the 3DS had none. Measures and rules are those tried in the original (overrides/camera.c, docs/pocky/TELECAMERA.md).
    private const float Glides = 5, WorldGlides = 3.5f, Tilts = 3.5f, Eases = 0.35f, Levels = 0.75f;
    /// <summary>For how many steps, after the stick is released, it does not go back behind the walker by itself.</summary>
    private const int HandsOff = 60;
    private Vector2 _glide;
    private float _tilt;
    private int _handsOff;
    private bool _levels;

    /// <summary>How far the second stick is tilted, from -1 to 1: right and up. At rest, the camera is in every way the game's.</summary>
    public Vector2 Glide { get; set; }

    /// <summary>Degrees more or less than where the game keeps it.</summary>
    public float Tilt => _tilt;

    /// <summary>How many degrees the stick turns it in this step; it starts and stops gradually.</summary>
    private float Steer(bool turning)
    {
        _glide += (Glide - _glide) * Eases;
        if (Glide == Vector2.Zero && _glide.Length() < 0.02f) _glide = Vector2.Zero;
        if (turning) (_levels, _handsOff) = (true, 0);
        else if (_glide.Y != 0) _levels = false;
        if (_levels) { _tilt *= Levels; if (MathF.Abs(_tilt) < 0.2f) (_tilt, _levels) = (0, false); }
        else _tilt -= _glide.Y * Tilts; // pushing up looks up: the eye goes down
        var (least, most) = Leeway;
        _tilt = Math.Clamp(_tilt, least, most);
        if (turning) return 0;
        if (_glide != Vector2.Zero) _handsOff = HandsOff; else if (_handsOff > 0) _handsOff--;
        return -_glide.X * (_world ? WorldGlides : Glides);
    }

    private const float Degrees = 180 / MathF.PI;
    private static float Pitch(FieldView v) => MathF.Atan2(v.Eye - v.Look, v.Distance) * Degrees;
    private (float Least, float Most) Leeway => (MathF.Min(0, (_world ? 5 : -20) - Pitch(View)), MathF.Max(0, (_world ? 70 : 45) - Pitch(View)));

    /// <summary>
    /// The framing with the eye higher or lower, at the same distance. The game keeps the eye between 5 and 350 above the feet: near those limits it moves closer instead of stopping, and less is seen
    /// of what nobody ever built.
    /// </summary>
    private FieldView Tilted(FieldView view)
    {
        if (_tilt == 0 || _frame.Arena && !_world) return view;
        var (sin, cos) = MathF.SinCos((Pitch(view) + _tilt) / Degrees);
        float far = new Vector2(view.Distance, view.Eye - view.Look).Length(), height = far * sin;
        if (!_world)
        {
            if (_tilt > 0 && height > Highest - 5 - view.Look && view.Look < Highest - 5) far *= (Highest - 5 - view.Look) / height;
            if (_tilt < 0 && height < 12 - view.Look && view.Look > 12) far *= (12 - view.Look) / height;
        }
        return view with { Eye = view.Look + far * sin, Distance = far * cos };
    }

    private FieldView Framed => _shot ?? Tilted(View);
    private int _swing, _rest, _gripped;
    private bool _following, _cut, _gone;

    /// <summary>The last step moved it all at once: no blending.</summary>
    public bool Jumped { get; private set; }

    /// <summary>Which of the three distances, from 0.</summary>
    public int Zoom { get; private set; }

    /// <summary>A framing wanted by whoever is telling the story, in place of the one chosen with the D-pad; null lets it go (0x002735C8). It gets there by an eighth per step (0x00277830).</summary>
    public void Hold(FieldView? shot)
    {
        if (_world) return; // the world map does not look at it
        _shot = shot;
        (_following, _follow, _rest) = (false, 0, Rests);
    }
    public bool Held => _shot != null;
    private FieldView? _shot;

    /// <summary>D-pad right goes to the next one, left to the previous one, wrapping around; all at once (0x002D2354).</summary>
    public void Closer(int by)
    {
        if (_world || by == 0 || _frame.Arena) return; // 0x002D2338
        Zoom = (Zoom + by + FieldView.Dungeons.Length) % FieldView.Dungeons.Length;
        View = _frame.Views[Zoom];
        _cut = true;
    }

    public FieldCamera(Ground ground, Walker walker, float angle, int zoom = 0)
    {
        Angle = angle;
        _world = walker.World;
        Zoom = Math.Clamp(zoom, 0, FieldView.Dungeons.Length - 1);
        _frame = ground.Frame;
        View = _world ? FieldView.World : _frame.Views[Math.Min(Zoom, _frame.Views.Length - 1)];
        _rest = Rests;
        Place(ground, walker, true);
    }

    private const float WorldTurn = 3, WorldSwing = 15, North = 180, HighestLook = 1200, HighestEye = 2800;

    /// <summary>
    /// 0x0026617C: no chasing sideways, the height of the eye catches up by half per step, and a building in the way brings it closer. The building is looked for on the plane, at the height of the eye
    /// (0x00266290): moving closer does not lower it. In one alley of Tokyo walls do not count: there it would always be right on top.
    /// </summary>
    private void PlaceHigh(Ground ground, Vector3 at, bool cut)
    {
        var view = Tilted(View);
        var look = new Vector3(at.X, MathF.Min(at.Y + view.Look, HighestLook), at.Z);
        var back = at - Turn.Forward(Angle) * view.Distance;
        var eye = new Vector3(back.X, MathF.Min(at.Y + view.Eye, HighestEye), back.Z);
        bool alley = at.X is > -11724 and < -10700 && at.Z is > -11000 and < -9900;
        var above = look with { Y = eye.Y };
        var seen = alley ? eye : ground.Screened(eye, above);
        float distance = (seen - above).Length();
        var away = distance > 0.0001f ? (seen - above) / distance : -Vector3.UnitZ * 0.1f; // 0x002663D4
        if (cut || _distance >= distance) (_distance, _widen) = (distance, 0);
        else
        {
            _widen = MathF.Min(100, _widen + 10);
            _distance = MathF.Min(distance, _distance + _widen);
        }
        var to = above + away * _distance;
        Look = look;
        Eye = cut ? to : to with { Y = Eye.Y + (to.Y - Eye.Y) * 0.5f };
    }

    /// <summary>Before the step.</summary>
    /// <param name="buttons">1 with R held, −1 with L, 0 with neither.</param>
    /// <param name="grip">L and R held together.</param>
    /// <param name="back">B just pressed: like L and R together, it puts the camera back behind the walker.</param>
    public void Rotate(Ground ground, Walker walker, int buttons, bool grip = false, bool back = false)
    {
        if (_world) { RotateHigh(grip ? -1 : buttons, grip, back); if (Steer(_swing != 0) is not 0 and var by) Angle = Turn.Whole(Angle + by); return; } // the game looks at L first
        _gripped = grip ? _gripped + 1 : 0;
        if (!grip && buttons == 0) _gone = false;
        if (_rest > 0) _rest--;
        bool free = walker.Slash < 0;
        if (_swing == 0 && _rest == 0 && free && (back || _gripped > 1 && !_gone)) Return(walker.Heading);
        if (_swing != 0)
        {
            (_following, _follow) = (false, 0);
            if (MathF.Abs(Turn.Between(Angle, _behind)) > Swing + 0.5f) Angle += _swing * Swing;
            else (Angle, _swing, _rest, _gone) = (_behind, 0, Rests, true);
            Angle = (Angle + 360) % 360;
            Steer(true);
            Lean(ground, walker);
            return;
        }
        float steer = Steer(false);
        if (grip) buttons = -1; // the game looks at L first
        if (_rest > Listens || !free) buttons = 0;
        if (buttons != 0) _turn = Approach(_turn, buttons > 0 ? -Quickest : Quickest, 1);
        else if (_turn != 0) _turn = Approach(_turn, 0, 3);
        if (steer != 0 && buttons == 0) _turn = 0;
        Angle += _turn + steer;
        if (Angle < 0) Angle += 360;
        if (Angle >= 360) Angle -= 360;
        if (_handsOff > 0) (_following, _follow) = (false, 0); else Follow(ground, walker);
        Lean(ground, walker);
    }

    /// <summary>
    /// 0x00264368: three degrees per step, no momentum. B, or L and R held together, bring it back to north, fifteen degrees per step: not behind Flynn. Once there, for
    /// four steps it does not listen, and for ten it does not start again.
    /// </summary>
    private void RotateHigh(int buttons, bool grip, bool back)
    {
        _gripped = grip ? _gripped + 1 : 0;
        if (_rest > 0) _rest--;
        if (_swing == 0)
        {
            if (buttons == 0) _gone = false;
            if (_rest == 0 && (back || _gripped > 1 && !_gone)) (_swing, _behind) = (Turn.Between(Angle, North) < 0 ? -1 : 1, North);
        }
        if (_swing != 0)
        {
            if (MathF.Abs(Turn.Between(Angle, _behind)) > WorldSwing + 0.5f) { Angle += _swing * WorldSwing; return; }
            (Angle, _swing, _rest, _gone) = (_behind, 0, Rests, true);
        }
        else if (_rest <= Listens) Angle -= buttons * WorldTurn;
        Angle = (Angle + 360) % 360;
    }

    /// <summary>
    /// How much to raise the eye for the slope. The game decides it at the end of the camera's turn (0x002D27E8), before the step: done afterwards, on a ladder
    /// the eye starts one step late. Replayed against the original in twelve areas.
    /// </summary>
    private void Lean(Ground ground, Walker walker) =>
        _slope = ground.Rise(walker.Shown, walker.Shown - Turn.Forward(Angle) * Framed.Distance, walker.Body);

    /// <summary>0x002D203C: twelve degrees per step, and from more than a hundred it starts already at 45 from the end.</summary>
    private void Return(float heading)
    {
        float turn = Turn.Between(Angle, heading);
        (_turn, _behind, _swing) = (0, heading, turn < 0 ? -1 : 1);
        if (MathF.Abs(turn) < 100) return;
        Angle = Turn.Whole(heading - _swing * 45);
        _cut = true;
    }

    private void Follow(Ground ground, Walker walker)
    {
        float turn = Turn.Between(Angle, walker.Heading), size = MathF.Abs(turn);
        // Someone coming toward the camera does not make it turn: at half a turn it would not know which way to go.
        if (!walker.Moving || size > 170) _following = false;
        else if (size > 20) _following = true;
        if (!_following) { _follow = 0; return; }

        var up = new Vector3(0, 150, 0);
        var ahead = Turn.Forward(walker.Heading);
        bool hidden = ground.Blocked(walker.Shown + ahead * 80 + up, Eye);
        bool facingWall = ground.Blocked(walker.Shown + ahead * 300 + up, walker.Shown + up);
        // The farther off it is the faster it goes, up to 120 degrees; from there it slows down, because it is about to have to pick a side.
        float wanted = size < 60 ? size / 30 : (size < 120 ? size : 120 - (size - 120) * 2) * 0.05f;
        if (hidden) _follow = Approach(_follow, Math.Clamp(wanted, 1, 6), facingWall ? 0.3f : 1, 0.3f);
        else _follow = Approach(_follow, Math.Clamp(wanted, 0.1f, 5), 0.15f, 0.3f);

        if (size < _follow) { Angle = walker.Heading; _following = false; _follow = 0; }
        else Angle += turn < 0 ? -_follow : _follow;
    }

    /// <summary>Someone jumping a gap: at each step it turns a fifth of the way toward where they are going, and stays behind them (0x003079F0). The slope stays as before: the game does not recompute it here.</summary>
    public void Trail(Ground ground, Walker walker, float way)
    {
        Angle = Turn.Whole(Angle + Turn.Between(Angle, way) * 0.2f);
        Place(ground, walker);
    }

    /// <summary>After the step.</summary>
    /// <param name="cut">True when you arrive in a place: no chasing.</param>
    public void Place(Ground ground, Walker walker, bool cut = false)
    {
        var at = walker.Shown;
        if (_world) { PlaceHigh(ground, at, cut); return; }
        Jumped = cut |= _cut;
        _cut = false;
        var view = Framed;
        var side = Turn.Forward(Angle - 90) * view.Side;
        var look = at + new Vector3(0, view.Look, 0) + side;
        var back = at - Turn.Forward(Angle) * view.Distance;
        // On a ladder the eye goes up and down with the slope, but stays just as far (0x002773EC).
        if (cut) Lean(ground, walker);
        float rise = _slope - _rise;
        _rise += cut ? rise : Math.Clamp(rise, -Climb, Climb);
        float full = new Vector2(view.Distance, view.Eye - view.Look).Length();
        var eye = look + Vector3.Normalize(back + new Vector3(0, Math.Clamp(view.Eye + _rise, Lowest, Highest), 0) + side - look) * full;
        if (_frame.Arena)
        {
            // Four arenas (mark +0x2B8): the height is the one of the place, walls do not count, and the eye catches up by two thirds vertically too (0x00277A30).
            var high = eye with { Y = _frame.Height(at, eye, Angle) };
            if (_shot != null && !cut) { Look += (look - Look) / 8; Eye += (high - Eye) / 8; return; }
            Look = look;
            Eye = cut ? high : Eye + (high - Eye) * (2 / 3f);
            return;
        }
        var seen = ground.Shorten(eye, look);
        float distance = (seen - look).Length();
        var away = distance > 0.0001f ? (seen - look) / distance : (eye - look) / full;
        if (distance > full) { distance = full; away = (eye - look) / full; }
        if (distance < Closest) { distance = Closest; away = (eye - look) / full; }

        // A wall brings it closer all at once; when the wall ends, it goes back gaining speed.
        if (cut || _distance >= distance) { _distance = distance; _widen = 0; }
        else
        {
            _widen = MathF.Min(40, _widen + 8);
            _distance = MathF.Min(distance, _distance + _widen);
        }
        var to = look + away * _distance;
        if (_shot != null && !cut)
        {
            Look += (look - Look) / 8;
            Eye += (to - Eye) / 8;
            return;
        }
        Look = look;
        Eye = cut ? to : Eye + (to - Eye) * new Vector3(2 / 3f, 1 / 3f, 2 / 3f);
    }

    private static float Approach(float value, float goal, float by) => Approach(value, goal, by, by);

    private static float Approach(float value, float goal, float up, float down) =>
        value < goal ? MathF.Min(goal, value + up) : MathF.Max(goal, value - down);
}
