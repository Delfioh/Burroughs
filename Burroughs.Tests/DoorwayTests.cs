using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Burroughs.Field;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Doors, crawlways and jumps. Tables and room are made up; timings and flight are those measured in the original.</summary>
public class DoorwayTests
{
    private static byte[] Row(int size, params (int At, object Value)[] fields)
    {
        var row = new byte[size];
        var w = new BinaryWriter(new MemoryStream(row));
        foreach (var (at, value) in fields)
        {
            w.Seek(at, SeekOrigin.Begin);
            if (value is uint u) w.Write(u);
            else if (value is short s) w.Write(s);
            else if (value is byte b) w.Write(b);
            else w.Write(Encoding.ASCII.GetBytes((string)value));
        }
        return row;
    }

    private static TbcrFile Table()
    {
        var doors = Row(32, (0, 0x01000007u), (4, 8u), (8, (byte)3), (9, (byte)2), (10, (byte)0x20), (0x12, (byte)3), (0x13, (byte)4), (0x14, (short)5), (0x16, (short)-100), (0x18, (short)20), (0x1A, (short)300), (0x1C, (short)90), (0x1E, (byte)2))
            .Concat(Row(32, (8, (byte)0xFF))).ToArray();
        var landings = Row(12, (0, (byte)3), (1, (byte)4), (2, (byte)5), (3, (byte)7), (4, (short)10), (6, (short)-20), (8, (short)30), (10, (short)270)).Concat(Row(12, (0, (byte)0xFF))).ToArray();
        var rules = Row(28, (0, 0x01000007u), (4, (short)50), (12, "uno")).Concat(Row(28, (0, 0x01000007u), (6, (short)60), (12, "due"))).Concat(Row(28)).ToArray();
        return TbcrFile.Parse(Fake.Tbcr((32, doors), (12, landings), (28, rules)));
    }

    [Fact]
    public void The_tables_say_where_a_doorway_is_where_it_leads_and_when_it_exists()
    {
        var table = Table();
        var door = Assert.Single(Doorway.ReadAll(table));
        Assert.Equal(new Doorway(0x01000007, 8, 3, 2, DoorwayKind.Crawl, 3, 4, 5, new(-100, 20, 300), 90, 2) { Row = 0, Creak = 0xAF }, door);
        Assert.Equal((600, 200, 120), door.Extent);
        Assert.Equal(new Landing(3, 4, 5, new(10, -20, 30), 270) { Floor = 7 }, Assert.Single(Landing.ReadAll(table)));

        var rules = DoorwayRule.ReadAll(table).ToArray();
        Assert.Equal(new[] { "uno", "due" }, rules.Select(r => r.Script));
        bool There(params int[] on) => DoorwayRule.Present(door, rules, on.Contains);
        Assert.True(There());
        Assert.False(There(60));
        Assert.True(There(50, 60));
        Assert.True(DoorwayRule.Present(door with { Id = 0x81001401 }, rules, _ => false));
        Assert.False(DoorwayRule.Present(door with { Id = 0x01001106 }, rules, _ => false));
        Assert.True(DoorwayRule.Present(door with { Id = 0x01001106, Kind = DoorwayKind.Seal }, rules, _ => false)); // type 0x12 is always there (0x0027BEBC)
    }

    [Theory] // e508_15 in the original, from both sides: at (0, 0, -1700), heading 180
    [InlineData(-1622, 180, true)]
    [InlineData(-1740, 0, false)]
    [InlineData(-1850, 0, true)]
    [InlineData(-1700, 59, false)]
    [InlineData(-1700, 300, false)]
    [InlineData(-1700, 299, true)]
    public void The_gauntlet_wants_who_walked_in_on_the_spot(float z, float facing, bool astray)
    {
        var door = new Doorway(0x9815000, 0, 5, 8, DoorwayKind.Event, 0, 0, 0, new(0, 0, -1700), 180, 0);
        Assert.Equal(0, Doorways.Stance(door) % 360);
        Assert.Equal(astray, Doorways.Astray(door, 5, new(0, 0, z), facing));
        Assert.False(Doorways.Astray(door, 35, new(0, 0, z), facing)); // the script has already taken Flynn to another map (e219_01): he must not be placed there
    }

