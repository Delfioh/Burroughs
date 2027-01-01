using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>The buttons used in front of a passage: A, D-pad up and down, B.</summary>
[Flags]
public enum Press { None = 0, Act = 1, Up = 2, Down = 4, Back = 8, Left = 16, Right = 32 }

/// <summary>The gestures of whoever passes: the number is that of the animation.</summary>
public enum Gesture { Stand = 0, Jump = 5, Swept = 6, Land = 7, Crawl = 8, Leap = 13, Reach = 14, Ascend = 15, Descend = 16, Walk = 18, Climb = 21, Rise = 27, LookUp = 28, LookDown = 29 }

/// <summary>What is heard in a step: a rustle of clothes, a foot, the takeoff of a jump with the voice, the landing with the voice, grabbing a ladder, one of its rungs, the void you fall into, a column of light coming on, a passage that pulls, and someone ending up inside it.</summary>
public enum Noise { None, Rustle, Foot, Leaves, Lands, Grips, Rung, Plunges, Lifts, Pulls, Swept }

/// <summary>Where a ladder ends at the top, and which way it faces.</summary>
public sealed record Ladder(int Map, int Part, Vector3 Top, float Facing)
{
    /// <summary>The closest one; whoever goes up wants the top at least 20 above them (0x002C8B2C).</summary>
    public static Ladder? Near(IEnumerable<Ladder>? all, Vector3 from, bool up) =>
        all?.Where(l => !up || l.Top.Y >= from.Y + 20).MinBy(l => (int)Vector3.Distance(l.Top, from));

    /// <summary>Figures 2 and 10, which are ladders, and mark 102, which is where the ladder is already in the model of the place.</summary>
    public static IEnumerable<Ladder> Of(IEnumerable<Board> all, int map, int part) =>
        all.Where(b => b.Map == map && b.Part == part && b.Figure is (2 or 10 or 102)).Select(b => new Ladder(map, part, b.At, b.Facing));
}

/// <summary>
/// Someone passing from one point of the map to another, thirty steps a second. A door opens with A and a boundary is simply crossed;
/// in front of a crawlway, a ledge or a jump instead you first take up a pose, with D-pad down or up (read in 0x001B9670), and then A goes
/// or B gives up. The timings and the framings are measured in the original, passage by passage.
/// </summary>
public sealed class Passage
{
    private enum Stage { Posing, Waiting, Going, Arriving, Leaving, Done }

    /// <summary>At which step of the gesture the dark begins, when the place changes and how long after you are free again.</summary>
    private readonly record struct Course(Gesture Gesture, int Dark, int Cross, Gesture Arrival, int Free, int Begins);
    private static readonly Course
        Walking = new(Gesture.Walk, 1, 18, Gesture.Stand, 1, 0),
        Opening = new(Gesture.Stand, 2, 22, Gesture.Stand, 1, 0),
        Crawling = new(Gesture.Crawl, 22, 59, Gesture.Rise, 19, 2),
        Climbing = new(Gesture.Climb, 12, 30, Gesture.Rise, 19, 2),
        Ascending = new(Gesture.Ascend, Clings + 30, Clings + 48, Gesture.Rise, 19, Clings),
        Descending = new(Gesture.Descend, Clings + 30, Clings + 48, Gesture.Stand, 4, Clings),
        Falling = new(Gesture.Jump, 53, 71, Gesture.Land, 42, 2),
        Plunging = new(Gesture.Jump, int.MaxValue, LeavesGround + Closes + Closing + 2, Gesture.Jump, 1, 1),
        Lifting = new(Gesture.Stand, 95, 112, Gesture.Stand, 1, 0),
        Pulling = new(Gesture.Swept, 40, 57, Gesture.Land, 42, 0),
        Leaping = new(Gesture.Leap, int.MaxValue, LeapLasts, Gesture.Stand, 1, 1),
        Landing = new(Gesture.Jump, int.MaxValue, int.MaxValue, Gesture.Land, 38, 2);

