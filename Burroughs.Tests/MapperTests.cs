using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Burroughs.Field;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>The minimap of places.</summary>
public class MapperTests
{
    private static byte[] Floor(short map, short zone, byte id, byte brush, sbyte x0, sbyte z0, sbyte x1, sbyte z1, sbyte low, sbyte high, short u, short v, short ox, short oy) =>
        BitConverter.GetBytes(map).Concat(BitConverter.GetBytes(zone)).Concat(new[] { id, brush, (byte)x0, (byte)z0, (byte)x1, (byte)z1, (byte)low, (byte)high })
            .Concat(new[] { u, v, ox, oy }.SelectMany(BitConverter.GetBytes)).ToArray();
    private static byte[] Mark(byte map, byte floor, byte number, sbyte level, short after, short until, short kind, short big, short small, short x, short y, sbyte dx = 0, sbyte dy = 0) =>
        new[] { map, floor, number, (byte)level }.Concat(new[] { after, until, kind, big, small, x, y }.SelectMany(BitConverter.GetBytes)).Concat(new[] { (byte)dx, (byte)dy }).ToArray();
    private static byte[] End(int size) => Enumerable.Repeat((byte)0xFF, size).ToArray();

    /// <summary>Two neighboring areas on the same level (5 and 6), one below (7), and one area on two heights (8 and 9).</summary>
    private static NaviTable Table() => NaviTable.Read(TbcrFile.Parse(Fake.Tbcr(
        (20, new[]
        {
            Floor(10, 1, 5, 0, -4, -4, 3, 3, -120, 120, 100, 200, 48, 48), Floor(10, 2, 6, 1, 0, 0, 3, 3, -120, 120, 160, 240, 0, 0), Floor(10, 3, 7, 0, 0, 0, 3, 3, -120, 120, 0, 0, 0, 0),
            Floor(10, 4, 8, 0, 0, 0, 3, 3, -120, 4, 0, 0, 0, 0), Floor(10, 4, 9, 0, 0, 0, 3, 3, 14, 120, 0, 0, 0, 0), End(20)
        }.SelectMany(b => b).ToArray()),
        (20, new[]
        {
            Mark(10, 5, 0, -1, 0, 0, 0, 9000, 9011, 100, 200), Mark(10, 5, 1, -1, 0, 0, 2, 7002, 7042, 130, 210, 1, -1), Mark(10, 5, 2, -1, 42, 49, 4, 7018, 7058, 140, 220),
            Mark(10, 6, 0, -1, 0, 0, 0, 9001, 9012, 160, 240), Mark(10, 7, 0, -2, 0, 0, 0, 9002, 9013, 0, 0), Mark(10, 8, 0, 0, 0, 0, 0, 9003, 9014, 0, 0), Mark(10, 9, 0, 1, 0, 0, 0, 9004, 9015, 0, 0), End(20)
        }.SelectMany(b => b).ToArray()),
        (16, BitConverter.GetBytes(5).Concat(new byte[] { 0, 0, 0, 3 }).Concat(new short[] { -2000, -2000, -1000, 2000 }.SelectMany(BitConverter.GetBytes)).Concat(End(16)).ToArray()),
        (12, End(12)))));

    private static Vector2 Big(int number) => new(96, 96);
    private static readonly Func<int, bool> None = _ => false;

    [Fact]
    public void ReadsTheTable()
    {
        var table = Table();
        Assert.Equal(5, table.Floors.Count);
        Assert.Equal(new NaviFloor(10, 1, 5, 0, -4, -4, 3, 3, -120, 120, new(148, 248)), table.Floors[0]);
        Assert.Equal((4, 4), (table.Floors[0].Across, table.Floors[0].Down));
        Assert.Equal(new NaviMark(10, 5, 1, -1, 0, 0, NaviKind.Way, 7002, 7042, new(130, 210), new(1, -1)), table.Marks[1]);
        Assert.Equal(new NaviGuard(5, 0, 0, 0, 3, new(-2000, -2000), new(-1000, 2000)), Assert.Single(table.Guards));
        Assert.Empty(table.Patches);
        Assert.Equal(new[] { new Vector2(-300, 300), new(0, 300), new(100, 300) }, NaviTable.Brushes[3][6..]);
        Assert.Equal(new Vector2(700, 700), NaviTable.Brushes[2][^1]);
    }

