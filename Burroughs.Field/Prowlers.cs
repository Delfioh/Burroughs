using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Battle;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>What an enemy on the map is doing, with the game's numbers. The others are used only by events.</summary>
public enum ProwlerMood
{
    Watching = 0, Hidden = 2, Rising = 3, Choosing = 4, Strolling = 5, Alert = 6, Chasing = 7, Rounding = 8, Losing = 9, Fading = 10,
    /// <summary>Chased off by the sword: it fades in half the time.</summary>
    Banished = 11,
    Leaving = 12, Leading = 13, LeadingRound = 14, Charging = 15, Struck = 16,
    /// <summary>Put there by the story: still, until you touch it.</summary>
    Posted = 17,
    /// <summary>A sentry changing place: it fades here; if the new place is not in this area, it stays away until its turn to come back.</summary>
    Moving = 18, Elsewhere = 19,
    /// <summary>An ambush (<see cref="Ambush"/>): called from around, on its way, called from hiding, popping out of a door, jumping.</summary>
    Roused = 20, Answering = 21, Summoned = 22, Bursting = 24, Leaping = 25,
}

/// <summary>The animations of the sym models: the number is the position in the file.</summary>
public enum ProwlerPose { Rising = 0, Standing = 1, Walking = 2, Leaping = 3, Running = 4, Struck = 5, Fading = 6 }

/// <summary>Flynn as they see the character: the figure, the body ahead of it, where it goes, whether there is something never seen nearby, and the sword when it wounds.</summary>
public readonly record struct Quarry(Vector3 Shown, Vector3 Body, float Heading, bool Busy = false, Blade? Cut = null, float Speed = Walker.Speed);

/// <summary>An enemy on the map: 384 bytes in the game, here only those that matter.</summary>
public sealed class Prowler
{
    public Vector3 Birthplace, Home, At;
    public float Facing;
    public ProwlerMood Mood = ProwlerMood.Hidden;
    public ProwlerPose Pose = ProwlerPose.Standing;
    /// <summary>Which group you fight on touching it, and with which shape it shows.</summary>
    public int Encounter, Kind;
    /// <summary>The encounter is one of the story's.</summary>
    public bool Staged;
    /// <summary>Who of the story is on guard here; nothing for a random one.</summary>
    public Sentry? Post;
    /// <summary>It is on guard and does not chase: once popped out it stays still.</summary>
    public bool Still;
    /// <summary>It takes turns: see <see cref="Sentry.Shifts"/>.</summary>
    public bool Shifts => Post?.Shifts == true;
    /// <summary>It is time for it to move, and where: nothing if outside this area. See <see cref="Prowlers.Send"/>.</summary>
    public bool Called;
    public (Vector3 At, float Facing)? Next;
    /// <summary>Whether it is in the framing: one that is not seen does not see.</summary>
    public bool OnScreen;
    /// <summary>Another has taken its place in the hunt: it slows down and gives up.</summary>
    public bool Relieved;
    /// <summary>An alarm called it (+0x13D): as long as it chases it does not care how far it is from home, and if a wall takes Flynn away from it, it does not look for the corner.</summary>
    public bool Rallied;
    /// <summary>Steps in the state, steps since it has existed, how long it waits standing, how long until it appears.</summary>
    public int Time, Age, Patience, Delay;
    /// <summary>How many times in a row a wall has taken Flynn out of its sight.</summary>
    public int Lost;
    public Vector3 Goal, Corner, Aim;
    public float Speed, TopSpeed, LeadSpeed, LeadTop, LeadFacing, ChargeFacing, Away;
    /// <summary>How far Flynn was the last time it redid its calculations.</summary>
    public float Range;
    public int Rethink, Breath, LeadRethink, LeadBreath;
    /// <summary>How long until it makes a cry, and until it raises dust.</summary>
    public int Grunt, Stride;
    /// <summary>Where it was when the sword hit it, and how much it still shakes.</summary>
    public Vector3 Rooted;
    public int Shake;

    /// <summary>The jump it is making.</summary>
    public Ambush? Jump;

    public bool Visible => Mood is not (ProwlerMood.Hidden or ProwlerMood.Leaving or ProwlerMood.Elsewhere or ProwlerMood.Summoned) && !(Time == 0 && Mood is (ProwlerMood.Bursting or ProwlerMood.Leaping));
    public bool Hunting => Mood is ProwlerMood.Chasing or ProwlerMood.Rounding or ProwlerMood.Leading or ProwlerMood.LeadingRound or ProwlerMood.Charging;
    /// <summary>It has seen Flynn: it carries a stamp above its head (0x001F9EC0).</summary>
    public bool Alarmed => Mood == ProwlerMood.Alert || Hunting;
}