    [Fact]
    public void A_side_quest_pauses_the_story()
    {
        var door = new Doorway(0x100, 0, 1, 1, DoorwayKind.Event, 0, 0, 0, default, 0, 0);
        DoorwayRule Rule(int number, int stance, uint id = 0x100) => new(id, 0, 0, "e010_01") { Number = number, Stance = stance };
        bool There(DoorwayRule rule, int active) => DoorwayRule.Present(door, new[] { rule }, _ => false, _ => false, active);
        Assert.True(There(Rule(10, 1), 0));
        Assert.False(There(Rule(10, 0), 7)); // absent while the quest lasts
        Assert.False(There(Rule(10, 1), 7));
        Assert.True(There(Rule(10, 5), 7)); // present, but turns you back
        Assert.True(Rule(10, 5).Halted(7));
        Assert.False(Rule(10, 2).Halted(7));
        Assert.False(Rule(601, 5).Halted(7)); // not a story one
        Assert.False(Rule(0, 5).Halted(7));
        Assert.False(Rule(10, 5, 0x03303001).Halted(7));
        Assert.False((Rule(10, 5) with { Quest = 7 }).Halted(7));
        var gate = door with { Id = 0x10105021 };
        Assert.True(DoorwayRule.Bars(gate, 7, _ => false));
        Assert.False(DoorwayRule.Bars(gate, 0, _ => false));
        Assert.False(DoorwayRule.Bars(gate, 7, f => f == 1687));
        var last = door with { Id = 0x90301405 };
        Assert.False(DoorwayRule.Bars(last, 7, f => f == 352));
        Assert.True(DoorwayRule.Bars(last, 7, f => f is 352 or 350));
        Assert.False(DoorwayRule.Bars(last, 7, f => f is 352 or 350 or 351));
    }

    [Fact]
    public void A_rule_can_put_a_room_behind_a_door_that_only_wanted_a_look()
    {
        var door = new Doorway(9, 0, 20, 3, DoorwayKind.Inspect, 0, 0, 0, default, 0, 0);
        var rules = new[] { new DoorwayRule(9, 258, 0, "0", Room: 65), new DoorwayRule(9, 259, 0, "scena") };
        Assert.Equal((DoorwayKind.Room, 65), (DoorwayRule.Now(door, rules, f => f == 258).Kind, DoorwayRule.Now(door, rules, f => f == 258).ToMap));
        Assert.Same(door, DoorwayRule.Now(door, rules, f => f == 259));
        Assert.Same(door, DoorwayRule.Now(door, rules, _ => false));
    }

    [Fact]
    public void A_side_quest_opens_its_own_points_and_comes_before_the_story()
    {
        byte[] none = Row(12, (0, (byte)0xFF)), end = Row(28, (0, uint.MaxValue));
        var quests = Row(28, (0, 7u), (4, (short)112), (8, (short)1280), (12, "sua")).Concat(Row(28, (0, 7u), (6, (short)230), (12, "di nessuno"))).Concat(end).ToArray();
        var omens = Row(12, (0, (byte)1), (1, (byte)10), (2, (byte)8), (4, (short)1280), (6, (short)1281), (8, (short)161))
            .Concat(Row(12, (0, (byte)1), (1, (byte)19), (2, (byte)2), (8, (short)211))).Concat(Row(12, (0, (byte)2), (3, (byte)4), (6, (short)150), (10, (short)1))).Concat(none).ToArray();
        var table = TbcrFile.Parse(Fake.Tbcr((32, Row(32, (8, (byte)0xFF))), (12, none), (28, Row(28, (0, 7u), (12, "storia"))), (20, Row(20)), (28, quests), (12, Row(12)), (12, Row(12)), (12, omens)));

        var rules = DoorwayRule.ReadAll(table).ToArray();
        Assert.Equal(new[] { ("sua", 112), ("storia", 0) }, rules.Select(r => (r.Script, r.Quest)));
        string Plays(int quest, params int[] on) => rules.First(r => r.Holds(on.Contains, q => q == quest)).Script;
        Assert.Equal("storia", Plays(0));
        Assert.Equal("sua", Plays(112));
        Assert.Equal("storia", Plays(112, 1280)); // the scene has already played
        Assert.False(rules[0].Holds(_ => false));

        var all = Omen.ReadAll(table).ToArray();
        Assert.Equal(new[] { 0, 0, 4 }, all.Select(o => o.Domain));
        bool Says(int i, int quest, bool guards, params int[] on) => all[i].Holds(on.Contains, q => q == quest, guards);
        Assert.True(Says(0, 161, false, 1280));
        Assert.False(Says(0, 0, false, 1280));
        Assert.False(Says(0, 161, false, 1280, 1281));
        Assert.False(Says(1, 211, true)); // without flags it never applies
        Assert.True(Says(2, 0, true));
        Assert.False(Says(2, 0, false));
    }

    [Fact]
    public void Chests_and_lockers_are_solid_and_the_rest_is_not()
    {
        static Treasure Of(TreasureKind kind) => new(0, 3, 6, new(250, 0, 248), 270, kind, 0, 0, 0, 0, 0, "");
        static (float, float, float, float, float)? Span(TreasureKind kind) => Of(kind).Wall is not { } wall ? null
            : (MathF.Round(wall.Foot.Min(p => p.X)), MathF.Round(wall.Foot.Max(p => p.X)), MathF.Round(wall.Foot.Min(p => p.Z)), MathF.Round(wall.Foot.Max(p => p.Z)), wall.Height);
        foreach (var chest in new[] { TreasureKind.Chest, TreasureKind.ChestChained, TreasureKind.ChestPlain }) Assert.Equal((232f, 268f, 208f, 288f, 70f), Span(chest));
        Assert.Equal((232f, 268f, 218f, 278f, 70f), Span(TreasureKind.Locker));
        foreach (var loose in new[] { TreasureKind.Crystal, TreasureKind.CrystalDeep, TreasureKind.Body, TreasureKind.Keepsake }) Assert.Null(Of(loose).Wall);
    }

