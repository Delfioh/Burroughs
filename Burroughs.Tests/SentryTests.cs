using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Battle;
using Burroughs.Field;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class SentryTests
{
    private static Sentry One(byte watches = 0, short mission = 0, byte habit = 0)
    {
        var row = new byte[36];
        (row[0], row[1], row[0xA], row[0xB], row[0xE]) = (10, 3, habit, watches, 19);
        foreach (var (at, value) in new (int, short)[] { (2, -820), (4, 451), (6, 12), (8, 270), (0x10, 311), (0x12, mission), (0x14, 26), (0x16, 1646) })
            BitConverter.GetBytes(value).CopyTo(row, at);
        return Assert.Single(Sentry.ReadAll(TbcrFile.Parse(Fake.Tbcr((36, row.Concat(new byte[36]).ToArray())))));
    }

    [Fact]
    public void The_story_posts_a_guard_between_two_flags()
    {
        var guard = One();
        Assert.Equal(new Sentry(10, 3, new(-820, 451, 12), 270, 19, 311, 0, 26, 1646, false), guard);
        bool Holds(Sentry s, params int[] on) => s.Holds(on.Contains);
        Assert.False(Holds(guard));
        Assert.True(Holds(guard, 26));
        Assert.False(Holds(guard, 26, 1646));
        Assert.False(Holds(One(mission: 4), 26)); // le missioni a tempo non ci sono ancora
    }

    /// <summary>Chi è di guardia non si sposta, neanche se Flynn gli passa davanti, ma toccarlo fa cominciare il suo incontro.</summary>
    [Fact]
    public void A_guard_never_leaves_its_post()
    {
        var herd = new Prowlers(FieldTests.Room(), new[] { new ProwlerKind(1, 1300, 30, 18, 40, 18, 30, 23) }, ProwlerZone.Default, new GameRandom(1), _ => (0, 0));
        herd.Post(One() with { Kind = 0 }, default);
        var guard = Assert.Single(herd.All);
        var hero = new Vector3(-1000, 451, 12);
        for (int i = 0; i < 500; i++) { Assert.Null(herd.Touch(hero, 90)); herd.Advance(new Quarry(hero, hero, 90)); }
        Assert.Equal((new Vector3(-820, 451, 12), 270f, ProwlerMood.Posted), (guard.At, guard.Facing, guard.Mood));
        var met = herd.Touch(new(-860, 451, 12), 90)!.Value.Enemy;
        Assert.Equal((311, true), (met.Encounter, met.Staged));
    }

    private static readonly Vector3 There = new(-820, 451, 12);
    private static Prowlers Herd() => new(FieldTests.Room(), new[] { new ProwlerKind(1, 1300, 30, 18, 40, 18, 30, 23) }, ProwlerZone.Default, new GameRandom(1), _ => (7, 0));

    /// <summary>Rianimati da Caronte si riappare accanto a chi ci ha battuti: non c'è finché non ci si allontana, poi torna di guardia e si può riprovare.</summary>
    [Fact]
    public void A_guard_hides_from_the_one_it_has_just_beaten_until_they_step_away()
    {
        var herd = Herd();
        herd.Post(One() with { Kind = 0 }, There + new Vector3(60, 0, 0));
        var guard = Assert.Single(herd.All);
        for (int i = 0; i < 3000; i++) { Assert.Null(herd.Touch(There, 90)); herd.Advance(new Quarry(There, There, 90)); }
        Assert.Equal((ProwlerMood.Hidden, 0), (guard.Mood, herd.Active));
        var aside = There + new Vector3(-460, 0, 0);
        for (int i = 0; i < 600; i++) herd.Advance(new Quarry(aside, aside, 90));
        Assert.Equal((ProwlerMood.Posted, There, 1), (guard.Mood, guard.At, herd.Active));
        Assert.Null(herd.Touch(There + new Vector3(-61, 0, 0), 90));
        Assert.Equal(311, herd.Touch(There + new Vector3(-59, 0, 0), 90)!.Value.Enemy.Encounter);
    }

    [Theory]
    [InlineData(0, 0, 1000, ProwlerMood.Posted)]
    [InlineData(0, 0, 199, ProwlerMood.Hidden)]
    [InlineData(1, 0, 1000, ProwlerMood.Posted)]
    [InlineData(1, 113, 1000, ProwlerMood.Hidden)]
    [InlineData(2, 113, 1000, ProwlerMood.Hidden)]
    [InlineData(3, 0, 10, ProwlerMood.Posted)]
    public void A_guard_begins_in_sight_or_not(byte habit, short mission, float away, ProwlerMood mood)
    {
        var herd = Herd();
        herd.Post(One(mission: mission, habit: habit) with { Kind = 0 }, There + new Vector3(away, 0, 0));
        Assert.Equal(mood, Assert.Single(herd.All).Mood);
    }

    /// <summary>Chi insegue e rinuncia rientra, ma resta il nemico della storia e aspetta otto secondi.</summary>
    [Fact]
    public void A_guard_that_gives_up_keeps_its_battle()
    {
        var herd = Herd();
        herd.Post(One(watches: 1) with { Kind = 0 }, There + new Vector3(1000, 0, 0));
        var guard = Assert.Single(herd.All);
        guard.Mood = ProwlerMood.Leaving;
        var far = There + new Vector3(-1000, 0, 0);
        for (int i = 0; i < 3; i++) herd.Advance(new Quarry(far, far, 90));
        Assert.Equal((311, ProwlerMood.Hidden, 240), (guard.Encounter, guard.Mood, guard.Delay));
    }

    /// <summary>Le salme di Shinjuku (incarico 210): ognuna ha la sua bandiera, e il suo script viene prima della battaglia.</summary>
    [Fact]
    public void Quest_guards_stay_beaten()
    {
        byte[] Row(short mission, short ahead, int first, short later)
        {
            var row = new byte[36];
            row[0] = 1;
            BitConverter.GetBytes(mission).CopyTo(row, 0x12);
            BitConverter.GetBytes(ahead).CopyTo(row, 0x18); row[0x1A] = 1;
            BitConverter.GetBytes(first).CopyTo(row, 0x1C);
            BitConverter.GetBytes(later).CopyTo(row, 0x20); row[0x22] = 2;
            return row;
        }
        var all = Sentry.ReadAll(TbcrFile.Parse(Fake.Tbcr((36, new[] { Row(210, 710, 0, 0), Row(133, 0, 0, 633), Row(210, 710, 0, 0), Row(115, 0, 1, 615), Row(0, 0, 0, 0) }.SelectMany(r => r).ToArray())))).ToArray();
        Assert.Equal(new[] { 784, 784, 785, 784, 0 }, all.Select(s => s.Beaten));
        Assert.Equal(new[] { "e710_01", null, "e710_01", "e615_02", null }, all.Select(s => s.Ahead));
        Assert.Equal(new[] { null, "e633_02", null, null, null }, all.Select(s => s.Afterwards));
        Assert.True(all[2].Holds(f => f == 784, _ => true));
        Assert.False(all[0].Holds(f => f == 784, _ => true));
    }

    /// <summary>Le otto dell'incarico 129: ne gira una sola, e quando un'altra è più vicina quella svanisce e tocca a lei.</summary>
    [Fact]
    public void Guards_that_take_turns_come_out_one_at_a_time()
    {
        Assert.True(One(mission: 129, habit: 2).Shifts);
        Assert.False(One(habit: 2).Shifts);
        var herd = new Prowlers(FieldTests.Room(), new[] { new ProwlerKind(1, 300, 30, 18, 40, 18, 30, 23) }, ProwlerZone.Default, new GameRandom(1), _ => (7, 0));
        var one = One(watches: 1, mission: 129, habit: 2) with { Kind = 0 };
        Vector3 left = new(-2000, 451, 12), right = new(2000, 451, 12);
        herd.Post(one with { At = left }, default);
        herd.Post(one with { At = right }, default);
        var (a, b) = (herd.All[0], herd.All[1]);
        void Stay(float x, int steps)
        {
            var hero = new Vector3(x, 451, 12);
            for (int i = 0; i < steps; i++) { herd.Advance(new Quarry(hero, hero, 90)); Assert.True(herd.All.Count(e => e.Visible) < 2); }
        }
        Stay(-1000, 1);
        Assert.Equal((ProwlerMood.Rising, ProwlerMood.Hidden), (a.Mood, b.Mood));
        Stay(-1000, 600);
        Assert.True(a.Visible); // gli altri dopo dodici secondi rientrano
        Stay(100, 100);
        Assert.True(a.Visible); // la nascosta conta trecento in più
        Stay(1000, 100);
        Assert.Equal((false, true), (a.Visible, b.Visible));
    }
}