    private const int Turns = 2, Frames = 10, Asks = 6, Gives = 7, LeavesGround = 21, Climbs = 12, Steps = 9, FrameStays = 7;
    /// <summary>
    /// The jump between two ledges lasts 41 steps (0x001BE850): ten of run-up, 18 in the air, then the landing (0x002719E8). The position goes in a straight
    /// line (0x002C9AD8): how high it rises is told by the animation.
    /// </summary>
    private const int LeapLasts = 41, LeapRises = 11, LeapFlies = 18;

    /// <summary>
    /// How much the dark grows at each step, and how much it drops: 16 out of 255 (read in the memory of the original, *(0x447A78)+0x34; it is switched on by 0x00273A98). After a
    /// door or a boundary you are free at once, and the light comes back while you walk.
    /// </summary>
    public const float Dims = 16 / 255f;

    /// <summary>
    /// A rung ladder (types 23 and 24: states 21 and 13, 0x002D47C8 and 0x002E9B20), twenty-four in all, done both ways. At the second step you find yourself attached:
    /// going up 250 below its top and 25 out, going down 142 below and 36. Then two units a step as long as it is dark.
    /// </summary>
    private const int Clings = 2, Climbed = 2, Below = 250, Under = 142, Outward = 25, Backward = 36;
    private readonly Ladder? _ladder;
    /// <summary>Which of the four sounds of a rung.</summary>
    public int Rung => _time - Clings & 3;

    /// <summary>
    /// A column of light (type 25, map 29; state 35, 0x00272ED4): Flynn stands in the middle and after twelve steps rises, slowly at first and then fast. The game has the positions in a table of 98 numbers
    /// (0x0040482C): it is a climb of 977 units in 119 steps, eased at both ends, of which the first part is seen.
    /// </summary>
    private const int Lights = 12, Climbing98 = 98, Eases = 119;
    private const float Heaven = 977.2f;
    /// <summary>
    /// A passage of map 22 (type 26, state 36, 0x00272FE4): it pulls Flynn to the center by a tenth per step, then takes him upward, by three more at each step. From areas 3 and 7, which are
    /// upside down, the camera flips over meanwhile; going to them, on arrival it is flipped and after thirty-five steps it straightens, ten degrees at a time (0x00307B7C, 0x00307C40, 0x00307D20).
    /// </summary>
    private const int Upturned = 35, Tilts = 10, Overturned = 67;
    private bool Inverted => Door.Part is 3 or 7;
    /// <summary>By how many degrees the camera is flipped.</summary>
    public float Roll { get; private set; }
    /// <summary>Which way is up for the camera: it turns around the axis closest to where Flynn is looking.</summary>
    public Vector3 Overhead
    {
        get
        {
            var (sin, cos) = MathF.SinCos(Roll * Turn.Radians);
            return (int)MathF.Round(Turn.Whole(Facing) / 90) % 2 == 1 ? new(0, cos, sin) : new(sin, cos, 0);
        }
    }

    /// <summary>
    /// A hole to jump into (type 28, state 17: 0x002EA4C0), twelve, all on map 21. You stop at 110; after A you jump in: up by 8, then 2 less at each step, and forward by a
    /// fortieth at a time. Twelve steps after the takeoff the void is heard (0x002EAAC8), after thirty-five the curtain closes in ten, and in the dark the hole's script starts.
    /// </summary>
    private const int Brink = 110, Whistles = 12, Closes = 35, Closing = 10;
    private readonly bool _hole;

    public Doorway Door { get; }
    public Landing To { get; }
    /// <summary>The landing is in the same area: nothing to load.</summary>
    public bool Near { get; }