    [Fact]
    public void A_heap_falls_only_to_a_sword_close_by_and_from_the_front()
    {
        byte[] end = Row(12, (0, (short)-1));
        var things = TbcrFile.Parse(Fake.Tbcr((12, end), (12, Row(12, (0, (short)4), (2, (short)5), (4, (short)100), (6, (short)-20), (8, (short)300), (10, (short)90)).Concat(end).ToArray())));
        var heap = Assert.Single(Barricade.ReadAll(things));
        Assert.Equal(new Barricade(0, 4, 5, new(100, -20, 300), 90), heap);
        Assert.Equal(300, heap.Wall.Height);
        Assert.Equal((0f, 200f, 50f, 550f), (heap.Wall.Foot.Min(p => MathF.Round(p.X)), heap.Wall.Foot.Max(p => MathF.Round(p.X)), heap.Wall.Foot.Min(p => MathF.Round(p.Z)), heap.Wall.Foot.Max(p => MathF.Round(p.Z))));
        Assert.True(heap.Falls(new Blade(new(350, -20, 300), 270)));
        Assert.True(heap.Falls(new Blade(new(350, -20, 300), 210)));
        Assert.False(heap.Falls(new Blade(new(350, -20, 300), 190)));
        Assert.False(heap.Falls(new Blade(new(450, -20, 300), 270)));
        Assert.False(heap.Falls(new Blade(new(-150, -20, 300), 90))); // not from behind
    }

    [Fact]
    public void Zone_names_are_read_from_the_program_and_survive_a_round_trip()
    {
        var code = new byte[0x348E18 + 92 * 3];
        Row(92, (0, 3u), (4, 1u), (8, 0x1000010u), (12, 40u | 50u << 16), (16, 0x1000011u), (28, "- Cellar")).CopyTo(code, 0x348E18);
        Row(92, (0, 3u), (4, 2u), (28, "- Attic")).CopyTo(code, 0x348E18 + 92);
        var names = ZoneName.Read(code);
        Assert.Equal(new[] { new ZoneName(3, 1, 0x1000010, "- Cellar") { Other = 0x1000011, After = 40, Until = 50 }, new ZoneName(3, 2, 0, "- Attic") }, names);
        var text = new StringWriter();
        ZoneName.Save(names, text);
        Assert.Equal(names, ZoneName.Load(new StringReader(text.ToString())));
        Assert.Empty(ZoneName.Read(new byte[100]));
        Assert.Equal(new uint[] { 0x1000010, 0x1000011, 0x1000010 }, new[] { new int[0], new[] { 40 }, new[] { 40, 50 } }.Select(on => names[0].Plays(on.Contains)));
    }

    [Fact]
    public void A_quest_in_hand_brings_its_own_music_but_not_everywhere()
    {
        static uint Heard(int map, int part, int domain, int quest, bool hunt, params int[] on) => new ZoneName(map, part, 1, "") { Other = 0 }.Plays(on.Contains, domain, quest, hunt);
        Assert.Equal(new uint[] { 1, 0x1000037, 0x1000038, 1, 1 }, new[] { Heard(10, 2, 0, 0, false), Heard(10, 2, 0, 110, true), Heard(10, 2, 0, 100, false), Heard(10, 2, 0, 0x160, false), Heard(42, 1, 0, 110, true) });
        Assert.Equal(new uint[] { 1, 0x1000037, 0x1000037, 0x100007A, 1 }, new[] { Heard(19, 4, 0, 110, true), Heard(19, 4, 0, 110, true, 184), Heard(19, 5, 0, 110, true), Heard(19, 5, 0, 110, true, 1580), Heard(19, 5, 0, 0, true, 1580, 1608) });
        Assert.Equal(new uint[] { 0x1000086, 1, 1, 0x100007A }, new[] { Heard(24, 1, 1, 0, false), Heard(24, 1, 1, 0, false, 44), Heard(24, 1, 2, 0, false, 1580), Heard(24, 1, 5, 0, false, 1580) });
    }

    private static Doorway Door(DoorwayKind kind, Vector3 at, float facing = 180, int part = 1) => new(1, 2, 1, 1, kind, 1, part, 0, at, facing, 0);

