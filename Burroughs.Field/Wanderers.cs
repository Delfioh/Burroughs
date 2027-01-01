using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Battle;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>Un nemico sulla mappa del mondo: una pedina rossa, senza sagoma e senza vista a cono.</summary>
public sealed class Wanderer
{
    public Vector3 At;
    /// <summary>Quanto sta sotto o sopra il suolo: sbuca da 500 sotto, e affonda quando il suo tempo finisce.</summary>
    public float Depth;
    public int Encounter;
    /// <summary>La sagoma che avrebbe in un sotterraneo: qui serve solo per la voce.</summary>
    public int Kind;
    /// <summary>L'ha messo lì la storia: sta fermo, non scade, e porta a un incontro suo.</summary>
    public bool Staged;
    public Sentry? Post;
    /// <summary>Nato con Flynn addosso: sbuca quando lui se ne va.</summary>
    public bool Hidden;

    internal int Spot = -1, Life = -1;
    internal bool Rising, Chases, Over;
    internal float Speed;
}

/// <summary>
/// I nemici della mappa del mondo (0x00266704, 0x00264B14, 0x003958A8). Entrando ne nascono quattro, poi uno ogni quattro secondi: nascono in uno dei punti della zona né
/// troppo vicini né troppo lontani, vivono fra cinque e quindici secondi, e ogni mezzo secondo guardano se Flynn è a tiro. Più si cammina senza combattere più
/// vedono lontano e corrono.
/// </summary>
public sealed class Wanderers
{
    public const int First = 4;
    /// <summary>Quanti in tutto, guardie comprese. Il gioco avrebbe anche un limite di quattro, ma il suo contatore (<c>+0x14</c>, 0x00232C64) non lo alza nessuno: in Pocky il quinto nasce.</summary>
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
    /// <summary>Ne nasce uno (falso), o comincia a rincorrere (vero): in tutti e due i casi si fa sentire (0x001E2878).</summary>
    public event Action<Wanderer, bool>? Stirs;

    /// <param name="pick">Che gruppo si incontra toccandone uno.</param>
    public Wanderers(IReadOnlyList<Vector3> places, Func<GameRandom, (int Encounter, int Kind)> pick, GameRandom random, Vector3 hero)
    {
        (_places, _pick, _random) = (places.ToArray(), pick, random);
        for (int i = 0; i < First; i++) Appear(hero, 900, 3000, true);
    }

    public const float Lifts = 100, Tilts = 60;

    /// <summary>
    /// 0x003955FC: quanto si alzano e si inclinano verso chi guarda, da 0 a 1. Succede quando un palazzo ha portato l'occhio quasi a piombo: da lì, dritte, non si vedrebbero.
    /// La pedina di Flynn non lo fa (0x00265E24).
    /// </summary>
    public static float Lean(Vector3 eye, Vector3 look) => Math.Clamp((Vector3.Normalize(eye - look).Y - 0.9f) * 10, 0, 1);

    /// <summary>Uno messo in posa a mano (--nemici=x,y,z;x,y,z), per le foto.</summary>
    public void Pose(Vector3 at) => All.Add(new Wanderer { At = at, Life = 450 });

    public void Post(Sentry sentry, Vector3 hero) =>
        All.Add(new Wanderer { At = sentry.At, Encounter = sentry.Encounter, Kind = sentry.Kind, Staged = true, Post = sentry, Hidden = Vector3.Distance(hero, sentry.At) < 200 });

    /// <param name="ready">Entrando in una zona sono già in piedi.</param>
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

    /// <summary>Con Estoma Sword un gruppo debole sparisce appena lo si tocca, senza spada (0x00396664).</summary>
    public Func<int, bool>? Weak { get; set; }
    public event Action<Wanderer>? Banished;

    /// <summary>
    /// 0x0039658C: chi è entro 150, in linea d'aria e a unità intere. Si scorrono tutti e vince il più vicino; ognuno che batte quelli prima sparisce, anche se poi
    /// ce n'è uno più vicino ancora.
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

    /// <param name="stuck">La pedina trema sul veleno: chi rincorre va avanti, ma vista e velocità non crescono (0x002FB94C non passa).</param>
    public void Advance(Vector3 hero, bool walks, bool stuck = false)
    {
        if (!stuck)
        {
            // 0x002FBB60 da fermi, 0x002FBCD8 camminando: o l'uno o l'altro.
            _sight = MathF.Min(FarthestSight, _sight + (walks ? 1 : 0.2f));
            if (walks) _speed = MathF.Min(TopSpeed, _speed + 0.05f);
            if (_blind > 0) _blind--;
        }
        if (++_clock >= Every) { _clock = 0; Appear(hero, 300, 4000); }
        foreach (var one in All)
        {
            if (one.Hidden && Vector3.Distance(one.At, hero) > 300) (one.Hidden, one.Rising, one.Depth) = (false, true, -Deep);
            // 0x0039611C: prima passa il tempo, poi decide, poi sale o affonda.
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