    public Vector3 At { get; private set; }
    public float Facing { get; private set; }
    public Gesture Gesture { get; private set; }
    /// <summary>From 0 to 1.</summary>
    public float Dark { get; private set; }
    public Vector3 Eye { get; private set; }
    public Vector3 Look { get; private set; }
    /// <summary>The camera is moved by the passage; otherwise it is the usual one, behind the walker.</summary>
    public bool Framed { get; private set; }
    /// <summary>The sign is open, and waits for A.</summary>
    public bool Asking => _stage == Stage.Waiting;
    /// <summary>Posed in front of the passage, or already off: the yellow frame is visible.</summary>
    public bool Posed => _stage is Stage.Posing or Stage.Waiting || _stage == Stage.Going && (_ladder == null || _time < Clings) || _stage == Stage.Arriving && Near && _course.Gesture == Gesture.Jump && _time < FrameStays;
    /// <summary>
    /// The marks of the map are alive (0x49FB45): going on foot, opening a door or rising in a column of light turns them all off until you are on the other side; posing, on a ladder, in a jump or in a passage does not,
    /// and from the top of a ladder you already start examining the one above.
    /// </summary>
    public bool Lively => _stage != Stage.Going || Door.Kind is not (DoorwayKind.Along or DoorwayKind.Up or DoorwayKind.Down or DoorwayKind.Door or DoorwayKind.Seal or DoorwayKind.Portal);
    /// <summary>Those with their sign open are visible (0x49FB46): they go out at the first step after A (0x002E8E5C, 0x002EA84C), at the second on a ladder (0x002D4C24), and come back on arrival.</summary>
    public bool Offered => _stage != Stage.Going || Door.Kind == DoorwayKind.Leap || _time < (_ladder != null ? Clings : 1);
    /// <summary>In this step the camera cuts: no blending with where it was.</summary>
    public bool Cuts => _stage == Stage.Going && (_ladder != null && _time == Clings || Door.Kind == DoorwayKind.Portal && _time == 1);
    /// <summary>Which way the posing walker looks.</summary>
    public float Away => _away;
    /// <summary>True in one step only: whoever draws loads the other area and puts Flynn at the landing.</summary>
    public bool Crossing { get; private set; }
    /// <summary>What is heard in this step.</summary>
    public Noise Noise { get; private set; }
    /// <summary>In this step the dust rises around the feet (0x0027FD54).</summary>
    public bool Dusty { get; private set; }
    /// <summary>On landing the ground shakes: for how many steps and how much (0x002E97CC, 0x00271E88). Zero if nothing happens.</summary>
    public (int Steps, int By) Shock { get; private set; }
    public bool Over => _stage == Stage.Done;
    /// <summary>Whether it went through, or had second thoughts.</summary>
    public bool Through { get; private set; }

    private Stage _stage;
    private int _time;
    private readonly Course _course;
    private readonly Vector3 _pose;
    /// <summary>
    /// A manhole (0x00280054): it has no side of its own, you look at it from where you are. The game would like to put whoever arrives one meter from the hole, thirty per step, but it stops
    /// as soon as the push of the walls touches something (0x0027F6FC), and the floor is always there: it takes only one. Measured in the original from two distances. Gesture and dark are those of the crawlway.
    /// </summary>
    private readonly bool _manhole;
    private const int Stride = 30, Nearby = 60, Aside = 100, Drifts = 300, Settled = 8;
    private readonly float _away;
    private Vector3 _eyeFrom, _lookFrom;
    private Vector3 _target;
    private readonly Vector3 _from;
    private int _flown;
    private readonly Ground? _ground;
    private readonly Vector3 _eyeOld, _lookOld;