    [Fact]
    public void A_line_is_crossed_and_a_box_is_stood_in_but_only_a_box_must_be_faced()
    {
        var line = new Doorways(new[] { Door(DoorwayKind.Down, new(0, 0, 100)) });
        Assert.NotNull(line.Touched(new(0, 0, 105), new(0, 0, 95), 0));
        Assert.Null(line.Touched(new(0, 0, 115), new(0, 0, 105), 0)); // already past it
        Assert.Null(line.Touched(new(0, 0, 95), new(0, 0, 105), 0));
        Assert.Null(line.Touched(new(160, 0, 105), new(160, 0, 95), 0));
        Assert.NotNull(line.Touched(new(0, 0, 105), new(0, 0, 95), 180)); // what counts is the direction of movement, not where one looks (0x00281248)

        var box = new Doorways(new[] { Door(DoorwayKind.Door, new(0, 0, 100)), Door(DoorwayKind.Room, new(0, 0, 110)) });
        Assert.Equal(DoorwayKind.Room, box.Touched(new(0, 0, 100), new(0, 0, 100), 80)!.Kind); // the last one wins
        Assert.Equal(DoorwayKind.Door, box.Touched(new(0, 0, 45), new(0, 0, 45), 0)!.Kind);
        Assert.Null(box.Touched(new(0, 0, 35), new(0, 0, 35), 0));
        Assert.Null(box.Touched(new(0, 100, 100), new(0, 100, 100), 0));
        Assert.Null(box.Touched(new(0, 0, 100), new(0, 0, 100), 100));
    }

    [Theory]
    [InlineData(DoorwayKind.Event, true)]
    [InlineData(DoorwayKind.Passing, true)]
    [InlineData(DoorwayKind.Inspect, false)]
    [InlineData(DoorwayKind.Exit, false)]
    public void Events_start_from_either_side_and_everything_else_must_be_faced(DoorwayKind kind, bool either)
    {
        var box = new Doorways(new[] { Door(kind, new(0, 0, 100)) });
        Assert.NotNull(box.Touched(new(0, 0, 100), new(0, 0, 100), 0));
        Assert.Equal(either, box.Touched(new(0, 0, 100), new(0, 0, 100), 180) != null);
    }

    private static Passage? Begin(DoorwayKind kind, Press press, int part = 1, Vector3? to = null, Ground? ground = null)
    {
        ground ??= FieldTests.Room();
        var walker = new Walker(new(0, 0, 60), 0);
        return Passage.Begin(Door(kind, new(0, 0, 100), 180, part), new Landing(1, part, 0, to ?? new(0, 0, 900), 90), press, walker, new FieldCamera(ground, walker, 0), ground);
    }

    [Fact]
    public void Each_doorway_has_its_own_button()
    {
        Assert.NotNull(Begin(DoorwayKind.Up, Press.None));
        Assert.Null(Begin(DoorwayKind.Door, Press.Down));
        Assert.NotNull(Begin(DoorwayKind.Door, Press.Act));
        Assert.Null(Begin(DoorwayKind.Crawl, Press.Act));
        Assert.NotNull(Begin(DoorwayKind.Crawl, Press.Down));
        Assert.NotNull(Begin(DoorwayKind.Drop, Press.Down));
        Assert.Null(Begin(DoorwayKind.Climb, Press.Down));
        Assert.NotNull(Begin(DoorwayKind.Climb, Press.Up));
        Assert.Null(Begin(DoorwayKind.Event, (Press)15));
    }

    [Fact]
    public void A_ramp_changes_floor_in_one_direction_only_wherever_one_looks()
    {
        var ramp = new Doorways(new[] { Door(DoorwayKind.Storey, new(0, 0, 100), 180) });
        Vector3 near = new(0, 0, 90), far = new(0, 0, 110);
        var there = ramp.Touched(far, near, 0) ?? ramp.Touched(near, far, 0);
        Assert.NotNull(there);
        bool onward = ramp.Touched(far, near, 0) != null;
        var (to, from) = onward ? (far, near) : (near, far);
        Assert.NotNull(ramp.Touched(to, from, 180));
        Assert.Null(ramp.Touched(from, to, 0));
        Assert.Null(ramp.Touched(from, to, 180));
    }

    [Theory]
    [InlineData(DoorwayKind.Recalled, 0x1E, 2003)]
    [InlineData(DoorwayKind.Recalled, 0x21, 401096)]
    [InlineData(DoorwayKind.Recalled, 0x22, null)]
    [InlineData(DoorwayKind.Outside, 0x1E, null)]
    public void The_edge_of_a_dream_calls_back(DoorwayKind kind, int which, int? voice) =>
        Assert.Equal(voice, (Door(kind, default) with { Creak = 0xAF + which }).Recall);

    [Theory]
    [InlineData(DoorwayKind.Door, true, false)]
    [InlineData(DoorwayKind.DoorOut, true, false)]
    [InlineData(DoorwayKind.Talk, true, false)]
    [InlineData(DoorwayKind.Shut, true, false)]
    [InlineData(DoorwayKind.Notice, true, false)]
    [InlineData(DoorwayKind.NoticeHere, false, true)]
    [InlineData(DoorwayKind.Threshold, false, true)]
    [InlineData(DoorwayKind.Passing, false, true)]
    [InlineData(DoorwayKind.Outside, false, false)]
    [InlineData(DoorwayKind.Leap, false, false)]
    [InlineData(DoorwayKind.Armoury, true, false)]
    [InlineData(DoorwayKind.Goods, false, false)]
    public void Some_doorways_speak_when_asked_and_some_on_their_own(DoorwayKind kind, bool speaks, bool calls)
    {
        var door = Door(kind, new(0, 0, 100));
        Assert.Equal((speaks, calls), (door.Speaks, door.Calls));
    }

