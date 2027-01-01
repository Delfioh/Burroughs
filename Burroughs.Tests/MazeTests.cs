using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Burroughs.Battle;
using Burroughs.Field;
using Burroughs.Formats;
using Burroughs.Play;
using Xunit;

namespace Burroughs.Tests;

public class MazeTests
{
    /// <summary>A horseshoe: one enters at the far left, leaves at the far right. A layout of ours.</summary>
    private static Maze Horseshoe(string? shapes = null)
    {
        string[] rows = { "#####", "#...#", "#.#.#", "#.#.#", "#####" };
        string cells = string.Concat(rows.SelectMany(r => r.Select(c => c == '#' ? "01" : "00")));
        shapes ??= string.Concat(Enumerable.Repeat("00", 32));
        return Maze.Load(new StringReader($"1\t5\t5\t1\t1\t0\t1\t3\t3\t3\t10\t4\t10\t{shapes}\t{cells}\n")).Single();
    }

    [Fact]
    public void Walls_around_a_cell_make_its_number()
    {
        var maze = Maze.Draw("###", "#.#", "#.#", "###");
        Assert.Equal(7, maze.Sides(1, 1));
        Assert.Equal(11, maze.Sides(1, 2));
        Assert.True(maze.Solid(-1, 9));
    }

    [Fact]
    public void A_way_out_stands_against_the_closed_end()
    {
        var maze = Horseshoe();
        Assert.Equal(new MazeGate(new(750, 0, 1900), 180), maze.Gate(maze.Back));
        Assert.Equal(new MazeGate(new(1750, 0, 1900), 180), maze.Gate(maze.Onward));
        Assert.Null(maze.Gate((2, 1)));
        Assert.Null(maze.Gate((0, 0)));
    }

    [Fact]
    public void Every_open_cell_gets_the_piece_its_walls_ask_for()
    {
        // Side 11 (closed at the far end) wants the second piece rotated by three quarters; all the others the first.
        var maze = Horseshoe(string.Concat(Enumerable.Range(0, 32).Select(i => i == 11 ? "13" : "00")));
        var pieces = maze.Pieces().ToArray();
        Assert.Equal(7, pieces.Length);
        Assert.Contains(new MazePiece(2, Maze.Middle(1, 3), -270), pieces);
        Assert.Equal(5, pieces.Count(p => p.Model == 1));
        Assert.Equal(2, maze.Doors().Count());
    }

    [Fact]
    public void Demons_are_born_in_odd_cells_but_never_in_front_of_a_way_out()
    {
        var maze = Horseshoe();
        Assert.Equal(new[] { Maze.Middle(1, 1), Maze.Middle(3, 1) }, maze.Lairs(_ => 0));
        Assert.Empty(maze.Lairs(_ => 40));
    }

    [Theory]
    [InlineData(500 + 100, 1)] // the wall is 40 from the edge, and Flynn is 60 wide
    [InlineData(1000 - 100, -1)]
    public void A_corridor_stops_Flynn_a_hundred_from_its_edge(float x, float stick)
    {
        var ground = new Ground(Horseshoe().Collisions());
        var walker = new Walker(new(750, 0, 1250), 0);
        for (int i = 0; i < 40; i++) walker.Step(ground, new Vector2(stick, 0), 0);
        Assert.Equal(x, walker.Body.X, 0.5f);
    }

    [Fact]
    public void In_front_of_a_way_out_he_stops_a_little_sooner()
    {
        var ground = new Ground(Horseshoe().Collisions());
        var walker = new Walker(new(750, 0, 1250), 0);
        for (int i = 0; i < 60; i++) walker.Step(ground, new Vector2(0, 1), 0);
        Assert.Equal(2000 - 120, walker.Body.Z, 0.5f);
    }

    [Fact]
    public void Written_and_read_back_it_is_the_same()
    {
        var text = new StringWriter();
        Maze.Save(new[] { Horseshoe() }, text);
        var maze = Maze.Load(new StringReader(text.ToString())).Single();
        Assert.Equal(((1, 3), (3, 3), (10, 4, 10)), (maze.Back, maze.Onward, maze.Outside));
        Assert.True(maze.Solid(2, 2));
        Assert.Throws<InvalidDataException>(() => Maze.Load(new StringReader(text.ToString().Trim()[..^2])));
    }

    private static byte[] Row(int size, params (int At, short Value)[] fields)
    {
        var row = new byte[size];
        foreach (var (at, value) in fields) BitConverter.TryWriteBytes(row.AsSpan(at), value);
        return row;
    }