/// <summary>
/// The enemies roaming an area (0x00208CE8, thirty times a second). Each has its own place: it waits hidden for Flynn to be
/// at the right distance, pops out, strolls, and if it sees the player it runs after them. After twelve seconds with nothing new it goes back in and starts over,
/// maybe with another group. Those put there by the story (<see cref="Sentry"/>) do not move instead.
/// </summary>
public sealed partial class Prowlers
{
    private const float Step = 5, Elbow = 50, Contact = 60, BladeReach = 250, BladeWidth = 70;

    private readonly Ground _ground;
    private readonly GameRandom _random;
    private readonly Func<GameRandom, (int Encounter, int Kind)> _pick;
    private readonly IReadOnlyList<ProwlerKind> _kinds;

    /// <summary>The last position the pass worked on: see <see cref="Stroll"/>.</summary>
    private Vector3 _last;
    /// <summary>How long until the battle after a sword hit, and against whom.</summary>
    private int _struck;
    private bool _banishes;
    /// <summary>Whether that group is weak enough to vanish at one hit of Estoma Sword; nothing if it is not active.</summary>
    public Func<int, bool>? Weak { get; set; }
    /// <summary>The sword has hit one, the first; and whether it chases it off.</summary>
    public event Action<Prowler, bool>? Cut;
    private Prowler? _victim;
    /// <summary>One of those taking turns has already come out, since you entered.</summary>
    private bool _called;

    public ProwlerZone Zone { get; }
    public List<Prowler> All { get; } = new();
    /// <summary>How many around, how many hunting, how many steps before another can take over.</summary>
    public int Active, Hunters, Truce;
    /// <summary>Just after entering, for two seconds nobody sees anything.</summary>
    public int Grace = 60;
    public int Most { get; set; }

    /// <param name="pick">Chooses the group to encounter and its shape.</param>
    public Prowlers(Ground ground, IReadOnlyList<ProwlerKind> kinds, ProwlerZone zone, GameRandom random, Func<GameRandom, (int Encounter, int Kind)> pick)
    {
        (_ground, _kinds, Zone, _random, _pick, Most) = (ground, kinds, zone, random, pick, zone.Most);
    }

    /// <summary>0x00253634: a group at random, according to the weights of the area.</summary>
    public static int Draw(EncounterArea area, GameRandom random)
    {
        int all = area.Groups.Sum(g => g.Weight), left = all > 0 ? random.UpTo(all - 1) : 0;
        foreach (var (group, weight) in area.Groups)
            if ((left -= weight) < 0) return group;
        return 0;
    }

    /// <summary>
    /// 0x0021BDA4: on entering an area each point already has its enemy, almost always hidden. Those halfway may
    /// already be around.
    /// </summary>
    public void Fill(IEnumerable<Vector3> places, Vector3 hero)
    {
        foreach (var place in places)
        {
            var e = new Prowler { Birthplace = place, Home = place, At = place, Facing = _random.UpTo(360) };
            All.Add(e);
            (e.Encounter, e.Kind) = _pick(_random);
            e.Patience = _random.UpTo(100) + 30;
            e.Delay = _random.UpTo(150) + 1;
            float away = Vector3.Distance(hero, place);
            if (Wary(away) is var more and > 0) e.Delay += more;
            else if (away < Zone.Start && Active < Most - 5 && MathF.Abs(hero.Y - place.Y) < 30 && _random.UpTo(100) < Zone.AtOnce)
            {
                e.Mood = ProwlerMood.Watching;
                Active++;
            }
        }
    }

    /// <summary>
    /// 0x001F9290: a story enemy, at its place. It must be placed before the others (<see cref="Fill"/>), because those in view count among the ones around.
    /// If Flynn is less than 200 away it starts hidden like any enemy, and pops out when the player moves away: this is how, after being revived by Charon next to
    /// whoever beat you, it does not start again at once. Seen in the original too with Orthrus: standing still it never comes back, coming back within 60 of it starts a fight.
    /// </summary>
    /// <param name="away">It is one that moves around and is elsewhere now, but passes through here.</param>
    public void Post(Sentry s, Vector3 hero, bool away = false)
    {
        var e = new Prowler { Birthplace = s.At, Home = s.At, At = s.At, Facing = s.Facing, Kind = s.Kind, Encounter = s.Encounter, Staged = true, Post = s, Still = !s.Watches };
        All.Add(e);
        if (away) { e.Mood = ProwlerMood.Elsewhere; return; }
        if (!s.Plain && (s.Lurks || Vector3.Distance(hero, s.At) < 200))
        {
            e.Patience = _random.UpTo(100) + 30;
            e.Delay = _random.UpTo(150) + 1;
            return;
        }
        e.Mood = s.Watches ? ProwlerMood.Watching : ProwlerMood.Posted;
        Active++;
    }

    /// <summary>
    /// The time of a moving sentry is up. One that is hidden, popping out or has just seen Flynn first finishes what it is doing; one that is chasing gives up
    /// (mark 0x20, checked at the top of nine states: 0x0020C2B0).
    /// </summary>
    public void Send(int slot, (Vector3 At, float Facing)? next)
    {
        foreach (var e in All) if (e.Post is { Stops.Count: > 0 } p && p.Slot == slot) (e.Called, e.Next) = (true, next);
    }