public class PatrolTests
{
    private static Sentry Tour()
    {
        var row = new byte[36];
        (row[0], row[1], row[0xE]) = (1, 3, 5);
        foreach (var (at, value) in new (int, short)[] { (2, -4828), (0xC, 332), (0x10, 523), (0x12, 133) }) BitConverter.GetBytes(value).CopyTo(row, at);
        var stops = new byte[60];
        BitConverter.GetBytes(332).CopyTo(stops, 0);
        void Stop(int k, byte part, short x, short minutes)
        {
            int at = 4 + k * 14;
            (stops[at], stops[at + 1], stops[at + 12], stops[at + 13]) = (1, part, 1, (byte)(part - 1));
            foreach (var (o, value) in new[] { (2, x), (4, (short)451), (6, (short)12), (8, (short)90), (10, minutes) }) BitConverter.GetBytes(value).CopyTo(stops, at + o);
        }
        Stop(0, 3, -820, 2);
        Stop(1, 4, -500, 1);
        Stop(2, 3, -400, 2);
        return Assert.Single(Sentry.ReadAll(TbcrFile.Parse(Fake.Tbcr((36, row.Concat(new byte[36]).ToArray()), (60, stops)))));
    }

    [Fact]
    public void A_patrol_walks_its_stops_in_a_ring_by_the_clock()
    {
        var (s, clock) = (Tour(), new Burroughs.Events.Patrols());
        Assert.Equal((3, 3, "b001_02"), (s.Stops.Count, clock.Placed(s).Part, clock.Current(s).Backdrop));
        Assert.Equal(-820, clock.Placed(s).At.X); // non -4828, che sta nella sua riga
        Assert.False(clock.Turn(s, 100));
        Assert.False(clock.Turn(s, 219));
        Assert.True(clock.Turn(s, 220));
        Assert.Equal(4, clock.Placed(s).Part);
        var kept = new Burroughs.Events.Patrols();
        kept.Restore(clock.Record());
        Assert.False(kept.Turn(s, 279));
        Assert.True(kept.Turn(s, 5000)); // una tappa per volta, anche se è passato tanto
        Assert.Equal(-400, kept.Placed(s).At.X);
        Assert.True(kept.Turn(s, 5120));
        Assert.Equal(-820, kept.Placed(s).At.X);
        Assert.False(kept.Turn(s with { Mission = 137 }, 9999)); // un altro incarico: si riparte
    }