    [Fact]
    public void A_barrier_lasts_between_its_two_flags_and_knows_its_maze()
    {
        var row = Row(36, (0, 0x4105), (2, 0x0100), (4, 42), (6, 49), (8, 1), (12, 24), (14, 6));
        Encoding.ASCII.GetBytes("e999_01").CopyTo(row, 20);
        var barrier = Assert.Single(Barrier.ReadAll(TbcrFile.Parse(Fake.Tbcr((36, row.Concat(Row(36, (0, -1), (2, -1))).ToArray())))));
        Assert.Equal(new Barrier(0x01004105, 42, 49, 1, "e999_01", (24, 6)), barrier);
        Assert.False(barrier.Holds(_ => false));
        Assert.True(barrier.Holds(f => f == 42));
        Assert.False(barrier.Holds(_ => true));
    }

    [Fact]
    public void Story_fixtures_come_from_the_third_table()
    {
        var one = Row(16, (0, 4 << 8 | 10), (2, 12), (4, -20), (6, -3), (8, 7), (10, 90), (12, 42), (14, 0));
        var file = TbcrFile.Parse(Fake.Tbcr((16, new byte[16]), (16, new byte[16]), (16, one.Concat(Row(16, (0, -1))).ToArray())));
        var fixture = Assert.Single(Fixture.ReadAll(file));
        Assert.Equal(new Fixture(10, 4, 12, new(-20, -3, 7), 90, 42, 0), fixture);
        Assert.Equal("u012", fixture.Model);
        Assert.True(fixture.Holds(_ => true));
    }

    /// <summary>A thing placed and still for as long as it is there; the second collision file is added and removed with it.</summary>
    [Fact]
    public void What_the_story_lays_down_stops_Flynn_until_it_is_taken_away()
    {
        var ground = FieldTests.Room();
        float Walk(float x, Vector2 stick)
        {
            var walker = new Walker(new(x, 0, 0), 0);
            for (int i = 0; i < 30; i++) walker.Step(ground, stick, 0);
            return walker.Body.Z;
        }
        var barrier = new Fixture(10, 4, 12, new(0, 0, 300), 0, 42, 0);
        ground.Lay(new[] { barrier.Wall!.Value });
        Assert.Equal(160, Walk(0, new(0, 1)), 0.01f);
        ground.Lay(Array.Empty<(Vector3[], float)>());
        Assert.True(Walk(0, new(0, 1)) > 160);
        var wall = Map4File.Of(new Vector3[] { new(-300, 0, 200), new(300, 0, 200), new(300, 300, 200), new(-300, 300, 200) }, new Vector3[] { new(0, 0, -1) },
            Array.Empty<Map4Face>(), new[] { new Map4Face(0, 1, 2, 3, 0, 0) });
        ground.Lay(Array.Empty<(Vector3[], float)>(), wall);
        Assert.Equal(140, Walk(0, new(0, 1)), 0.01f);
        ground.Lay(Array.Empty<(Vector3[], float)>());
        Assert.True(Walk(0, new(0, 1)) > 160);
        Assert.Null((barrier with { Unit = 18 }).Wall);
    }

    /// <summary>5 and 11 are opened by the story: at the far end there is a scene, which starts by itself or with A, and not the usual question.</summary>
    [Fact]
    public void Two_mazes_end_in_a_scene()
    {
        Assert.Equal(new[] { "e163_01", "e146_01" }, Maze.Rules.Select(r => r.Script));
        Assert.Equal(2, Maze.Rules.Select(r => r.Id).Distinct().Count());
        Assert.All(Maze.Rules, r => Assert.True(r.Holds(_ => false)));
    }

    [Fact]
    public void A_stray_domain_is_dug_so_that_everything_can_be_reached()
    {
        for (int seed = 0; seed < 300; seed++)
        {
            var random = new Random(seed);
            int size = seed % 4 * 2 + 9;
            var (open, back, onward, chest) = MazeDigger.Dig(size, most => random.Next(most + 1));
            Assert.All(Enumerable.Range(0, size), i => Assert.False(open[i, 0] || open[0, i] || open[i, size - 1] || open[size - 1, i]));
            int Around((int X, int Z) c) => new[] { open[c.X - 1, c.Z], open[c.X + 1, c.Z], open[c.X, c.Z - 1], open[c.X, c.Z + 1] }.Count(o => o);
            Assert.Equal((1, 1), (Around(back), Around(onward)));
            Assert.NotEqual(back, onward);
            if (chest is { } box) Assert.True(Around(box) == 1 && box != back && box != onward);
            var seen = new System.Collections.Generic.HashSet<(int, int)> { back };
            var next = new System.Collections.Generic.Queue<(int X, int Z)>(seen);
            while (next.TryDequeue(out var c))
                foreach (var n in new[] { (c.X - 1, c.Z), (c.X + 1, c.Z), (c.X, c.Z - 1), (c.X, c.Z + 1) })
                    if (open[n.Item1, n.Item2] && seen.Add(n)) next.Enqueue(n);
            Assert.Equal(open.Cast<bool>().Count(o => o), seen.Count);
        }
    }

