using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Burroughs.Battle;
using Burroughs.Field;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>The enemies on the map: when they appear, how they see, how they chase, when they touch. Room and numbers are made up.</summary>
public class ProwlerTests
{
    private static readonly ProwlerKind Chaser = new(1, 1300, 1, 17, 0, 0, 0, 0), Leader = new(1, 1300, 0, 0, 1, 18, 0, 0), Charger = new(1, 1300, 0, 0, 0, 0, 1, 23);

    private static Prowlers Herd(ProwlerKind kind, params Prowler[] all)
    {
        var herd = new Prowlers(FieldTests.Room(), new[] { kind }, ProwlerZone.Default, new GameRandom(1), _ => (7, 0)) { Grace = 0, Active = all.Count(e => e.Visible) };
        herd.All.AddRange(all);
        return herd;
    }

    private static Prowler Watcher(Vector3 at, float facing = 0) =>
        new() { Birthplace = at, Home = at, At = at, Facing = facing, Mood = ProwlerMood.Watching, OnScreen = true, Patience = 1000 };

    private static Quarry Still(Vector3 at, bool busy = false) => new(at, at, 0, busy);

    private static TbcrFile Nests()
    {
        static byte[] Row(int size, params (int At, int Value)[] shorts)
        {
            var r = new byte[size];
            foreach (var (at, value) in shorts) BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(at), (short)value);
            return r;
        }
        const int here = 5 << 8 | 4, sure = 20 << 8 | 100; // map 4, area 5; a hundred the first time, twenty afterwards
        byte[] End(int size) => Row(size, (0, -1));
        return TbcrFile.Parse(Fake.Tbcr((8, End(8)), (8, Row(8, (0, 4), (2, 5), (4, 82), (6, 85)).Concat(End(8)).ToArray()),
            (24, Row(24, (0, here), (2, -100), (6, 300), (8, 200), (10, 100), (14, 1 << 8), (0x10, 70), (0x14, 851), (0x16, sure)).Concat(End(24)).ToArray()),
            (28, Row(28, (0, here), (6, -200), (8, 400), (10, 180), (0x10, 852), (0x12, sure), (0x18, -600), (0x1A, 90)).Concat(End(28)).ToArray()),
            (44, Row(44, (0, here), (2, -100), (6, 700), (8, 200), (10, 100), (0x14, 853), (0x16, sure), (0x18, 300), (0x1A, 200), (0x1C, 900), (0x1E, 45), (0x20, 0), (0x24, 900), (0x26, 90), (0x28, 20), (0x2A, 300)).Concat(End(44)).ToArray())));
    }

    [Fact]
    public void Ambushes_are_drawn_on_arrival_and_spring_once()
    {
        var all = Ambush.ReadAll(Nests()).ToArray();
        Assert.Equal(new[] { AmbushKind.Alarm, AmbushKind.Burst, AmbushKind.Leap }, all.Select(a => a.Kind));
        Assert.Equal((true, 70, 851, 100, 20), (all[0].Packed, all[0].After, all[0].Once, all[0].First, all[0].Later));
        Assert.Equal((new Vector3(0, 0, -600), 90f, 400f), (all[1].From, all[1].Facing, all[1].Wide));
        Assert.Equal((new Vector3(300, 200, 900), new Vector3(0, 0, 900), 20, 300f), (all[2].From, all[2].To, all[2].Steps, all[2].Rise));

        Ambushes Enter(int part, params int[] on) => new(all, 4, part, on.Contains, new GameRandom(1));
        Assert.Empty(Enter(6, 70).Set);
        Assert.Equal(new[] { AmbushKind.Burst, AmbushKind.Leap }, Enter(5).Set.Select(a => a.Kind)); // the alarm waits for its flag
        var set = Enter(5, 70);
        Assert.Equal(3, set.Set.Count);
        AmbushKind[] Walk(Vector3 from, Vector3 to, float facing) => set.Step(to, from, facing).Select(a => a.Kind).ToArray();
        Assert.Empty(Walk(new(0, 0, 0), new(0, 0, 100), 0));
        Assert.Equal(new[] { AmbushKind.Alarm }, Walk(new(0, 0, 200), new(0, 0, 250), 0));
        Assert.Empty(Walk(new(0, 0, 200), new(0, 0, 250), 0));
        Assert.Equal(new[] { AmbushKind.Leap }, Walk(new(0, 0, 600), new(0, 0, 650), 0));
        Assert.Empty(set.Step(new(0, 0, -190), new(0, 0, -210), 180)); // turned the wrong way
        Assert.Single(set.Step(new(0, 0, -190), new(0, 0, -210), 0).Concat(set.Step(new(0, 0, -210), new(0, 0, -190), 0)));

        Assert.True(Ambush.Deserted(Nests(), 4, 5, f => f == 82));
        Assert.False(Ambush.Deserted(Nests(), 4, 5, f => f is 82 or 85));
        Assert.False(Ambush.Deserted(Nests(), 4, 5, _ => false));
        Assert.False(Ambush.Deserted(Nests(), 4, 6, _ => true));
    }

    [Fact]
    public void One_leaps_over_and_gives_chase()
    {
        var kind = new ProwlerKind(1, 1300, 1, 17, 0, 0, 0, 0);
        var e = new Prowler { At = new(5000, 0, 5000), Home = new(5000, 0, 5000), Kind = 1 };
        var guard = new Prowler { Kind = 1, Delay = 1000, Post = new Sentry(0, 0, default, 0, 1, 0, 0, 0, 0, false) };
        var herd = new Prowlers(FieldTests.Room(), new[] { kind, kind }, ProwlerZone.Default, new GameRandom(1), _ => (7, 0)) { Grace = 0 };
        herd.All.AddRange(new[] { guard, e });
        var landed = new List<bool>();
        var heard = new List<int>();
        herd.Lands += (_, down) => landed.Add(down);
        herd.Cries += (_, which) => heard.Add(which);
        herd.Spring(new Ambush(AmbushKind.Leap, 4, 5, 0, 0, 0, 0, 0, 0, false, new(100, 100, 0), 0, new(0, 0, 0), 0, 20, 300), 0);
        Assert.Equal((ProwlerMood.Leaping, false), (e.Mood, e.Visible));
        float top = 0;
        for (int i = 0; i < 20; i++) { herd.Advance(Still(new(0, 0, 150))); top = Math.Max(top, e.At.Y); if (i == 9) Assert.Equal((350f, 50f), (MathF.Round(e.At.Y), MathF.Round(e.At.X))); }
        Assert.Equal((ProwlerPose.Leaping, true, 1), (e.Pose, e.Visible, herd.Active));
        Assert.Equal(new[] { false, true }, landed);
        Assert.Equal(new[] { Prowlers.Shout }, heard);
        herd.Advance(Still(new(0, 0, 150)));
        Assert.Equal((new Vector3(0, 0, 0), ProwlerMood.Alert, 6, 1), (e.At, e.Mood, e.Time, herd.Hunters));
    }

    [Fact]
    public void The_alarm_rouses_everyone_and_brings_the_far_ones_close()
    {
        var kind = new ProwlerKind(1, 1300, 1, 17, 0, 0, 0, 0);
        var near = Watcher(new(0, 0, 300));
        near.Kind = 1;
        var far = new Prowler { At = new(5000, 0, 5000), Home = new(5000, 0, 5000), Kind = 1 };
        var big = new Prowler { At = new(5000, 0, 5000), Home = new(5000, 0, 5000), Kind = 11 };
        var herd = new Prowlers(FieldTests.Room(), Enumerable.Repeat(kind, 12).ToArray(), ProwlerZone.Default, new GameRandom(1), _ => (7, 0)) { Grace = 0, Active = 1 };
        herd.All.AddRange(new[] { near, far, big });
        herd.Spring(new Ambush(AmbushKind.Alarm, 4, 5, 0, 0, 0, 0, 0, 0, false, default, 0, default, 0, 0, 0), 0);
        Assert.Equal((ProwlerMood.Roused, ProwlerMood.Summoned, ProwlerMood.Hidden), (near.Mood, far.Mood, big.Mood));
        herd.Advance(Still(Vector3.Zero));
        Assert.Equal((ProwlerMood.Alert, 1), (near.Mood, herd.Hunters));
        Assert.Equal((ProwlerMood.Answering, 2), (far.Mood, herd.Active));
        Assert.InRange(far.At.Length(), 560, 610);
        for (int i = 0; i < 22; i++) herd.Advance(Still(Vector3.Zero));
        Assert.True(far.Hunting || far.Mood == ProwlerMood.Alert, far.Mood.ToString());
    }

    [Fact]
    public void Every_shape_has_three_cries_and_the_sword_draws_the_last()
    {
        Assert.Equal(new[] { 0x242, 0x243, 0x247, 0x24F, 0x242, 0x257, 0 }, new[] { (0, 0), (1, 1), (2, 2), (5, 1), (11, 0), (20, 0), (21, 0) }.Select(k => Prowlers.CryOf(k.Item1, k.Item2)));
        var e = Watcher(new Vector3(0, 0, 200));
        var herd = Herd(Chaser, e);
        var heard = new List<int>();
        herd.Cries += (_, which) => heard.Add(which);
        e.Mood = ProwlerMood.Alert;
        herd.Advance(Still(Vector3.Zero));
        e.Mood = ProwlerMood.Struck;
        e.Time = 0;
        herd.Advance(Still(Vector3.Zero));
        herd.Advance(Still(Vector3.Zero));
        Assert.Equal(new[] { Prowlers.Shout, Prowlers.Groan }, heard);
    }

    /// <summary>Measured in the original: hit at the eighth step, it shakes by 10, 9, 8…, and the battle starts seven steps later.</summary>
    [Fact]
    public void A_sword_stroke_opens_the_battle_seven_steps_later()
    {
        var e = Watcher(new Vector3(0, 0, 200));
        var beside = Watcher(new Vector3(200, 0, -40));
        var herd = Herd(Chaser, e, beside);
        (herd.Hunters, beside.OnScreen) = (1, false);
        e.Mood = ProwlerMood.Charging;
        var hero = Vector3.Zero;
        herd.Advance(new Quarry(hero, hero, 0, Cut: new Blade(hero, 0)));
        Assert.Equal((ProwlerMood.Struck, 0, 180f), (e.Mood, herd.Hunters, MathF.Round(e.Facing)));
        Assert.NotEqual(ProwlerMood.Struck, beside.Mood);
        var seen = new List<float>();
        for (int i = 0; i < 6; i++) { Assert.Null(herd.Touch(hero, 0)); herd.Advance(Still(hero)); seen.Add(e.At.X); }
        Assert.Equal(new[] { 10f, -9, 8, -7, 6, -5 }, seen);
        Assert.Equal((e, Opening.Ambush), herd.Touch(hero, 0)!.Value);
    }

    [Fact]
    public void Whoever_has_just_risen_is_safe_from_the_sword()
    {
        var e = Watcher(new Vector3(0, 0, 100));
        (e.Mood, e.Time) = (ProwlerMood.Rising, 20);
        var herd = Herd(Chaser, e);
        var cut = new Quarry(Vector3.Zero, Vector3.Zero, 0, Cut: new Blade(Vector3.Zero, 0));
        herd.Advance(cut);
        Assert.Equal(ProwlerMood.Rising, e.Mood);
        herd.Advance(cut);
        Assert.Equal(ProwlerMood.Struck, e.Mood);
    }

    [Fact]
    public void They_rise_only_when_flynn_is_neither_too_near_nor_too_far()
    {
        foreach (var (away, comes) in new[] { (100f, false), (600f, true), (2500f, false) })
        {
            var e = new Prowler { Delay = 5 };
            var herd = Herd(Chaser, e);
            herd.All[0].OnScreen = false;
            for (int i = 0; i < 40; i++) herd.Advance(Still(new Vector3(0, 0, away)));
            if (away < 2000) Assert.Equal(comes, e.Mood == ProwlerMood.Rising);
            Assert.Equal(comes ? 1 : 0, away < 2000 ? herd.Active : 0);
        }
        var full = Herd(Chaser, new Prowler { Delay = 1 });
        full.Active = full.Most;
        full.Advance(Still(new Vector3(0, 0, 600)));
        Assert.Equal(ProwlerMood.Hidden, full.All[0].Mood);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Whoever_sees_flynn_runs_him_down(int way)
    {
        var e = Watcher(new Vector3(0, 0, -900), 180);
        var herd = Herd(new[] { Chaser, Leader, Charger }[way], e);
        var hero = new Vector3(0, 0, 0);
        int steps = 0;
        while (herd.Touch(hero, 0) == null && steps < 200) { herd.Advance(Still(hero)); steps++; }
        Assert.InRange(steps, 40, 120);
        Assert.Equal(1, herd.Hunters);
        Assert.Equal(new[] { ProwlerMood.Chasing, ProwlerMood.Leading, ProwlerMood.Charging }[way], e.Mood);
        Assert.Equal(Opening.Enemies, herd.Touch(hero, 0)!.Value.First);
        Assert.Equal(Opening.Drawn, herd.Touch(hero, 180)!.Value.First);
        var cries = new List<int>();
        herd.Cries += (_, which) => cries.Add(which);
        herd.Touch(hero, 180);
        Assert.Equal(new[] { Prowlers.Groan }, cries);
    }

    [Fact]
    public void Nobody_sees_from_off_screen_or_through_walls_or_in_the_first_two_seconds()
    {
        var hero = Still(Vector3.Zero);
        var off = Watcher(new Vector3(0, 0, 500));
        off.OnScreen = false;
        var herd = Herd(Chaser, off);
        for (int i = 0; i < 60; i++) herd.Advance(hero);
        Assert.Equal(0, herd.Hunters);

        var hidden = Watcher(new Vector3(0, 0, 2100)); // beyond the wall of the room
        herd = Herd(Chaser, hidden);
        for (int i = 0; i < 60; i++) herd.Advance(Still(new Vector3(0, 0, 1500)));
        Assert.Equal(0, herd.Hunters);

        herd = Herd(Chaser, Watcher(new Vector3(0, 0, 500)));
        herd.Grace = 60;
        for (int i = 0; i < 59; i++) herd.Advance(hero);
        Assert.Equal(0, herd.Hunters);
        herd.Advance(hero);
        Assert.Equal(1, herd.Hunters);
    }

    /// <summary>Whoever cuts off the way aims where Flynn will be; if he stands still, where he is (the real speed is at +0x20 of the manager).</summary>
    [Theory]
    [InlineData(20, true)]
    [InlineData(0, false)]
    public void A_leader_aims_ahead_only_of_someone_who_moves(float speed, bool ahead)
    {
        var e = Watcher(new(0, 0, 0));
        (e.Mood, e.LeadSpeed, e.LeadTop, e.LeadBreath) = (ProwlerMood.Leading, 10, 10, 200);
        var hero = new Vector3(0, 0, 800);
        Herd(Leader, e).Advance(new Quarry(hero, hero, 90, Speed: speed));
        Assert.Equal(ahead, e.Aim.X > 100);
        Assert.Equal(hero.Z, e.Aim.Z, 1f);
    }

    /// <summary>0x0027F150 gives the absolute value: the braking in a turn applies on both sides.</summary>
    [Theory]
    [InlineData(90)]
    [InlineData(270)]
    public void A_leader_slows_down_turning_either_way(float facing)
    {
        var e = Watcher(new(0, 0, 0), facing);
        (e.Mood, e.LeadSpeed, e.LeadTop, e.LeadBreath, e.LeadRethink, e.Range) = (ProwlerMood.Leading, 18, 18, 200, 5, 800);
        e.Aim = new(0, 0, 800);
        Herd(Leader, e).Advance(Still(new(0, 0, 800)));
        Assert.Equal(17, e.LeadSpeed);
    }

    /// <summary>Whoever has raised an alarm does not think of home and starts faster (+0x13D).</summary>
    [Theory]
    [InlineData(false, ProwlerMood.Losing)]
    [InlineData(true, ProwlerMood.Chasing)]
    public void Whoever_was_rallied_never_minds_how_far_home_is(bool rallied, ProwlerMood then)
    {
        var e = Watcher(new(0, 0, 0));
        (e.Home, e.Mood, e.Rallied, e.Speed, e.TopSpeed, e.Breath) = (new(0, 0, -2600), ProwlerMood.Chasing, rallied, 6, 17, 100);
        Herd(Chaser, e).Advance(Still(new(0, 0, 800)));
        Assert.Equal(then, e.Mood);

        var seen = Watcher(new(0, 0, 0));
        (seen.Mood, seen.Time, seen.Rallied) = (ProwlerMood.Alert, 7, rallied);
        Herd(Chaser, seen).Advance(Still(new(0, 0, 800)));
        Assert.Equal(ProwlerMood.Chasing, seen.Mood);
        if (rallied) { Assert.Equal(17, seen.Speed); Assert.InRange(seen.TopSpeed, 18, 21); } else Assert.Equal((6f, 17f), (seen.Speed, seen.TopSpeed));
    }

    [Fact]
    public void One_hunts_at_a_time_and_a_nearer_one_takes_over()
    {
        Prowler first = Watcher(new Vector3(0, 0, -1200)), second = Watcher(new Vector3(400, 0, 400));
        second.OnScreen = false;
        var herd = Herd(Chaser, first, second);
        for (int i = 0; i < 20; i++) herd.Advance(Still(Vector3.Zero));
        Assert.True(first.Hunting);
        second.OnScreen = true;
        herd.Advance(Still(Vector3.Zero));
        Assert.True(first.Relieved);
        Assert.Equal((ProwlerMood.Alert, 90), (second.Mood, herd.Truce));
        // Whoever has been relieved does not stop at once: it slows down every time it reconsiders, and below 5 it gives up.
        for (int i = 0; i < 60; i++) herd.Advance(Still(Vector3.Zero));
        Assert.False(first.Hunting);
        Assert.Equal(1, herd.Hunters);
    }

    [Fact]
    public void After_twelve_seconds_without_news_it_goes_home_and_comes_back_as_someone_else()
    {
        var e = Watcher(new Vector3(0, 0, 500));
        e.OnScreen = false;
        e.Birthplace = new Vector3(100, 0, 500);
        var herd = Herd(Chaser, e);
        var seen = new HashSet<ProwlerMood>();
        for (int i = 0; i < 361 + 31 + 31 + 3; i++) { herd.Advance(Still(Vector3.Zero)); seen.Add(e.Mood); }
        Assert.Subset(seen, new HashSet<ProwlerMood> { ProwlerMood.Losing, ProwlerMood.Fading, ProwlerMood.Leaving, ProwlerMood.Hidden });
        Assert.Equal((ProwlerMood.Hidden, 7, e.Birthplace, 0), (e.Mood, e.Encounter, e.At, herd.Active));
    }

    [Fact]
    public void The_newborn_and_the_fading_touch_nobody_and_long_ones_reach_ahead()
    {
        var e = Watcher(new Vector3(0, 0, 50));
        var herd = Herd(Chaser with { Model = 6 }, e);
        Assert.NotNull(herd.Touch(Vector3.Zero, 0));
        (e.Mood, e.Time) = (ProwlerMood.Rising, 19);
        Assert.Null(herd.Touch(Vector3.Zero, 0));
        e.Time = 20;
        Assert.NotNull(herd.Touch(Vector3.Zero, 0));
        e.Pose = ProwlerPose.Fading;
        Assert.Null(herd.Touch(Vector3.Zero, 0));
        (e.Mood, e.Pose, e.At, e.Facing) = (ProwlerMood.Chasing, ProwlerPose.Running, new Vector3(0, 0, -120), 0);
        Assert.NotNull(herd.Touch(Vector3.Zero, 0));
        e.Facing = 180;
        Assert.Null(herd.Touch(Vector3.Zero, 0));
    }

    [Fact]
    public void A_group_is_drawn_by_weight_and_shows_its_strongest()
    {
        var area = new EncounterArea(10, 2, (5, 1), new[] { (3, 1), (4, 9) });
        // The story changes who is met: the first row with its flag raised and the other still down counts.
        var all = new[] { area with { Part = 1 }, area with { After = 396 }, area with { Until = 60, Backdrop = (5, 2) }, area with { Backdrop = (5, 3) } };
        var story = new HashSet<int>();
        int Row() => Array.IndexOf(all, EncounterArea.Choose(all, 10, 2, story.Contains));
        Assert.Equal(2, Row());
        story.Add(60);
        Assert.Equal(3, Row());
        story.Add(396);
        Assert.Equal(1, Row());
        Assert.Null(EncounterArea.Choose(all, 9, 2, story.Contains));
        var random = new GameRandom(5);
        int rare = Enumerable.Range(0, 2000).Count(_ => Prowlers.Draw(area, random) == 3);
        Assert.InRange(rare, 140, 260);

        byte[] code = new byte[0x349000];
        for (int i = 0; i < 3; i++) for (int k = 0; k < 8; k++) BinaryPrimitives.WriteInt16LittleEndian(code.AsSpan(0x348CA8 + i * 16 + k * 2), (short)(i + 1 + k * 10));
        Array.Fill(code, (byte)1, 0x347620, 1000);
        code[0x347620 + 2] = 2;
        code[0x347620 + 3] = 0;
        var kinds = ProwlerKinds.Read(code)!;
        var saved = new StringWriter();
        kinds.Save(saved);
        foreach (var k in new[] { kinds, ProwlerKinds.Load(new StringReader(saved.ToString())) })
        {
            Assert.Equal(3, k.All.Count);
            Assert.Equal(new ProwlerKind(2, 12, 22, 32, 42, 52, 62, 72), k.All[1]);
            var sheets = Enumerable.Range(0, 4).Select(i => Sheet(i, i == 1 ? 5 : 9, false)).ToArray();
            Assert.Equal(2, k.Of(new Formation(1, new[] { 1, 2, 3 }), sheets)); // 2 and 3 tie: the first counts
            sheets[3] = Sheet(3, 1, true);
            Assert.Equal(0, k.Of(new Formation(1, new[] { 1, 2, 3 }), sheets));
            Assert.Equal(1, k.Of(5000));
        }
        Assert.Null(ProwlerKinds.Read(code.AsSpan(0, 0x347000)));
        code[0x347620] = 9;
        Assert.Null(ProwlerKinds.Read(code));

        static EnemySheet Sheet(int id, int level, bool chief)
        {
            var row = new byte[0x80];
            (row[2], row[3]) = ((byte)level, (byte)(chief ? 1 : 0));
            return EnemySheet.Read(id, row);
        }
    }

    [Fact]
    public void A_zone_has_its_rules_and_its_birthplaces()
    {
        byte[] rule = new byte[40];
        (rule[0], rule[1], rule[3]) = (10, 2, 30);
        int at = 4;
        foreach (short x in new short[] { 1500, 1600, 500, 150, 1000, 70, 6 }) { BinaryPrimitives.WriteInt16LittleEndian(rule.AsSpan(at), x); at += 2; }
        (rule[18], rule[19]) = (2, 3);
        var system = TbcrFile.Parse(Fake.Tbcr((1, new byte[1]), (1, new byte[1]), (1, new byte[1]), (20, rule)));
        Assert.Equal(new ProwlerZone(30, 1500, 1600, 500, 150, 1000, 70, 6, 2, 3), ProwlerZone.Of(system, 10, 2));
        Assert.Same(ProwlerZone.Default, ProwlerZone.Of(system, 10, 3));
        byte[] places = { 10, 2, 0xFF, 0xFF, 2, 0, 0, 1, 10, 3, 0, 0, 0, 0, 0, 0 };
        Assert.Equal(new[] { new Vector3(-1, 2, 256) }, ProwlerZone.Places(TbcrFile.Parse(Fake.Tbcr((8, places))), 10, 2));
    }

    /// <summary>With Estoma Sword a weak one that is hit does not make one fight: seven steps, then it fades in fifteen. The strong one and story ones are fought as usual.</summary>
    [Theory]
    [InlineData(true, 1, false, true)]
    [InlineData(false, 1, false, false)]
    [InlineData(true, 11, false, false)]
    [InlineData(true, 1, true, false)]
    public void A_weak_one_struck_with_Estoma_Sword_vanishes(bool weak, int kind, bool staged, bool gone)
    {
        var e = new Prowler { At = new(0, 0, 100), Home = new(0, 0, 100), Mood = ProwlerMood.Watching, Patience = 1000, Encounter = 5, Kind = kind, Staged = staged };
        var herd = new Prowlers(FieldTests.Room(), Enumerable.Repeat(new ProwlerKind(1, 1300, 30, 18, 40, 18, 30, 23), 21).ToArray(), ProwlerZone.Default, new GameRandom(1), _ => (7, 1)) { Grace = 0, Active = 1, Weak = group => group == 5 && weak };
        herd.All.Add(e);
        bool? cut = null;
        herd.Cut += (_, banished) => cut = banished;
        var hero = new Vector3(0, 0, 0);
        herd.Advance(new Quarry(hero, hero, 0, false, new Blade(hero, 0)));
        Assert.Equal(gone, cut);
        (Prowler, Opening)? met = null;
        for (int i = 0; i < 8 && met == null; i++) { met = herd.Touch(hero, 0); herd.Advance(new Quarry(hero, hero, 0)); }
        Assert.Equal(gone, met == null);
        if (!gone) return;
        Assert.Equal(ProwlerMood.Banished, e.Mood);
        for (int i = 0; i < 16; i++) herd.Advance(new Quarry(hero, hero, 0));
        Assert.False(e.Visible);
    }
}