    [Fact]
    public void It_fades_in_thirty_steps_and_comes_up_elsewhere_or_not_at_all()
    {
        var herd = new Prowlers(FieldTests.Room(), new[] { new ProwlerKind(1, 1300, 30, 18, 40, 18, 30, 23) }, ProwlerZone.Default, new GameRandom(1), _ => (0, 0));
        herd.Post(Tour() with { Kind = 0, At = new(-820, 451, 12) }, default);
        var guard = Assert.Single(herd.All);
        var hero = new Vector3(9000, 451, 9000);
        void Steps(int n) { for (int i = 0; i < n; i++) herd.Advance(new Quarry(hero, hero, 90)); }
        Steps(5);
        herd.Send(0, null);
        Steps(31);
        Assert.Equal((ProwlerMood.Moving, ProwlerPose.Fading), (guard.Mood, guard.Pose));
        Steps(1);
        Assert.Equal((ProwlerMood.Elsewhere, false), (guard.Mood, guard.Visible));
        Assert.InRange(guard.Patience, 30, 130); // i conti ricominciano (0x0020C40C)
        Steps(400);
        Assert.False(guard.Visible);
        herd.Send(0, (new(-400, 451, 12), 45));
        Steps(1);
        Assert.Equal((ProwlerMood.Rising, new Vector3(-400, 451, 12), 45f), (guard.Mood, guard.At, guard.Facing));
        Steps(62);
        Assert.Equal(ProwlerMood.Posted, guard.Mood);
    }
}