    [Fact]
    public void LeafsThroughTheFloorsAlreadySeen()
    {
        var map = new Mapper(Table(), new HashSet<int>());
        map.Enter(10, 3); // the lowest level: the others have not been seen yet
        Assert.Equal((-2, false, false), (map.Level, map.Turns(1, None), map.Turns(-1, None)));
        map.Enter(10, 4, 9);
        map.Enter(10, 1);
        Assert.Equal(new[] { 1, -1, -2 }, map.Levels(None)); // from the highest; the one at 0 is missing
        Assert.False(map.Away);
        Assert.True(map.Turn(1, None));
        Assert.True(map.Away); // here Flynn's arrow is not drawn
        Assert.Equal((1, false), (map.Level, map.Turn(1, None)));
        Assert.True(map.Look(None, Big).Pieces.All(p => p.Mark.Level == 1 && !p.Here));
        Assert.True(map.Return());
        Assert.False(map.Away);
        Assert.Equal((-1, false), (map.Level, map.Return()));
        Assert.True(map.Turn(-1, None));
        map.Enter(10, 2); // changing area goes back to one's own
        Assert.Equal(-1, map.Level);
    }

    [Fact]
    public void WalkingUncoversWhatIsAround()
    {
        var known = new HashSet<int>();
        var map = new Mapper(Table(), known);
        Assert.True(map.Enter(10, 1));
        Assert.False(map.Enter(10, 1));
        Assert.True(map.Seen(5, 0));
        Assert.Equal(-1, map.Level);
        // The origin of the area is two squares to the right and two below the corner; around Flynn it is uncovered at 500 units.
        Assert.True(map.Walk(new(500, 0, 500)));
        Assert.Equal(new[] { 0 + 2 + 4 * 2, 3 + 4 * 2, 2 + 4 * 3, 3 + 4 * 3 }.OrderBy(n => n), known.Where(n => n >= 0).OrderBy(n => n));
        Assert.False(map.Walk(new(500, 0, 500)));
        Assert.Equal(new Vector2(148 + 12, 248 + 12), map.Foot(new(500, 0, 500)));
        // The first column is uncovered only from inside its rectangle.
        map.Walk(new(-900, 0, 500));
        Assert.DoesNotContain(8, known);
        map.Walk(new(-1100, 0, 500));
        Assert.Contains(8, known);
    }

    [Fact]
    public void AnUnseenSquareCoversItsZoneAndThoseBelow()
    {
        var map = new Mapper(Table(), new());
        map.Enter(10, 1);
        map.Walk(new(500, 0, 500));
        var (pieces, marks) = map.Look(None, Big);
        var piece = Assert.Single(pieces);
        Assert.True(piece.Here);
        Assert.Empty(marks);
        float Area(Mapper.Drawn d) => d.Open.Sum(b => (b.X1 - b.X0) * (b.Y1 - b.Y0));
        Assert.Equal(4 * 24 * 24, Area(piece));
        Assert.Equal((148, 248, 196, 296), (piece.Open.Min(b => b.X0), piece.Open.Min(b => b.Y0), piece.Open.Max(b => b.X1), piece.Open.Max(b => b.Y1)));

        // The neighboring area overlaps: while it is only known and not walked it hides the one below; itself, it is not visible yet.
        map.Pass(new Doorway(1, 0, 10, 1, DoorwayKind.Door, 10, 2, 0, default, 0, 0) { Charts = new[] { (5, 1), (6, 0) } });
        (pieces, marks) = map.Look(None, Big);
        Assert.Equal(2, pieces.Length);
        Assert.Equal(48 * 48 - 36 * 40, Area(pieces[0])); // between 160,248 and 196,288 it is covered
        Assert.Equal(96 * 96 - 48 * 48, Area(pieces[1])); // nobody covers the drawing outside the squares
        Assert.Equal(1, Assert.Single(marks).Mark.Number);
    }

    [Fact]
    public void MarksWaitForTheirFlagAndTheirFloor()
    {
        var map = new Mapper(Table(), new());
        map.Enter(10, 1);
        map.Reveal(10);
        Assert.Equal(1, map.Look(None, Big).Marks.Length);
        Assert.Equal(new[] { NaviKind.Room, NaviKind.Way }, map.Look(f => f == 42, Big).Marks.Select(m => m.Mark.Kind));
        Assert.Single(map.Look(f => f is 42 or 49, Big).Marks);
        Assert.Equal(new[] { 9000, 9001 }, map.Look(None, Big).Pieces.Select(p => p.Mark.Big)); // 7 is one level below
        Assert.True(map.Enter(10, 3));
        Assert.Equal(9002, Assert.Single(map.Look(None, Big).Pieces).Mark.Big);
    }

