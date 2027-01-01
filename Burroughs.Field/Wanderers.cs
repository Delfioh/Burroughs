using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Battle;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>An enemy on the world map: a red token, with no shape and no cone of sight.</summary>
public sealed class Wanderer
{
    public Vector3 At;
    /// <summary>How far below or above the ground it is: it pops up from 500 below, and sinks when its time is up.</summary>
    public float Depth;
    public int Encounter;
    /// <summary>The shape it would have in a dungeon: here it serves only for the voice.</summary>
    public int Kind;
    /// <summary>The story put it there: it stays still, does not expire, and leads to an encounter of its own.</summary>
    public bool Staged;
    public Sentry? Post;
    /// <summary>Born right on top of Flynn: it pops up when the player leaves.</summary>
    public bool Hidden;

    internal int Spot = -1, Life = -1;
    internal bool Rising, Chases, Over;
    internal float Speed;
}

/// <summary>
/// The enemies of the world map (0x00266704, 0x00264B14, 0x003958A8). On entering four are born, then one every four seconds: they are born at one of the points of the area neither
/// too close nor too far, live between five and fifteen seconds, and every half second check whether Flynn is in range. The more you walk without fighting the farther
/// they see and the faster they run.
/// </summary>
public sealed class Wanderers
{
    public const int First = 4;
    /// <summary>How many in all, sentries included. The game would also have a limit of four, but nobody raises its counter (<c>+0x14</c>, 0x00232C64): in the original the fifth is born.</summary>
    public const int Most = 16;
    private const int Every = 120, Blind = 60, Looks = 15, Sinks = 10, ChanceToChase = 30;
    private const int Touches = 150;
    private const float Deep = 500, Climbs = 50, FarthestSight = 1500, TopSpeed = 35;

    private readonly Vector3[] _places;
    private readonly Func<GameRandom, (int Encounter, int Kind)> _pick;
    private readonly GameRandom _random;
    private float _sight = 600, _speed = 20;
    private int _clock, _blind = Blind;

    public List<Wanderer> All { get; } = new();
    /// <summary>One is born (false), or starts chasing (true): in both cases it makes itself heard (0x001E2878).</summary>
    public event Action<Wanderer, bool>? Stirs;

    /// <param name="pick">Which group is encountered on touching one.</param>
    public Wanderers(IReadOnlyList<Vector3> places, Func<GameRandom, (int Encounter, int Kind)> pick, GameRandom random, Vector3 hero)
    {
        (_places, _pick, _random) = (places.ToArray(), pick, random);
        for (int i = 0; i < First; i++) Appear(hero, 900, 3000, true);
    }

    public const float Lifts = 100, Tilts = 60;

    /// <summary>
    /// 0x003955FC: how much they rise and tilt toward the viewer, from 0 to 1. It happens when a building has brought the eye almost straight overhead: from there, upright, they would not be seen.
    /// Flynn's token does not do it (0x00265E24).
    /// </summary>
    public static float Lean(Vector3 eye, Vector3 look) => Math.Clamp((Vector3.Normalize(eye - look).Y - 0.9f) * 10, 0, 1);

    /// <summary>One posed by hand (--nemici=x,y,z;x,y,z), for screenshots.</summary>
    public void Pose(Vector3 at) => All.Add(new Wanderer { At = at, Life = 450 });

    public void Post(Sentry sentry, Vector3 hero) =>
        All.Add(new Wanderer { At = sentry.At, Encounter = sentry.Encounter, Kind = sentry.Kind, Staged = true, Post = sentry, Hidden = Vector3.Distance(hero, sentry.At) < 200 });

    /// <param name="ready">On entering an area they are already up.</param>
    private void Appear(Vector3 hero, float near, float far, bool ready = false)
    {
        if (All.Count >= Most) return;
        var free = Enumerable.Range(0, _places.Length).Where(i => All.All(w => w.Spot != i) && Vector3.Distance(hero, _places[i]) is var away && away > near && away < far).ToArray();
        if (free.Length == 0) return;
        int spot = free[_random.UpTo(free.Length - 1)];
        var (encounter, kind) = _pick(_random);
        var one = new Wanderer { At = _places[spot], Spot = spot, Encounter = encounter, Kind = kind, Life = 150 + _random.UpTo(300), Rising = !ready, Depth = ready ? 0 : -Deep };
        All.Add(one);
        if (!ready) Stirs?.Invoke(one, false);
    }

    /// <summary>With Estoma Sword a weak group vanishes as soon as you touch it, without the sword (0x00396664).</summary>
    public Func<int, bool>? Weak { get; set; }
    public event Action<Wanderer>? Banished;

    /// <summary>
    /// 0x0039658C: whoever is within 150, as the crow flies and in whole units. All are gone through and the closest wins; each one that beats those before vanishes, even if later
    /// there is one closer still.
    /// </summary>
    public Wanderer? Touch(Vector3 hero)
    {
        Wanderer? met = null;
        int near = Touches;
        foreach (var one in All.ToArray())
        {
            if (one.Hidden || one.Rising && one.Staged || (int)Vector3.Distance(one.At, hero) is var far && far >= near) continue;
            (near, met) = (far, one);
            All.Remove(one);
        }
        if (met == null || met.Staged || Weak?.Invoke(met.Encounter) != true) return met;
        (_sight, _speed) = (600, 20); // 0x001D59DC
        Banished?.Invoke(met);
        return null;
    }

    /// <param name="stuck">The token shakes on the poison: chasers move on, but sight and speed do not grow (0x002FB94C is not run).</param>
    public void Advance(Vector3 hero, bool walks, bool stuck = false)
    {
        if (!stuck)
        {
            // 0x002FBB60 when standing, 0x002FBCD8 when walking: one or the other.
            _sight = MathF.Min(FarthestSight, _sight + (walks ? 1 : 0.2f));
            if (walks) _speed = MathF.Min(TopSpeed, _speed + 0.05f);
            if (_blind > 0) _blind--;
        }
        if (++_clock >= Every) { _clock = 0; Appear(hero, 300, 4000); }
        foreach (var one in All)
        {
            if (one.Hidden && Vector3.Distance(one.At, hero) > 300) (one.Hidden, one.Rising, one.Depth) = (false, true, -Deep);
            // 0x0039611C: first time passes, then it decides, then it rises or sinks.
            bool over = !one.Staged && --one.Life <= 0;
            if (!one.Staged) Chase(one, hero);
            if (one.Rising && (one.Depth += Climbs) > 0) (one.Rising, one.Depth) = (false, 0);
            if (!one.Staged && one.Life < Sinks) one.Depth -= Climbs;
            one.Over = over;
        }
        All.RemoveAll(w => w.Over);
    }

    private void Chase(Wanderer one, Vector3 hero)
    {
        if (one.Chases)
        {
            var way = hero - one.At;
            if (way.Length() > 0.001f) one.At += Vector3.Normalize(way) * one.Speed;
            return;
        }
        if (_blind > 0 || one.Life % Looks != 0 || _random.UpTo(100) >= ChanceToChase || Vector3.Distance(one.At, hero) >= _sight) return;
        (one.Chases, one.Speed, one.Life) = (true, _speed, Math.Max(60, one.Life));
        Stirs?.Invoke(one, true);
    }
}
