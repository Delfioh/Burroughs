using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Battle;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>What happens when you pass that way.</summary>
public enum AmbushKind
{
    /// <summary>The alarm: all the enemies of the area notice Flynn at once, and the far ones appear around the character (table 2, 0x002D29F4).</summary>
    Alarm = 1,
    /// <summary>One pops out at a spot, and stays there watching (table 3, 0x001F9020).</summary>
    Burst = 2,
    /// <summary>One jumps on you, from a wall or from a higher floor (table 4, 0x001F90E4).</summary>
    Leap = 3,
}

/// <summary>
/// A prepared ambush (map/all/MapEnemyTable.tbb, tables 2, 3 and 4; 24, 28 and 44 bytes). The first time is almost always certain, and after that it happens twenty or thirty times in a hundred.
/// </summary>
/// <param name="Once">The flag that says whether it has already sprung; 0 if there is no first time.</param>
/// <param name="First">How many times in a hundred it is there, until it has sprung, and how many afterwards.</param>
/// <param name="Wide">How wide the passage to cross is; only for the one that pops out.</param>
/// <param name="Packed">The summoned ones crowd closer around Flynn; only for the alarm.</param>
/// <param name="To">Where the jumper lands, facing where, in how many steps and rising by how much.</param>
public sealed record Ambush(AmbushKind Kind, int Map, int Part, int After, int Until, int Once, int First, int Later, float Wide, bool Packed, Vector3 From, float Facing, Vector3 To, float Landing, int Steps, float Rise)
{
    /// <summary>The passage to cross, for the one that pops out: where it is and which way you go.</summary>
    public (Vector3 At, float Facing) Line { get; init; }
    /// <summary>Where you set foot, for the other two.</summary>
    internal GroundFace? Floor { get; init; }

    public static IEnumerable<Ambush> ReadAll(TbcrFile enemies)
    {
        for (int kind = 1; kind <= 3 && kind + 1 < enemies.Tables.Count; kind++)
            for (int i = 0; i < enemies.Tables[kind + 1].RowCount; i++)
            {
                var r = enemies.Tables[kind + 1].Row(i).ToArray();
                if (r[0] == 0xFF) break;
                int Short(int at) => BitConverter.ToInt16(r, at);
                Vector3 Place(int at) => new(Short(at), Short(at + 2), Short(at + 4));
                if (kind == 2)
                {
                    yield return new Ambush(AmbushKind.Burst, r[0], r[1], 0, 0, Short(0x10), r[0x12], r[0x13], Short(8), false, Place(0x14), Short(0x1A), default, 0, 0, 0) { Line = (Place(2), Short(0xA)) };
                    continue;
                }
                bool leaps = kind == 3;
                yield return new Ambush((AmbushKind)kind, r[0], r[1], Short(0x10), Short(0x12), Short(0x14), r[0x16], r[0x17], 0, !leaps && r[0xF] != 0,
                    leaps ? Place(0x18) : default, leaps ? Short(0x1E) : 0, leaps ? Place(0x20) : default, leaps ? Short(0x26) : 0, leaps ? Short(0x28) : 0, leaps ? Short(0x2A) : 0)
                    { Floor = FloorZones.Lay(Place(2), Short(8), Short(0xA), Short(0xC), (sbyte)r[0xE]) };
            }
    }

    /// <summary>The areas where, between two story flags, no ordinary enemy roams at all (table 1, 8 bytes; 0x0021BFEC).</summary>
    public static bool Deserted(TbcrFile enemies, int map, int part, Func<int, bool> flag)
    {
        for (int i = 0; enemies.Tables.Count > 1 && i < enemies.Tables[1].RowCount; i++)
        {
            var r = enemies.Tables[1].Row(i).ToArray();
            int Short(int at) => BitConverter.ToInt16(r, at);
            if (Short(0) == map && Short(2) == part && (Short(4) == 0 || flag(Short(4))) && (Short(6) == 0 || !flag(Short(6)))) return true;
        }
        return false;
    }
}