    [Fact]
    public void A_shop_a_bar_and_a_room_are_indoors_and_an_armoury_asks_first() =>
        Assert.Equal(new[] { DoorwayKind.Goods, DoorwayKind.Bar, DoorwayKind.Room },
            Enum.GetValues<DoorwayKind>().Where(k => Door(k, new(0, 0, 0)).Indoors));

    [Fact]
    public void A_lift_knows_its_procedure()
    {
        var rows = Row(20, (0, 7u), (4, "scr_elv_01")).Concat(Row(20, (0, uint.MaxValue), (4, "mai"))).ToArray();
        var table = TbcrFile.Parse(Fake.Tbcr((32, Row(32)), (12, Row(12)), (28, Row(28)), (20, rows)));
        Assert.Equal((7u, "scr_elv_01"), Assert.Single(Lift.ReadAll(table).Select(l => (l.Key, l.Value))));
    }

    /// <summary>Forty-one steps in all, in a straight line: takeoff at the eleventh, landing at the thirtieth, with no fade and no question asked.</summary>
    [Fact]
    public void A_leap_goes_over_the_gap_and_never_asks()
    {
        Assert.Null(Begin(DoorwayKind.Leap, Press.Down));
        var p = Begin(DoorwayKind.Leap, Press.Act)!;
        var heard = new List<(int, Noise)>();
        int now = 0;
        int steps = Until(p, () => { if (p.Noise != Noise.None) heard.Add((now, p.Noise)); now++; Assert.False(p.Asking); Assert.Equal(0, p.Dark); return p.Over; });
        Assert.InRange(steps, 38, 43);
        Assert.Equal(new[] { (11, Noise.Leaves), (30, Noise.Lands) }, heard);
        Assert.True(p.Through);
        Assert.Equal(new Vector3(0, 0, 900), p.At);
    }

    /// <summary>0x00272ED4: twelve steps still in the light, then up; once it is dark one is on the other side, standing.</summary>
    [Fact]
    public void A_pillar_of_light_lifts_whoever_steps_in()
    {
        Assert.Null(Begin(DoorwayKind.Portal, Press.None));
        var p = Begin(DoorwayKind.Portal, Press.Act, 2)!;
        var high = new List<float>();
        while (!p.Crossing) { p.Step(Press.None); if (!p.Crossing) { high.Add(p.At.Y); Assert.Equal((0f, 100f), (p.At.X, p.At.Z)); } }
        Assert.Equal(111, high.Count);
        Assert.Equal(0, high[11]);
        Assert.Equal(372.5f, high[11 + 50], 0.5f); // the fiftieth number of 0x0040482C
        Assert.Equal(896.5f, high[^1], 0.5f); // and the last
        Assert.Equal(Gesture.Stand, p.Gesture);
    }

    /// <summary>0x00272FE4: the gate pulls to its center, then up. From upside-down areas the camera flips on departure, from the others on arrival.</summary>
    [Theory]
    [InlineData(2, "8 Pulls, 19 Swept, 62 Lands", 0, 180, 67)]
    [InlineData(7, "8 Pulls, 19 Swept, 62 Lands", 180, 0, 42)]
    [InlineData(3, "16 Pulls, 27 Swept, 62 Lands", 180, 0, 42)]
    public void A_gate_of_the_floating_isles_turns_the_world_over(int part, string noises, float leaving, float arriving, int free)
    {
        var ground = FieldTests.Room();
        var walker = new Walker(new(0, 0, 60), 0);
        var p = Passage.Begin(Door(DoorwayKind.Warp, new(0, 0, 100), 180, 1) with { Part = part }, new Landing(22, 5, 0, new(0, 0, 900), 90), Press.None, walker, new FieldCamera(ground, walker, 0), ground)!;
        var heard = new List<string>();
        int now = 0, crossed = 0;
        float before = 0, last = 0;
        for (; !p.Over && now < 300; now++)
        {
            before = p.Roll;
            p.Step(Press.None);
            if (p.Crossing) { Assert.Equal((leaving, arriving), (before, p.Roll)); Assert.True(last > 1500); crossed = now; }
            if (p.Noise != Noise.None) heard.Add($"{now} {p.Noise}");
            last = p.At.Y;
            // While it pulls, the gaze stays on the figure; the eye lags behind, by up to six more at each step.
            if (crossed == 0 && last > 1000) Assert.InRange(p.Look.Y - last, 0, 200);
            if (crossed == 0 && last > 1000) Assert.InRange(p.Eye.Y - last, -200, 40);
        }
        Assert.Equal(noises, string.Join(", ", heard));
        Assert.Equal((free, 0f), (now - 1 - crossed, p.Roll));
    }