    /// <summary>What happens on pressing a button in front of this point; null if it is none of its business.</summary>
    public static Passage? Begin(Doorway door, Landing? to, Press press, Walker walker, FieldCamera camera, Ground? ground = null, IEnumerable<Ladder>? ladders = null)
    {
        if (door.Kind == DoorwayKind.Hole) to = new Landing(door.Map, door.Part, 0, door.At, door.Facing); // where you end up is known by its script
        if (to == null) return null;
        bool begins = door.Kind switch
        {
            DoorwayKind.Along or DoorwayKind.Up or DoorwayKind.Down or DoorwayKind.Warp => true,
            DoorwayKind.Door or DoorwayKind.Seal or DoorwayKind.Portal or DoorwayKind.Leap => press.HasFlag(Press.Act),
            DoorwayKind.Drop or DoorwayKind.DropFar or DoorwayKind.Crawl or DoorwayKind.CrawlToo or DoorwayKind.Hole => press.HasFlag(Press.Down),
            DoorwayKind.Climb or DoorwayKind.ClimbFar => press.HasFlag(Press.Up),
            _ => false,
        };
        return begins ? new Passage(door, to, walker, camera, ground, ladders) : null;
    }

    private Passage(Doorway door, Landing to, Walker walker, FieldCamera camera, Ground? ground, IEnumerable<Ladder>? ladders)
    {
        _ground = ground;
        (_eyeOld, _lookOld) = (camera.Eye, camera.Look);
        (Door, To, Near) = (door, to, door.ToMap == door.Map && door.ToPart == door.Part);
        (At, Facing) = (walker.Shown, walker.Facing);
        (Eye, Look, _eyeFrom, _lookFrom) = (camera.Eye, camera.Look, camera.Eye, camera.Look);
        _away = door.Kind != DoorwayKind.Leap ? Turn.Whole(door.Facing + 180) // the jumper looks where they land (0x002C9B24)
            : Turn.Whole(MathF.Atan2(to.At.X - walker.Shown.X, to.At.Z - walker.Shown.Z) / Turn.Radians);
        _hole = door.Kind == DoorwayKind.Hole;
        _manhole = _hole || door.Kind == DoorwayKind.CrawlToo;
        float came = Vector3.Distance(walker.Body, door.At) < Nearby ? walker.Facing : walker.Heading;
        if (_manhole) _away = Turn.Whole(MathF.Atan2(door.At.X - walker.Body.X, door.At.Z - walker.Body.Z) / Turn.Radians);
        var ahead = Turn.Forward(_away);
        // How far before the point you stop, posing.
        _pose = door.At - ahead * (door.Kind switch { DoorwayKind.Crawl => 40, DoorwayKind.Climb or DoorwayKind.ClimbFar => 25, _ => 0 });
        if (door.Kind is DoorwayKind.ClimbFar or DoorwayKind.DropFar) _ladder = Ladder.Near(ladders, _pose, door.Kind == DoorwayKind.ClimbFar);
        if (_hole) (_came, _pose) = (door.At - ahead * Brink, door.At - ahead * Brink);
        else if (_manhole)
        {
            Vector3 aim = door.At - Turn.Forward(came) * Aside, way = aim - walker.Body, spot = way.Length() <= Stride ? aim : walker.Body + Vector3.Normalize(way) * Stride;
            ground?.Push(ref spot, walker.Body);
            (_came, _pose) = (walker.Body, spot);
        }
        switch (door.Kind)
        {
            case DoorwayKind.Portal: (_course, _stage, _target) = (Lifting, Stage.Going, door.At); break;
            case DoorwayKind.Warp:
                (_course, _stage, _target) = (Inverted ? Pulling : Pulling with { Free = Overturned }, Stage.Going, walker.Shown);
                _away = Turn.Whole(MathF.Atan2(door.At.X - walker.Shown.X, door.At.Z - walker.Shown.Z) / Turn.Radians);
                break;
            case DoorwayKind.Along or DoorwayKind.Up or DoorwayKind.Down:
                (_course, _stage) = (Walking, Stage.Going);
                // Straight along the passage, up to a meter beyond: it arrives slower and slower, and meanwhile it gets dark.
                _target = walker.Shown + ahead * (Vector3.Dot(door.At - walker.Shown, ahead) + 100);
                break;
            case DoorwayKind.Door or DoorwayKind.Seal:
                (_course, _stage) = (Opening, Stage.Going);
                _target = walker.Shown;
                break;
            case DoorwayKind.Leap:
                (_course, _stage) = (Leaping, Stage.Going);
                _target = walker.Shown;
                break;
            case DoorwayKind.Crawl or DoorwayKind.CrawlToo: _course = Crawling; break;
            case DoorwayKind.ClimbFar when _ladder != null: _course = Ascending; break;
            case DoorwayKind.DropFar when _ladder != null: _course = Descending; break;
            case DoorwayKind.Climb or DoorwayKind.ClimbFar: _course = Climbing; break;
            case DoorwayKind.Hole: _course = Plunging; break;
            default: _course = Near ? Landing : Falling; break;
        }
        _from = _target;
        Gesture = _stage == Stage.Going && door.Kind != DoorwayKind.Warp ? _course.Gesture : Gesture.Stand;
        Framed = door.Kind != DoorwayKind.Leap;
    }