    private static bool Movable(ProwlerMood m) => m is ProwlerMood.Watching or ProwlerMood.Choosing or ProwlerMood.Strolling or ProwlerMood.Chasing or ProwlerMood.Rounding
        or ProwlerMood.Leading or ProwlerMood.LeadingRound or ProwlerMood.Charging or ProwlerMood.Posted;

    /// <summary>0x0020C2E0 and 0x0020C450: thirty steps to fade, then it pops out at the new place, if it is here.</summary>
    private void Move(Prowler e)
    {
        if (e.Mood == ProwlerMood.Moving ? Pass(e, ProwlerPose.Fading) <= 30 : !e.Called) return;
        e.Called = false;
        if (e.Next is not { } next)
        {
            Turn(e, ProwlerMood.Elsewhere);
            (e.Patience, e.Age, e.Grunt, e.Delay, e.Relieved, e.Rallied) = (_random.UpTo(100) + 30, 0, 0, _random.UpTo(150) + 1, false, false); // 0x0020C40C
            return;
        }
        (e.At, e.Home, e.Birthplace, e.Facing) = (next.At, next.At, next.At, next.Facing);
        Turn(e, ProwlerMood.Rising); // the pose stays that of the fading one for one more step
    }

    /// <summary>
    /// 0x00253DE0: among those taking turns the closest one goes, and a hidden one counts 300 more: to take over from the one outside you must be closer by that much.
    /// </summary>
    private bool Called(Prowler e, Quarry hero)
    {
        float Far(Prowler x) => Vector3.Distance(hero.Shown, x.At) + (x.Mood == ProwlerMood.Hidden ? 300 : 0);
        return !All.Any(x => x != e && x.Shifts && Far(x) < Far(e));
    }

    /// <summary>The closer Flynn is, the longer they take to appear.</summary>
    private static int Wary(float away) => away < 500 ? 300 : away < 800 ? 210 : away < 1200 ? 150 : 0;

    public void Advance(Quarry hero)
    {
        if (Grace > 0) Grace--;
        if (Truce > 0) Truce--;
        foreach (var e in All)
        {
            var from = e.At;
            if (Falls(e, hero)) { Turn(e, ProwlerMood.Struck); continue; }
            if (e.Called && Movable(e.Mood)) // one that was chasing stays in the count of chasers: the game does that too
            {
                Turn(e, ProwlerMood.Moving);
                continue;
            }
            bool works = e.Mood is not (ProwlerMood.Moving or ProwlerMood.Elsewhere or ProwlerMood.Hidden or ProwlerMood.Summoned or ProwlerMood.Fading or ProwlerMood.Banished or ProwlerMood.Leaving);
            switch (e.Mood)
            {
                case ProwlerMood.Watching: Watch(e, hero); break;
                case ProwlerMood.Hidden: Hide(e, hero); break;
                case ProwlerMood.Rising: Rise(e); break;
                case ProwlerMood.Choosing: Choose(e, hero); break;
                case ProwlerMood.Strolling: Stroll(e, hero); break;
                case ProwlerMood.Alert: Notice(e, hero); break;
                case ProwlerMood.Chasing: Chase(e, hero); break;
                case ProwlerMood.Rounding: Round(e, hero); break;
                case ProwlerMood.Losing: if (Pass(e, ProwlerPose.Standing) > (e.Shifts ? 0 : 30)) Turn(e, ProwlerMood.Fading); break;
                case ProwlerMood.Fading: if (Pass(e, ProwlerPose.Fading) > (e.Shifts ? 15 : 30)) Turn(e, ProwlerMood.Leaving); break;
                case ProwlerMood.Banished: if (Pass(e, ProwlerPose.Fading) > 15) Turn(e, ProwlerMood.Leaving); break; // 0x0020ACAC
                case ProwlerMood.Leaving: if (++e.Time > 2) Return(e, hero); break;
                case ProwlerMood.Leading: Lead(e, hero); break;
                case ProwlerMood.LeadingRound: LeadRound(e, hero); break;
                case ProwlerMood.Charging: Charge(e, hero); break;
                case ProwlerMood.Struck: Stagger(e); break;
                case ProwlerMood.Moving or ProwlerMood.Elsewhere: Move(e); break;
                case ProwlerMood.Posted: Pass(e, ProwlerPose.Standing); break;
                case ProwlerMood.Roused: Rouse(e, hero); break;
                case ProwlerMood.Summoned: Heed(e, hero); break;
                case ProwlerMood.Answering: Answer(e, hero, All.IndexOf(e)); break;
                case ProwlerMood.Bursting: Burst(e); break;
                case ProwlerMood.Leaping: Leap(e, hero); break;
            }
            if (works) _last = e.Mood == ProwlerMood.Rising ? from : e.At;
        }
        foreach (var e in All) e.Away = Vector3.Distance(hero.Shown, e.At);
    }