    /// <summary>0x002EA4C0: the jump is at the twenty-first step, the falling sound comes twelve later, and at full dark the script takes over.</summary>
    [Fact]
    public void A_hole_swallows_whoever_jumps_and_hands_over_to_its_script()
    {
        Assert.Null(Begin(DoorwayKind.Hole, Press.Act));
        var p = Begin(DoorwayKind.Hole, Press.Down)!;
        Until(p, () => p.Asking);
        p.Step(Press.Act);
        var heard = new List<string>();
        int now = 0, dark = 0;
        for (; !p.Over && now < 200; now++)
        {
            if (p.Noise != Noise.None) heard.Add($"{now} {p.Noise}");
            if (dark == 0 && p.Dark > 0) dark = now;
            if (now == 20) Assert.Equal((0f, -10f), (p.At.Y, MathF.Round(p.At.Z))); // still closing in while gathering momentum
            if (now == 25) Assert.Equal(20, p.At.Y);
            p.Step(Press.None);
        }
        Assert.Equal("22 Leaves, 33 Plunges", string.Join(", ", heard));
        Assert.Equal((57, 68, 1f, true), (dark, now, p.Dark, p.Crossing));
    }

    /// <summary>0x002D47C8 and 0x002E9B20: the ladder is the one with the nearest top; one grabs it at the second step and moves by two per step.</summary>
    [Theory]
    [InlineData(DoorwayKind.ClimbFar, Gesture.Ascend, 50, 75, 1, "1 Grips, 13 Rung, 30 Rung, 43 Rung, 51 Rustle")]
    [InlineData(DoorwayKind.DropFar, Gesture.Descend, 158, 64, -1, "1 Grips, 3 Rung, 13 Rung, 30 Rung, 43 Rung")]
    public void A_ladder_is_climbed_rung_by_rung(DoorwayKind kind, Gesture gesture, float high, float along, int way, string noises)
    {
        var ground = FieldTests.Room();
        var walker = new Walker(new(0, 0, 60), 0);
        var ladders = new[] { new Ladder(1, 1, new(0, 300, 100), 180), new Ladder(1, 1, new(3000, 300, 100), 180), new Ladder(1, 1, new(0, 10, 100), 90) };
        if (kind == DoorwayKind.DropFar) ladders = ladders[..2];
        var p = Passage.Begin(Door(kind, new(0, 0, 100), 180, 1), new Landing(1, 1, 0, new(0, 300, 200), 0), kind == DoorwayKind.ClimbFar ? Press.Up : Press.Down, walker, new FieldCamera(ground, walker, 0), ground, ladders)!;
        Until(p, () => p.Asking);
        p.Step(Press.Act);
        var heard = new List<string>();
        for (int now = 0; !p.Over && now < 200; now++)
        {
            if (p.Noise != Noise.None) heard.Add($"{now} {p.Noise}");
            if (now == 2) Assert.Equal((gesture, new Vector3(0, high, along), 0f), (p.Gesture, new Vector3(MathF.Round(p.At.X, 2), p.At.Y, MathF.Round(p.At.Z, 1)), p.Facing % 360));
            if (now == 12) Assert.Equal(high + way * 20, p.At.Y);
            p.Step(Press.None);
        }
        Assert.Equal(noises, string.Join(", ", heard));
        Assert.True(p.Through);
    }

    /// <summary>Which sound plays when, passage by passage, counting steps from the A press; and how much the ground shakes.</summary>
    [Theory]
    [InlineData(DoorwayKind.Climb, 1, "12 Leaves, 31 Lands", 0)]
    [InlineData(DoorwayKind.Crawl, 1, "2 Rustle, 60 Rustle", 0)]
    [InlineData(DoorwayKind.Drop, 2, "22 Leaves, 77 Lands", 50)]
    [InlineData(DoorwayKind.Along, 1, "9 Foot", 0)]
    public void Every_passage_has_its_noises(DoorwayKind kind, int part, string noises, int shakes)
    {
        var p = Begin(kind, kind is DoorwayKind.Climb ? Press.Up : Press.Down, part)!;
        if (kind != DoorwayKind.Along) { Until(p, () => p.Asking); p.Step(Press.Act); }
        var heard = new List<string>();
        int now = 0, by = 0;
        Until(p, () => { if (p.Noise != Noise.None) heard.Add($"{now} {p.Noise}"); now++; by = Math.Max(by, p.Shock.By); return p.Over; });
        Assert.Equal(noises, string.Join(", ", heard));
        Assert.Equal(shakes, by);
    }

    /// <summary>Whoever falls into another area lands crouched, and is free again after forty-two steps (0x00271E14).</summary>
    [Fact]
    public void A_fall_into_another_zone_lands_on_bent_knees()
    {
        var p = Begin(DoorwayKind.Drop, Press.Down, 2)!;
        Until(p, () => p.Asking);
        p.Step(Press.Act);
        Until(p, () => p.Crossing);
        Assert.Equal(Gesture.Land, p.Gesture);
        Assert.Equal(42, Until(p, () => p.Over));
    }

    private static int Until(Passage p, Func<bool> done, Press press = Press.None)
    {
        int steps = 0;
        while (!done()) { p.Step(press); if (++steps > 300) Assert.Fail("non finisce mai"); }
        return steps;
    }