    [Fact]
    public void WhoArrivesSaysTheFloorAndItStaysUntilARampSaysAnother()
    {
        var map = new Mapper(Table(), new());
        map.Enter(10, 4); // nobody says it: the first of the area
        Assert.Equal(8, map.Floor!.Id);
        Assert.True(map.Enter(10, 4, 9));
        Assert.Equal((9, 1), (map.Floor!.Id, map.Level));
        Assert.False(map.Enter(10, 4));
        Assert.False(map.Enter(10, 4, 77)); // a level that is not here
        Assert.Equal(9, map.Floor!.Id);
        Assert.True(map.Enter(10, 4, 8));
        Assert.True(map.Enter(99, 1)); // a place without a minimap
        Assert.Null(map.Floor);
        Assert.False(map.Walk(default));
        Assert.Empty(map.Look(None, Big).Pieces);
    }

    [Fact]
    public void WhatIsKnownIsSaved()
    {
        var game = new Burroughs.Play.Playthrough();
        new Mapper(Table(), game.Charted).Enter(10, 1);
        var saved = game.Record(null);
        game.Charted.Clear();
        game.Resume(saved);
        Assert.True(new Mapper(Table(), game.Charted).Seen(5, 0));
        game.Resume(saved with { Charted = null });
        Assert.Empty(game.Charted);
    }

    [Theory]
    [InlineData(0, 4), InlineData(44, 3), InlineData(90, 2), InlineData(180, 0), InlineData(-90, 6), InlineData(359, 4), InlineData(315, 5), InlineData(225, 7)]
    public void EightArrows(float degrees, int arrow) => Assert.Equal(arrow, Mapper.Arrow(degrees));

    [Fact]
    public void AWorldIsUncoveredByTiles()
    {
        var known = new HashSet<int>();
        var map = new Mapper(Table(), known);
        var sheet = WorldSheet.Of(101)!;
        Assert.Null(WorldSheet.Of(10));
        Assert.True((new Vector2(317, 400) - sheet.Foot(new(4000, 19500))).Length() < 0.01f);
        Assert.True(map.Roam(101, new(-25500 + 32 / sheet.Scale.X, 0, -18500 + 60 / sheet.Scale.Y)));
        Assert.Equal(new[] { (0, 0), (0, 1) }, map.World(101, None).Tiles); // eight pixels farther down the panel below begins
        Assert.False(map.Roam(101, new(-25500 + 32 / sheet.Scale.X, 0, -18500 + 60 / sheet.Scale.Y)));
        Assert.Empty(map.World(102, None).Tiles);
        Assert.False(map.Roam(10, default));
        map.Roam(103, new(-17000 + 300 / WorldSheet.Of(103)!.Scale.X, 0, 18000));
        Assert.All(map.World(103, None).Tiles, t => Assert.InRange(t.X, 0, 4));
    }

    [Fact]
    public void TheSecondWorldReachesFurtherInPlaces()
    {
        var sheet = WorldSheet.Of(102)!;
        Assert.Equal(6, sheet.Reach(new(0, -9000)).Count());
        Assert.Equal(8, sheet.Reach(new(6000, -9000)).Count());
        Assert.Equal(11, sheet.Reach(new(6000, 9000)).Count());
        Assert.Equal((5, 6), (WorldSheet.Of(103)!.Reach(default).Count(), WorldSheet.Of(103)!.Reach(new(0, 4000)).Count()));
    }

    /// <summary>A mark on a point of the area: 0.024 pixels per unit from the origin, and the clip is fourteen wide (0x0039DB4C).</summary>
    [Fact]
    public void Pins_a_spot_only_on_the_level_you_are_on()
    {
        var map = new Mapper(Table(), new());
        Assert.Null(map.Pin(1, 0, Vector3.Zero));
        map.Enter(10, 1);
        var floor = map.Floor!;
        var pin = map.Pin(1, floor.Id, new Vector3(1000, 0, -500))!.Value;
        Assert.Equal(new Vector2((int)(floor.At.X + 24) - 7, (int)(floor.At.Y - 12) - 7), pin);
        Assert.Null(map.Pin(99, 0, Vector3.Zero));
    }
}