    /// <summary>0x001D2F1C: those within 40 degrees of the center of the framing are visible.</summary>
    public void See(Vector3 eye, Vector3 look)
    {
        float middle = Toward(eye, look);
        foreach (var e in All)
            e.OnScreen = MathF.Abs(Field.Turn.Between(middle, Toward(eye, e.At))) < 40 && Vector3.Dot(look - eye, e.At - eye) >= 0;
    }

    /// <summary>
    /// 0x00253BA8: the sword reaches two and a half meters, 70 degrees each side. One that has just popped out is spared. The first one hit turns around, and
    /// seven steps later the battle begins.
    /// </summary>
    private bool Falls(Prowler e, Quarry hero)
    {
        if (hero.Cut is not { } cut || e.Mood is ProwlerMood.Hidden or ProwlerMood.Moving or ProwlerMood.Elsewhere or ProwlerMood.Banished or ProwlerMood.Leaving or ProwlerMood.Struck || e.Mood is ProwlerMood.Summoned or ProwlerMood.Leaping || e.Mood == ProwlerMood.Answering && e.Time <= 20 || e.Mood == ProwlerMood.Bursting && e.Time <= 10 || e.Mood == ProwlerMood.Rising && e.Time <= 20) return false;
        bool Within(Vector3 at) => Vector3.Distance(at, cut.At) < BladeReach && MathF.Abs(Field.Turn.Between(cut.Facing, Toward(cut.At, at))) < BladeWidth;
        if (!Within(e.At) && !(Longer(e) && Within(e.At + Field.Turn.Forward(e.Facing) * 100))) return false;
        if (e.Hunting) Hunters--;
        if (_struck > 0) return true;
        (_struck, _victim) = (8, e);
        e.Facing = Toward(e.At, hero.Shown);
        _banishes = !e.Staged && Slight(e) && Weak?.Invoke(e.Encounter) == true; // 0x00253D3C
        Cut?.Invoke(e, _banishes);
        return true;
    }

    private void Stagger(Prowler e)
    {
        if (e.Time == 0) { (e.Rooted, e.Shake) = (e.At, 10); Cries?.Invoke(e, Groan); }
        Pass(e, ProwlerPose.Struck);
        float aside = (e.Time & 1) != 0 ? e.Shake : -e.Shake;
        e.At = e.Rooted + new Vector3(aside, 0, aside);
        if (e.Shake > 0) e.Shake--;
    }

    /// <summary>Shapes 6 and 16 are long: they run with the head a meter ahead.</summary>
    private bool Longer(Prowler e) => _kinds[e.Kind].Model is 6 or 16 && e.Pose == ProwlerPose.Running;

    /// <summary>
    /// 0x002D2A94: who you are fighting against now, and who starts: they do if they catch Flynn from behind, the party if it has hit them with
    /// the sword. One that has just popped out or is fading does not touch. It must be asked once per step, before moving everyone.
    /// </summary>
    public (Prowler Enemy, Opening First)? Touch(Vector3 hero, float facing)
    {
        if (_struck > 0)
        {
            if (--_struck != 1) return null;
            _struck = 0;
            if (!_banishes) return (_victim!, Opening.Ambush);
            Banish();
            return null;
        }
        foreach (var e in All)
        {
            if (!e.Visible || e.Mood == ProwlerMood.Rising && e.Time < 20 || e.Pose == ProwlerPose.Fading) continue;
            if (Vector3.Distance(hero, e.At) >= Contact && !(Longer(e) && Vector3.Distance(hero, e.At + Field.Turn.Forward(e.Facing) * 100) < Contact)) continue;
            Cries?.Invoke(e, Groan); // 0x002D2D18
            return (e, MathF.Abs(Field.Turn.Between(facing, Toward(hero, e.At))) > 120 ? Opening.Enemies : Opening.Drawn);
        }
        return null;
    }

    /// <summary>0x001D2E4C: no battle, all those hit vanish. Shapes from 11 up, and the one with no model, stay.</summary>
    private void Banish()
    {
        foreach (var e in All) if (e.Mood == ProwlerMood.Struck && Slight(e)) Turn(e, ProwlerMood.Banished);
    }

    private static bool Slight(Prowler e) => e.Kind is > 0 and < 11;

    private static void Turn(Prowler e, ProwlerMood mood) => (e.Mood, e.Time) = (mood, 0);

    private static int Pass(Prowler e, ProwlerPose pose)
    {
        e.Pose = pose;
        return ++e.Time;
    }

    private void Rest(Prowler e, int upTo)
    {
        Turn(e, ProwlerMood.Watching);
        e.Patience = _random.UpTo(upTo) + 30;
    }

    private void GiveUp(Prowler e)
    {
        Hunters--;
        Turn(e, ProwlerMood.Losing);
    }