    public void Step(Press press)
    {
        (Crossing, Noise, Dusty, Shock) = (false, Noise.None, false, default);
        _time++;
        switch (_stage)
        {
            case Stage.Posing or Stage.Waiting: Pose(press); break;
            case Stage.Going: Go(); break;
            case Stage.Arriving:
                // Whoever gets up turns the light back on as soon as they arrive (states 0x68-0x6B), whoever comes down a ladder waits four steps for it (0x001BF0D8).
                if (_course.Arrival == Gesture.Stand ? _ladder == null : _time > 1) Dark = MathF.Max(0, Dark - Dims);
                if (Door.Kind == DoorwayKind.Warp && _time > Upturned) Roll = MathF.Max(0, Roll - Tilts);
                Settles();
                if (_time >= _course.Free) Finish(true);
                break;
            case Stage.Leaving:
                Frame(_eyeFrom, _lookFrom, _eyeOld, _lookOld, _time / (float)Gives);
                if (_time >= Gives) Finish(false);
                break;
        }
    }

    /// <summary>
    /// The noises of whoever arrives: whoever falls raises dust at the third step and thuds at the sixth if they changed area, all at the third if in the same one; whoever
    /// climbed and whoever comes out of a crawlway get up at once, one with the thud and the other with the clothes (0x002722BC, 0x00272214).
    /// </summary>
    private void Settles()
    {
        if (_course.Arrival == Gesture.Land)
        {
            Dusty = _time == 3;
            if (_time == (Near ? 3 : 6)) Noise = Noise.Lands;
            if (_time == 6) Shock = !Near ? (30, 50) : _flown > 35 ? (20, 30) : (10, 15);
        }
        else if (_time == 1) Noise = _course.Gesture switch { Gesture.Climb => Noise.Lands, Gesture.Crawl or Gesture.Ascend => Noise.Rustle, _ => Noise.None };
    }

    private void Finish(bool through) => (_stage, Through, Dark, Gesture) = (Stage.Done, through, through ? Dark : 0, Gesture.Stand);

    private void Pose(Press press)
    {
        if (_time > Turns)
        {
            At += (_pose - At) * Nears;
            Facing = Turn.Whole(Facing + Turn.Between(Facing, _away) * (1 / 3f));
            if (MathF.Abs(Turn.Between(Facing, _away)) < 1) Facing = _away;
        }
        if (_time == Turns + 3) Gesture = _course.Gesture is Gesture.Climb or Gesture.Ascend ? Gesture.LookUp : Gesture.LookDown;
        if (_manhole) Peer();
        else
        {
            var (eye, look) = Close();
            Frame(_eyeFrom, _lookFrom, eye, look, _time / (float)Frames);
        }
        if (_time < Asks) return; // three steps of posing, and from the fourth it listens (0x002802F4, the same in the other six; measured in the original at the manhole)
        _stage = Stage.Waiting;
        if (press.HasFlag(Press.Act))
        {
            (_short, _askew, _posed) = (At - _pose, Turn.Between(_away, Facing), _time);
            (_stage, _time) = (Stage.Going, 0);
            (_eyeSeen, _lookSeen) = (_eyeFrom, _lookFrom);
            if (!_manhole) (_eyeFrom, _lookFrom) = (Eye, Look); // on the manhole the framing goes on by itself
        }
        else if (press.HasFlag(Press.Back))
        {
            (_stage, _time, Gesture) = (Stage.Leaving, 0, Gesture.Stand);
            (_eyeFrom, _lookFrom) = (Eye, Look);
        }
    }