/// <summary>
/// The ambushes of an area. On entering, a random roll decides which ones are there (0x002791FC, 0x0021DB28); then each springs only once.
/// </summary>
public sealed class Ambushes
{
    private readonly List<Ambush> _set = new();
    public IReadOnlyList<Ambush> Set => _set;

    public Ambushes(IEnumerable<Ambush> all, int map, int part, Func<int, bool> flag, GameRandom random)
    {
        foreach (var a in all.Where(a => a.Map == map && a.Part == part))
        {
            if (a.After != 0 && !flag(a.After) || a.Until != 0 && flag(a.Until)) continue;
            int chance = a.Once != 0 && !flag(a.Once) ? a.First : a.Later;
            if (random.UpTo(99) <= chance) _set.Add(a);
        }
    }

    /// <summary>Those sprung with this step, which are then gone. One per kind: the game looks at no others.</summary>
    public IEnumerable<Ambush> Step(Vector3 body, Vector3 before, float facing)
    {
        foreach (var kind in new[] { AmbushKind.Burst, AmbushKind.Alarm, AmbushKind.Leap })
        {
            var sprung = _set.FirstOrDefault(a => a.Kind == kind && (a.Floor is { } floor ? FloorZones.Touches(floor, body) : Doorways.Passes(a.Line.At, a.Line.Facing, a.Wide, body, before, facing)));
            if (sprung == null) continue;
            _set.Remove(sprung);
            yield return sprung;
        }
    }
}

public sealed partial class Prowlers
{
    private const float Far = 1500;
    /// <summary>Who can be called: not the sentries, and only the shapes up to the tenth.</summary>
    private static bool Common(Prowler e) => e.Post == null && Slight(e);
    /// <summary>How many have already reappeared around Flynn with this alarm, and whether crowded.</summary>
    private int _around;
    private bool _packed;

    /// <param name="eye">Which way the camera looks: the summoned ones fan out from there.</param>
    public void Spring(Ambush a, float eye)
    {
        Eye = eye;
        if (a.Kind == AmbushKind.Alarm)
        {
            (_around, _packed) = (0, a.Packed);
            foreach (var e in All.Where(Common))
                if (e.Mood == ProwlerMood.Hidden) Turn(e, ProwlerMood.Summoned);
                else if (e.Mood is ProwlerMood.Watching or ProwlerMood.Choosing or ProwlerMood.Strolling) Turn(e, ProwlerMood.Roused);
            return;
        }
        if (All.FirstOrDefault(e => Common(e) && e.Mood == ProwlerMood.Hidden) is not { } one) return;
        (one.Home, one.At, one.Facing, one.Jump) = (a.From, a.From, a.Facing, a); // from then on that is its home (0x001F90B0, 0x001F9258)
        Turn(one, a.Kind == AmbushKind.Leap ? ProwlerMood.Leaping : ProwlerMood.Bursting);
    }

    /// <summary>The camera angle at this step: whoever appears later is placed by that one, not by the one from when the alarm sprang.</summary>
    public float Eye { get; set; }

    /// <summary>
    /// 0x002DFAD4: a spot from which Flynn can be seen, at the same height. The first at the far end of the view, the others spreading right and left; from the fourteenth on, closer. Four attempts.
    /// </summary>
    private bool Gather(Prowler e, Vector3 hero)
    {
        for (int i = 0; i < 4; i++)
        {
            int k = _around++;
            float angle = Eye + (k + 1) / 2 * (_packed ? 25 : 35) * ((k & 1) != 0 ? -1 : 1);
            float away = _random.UpTo(50) + (_packed ? k > 12 ? 500 : 900 : k > 12 ? 250 : 560);
            var at = hero + Field.Turn.Forward(angle) * away;
            if (!Clear(at, hero, 35)) continue;
            (e.At, e.Facing) = (at, Toward(at, hero));
            return true;
        }
        return false;
    }

    /// <summary>It has seen Flynn, or at least knows where the player is.</summary>
    private void Spot(Prowler e, int time = 0)
    {
        Hunters++;
        (e.Lost, e.Age, e.Grunt) = (0, 0, 0);
        Turn(e, ProwlerMood.Alert);
        e.Time = time;
    }