    /// <summary>0x00287E4C.</summary>
    private static float Toward(Vector3 from, Vector3 to) => Field.Turn.Whole(MathF.Atan2(to.X - from.X, to.Z - from.Z) * Field.Turn.Degrees);

    /// <summary>0x0025382C: at most <paramref name="step"/> degrees at a time.</summary>
    private static float Swing(float from, float to, float step)
    {
        float turn = Field.Turn.Between(from, to);
        return MathF.Abs(turn) <= step ? to : turn < 0 ? from - step : from + step;
    }

    private static float Swing(float from, Vector3 at, Vector3 goal, float step) =>
        Swing(from, MathF.Atan2(goal.X - at.X, goal.Z - at.Z) * Field.Turn.Degrees, step);

    private bool Clear(Vector3 a, Vector3 b, float up) => !_ground.Blocked(a + new Vector3(0, up, 0), b + new Vector3(0, up, 0));

    /// <summary>The three cries of each shape: now and then and when it pops out, when it has seen Flynn, when the sword hits it (0x00253AA0).</summary>
    public const int Mumble = 0, Shout = 1, Groan = 2;
    /// <summary>Who makes a cry, and which.</summary>
    public event Action<Prowler, int>? Cries;

    /// <summary>The first sound of each shape; the other two follow it. Twenty-one shapes, two identical rows from the second on.</summary>
    private static readonly int[] Voices = { 0x242, 0x242, 0x245, 0x248, 0x24B, 0x24E, 0x24B, 0x251, 0x254, 0x251, 0x257 };
    public static int CryOf(int kind, int which) => kind is < 0 or > 20 ? 0 : Voices[kind > 10 ? kind - 10 : kind] + which;

    /// <summary>Every second, one time in seven, a cry.</summary>
    private void Mutter(Prowler e)
    {
        if (e.Grunt != 30) return;
        if (_random.UpTo(100) < 15) Cries?.Invoke(e, Mumble);
        e.Grunt = 0;
    }

    private void Watch(Prowler e, Quarry hero)
    {
        if (e.Shifts && !Called(e, hero)) { Turn(e, ProwlerMood.Losing); return; }
        e.Time++;
        e.Age++;
        e.Grunt++;
        e.Pose = ProwlerPose.Standing;
        if (e.Age > 360 && !e.Shifts) { Turn(e, ProwlerMood.Losing); return; }
        float sight = _kinds[e.Kind].Sight;
        var rival = !e.Shifts && Truce == 0 && Hunters > 0 ? All.FirstOrDefault(x => x.Hunting) : null;
        if (rival != null && !Outruns(e, rival, hero.Shown)) rival = null;
        bool may = (rival != null || Hunters <= 0) && e.OnScreen;
        // Someone near a question mark, with the wide ring lit, is almost invisible: one look every half second, and one in five succeeds (0x00209104).
        if (may && hero.Busy) may = e.Time % 15 == 0 && _random.UpTo(100) >= 80;
        may |= e.Shifts; // 0x00209090: it sees from behind too, and even if another is already hunting
        if (may && Grace == 0 && MathF.Abs(hero.Shown.Y - e.At.Y) < 120 && Vector3.Distance(hero.Shown, e.At) < sight && Clear(hero.Shown, e.At, 35))
        {
            if (rival != null) { rival.Relieved = true; Truce = 90; }
            Hunters++;
            (e.Lost, e.Age, e.Grunt) = (0, 0, 0);
            Turn(e, ProwlerMood.Alert);
            return;
        }
        if (sight - 200 < Vector3.Distance(e.Home, e.At)) { Turn(e, ProwlerMood.Losing); return; }
        if (e.Time > e.Patience) { Turn(e, ProwlerMood.Choosing); return; }
        Mutter(e);
    }

    /// <summary>Whether it can take over from the chaser: usually yes, unless that one is much farther and this one already right there.</summary>
    private static bool Outruns(Prowler e, Prowler rival, Vector3 hero)
    {
        if (rival.Relieved) return false;
        float his = Vector3.Distance(hero, rival.At), mine = Vector3.Distance(hero, e.At);
        return his - mine < 500 || mine > 300 && his > 400;
    }

    private void Hide(Prowler e, Quarry hero)
    {
        if (Active >= Most) return;
        if (e.Shifts) // 0x00209470: no waiting, as soon as there is no other
        {
            if (!_called && Vector3.Distance(hero.Body, e.At) < 150 || All.Any(x => x.Shifts && x.Mood != ProwlerMood.Hidden) || !Called(e, hero)) return;
            Emerge(e);
            return;
        }
        float away = Vector3.Distance(hero.Body, e.At);
        if (away > Zone.Far)
        {
            if (e.OnScreen && Active < Most / 2) { if (_random.UpTo(100) < 30) return; }
            else if (_random.UpTo(100) < 80) return;
        }
        if (away > Zone.Middle && !e.OnScreen && _random.UpTo(99) < 100 - Zone.Seldom) return;
        float height = hero.Body.Y - e.At.Y;
        if (away < Zone.Near || MathF.Abs(height) > Zone.Height || --e.Delay > 0) return;
        Emerge(e);
    }