    /// <summary>How much it draws near at each step: a third of what is left, in height a sixth (0x002E8BA0, 0x00280054).</summary>
    private static readonly Vector3 Nears = new(1 / 3f, 1 / 6f, 1 / 3f);
    /// <summary>How far from the pose it still was when A was pressed: it keeps drawing near and turning afterwards too (0x00280BF8).</summary>
    private Vector3 _short, _eyeSeen, _lookSeen;
    private float _askew;
    private int _posed;

    /// <summary>From a point of the pose: to the right, up, forward.</summary>
    private Vector3 From(float side, float up, float ahead)
    {
        var way = Turn.Forward(_away);
        return _pose + way * ahead + new Vector3(way.Z * side, up, -way.X * side);
    }

    /// <summary>
    /// On the manhole (0x00307DE4): in eight steps it looks from where Flynn was before moving, then in three hundred it rises by forty, lowers its gaze by ten and goes where the walker is now.
    /// It does not stop even after A. Every position was read back in the original.
    /// </summary>
    private void Peer()
    {
        _watched++;
        Vector3 back = _came - _pose, eye = From(-113, 210, -41), look = From(0, 75, 90);
        if (_watched <= Turns + Settled) Frame(_eyeFrom, _lookFrom, eye + back, look + back, (_watched - Turns) / (float)Settled);
        else Frame(eye + back, look + back, eye + new Vector3(0, 40, 0), look - new Vector3(0, 10, 0), (_watched - Turns - Settled - 1) / (float)Drifts);
    }
    private int _watched;
    private readonly Vector3 _came;

    /// <summary>The framing of the pose, from over the shoulder.</summary>
    private (Vector3 Eye, Vector3 Look) Close() => _course.Gesture switch
    {
        Gesture.Crawl => (From(-121, 200, -70), From(0, 70, 120)),
        Gesture.Climb or Gesture.Ascend => (From(-64, 100, -64), From(0, 210, 40)),
        _ => (From(-104, 210, -38), From(0, 90, 100)),
    };

    private void Frame(Vector3 eyeFrom, Vector3 lookFrom, Vector3 eyeTo, Vector3 lookTo, float share)
    {
        share = Math.Clamp(share, 0, 1);
        (Eye, Look) = (Vector3.Lerp(eyeFrom, eyeTo, share), Vector3.Lerp(lookFrom, lookTo, share));
    }

    private void Go()
    {
        (At, Facing) = (At - _short, Turn.Whole(Facing - _askew));
        (_short, _askew) = (_short.Length() < 0.01f ? default : _short - _short * Nears, MathF.Abs(_askew) * 2 / 3 < 1 ? 0 : _askew * 2 / 3);
        Goes();
        if (_stage != Stage.Going) return;
        if (_ladder != null && _time >= Clings) (_short, _askew) = (default, 0); // on the ladder the position is another one
        (At, Facing) = (At + _short, Turn.Whole(Facing + _askew));
    }