    [Fact]
    public void One_can_think_better_of_it()
    {
        var p = Begin(DoorwayKind.Crawl, Press.Down)!;
        var eye = p.Eye;
        Until(p, () => p.Asking);
        Assert.Equal(Gesture.LookDown, p.Gesture);
        Assert.Equal(60, p.At.Z, 0.5f); // forty before the point
        Assert.NotEqual(eye, p.Eye);
        p.Step(Press.Back);
        Assert.Equal(7, Until(p, () => p.Over));
        Assert.False(p.Through);
        Assert.Equal(eye, p.Eye);
        Assert.Equal(0, p.Dark);
    }

    [Theory]
    [InlineData(-20, 0)] // below the floor: up
    [InlineData(40, 0)]
    [InlineData(150, 150)] // too high: stays where it is
    public void Whoever_is_put_down_stands_on_the_floor(float from, float at) =>
        Assert.Equal(at, FieldTests.Room().Rest(new(100, from, 100)).Y, 0.01f);

    /// <summary>0x00280054: a manhole has no side: one faces it from where one is after a single step of thirty, and the camera rises slowly (0x00307DE4).</summary>
    [Theory]
    [InlineData(-300, 90, -270, 90)]
    [InlineData(300, 270, 270, 270)]
    [InlineData(54, 90, 24, 270)] // already past it: goes back one step and turns
    [InlineData(-6, 270, 24, 90)]
    public void A_manhole_is_faced_from_wherever_one_is(float x, float heading, float stops, float faces)
    {
        var ground = FieldTests.Room();
        var walker = new Walker(new(x, 0, 100), heading);
        var p = Passage.Begin(Door(DoorwayKind.CrawlToo, new(0, 0, 100), 180, 1), new Landing(1, 1, 0, new(0, 0, 900), 90), Press.Down, walker, new FieldCamera(ground, walker, 0), ground)!;
        Assert.Equal(faces, p.Away);
        for (int i = 0; i < 40; i++) p.Step(Press.None);
        Assert.Equal(stops, p.At.X, 0.5f);
        Assert.Equal((100f, Gesture.LookDown), (MathF.Round(p.At.Z), p.Gesture));
        Vector3 eye = p.Eye, look = p.Look;
        for (int i = 0; i < 100; i++) p.Step(Press.None);
        Assert.Equal((13.3f, -3.3f, MathF.Sign(stops - x) * 10f), (MathF.Round(p.Eye.Y - eye.Y, 1), MathF.Round(p.Look.Y - look.Y, 1), MathF.Round(p.Eye.X - eye.X, 1)));
        p.Step(Press.Act);
        Assert.Equal(59, Until(p, () => p.Crossing));
    }

    [Theory]
    [InlineData(DoorwayKind.Crawl, Press.Down, 59, 19)]
    [InlineData(DoorwayKind.CrawlToo, Press.Down, 59, 19)]
    [InlineData(DoorwayKind.Climb, Press.Up, 30, 19)]
    public void It_is_dark_when_the_place_changes(DoorwayKind kind, Press press, int cross, int free)
    {
        var p = Begin(kind, press)!;
        Until(p, () => p.Asking);
        p.Step(Press.Act);
        Assert.True(p.Posed && p.Offered && p.Lively);
        p.Step(Press.None); p.Step(Press.None);
        Assert.False(p.Offered);
        cross -= 2;
        Assert.Equal(cross, Until(p, () => p.Crossing));
        Assert.Equal(1, p.Dark);
        Assert.Equal((new Vector3(0, 0, 900), 90f, Gesture.Rise), (p.At, p.Facing, p.Gesture));
        Assert.Equal(free, Until(p, () => p.Over));
        Assert.True(p.Through);
    }

    /// <summary>The jump of area 2, height by height, as found in the memory of the original.</summary>
    [Fact]
    public void A_drop_is_a_real_fall_that_ends_where_the_table_says()
    {
        var p = Begin(DoorwayKind.Drop, Press.Down, to: new(17, -215, 571))!;
        Until(p, () => p.Asking);
        p.Step(Press.Act);
        var seen = new List<Vector3>();
        int landed = 0;
        for (int i = 1; !p.Over; i++)
        {
            p.Step(Press.None);
            if (p.Crossing) landed = i;
            seen.Add(p.At);
            Assert.Equal(0, p.Dark);
        }
        Assert.Equal(46, landed);
        Assert.Equal(46 + 38, seen.Count);
        float[] heights = { 0, 15, 28, 39, 48, 55, 60, 63, 64, 63, 60, 55, 48, 39, 28, 15, 0, -17, -36, -57, -80, -105, -132, -161, -192, -215, -215 };
        Assert.Equal(heights, seen.Skip(20).Take(heights.Length).Select(v => v.Y));
        Assert.Equal(100, seen[21].Z);
        Assert.Equal(100 + 471 / 40f, seen[22].Z, 0.01f);
        Assert.Equal(571, seen[^1].Z);
    }