    private void Emerge(Prowler e)
    {
        Active++;
        _called |= e.Shifts;
        Turn(e, ProwlerMood.Rising);
        e.At = e.Home;
        e.Pose = ProwlerPose.Rising;
    }

    private void Rise(Prowler e)
    {
        e.At = e.Home;
        if (e.Time == 0) Cries?.Invoke(e, Mumble);
        if (Pass(e, ProwlerPose.Rising) <= 60) return;
        if (e.Still) { Turn(e, ProwlerMood.Posted); e.Pose = ProwlerPose.Standing; e.Patience = e.Age = e.Grunt = 0; return; } // 0x0020976C
        Turn(e, ProwlerMood.Watching);
        e.Patience = _random.UpTo(100) + 10;
        e.Age = e.Grunt = 0;
    }

    private void Choose(Prowler e, Quarry hero)
    {
        if (e.Shifts && !Called(e, hero)) { Rest(e, 30); return; }
        e.Time++;
        e.Age++;
        e.Grunt++;
        e.Pose = ProwlerPose.Walking;
        for (int i = 0; i < 3; i++)
        {
            float x = e.Home.X + _random.UpTo(500);
            e.Goal = new Vector3(x, e.Home.Y, e.Home.Z + _random.UpTo(500));
            if (!Clear(e.Goal, e.At, 35)) continue;
            var goal = e.Goal;
            for (int k = 0; k < 4; k++)
            {
                e.Goal.Y += k == 0 ? 1 : -15;
                goal = e.Goal;
                if (_ground.Settle(ref goal).Floor) break;
            }
            e.Goal = goal;
            Turn(e, ProwlerMood.Strolling);
            return;
        }
        Rest(e, 30);
    }

    private void Stroll(Prowler e, Quarry hero)
    {
        if (e.Shifts && !Called(e, hero)) { Rest(e, 30); return; }
        e.Time++;
        e.Age++;
        e.Grunt++;
        // It would like to stop when Flynn is near, but the game looks at the wrong position: that of the enemy before it.
        if (e.Time > 5 && _random.UpTo(100) < 5 && Vector3.Distance(hero.Shown, _last) < 1200) { Rest(e, 100); return; }
        e.Pose = ProwlerPose.Walking;
        float left = Vector3.Distance(e.Goal, e.At);
        if (left < 30) { Rest(e, 100); return; }
        e.Facing = Swing(e.Facing, e.At, e.Goal, 8);
        var to = e.At + (e.Goal - e.At) / left * Step;
        if ((e.Time & 3) == 0 || MathF.Abs(e.Goal.Y - to.Y) > 5)
        {
            to.Y -= 5;
            if (_ground.Settle(ref to).Wall) { Rest(e, 100); return; }
        }
        if (Vector3.Distance(e.At, to) < 1) { Rest(e, 30); return; }
        e.At = to;
        Mutter(e);
    }

    private void Notice(Prowler e, Quarry hero)
    {
        if (Pass(e, ProwlerPose.Walking) == 1) Cries?.Invoke(e, Shout);
        float there = MathF.Atan2(hero.Shown.X - e.At.X, hero.Shown.Z - e.At.Z) * Field.Turn.Degrees;
        e.Facing = Swing(e.Facing, there, 15);
        if (e.Time <= 6 || MathF.Abs(Field.Turn.Between(e.Facing, there)) >= 40) return;
        e.Pose = ProwlerPose.Running;
        e.Stride = 0;
        var kind = _kinds[e.Kind];
        int roll = _random.UpTo(kind.Chase + kind.Lead + kind.Charge - 1);
        // One that has been rounded up starts already running, and goes one to four faster than the others (0x00209E54, 0x00209EFC, 0x00209F94).
        float More() => e.Rallied ? _random.UpTo(3) + 1 : 0;
        float start = e.Rallied ? kind.ChaseSpeed : 6;
        if (roll < kind.Chase || e.Shifts)
        {
            Turn(e, ProwlerMood.Chasing);
            (e.Speed, e.TopSpeed, e.Rethink, e.Breath) = (start, kind.ChaseSpeed + More(), 0, 180);
        }
        else if (roll < kind.Chase + kind.Lead)
        {
            Turn(e, ProwlerMood.Leading);
            // The speed of this chase does not start over: it stays that of the last time. That is what the game does.
            (e.Speed, e.LeadTop, e.LeadFacing, e.LeadRethink, e.LeadBreath) = (start, kind.LeadSpeed + More(), e.Facing, 0, 240);
        }
        else
        {
            Turn(e, ProwlerMood.Charging);
            e.Speed = e.TopSpeed = kind.ChargeSpeed + More();
            (e.Rethink, e.Breath) = (0, 130);
        }
    }