    private void Goes()
    {
        if (_time == _course.Begins && _course.Begins > 0) Gesture = _course.Gesture;
        Dark = Math.Clamp((_time - _course.Dark + 1) * Dims, 0, 1);
        switch (_course.Gesture)
        {
            case Gesture.Walk:
                if (_time == Steps) Noise = Noise.Foot; // frame 8 of the walk (0x00274550)
                var to = At + (_target - At) * new Vector3(0.125f, 0, 0.125f);
                if (_ground != null)
                {
                    to.Y -= 10;
                    if (!_ground.Push(ref to, At)) to.Y = At.Y;
                }
                At = to;
                Facing = Turn.Whole(Facing + Turn.Between(Facing, _away) * (1 / 3f));
                break;
            case Gesture.Stand when Door.Kind == DoorwayKind.Portal: Lift(); break;
            case Gesture.Swept: Pull(); break;
            case Gesture.Stand:
                Facing = Turn.Whole(Facing + Turn.Between(Facing, _away) * (1 / 3f));
                break;
            case Gesture.Leap:
                Facing = Turn.Whole(Facing + Turn.Between(Facing, _away) * (1 / 3f));
                if (_time == LeapRises) (Noise, Dusty) = (Noise.Leaves, true);
                if (_time == LeapRises + LeapFlies + 1) (Noise, Dusty) = (Noise.Lands, true);
                _target = Vector3.Lerp(_from, To.At, Math.Clamp((_time - LeapRises) / (float)LeapFlies, 0, 1));
                At += (_target - At) * new Vector3(1 / 3f, 1 / 6f, 1 / 3f);
                break;
            case Gesture.Crawl:
                if (_time == _course.Begins) Noise = Noise.Rustle;
                if (!_manhole && _posed + _time <= Frames && Close() is var (eye, look)) Frame(_eyeSeen, _lookSeen, eye, look, (_posed + _time) / (float)Frames); // it finishes moving closer
                break;
            case Gesture.Climb:
                if (_time == Climbs) (Noise, Dusty) = (Noise.Leaves, true);
                Frame(_eyeFrom, _lookFrom, From(-43, 41, -157), From(0, 238, 40), _time / 25f);
                break;
            case Gesture.Jump when _hole: Plunge(); break;
            case Gesture.Jump: Fall(); break;
            case Gesture.Ascend or Gesture.Descend: Rungs(_course.Gesture == Gesture.Ascend); break;
        }
        if (_manhole) Peer();
        if (_time < _course.Cross) return;
        if (_hole) (_stage, Crossing, Through) = (Stage.Done, true, true);
        else Cross();
    }

    private void Lift()
    {
        (At, Facing) = (Door.At, Turn.Whole(Door.Facing));
        if (_time == Lights) Noise = Noise.Lifts;
        if (_time > Lights)
        {
            float share = Math.Min(_time - Lights, Climbing98) / (float)Eases;
            At += new Vector3(0, Heaven * share * share * (3 - 2 * share), 0);
        }
        (Eye, Look) = (Door.At + Turn.Forward(Door.Facing) * 600 + new Vector3(0, 150, 0), At + new Vector3(0, 150, 0)); // 0x00307AEC
    }

    private void Pull()
    {
        int swept = _time - (Door.Part == 3 ? 24 : 16); // two steps later than when it starts pulling upward
        if (_time == 1) return;
        if (swept <= -7) Facing = Turn.Whole(Facing + Turn.Between(Facing, _away) * (1 / 3f));
        if (swept == -7) Noise = Noise.Pulls;
        if (swept == -1) Gesture = Gesture.Swept;
        if (swept == 4) Noise = Noise.Swept;
        At += (Door.At - At) * new Vector3(0.1f, swept < -6 ? 0.1f : 0, 0.1f) + new Vector3(0, Math.Max(0, swept) * 3, 0);
        if (Inverted && _time > 2) Roll = Math.Min(180, Roll + Tilts);
        // The camera is the walking one: the gaze stays on the character, the raised eye recovers a third of what is left (measured in the original, to a tenth of a unit).
        var shift = At - _target;
        float height = Eye.Y + (_eyeOld.Y + shift.Y - Eye.Y) / 3;
        (Eye, Look) = (_eyeOld + shift with { Y = height - _eyeOld.Y }, _lookOld + shift);
    }

