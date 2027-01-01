using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Field;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Una partita sola: ciò che resta da una scena all'altra e su disco, chi perde, e chi gioca da solo per provarla. Tutto inventato.</summary>
public class JourneyTests
{
    private static T Kept<T>(T what) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(what))!;

    [Fact]
    public void A_fighter_comes_back_from_disk_as_he_was()
    {
        var hero = Fighter.Novice("Prova", 3, (80, 50), new[] { 7, 8, 9, 10, 11 }, new[] { 12 });
        (hero.Hp, hero.Mp, hero.Experience) = (31, 7, 400);
        var again = Fighter.From(Kept(hero.Record()), null, _ => null, new Dictionary<int, Passive>());
        Assert.True(again.Hero);
        Assert.Equal(("Prova", 3, 31, 80, 7, 50, 400L), (again.Name, again.Level, again.Hp, again.MaxHp, again.Mp, again.MaxMp, again.Experience));
        Assert.Equal(hero.Stats, again.Stats);
        Assert.Equal(new[] { 12 }, again.Skills);

        var sheet = new Demon(7, 1, 2, 40, 20, 5, 10, new[] { 5, 5, 5, 5, 5 }, new[] { 3, 4 }, new Resistance[Resistance.Count]);
        var demon = Fighter.From(sheet, "Imp");
        demon.Hp = 0;
        var fallen = Fighter.From(Kept(demon.Record()), sheet, _ => null, new Dictionary<int, Passive>());
        Assert.Equal((7, 0, demon.MaxHp, false), (fallen.Demon, fallen.Hp, fallen.MaxHp, fallen.Hero));
        fallen.Rest();
        Assert.Equal((fallen.MaxHp, fallen.MaxMp), (fallen.Hp, fallen.Mp));
    }

    [Fact]
    public void Quests_and_open_chests_come_back_too()
    {
        var log = new QuestLog();
        log.Give(1, begins: true);
        log.Give(2, begins: true);
        log.End(2);
        var again = new QuestLog();
        again.Give(9, begins: true);
        again.Restore(Kept(log.Record()));
        Assert.Equal((true, false, true, false), (again.Is(1, 1), again.Is(2, 1), again.Is(2, 4), again.Is(9, 0)));

        var memory = new HoardMemory { Clocks = { [10] = 90, [101] = 7 } };
        memory.Opened.UnionWith(new[] { 3, 5 });
        memory.Lit.Add(8);
        var back = new HoardMemory();
        back.Restore(Kept(memory.Record()));
        Assert.Equal((90, 7), (back.Clocks[10], back.Clocks[101]));
        Assert.Equal(new[] { 3, 5 }, back.Opened.Order());
        Assert.Equal(new[] { 8 }, back.Lit);
        back.Restore(null); // un salvataggio di prima che ci fosse
        Assert.Equal((0, 0, 0), (back.Clocks.Count, back.Opened.Count, back.Lit.Count));
    }

    [Fact]
    public void A_chest_opened_before_leaving_stays_open()
    {
        var chest = new Treasure(4, 10, 2, default, 0, TreasureKind.Chest, 0, 0, 0, 7, 0, "");
        var memory = new HoardMemory();
        Hoard Enter() => new Hoard(new[] { chest }, Array.Empty<TreasureLot>(), _ => 0, null, memory).Enter(10);
        Assert.Equal(7, Enter().Take(chest));
        Assert.True(Enter().Opened(chest));
    }

    [Theory]
    [InlineData(1, 0, 1, 81)]
    [InlineData(4, 0, 1, 352)]
    [InlineData(4, 7200, 1, 704)]
    [InlineData(4, 99999, 1, 704)]
    [InlineData(4, 0, 0.5f, 176)]
    [InlineData(4, 3600, 3, 1584)]
    public void Charon_asks_more_as_time_goes_by(int level, int seconds, float factor, int price) => Assert.Equal(price, Charon.Price(level, seconds, factor));

    [Theory]
    [InlineData(165, false, "ProcCharonRequestFirst")] // anche senza un soldo: dice che aspetterà
    [InlineData(0, false, null)] // i due carcerieri non chiedono niente
    [InlineData(0, true, "ProcCharonRequestFirst")]
    public void He_asks_as_soon_as_one_is_back(int debt, bool coins, string? asks) => Assert.Equal(asks, Charon.Collects(debt, coins));

    [Theory]
    [InlineData(165, 164, null)]
    [InlineData(165, 165, "ProcCharonRequestSecond")]
    [InlineData(0, 900, null)]
    public void Then_he_waits_for_the_money(int debt, int macca, string? asks) => Assert.Equal(asks, Charon.Settles(debt, macca));

    private static EventStage Play(Action<EventStage> set, params (int Command, int[] With)[] calls)
    {
        var stage = new EventStage();
        set(stage);
        var takes = calls.GroupBy(c => c.Command).ToDictionary(g => g.Key, g => g.First().With.Length);
        var code = calls.SelectMany(c => c.With.Reverse().Select(v => (Op.PushIS, (ushort)v, 0u)).Append((Op.Comm, (ushort)c.Command, 0u))).Append((Op.End, (ushort)0, 0u)).ToArray();
        var script = new Script(Flw0File.Parse(Fake.Flw0("prova", Array.Empty<int>(), code)), "prova", stage, new Shared(), takes);
        for (int i = 0; i < 50 && script.Step(); i++) stage.Tick();
        return stage;
    }

    [Fact]
    public void The_price_becomes_a_debt_and_the_ferryman_gives_his_verdict()
    {
        int debt = 0;
        var stage = Play(s => (s.Price, s.Owe) = (() => 352, n => debt = n), (0x233, Array.Empty<int>()), (0x232, new[] { 1 }), (0x042, new[] { 24, 77 }));
        Assert.Equal((352, 1, 77), (debt, stage.Verdict, stage.Number));
        (int, int) given = default;
        Play(s => s.Give = (item, many) => given = (item, many), (0x20D, new[] { 20, 5 }));
        Assert.Equal((20, 5), given);
        stage = Play(s => s.Owe = n => debt = n, (0x05D, new[] { 0 }), (0x232, new[] { 0 }));
        Assert.Equal((0, 0), (debt, stage.Verdict));
    }

    [Fact]
    public void Sleeping_heals_everyone()
    {
        int nights = 0;
        Play(s => s.Heal = () => nights++, (0x07B, Array.Empty<int>()));
        Assert.Equal(1, nights);
    }

    [Fact]
    public void A_path_crosses_the_room_and_stops_at_the_walls()
    {
        var paths = new Footpaths(FieldTests.Room(600), default);
        Assert.InRange(paths.Count, 100, 400);
        var way = paths.Route(default, new Vector3(400, 0, -400))!;
        Assert.InRange((way[^1] - new Vector3(400, 0, -400)).Length(), 0, 100);
        Assert.All(way.Zip(way.Skip(1)), p => Assert.InRange((p.First - p.Second).Length(), 1, 250));
        Assert.Null(paths.Route(default, new Vector3(2000, 0, 0)));
    }

    [Fact]
    public void A_path_goes_around_what_must_not_be_touched()
    {
        var ground = FieldTests.Room(600);
        Vector3 from = new(0, 0, -400), to = new(0, 0, 400);
        var bar = new Doorway(1, 0, 10, 2, DoorwayKind.Event, 0, 0, 0, default, 180, 2);
        Assert.Contains(new Footpaths(ground, from).Route(from, to)!, p => MathF.Abs(p.X) < 200 && MathF.Abs(p.Z) < 60);
        var around = new Footpaths(ground, from, shut: new Doorways(new[] { bar })).Route(from, to)!;
        Assert.DoesNotContain(around, p => MathF.Abs(p.X) < 300 && MathF.Abs(p.Z) < 40);
    }
}