    /// <summary>While it has breath it speeds up, then slows down; below 5 it stops. False if it has stopped.</summary>
    private bool Pace(Prowler e, ref float speed, float top)
    {
        if (e.Shifts || e.Breath >= 0 && !e.Relieved) speed = MathF.Min(top, speed + (3 + _random.UpTo(300) * 0.01f));
        else if (speed > 5) speed--;
        else return false;
        return true;
    }

    private void Chase(Prowler e, Quarry hero)
    {
        if (e.Shifts && !Called(e, hero)) { GiveUp(e); return; }
        Pass(e, ProwlerPose.Running);
        if (--e.Rethink <= 0)
        {
            if (!Pace(e, ref e.Speed, e.TopSpeed) || TooFar(e, hero.Shown)) { GiveUp(e); return; }
            if (Clear(hero.Shown, e.At, 25))
            {
                e.Lost = 0;
                e.Rethink = _random.UpTo(2) + 2;
                e.Aim = hero.Shown;
            }
            else if (!e.Rallied && GoRound(e, hero.Shown, hero.Shown, ProwlerMood.Rounding)) return; // 0x0020A210
            else (e.Lost, e.Rethink) = (e.Lost + 1, 0);
        }
        Pursue(e);
    }

    private void Round(Prowler e, Quarry hero)
    {
        if (e.Shifts && !Called(e, hero)) { GiveUp(e); return; }
        Pass(e, ProwlerPose.Running);
        bool back = false;
        if (--e.Rethink <= 0)
        {
            if (!Pace(e, ref e.Speed, e.TopSpeed) || TooFar(e, hero.Shown)) { GiveUp(e); return; }
            back = Clear(hero.Shown, e.At, 25);
            if (!back) (e.Lost, e.Rethink, e.Aim) = (0, _random.UpTo(2) + 2, e.Corner);
        }
        if (back || Vector3.Distance(e.Corner, e.At) < e.Speed)
        {
            e.Lost = e.Rethink = 0;
            Turn(e, ProwlerMood.Chasing);
            return;
        }
        Pursue(e);
    }

    /// <summary>Those taking turns do not give up because of distance (0x0020A1A4, 0x0020A7E8).</summary>
    private static bool TooFar(Prowler e, Vector3 hero) => !e.Shifts && (!e.Rallied && Vector3.Distance(e.Home, e.At) > 2500 || Vector3.Distance(hero, e.At) > 3000 || e.Lost > 90);

    /// <summary>With a wall in between it tries the two right-angle corners between itself and Flynn: if the gaze gets through from one, it goes there.</summary>
    private bool GoRound(Prowler e, Vector3 corner, Vector3 hero, ProwlerMood mood)
    {
        if (MathF.Abs(e.At.Y - hero.Y) >= 10) return false;
        foreach (var c in new[] { new Vector3(corner.X, corner.Y, e.At.Z), new Vector3(e.At.X, corner.Y, corner.Z) })
        {
            if (!Clear(c, e.At, 25) || !Clear(c, hero, 25)) continue;
            e.Corner = c;
            Turn(e, mood);
            return true;
        }
        return false;
    }

    private void Pursue(Prowler e)
    {
        if (!e.Shifts && --e.Breath < 0 && e.Speed > 5) e.Speed--;
        var to = e.At;
        if (e.Lost >= 15) e.Pose = ProwlerPose.Standing;
        else
        {
            e.Facing = Swing(e.Facing, e.At, e.Aim, 10);
            to += Field.Turn.Forward(e.Facing) * e.Speed;
        }
        Land(e, Apart(e, to), 9);
    }

    /// <summary>They do not climb over each other: the first other enemy within 50 shifts it by 5, even if hidden.</summary>
    private Vector3 Apart(Prowler e, Vector3 to)
    {
        foreach (var other in All)
        {
            if (other == e) continue;
            float away = Vector3.Distance(e.At, other.At);
            if (away < Elbow) return to - (other.At - e.At) / MathF.Max(1, away) * Step;
        }
        return to;
    }

    private void Land(Prowler e, Vector3 to, int stride)
    {
        to.Y -= 5;
        _ground.Settle(ref to);
        e.At = to;
        if (--e.Stride <= 0) e.Stride = _random.UpTo(2) + stride; // a puff of dust at every stride
    }

    private void Return(Prowler e, Quarry hero)
    {
        Active--;
        if (!e.Staged) (e.Encounter, e.Kind) = _pick(_random);
        e.Home = e.At = e.Birthplace;
        e.Facing = _random.UpTo(360);
        Turn(e, ProwlerMood.Hidden);
        e.Pose = ProwlerPose.Standing;
        e.Relieved = e.Rallied = false;
        e.Patience = _random.UpTo(100) + 30;
        e.Age = e.Grunt = 0;
        e.Delay = _random.UpTo(120) + 30 + Wary(Vector3.Distance(hero.Shown, e.Home));
        if (e.Staged) e.Delay = 240; // 0x0020AED8: the game computes the earlier count and throws it away
    }