    private void Plunge()
    {
        int flight = _time - LeavesGround;
        if (flight == 1) (Noise, Dusty) = (Noise.Leaves, true);
        if (flight == Whistles) Noise = Noise.Plunges;
        if (flight <= 0) return;
        At = _pose + (Door.At - _pose) * new Vector3(1, 0, 1) * MathF.Min(1, (flight - 1) / 40f) + new Vector3(0, 9 * flight - flight * flight, 0);
        Dark = Math.Clamp((flight - Closes) / (float)Closing, 0, 1);
    }

    /// <summary>
    /// Up or down the ladder. The camera cuts: going up it stays 200 behind and looks 200 above the climber, never lower than it was in the pose (0x001F8C1C); going down it stays 350 above
    /// and looks down (0x0021B90C). Then it follows, each time by half of what is left (0x00282314).
    /// </summary>
    private void Rungs(bool up)
    {
        if (_time == 1) Noise = Noise.Grips;
        if (_time < Clings) return;
        var out_ = Turn.Forward(_ladder!.Facing);
        if (_time == Clings)
        {
            var way = up ? Turn.Forward(_away) * -Outward : out_ * Backward;
            (At, Facing) = (_ladder.Top + way - new Vector3(0, up ? Below : Under, 0), Turn.Whole(_ladder.Facing + 180));
        }
        else
        {
            At += new Vector3(0, up ? Climbed : -Climbed, 0);
            if (_time - Clings is 11 or 28 or 41 || !up && _time - Clings == 1) Noise = Noise.Rung;
        }
        var (eye, look) = up ? (At + out_ * 200 + new Vector3(0, 10, 0), At + new Vector3(0, 200, 0)) : (At + out_ * 50 + new Vector3(0, 350, 0), At + out_ * 51);
        if (up) eye.Y = MathF.Max(eye.Y, _pose.Y + 100);
        (Eye, Look) = _time == Clings ? (eye, look) : ((Eye + eye) / 2, (Look + look) / 2);
    }

    private void Fall()
    {
        int flight = _time - LeavesGround;
        if (Near) Frame(_eyeFrom, _lookFrom, From(0, 312, -49), From(0, 14, 195), _time / 22f);
        else Frame(_eyeFrom, _lookFrom, From(0, 300, 50), From(0, 0, 250), _time / 62f);
        if (flight <= 0) return;
        if (flight == 1) (Noise, Dusty) = (Noise.Leaves, true);
        _flown = Math.Min(40, flight - 1);
        // A real jump: up by 15 at the first step, then 2 less each time. Forward it would reach the destination in forty steps.
        float share = MathF.Min(1, (flight - 1) / 40f);
        var flat = Near ? To.At - _pose : Turn.Forward(_away) * 250;
        At = _pose + new Vector3(flat.X * share, 16 * flight - flight * flight, flat.Z * share);
        if (!Near) return;
        // From here the camera follows from above.
        var way = Turn.Forward(_away);
        var (eye, look) = (At + way * 15 + new Vector3(0, 280, 0), At + way * 126 + new Vector3(0, 60, 0));
        float close = MathF.Min(1, flight / 8f);
        (Eye, Look) = (Vector3.Lerp(Eye, eye, close), Vector3.Lerp(Look, look, close));
        if (flight > 8 && At.Y <= To.At.Y || flight > 200) Cross();
    }

    private void Cross()
    {
        (_stage, _time, Crossing, Framed) = (Stage.Arriving, 0, true, false);
        (At, Facing, Gesture) = (To.At, Turn.Whole(To.Facing), _course.Arrival);
        Roll = Door.Kind == DoorwayKind.Warp && !Inverted ? 180 : 0;
    }
}