    [Fact]
    public void Walking_out_goes_on_by_itself_and_stops_at_a_wall()
    {
        var p = Begin(DoorwayKind.Down, Press.None, 2)!;
        Assert.False(p.Near);
        for (int i = 0; i < 17; i++) p.Step(Press.None);
        Assert.InRange(p.At.Z, 180, 200);
        Assert.Equal(1, p.Dark);
        p.Step(Press.None);
        Assert.True(p.Crossing);

        p = Begin(DoorwayKind.Down, Press.None, 2, ground: FieldTests.Room(150))!;
        for (int i = 0; i < 17; i++) p.Step(Press.None);
        Assert.InRange(p.At.Z, 60, 150);
        Assert.Equal(0, p.At.Y, 0.1f);
    }

    [Fact]
    public void Some_scenes_start_by_themselves_on_arrival_until_they_are_done()
    {
        var row = Row(24, (0, (byte)6), (1, (byte)1), (2, (short)96), (4, (short)98), (6, (short)70));
        "e070_01"u8.CopyTo(row.AsSpan(8));
        var end = Row(24, (0, (byte)0xFF));
        var empty = Enumerable.Range(0, 8).Select(_ => (4, new byte[4]));
        var one = Assert.Single(ArrivalScene.ReadAll(TbcrFile.Parse(Fake.Tbcr(empty.Append((24, row.Concat(end).ToArray())).ToArray()))));
        Assert.Equal(new ArrivalScene(6, 1, 96, 98, "e070_01"), one);
        Assert.False(one.Holds(_ => false));
        Assert.True(one.Holds(f => f == 96));
        Assert.False(one.Holds(_ => true));
    }

    [Fact]
    public void Who_stands_on_a_map_depends_on_the_story()
    {
        var rows = Row(52, (0, (short)36), (2, (byte)1), (4, (short)7), (6, (short)9), (42, (short)10), (44, (short)-20), (46, (short)30), (48, (short)270), (51, (byte)22));
        "e001_02"u8.CopyTo(rows.AsSpan(8));
        var all = MapPerson.ReadAll(TbcrFile.Parse(Fake.Tbcr((52, rows.Concat(new byte[52]).ToArray())))).ToArray();
        var one = Assert.Single(all); // the empty row is nobody
        Assert.Equal(new MapPerson(36, 1, 7, 9, "e001_02", new Vector3(10, -20, 30), 270, 22), one);
        Assert.False(one.Here(_ => false));
        Assert.True(one.Here(f => f == 7));
        Assert.False(one.Here(_ => true));
        Assert.True((one with { After = 0, Until = 0 }).Here(_ => false));
    }

    [Theory, InlineData(DoorwayKind.Crawl), InlineData(DoorwayKind.CrawlToo), InlineData(DoorwayKind.Climb), InlineData(DoorwayKind.Drop)]
    public void A_is_heard_from_the_sixth_step_and_he_keeps_coming_closer(DoorwayKind kind)
    {
        Passage Posing() => Begin(kind, kind == DoorwayKind.Climb ? Press.Up : Press.Down)!;
        var early = Posing();
        for (int i = 1; i < 6; i++) { early.Step(Press.Act); Assert.False(early.Asking); } // too early: does not count
        early.Step(Press.None);
        Assert.True(early.Asking);

        var (going, waits) = (Posing(), Posing());
        for (int i = 1; i < 6; i++) { going.Step(Press.None); waits.Step(Press.None); }
        going.Step(Press.Act);
        waits.Step(Press.None);
        for (int i = 0; i < 6; i++)
        {
            going.Step(Press.None);
            waits.Step(Press.None);
            Assert.True(Vector3.Distance(going.At, waits.At) < 0.1f, $"{i}: {going.At} e {waits.At}");
            Assert.Equal(0, Turn.Between(going.Facing, waits.Facing), 1);
        }
    }

    [Theory]
    [InlineData(0, 400, true)]
    [InlineData(0, 401, false)]
    [InlineData(150, 0, true)]
    [InlineData(151, 0, false)]
    public void A_way_out_warns_from_four_metres_whichever_way_one_looks(float side, float ahead, bool warned)
    {
        var door = new Doorway(9, 0, 10, 2, DoorwayKind.Down, 0, 0, 0, default, 0, 0);
        Assert.Equal(warned, new Doorways(new[] { door }).Warned(new Vector3(side, 0, ahead)) != null);
        Assert.Null(new Doorways(new[] { door with { Kind = DoorwayKind.Door } }).Warned(new Vector3(side, 0, ahead)));
    }

    [Theory]
    [InlineData(DoorwayKind.Up, 0, "04u")]
    [InlineData(DoorwayKind.Up, 9, "06u")]
    [InlineData(DoorwayKind.Down, 9, "04s")]
    [InlineData(DoorwayKind.Down, 3, "06s")]
    [InlineData(DoorwayKind.Along, 5, "40")]
    [InlineData(DoorwayKind.Outside, 2, "06")]
    public void Its_grid_is_as_wide_as_the_way(DoorwayKind kind, int size, string grid) =>
        Assert.Equal(grid, Doorway.Warnings[new Doorway(9, 0, 10, 2, kind, 0, 0, 0, default, 0, size).Warning]);
}