    /// <summary>It aims where Flynn will be, not where the character is: up to 40 steps ahead, less when already within range.</summary>
    private void Lead(Prowler e, Quarry hero)
    {
        Pass(e, ProwlerPose.Running);
        if (!e.Rallied && Vector3.Distance(e.Home, e.At) > 1800) { GiveUp(e); return; }
        float away = Vector3.Distance(hero.Body, e.At);
        if (--e.LeadRethink <= 0)
        {
            if (!Pace(e, ref e.LeadSpeed, e.LeadTop)) { GiveUp(e); return; }
            e.Range = away;
            float beside = MathF.Abs(Field.Turn.Between(hero.Heading, Toward(hero.Body, e.At)));
            e.Aim = hero.Body + Field.Turn.Forward(hero.Heading) * hero.Speed * MathF.Min(40, away / MathF.Max(1, MathF.Abs(hero.Speed - e.LeadSpeed)));
            if (_ground.Blocked(e.Aim + new Vector3(0, 25, 0), hero.Body + new Vector3(0, 25, 0), out var wall)) e.Aim = wall;
            if (away > 1200 || (away < 500 ? beside < 80 : e.LeadSpeed > 15 && Vector3.Distance(e.At, e.Aim) < away)) e.Aim = hero.Body;
            if (away > 3000 || e.Lost > 90) { GiveUp(e); return; }
            if (Clear(e.Aim, e.At, 25)) (e.Lost, e.LeadRethink) = (0, _random.UpTo(2) + 2);
            else
            {
                e.Lost++;
                e.LeadRethink = 0;
                var ahead = e.At + Field.Turn.Forward(Toward(e.At, hero.Body)) * 100;
                if (Clear(ahead, e.At, 25)) e.Aim = ahead;
                else
                {
                    if (e.Rallied || !GoRound(e, hero.Shown, hero.Body, ProwlerMood.LeadingRound)) e.Pose = ProwlerPose.Standing;
                    return;
                }
            }
        }
        Intercept(e, hero);
    }

    private void LeadRound(Prowler e, Quarry hero)
    {
        Pass(e, ProwlerPose.Running);
        if (!e.Rallied && Vector3.Distance(e.Home, e.At) > 1800) { GiveUp(e); return; }
        bool back = false;
        if (--e.LeadRethink <= 0)
        {
            if (!Pace(e, ref e.LeadSpeed, e.LeadTop)) { GiveUp(e); return; }
            e.Range = Vector3.Distance(hero.Body, e.At);
            e.Aim = e.Corner;
            if (e.Range > 3000 || e.Lost > 90) { GiveUp(e); return; }
            back = Clear(hero.Body, e.At, 25);
            if (!back) (e.Lost, e.Rethink) = (0, _random.UpTo(2) + 2);
        }
        if (back || Vector3.Distance(e.Corner, e.At) < e.LeadSpeed)
        {
            e.Lost = e.Rethink = 0;
            Turn(e, ProwlerMood.Leading);
            return;
        }
        Intercept(e, hero);
    }

    private void Intercept(Prowler e, Quarry hero)
    {
        if (--e.LeadBreath < 0 && e.LeadSpeed > 5) e.LeadSpeed--;
        if (Vector3.Distance(e.Aim, e.At) > 1) e.LeadFacing = Swing(e.LeadFacing, e.At, e.Aim, 10);
        if (e.Range < 400 || e.Lost > 15) e.Facing = Swing(e.Facing, e.At, hero.Body, 5);
        else
        {
            e.Facing = Swing(e.Facing, e.LeadFacing, 5);
            if (MathF.Abs(Field.Turn.Between(e.Facing, e.LeadFacing)) > 10 && e.LeadSpeed > 5) e.LeadSpeed--; // 0x0027F150: turning on both sides
        }
        Land(e, Apart(e, e.At + Field.Turn.Forward(e.LeadFacing) * e.LeadSpeed), 9);
    }

    /// <summary>It takes aim for eight steps and then goes straight: if there is a wall ahead it gives up.</summary>
    private void Charge(Prowler e, Quarry hero)
    {
        Pass(e, ProwlerPose.Running);
        if (e.Rethink < 8)
        {
            e.Aim = hero.Shown;
            e.ChargeFacing = Toward(e.At, hero.Shown);
            e.Rethink++;
        }
        if (--e.Breath < 0 || e.Relieved) { GiveUp(e); return; }
        e.Facing = Swing(e.Facing, e.ChargeFacing, 15);
        if (!Clear(e.At, e.At + Field.Turn.Forward(e.ChargeFacing) * 100, 25)) { GiveUp(e); return; }
        Land(e, e.At + Field.Turn.Forward(e.Facing) * e.Speed, 5);
    }
}