    /// <summary>Dug in the original with the random roll set by hand (0x004651C0): same layout and same three places.</summary>
    [Theory]
    [InlineData(11, 0x1234567u, 9, 7, 9, 1, 7, 5, "0DCA89A8785F0B53")]
    [InlineData(13, 0x2345u, 3, 1, 11, 7, 11, 9, "19581F327D0BE241")]
    [InlineData(15, 0x777u, 9, 13, 1, 1, 13, 13, "B58B42B17CB682F9")]
    [InlineData(15, 0xBEEFu, 1, 13, 13, 1, 9, 1, "E08F4346D604031C")]
    [InlineData(9, 0x99u, 1, 7, 1, 1, 3, 7, "81E961500792FC7F")]
    public void The_same_dice_dig_the_same_domain(int size, uint seed, int bx, int bz, int ox, int oz, int cx, int cz, string plan)
    {
        // The direction comes first, then a dry preparation of eleven cells (0x001ABAB0, 0x001ABAF0): six numbers that we do not ask for in that order.
        var dice = new GameRandom(seed);
        int way = dice.UpTo(4), asked = 0;
        for (int i = 0; i < 5; i++) dice.UpTo(1);
        var (open, back, onward, chest) = MazeDigger.Dig(size, most => ++asked == 6 ? way : dice.UpTo(most));
        Assert.Equal(((bx, bz), (ox, oz), ((int, int)?)(cx, cz)), (back, onward, chest));
        var cells = string.Concat(Enumerable.Range(0, size * size).Select(i => open[i % size, i / size] ? '.' : '#'));
        Assert.Equal(plan, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(cells)))[..16]);
    }

    [Fact]
    public void A_dug_plan_comes_back_from_a_save_as_it_was()
    {
        var den = new StrayMaze(4, 7, 0, 0, 0, 11, (24, 3), 120, 9, 60, 2);
        var random = new Random(5);
        var dug = Maze.Dig(den, new Maze(), most => random.Next(most + 1));
        var back = Maze.Rebuild(den, new Maze(), dug.Plan())!;
        Assert.Equal(dug.Plan(), back.Plan());
        Assert.Equal((dug.Start, dug.Facing, dug.Onward, dug.Chest, dug.Grounds), (back.Start, back.Facing, back.Onward, back.Chest, back.Grounds));
        Assert.Equal((0, 1, "b001_07"), (back.Number, back.Air, back.BackdropName));
        Assert.Null(Maze.Rebuild(den, new Maze(), new[] { 11, 0, 1 }));
        var kept = new Playthrough { Den = new(den.Row, dug.Plan(), 451, den.Name, new(null, 101, 4, new[] { 1f, 2, 3 }, 90, 90)) }.Record(null);
        var open = new Playthrough();
        open.Resume(kept);
        Assert.Equal(dug.Plan(), open.Den!.Plan);
        Assert.Null(open.Reborn(Rebirth.Reincarnation).Den);
    }

    [Fact]
    public void Entrances_to_stray_domains_follow_the_story()
    {
        var row = new byte[24];
        BitConverter.GetBytes(0x00103001).CopyTo(row, 0);
        foreach (var (at, value) in new[] { (4, 7), (6, 100), (8, 200), (0xA, 11), (0xC, 5), (0xE, 2), (0x10, 164), (0x12, 900), (0x14, 60) }) BitConverter.GetBytes((short)value).CopyTo(row, at);
        var den = Assert.Single(StrayMaze.ReadAll(TbcrFile.Parse(Fake.Tbcr((4, new byte[4]), (24, row)))));
        Assert.Equal(new StrayMaze(0, 0x00103001, 7, 100, 200, 11, (5, 2), 164, 900, 60), den);
        Assert.True(den.Holds(f => f == 100, q => q == 7));
        Assert.False(den.Holds(_ => true, _ => true));
        Assert.False(den.Holds(f => f == 100, _ => false));
        Assert.Equal(new[] { 452, 453, 454 }, new[] { 0, 1746, 1608 }.Select(f => StrayMaze.Chest(g => g == f, most => most)));
        Assert.Empty(StrayMaze.ReadAll(TbcrFile.Parse(Fake.Tbcr((4, new byte[4])))));
    }
}