    /// <summary>0x0020C56C: one that was already around. If it can see Flynn from where it is, it starts off; otherwise it appears nearby.</summary>
    private void Rouse(Prowler e, Quarry hero)
    {
        Pass(e, ProwlerPose.Standing);
        e.Rallied = true;
        if (MathF.Abs(hero.Shown.Y - e.At.Y) < 120 && Vector3.Distance(hero.Shown, e.At) < Far && Clear(hero.Shown, e.At, 35)) Spot(e);
        else Turn(e, ProwlerMood.Answering);
    }

    /// <summary>
    /// 0x0020C808: one that was hidden. If near it pops out at its place, if far it appears around Flynn. If there are already too many around, or there is no room, it stays hidden (in the game it ends up among the idle ones, but with no figure).
    /// </summary>
    private void Heed(Prowler e, Quarry hero)
    {
        if (Active >= Most) { Turn(e, ProwlerMood.Hidden); return; }
        if (Vector3.Distance(hero.Body, e.At) < Far) e.At = e.Home;
        else if (!Gather(e, hero.Shown)) { Turn(e, ProwlerMood.Hidden); return; }
        Active++;
        e.Rallied = true;
        Turn(e, ProwlerMood.Answering);
        (e.Time, e.Delay, e.Pose) = (1, 0, ProwlerPose.Rising);
    }

    /// <summary>0x0020C69C: it pops out, and after twenty steps, two more for each one before it, it knows where Flynn is. If there is a wall in between it stops there.</summary>
    private void Answer(Prowler e, Quarry hero, int turn)
    {
        if (e.Time == 0)
        {
            if (!Gather(e, hero.Shown)) { Rest(e, 30); return; }
            e.Rallied = true;
        }
        if (e.Time == 1) Cries?.Invoke(e, Mumble);
        if (Pass(e, ProwlerPose.Rising) <= 20 + 2 * turn) return;
        if (Clear(hero.Shown, e.At, 35)) Spot(e); else Rest(e, 30);
    }

    /// <summary>0x0020CCC8: twenty steps, and then it stays on guard.</summary>
    private void Burst(Prowler e)
    {
        if (e.Time == 0)
        {
            if (Active >= Most) return;
            Active++;
            Cries?.Invoke(e, Mumble);
        }
        if (Pass(e, ProwlerPose.Rising) <= 20) return;
        Turn(e, ProwlerMood.Watching);
        (e.Patience, e.Age, e.Grunt, e.Pose) = (9999, 0, 0, ProwlerPose.Standing);
    }

    /// <summary>0x0020C974: an arc from one point to another; the cry at the fourth step, and in the last four it turns toward Flynn. Once landed, it runs after the player.</summary>
    private void Leap(Prowler e, Quarry hero)
    {
        var jump = e.Jump!;
        if (e.Time == 0)
        {
            if (Active >= Most) return;
            Active++;
        }
        Pass(e, ProwlerPose.Leaping);
        e.At = e.Time > jump.Steps ? jump.To : jump.From + (jump.To - jump.From) * e.Time / jump.Steps + new Vector3(0, MathF.Sin(MathF.PI * e.Time / jump.Steps) * jump.Rise, 0);
        e.Facing = e.Time >= jump.Steps - 4 ? Swing(e.Facing, e.At, hero.Shown, 10) : Swing(e.Facing, jump.Landing, 2);
        if (e.Time == 4) Cries?.Invoke(e, Shout);
        if (e.Time == jump.Steps - 4) Lands?.Invoke(jump.To, false);
        if (e.Time == jump.Steps) Lands?.Invoke(jump.To, true);
        if (e.Time <= jump.Steps) return;
        if (Clear(hero.Shown, e.At, 35)) { Spot(e, 6); return; }
        Turn(e, ProwlerMood.Watching);
        e.Patience = 10;
    }

    /// <summary>The jumper is about to touch the ground, and then touches it: everything shakes then.</summary>
    public event Action<Vector3, bool>? Lands;
}
