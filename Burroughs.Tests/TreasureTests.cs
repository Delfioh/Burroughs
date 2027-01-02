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

/// <summary>Chests and crystals, with made-up tables. Distances, angles and timings are those read in the program and measured in the original.</summary>
public class TreasureTests
{
    private static byte[] Row(int map, int part, Vector3 at, int facing, int kind, int after = 0, int until = 0, int raises = 0, int fixedItem = 0, int lot = 0, string script = "")
    {
        var row = new byte[40];
        using var w = new BinaryWriter(new MemoryStream(row));
        w.Write((sbyte)map); w.Write((sbyte)part);
        foreach (int v in new[] { (int)at.X, (int)at.Y, (int)at.Z, facing }) w.Write((short)v);
        w.Write((sbyte)0); w.Write((sbyte)kind);
        foreach (int v in new[] { after, until, raises, fixedItem, lot, script == "" ? 0 : 1 }) w.Write((short)v);
        w.Write(Encoding.ASCII.GetBytes(script == "" ? "0" : script));
        return row;
    }

    private static Treasure[] Read(params byte[][] rows) => Treasure.ReadAll(TbcrFile.Parse(Fake.Tbcr((40, rows.SelectMany(r => r).ToArray())))).ToArray();

    private static TreasureLot Lot(params (int, int, int)[] entries) => new(entries);

    [Fact]
    public void Reads_the_rows_and_skips_the_empty_ones()
    {
        var all = Read(Row(10, 2, new(5, -6, 7), 90, 4, 1, 2, 3, 0, 9), Row(-1, 0, default, 0, 0), Row(10, 3, default, 0, 6, script: "e001_02"));
        Assert.Equal(new[] { 0, 2 }, all.Select(t => t.Row));
        Assert.Equal(new Treasure(0, 10, 2, new(5, -6, 7), 90, TreasureKind.ChestChained, 1, 2, 3, 0, 9, ""), all[0]);
        Assert.Equal("e001_02", all[1].Script);
        var hidden = Row(18, 1, default, 90, 3);
        hidden[0xA] = 0xFF; // a signed number (0x0027CD20)
        Assert.Equal((-1, -1, 0), (Read(hidden)[0].Group, Read(hidden)[0].Spot.Group, all[0].Spot.Group));
        Assert.Equal(("u007", "u009"), (all[0].Model, all[1].Model));
    }

    [Fact]
    public void Lots_go_through_the_first_table()
    {
        byte[] Line(params int[] v) => v.SelectMany(x => BitConverter.GetBytes((ushort)x)).Concat(new byte[32]).Take(32).ToArray();
        var lots = TreasureLot.ReadAll(TbcrFile.Parse(Fake.Tbcr((4, new byte[] { 1, 0, 0, 0, 0, 0, 0, 0 }), (32, Line(7, 100).Concat(Line(8, 60, 5, 0, 9, 40)).ToArray()))));
        Assert.Equal((8, 60, 5), lots[0].Entries[0]);
        Assert.Equal((9, 40, 0), lots[0].Entries[1]);
        Assert.Equal(7, lots[1].Entries[0].Item);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(70, 1)] // not 69: the first has one more than its weight
    [InlineData(71, 2)]
    [InlineData(99, 2)]
    public void The_first_of_the_lot_has_one_more_chance(int drawn, int item) =>
        Assert.Equal(item, Lot((1, 70, 0), (2, 30, 0)).Draw(last => { Assert.Equal(99, last); return drawn; }, _ => false));

    [Fact]
    public void Flags_decide_who_is_in_the_lot()
    {
        var lot = Lot((1, 50, 9), (2, 50, 0));
        Assert.Equal(2, lot.Draw(last => { Assert.Equal(49, last); return 0; }, _ => false));
        Assert.Equal(1, lot.Draw(last => { Assert.Equal(99, last); return 0; }, _ => true));
        Assert.Equal(0, Lot((1, 50, 9)).Draw(_ => throw new Exception(), _ => false));
    }

    [Fact]
    public void A_chest_opens_from_the_front_and_only_once()
    {
        // The chest looks toward +X: whoever opens it is on that side and looks toward -X.
        var hoard = new Hoard(Read(Row(10, 2, default, 90, 4)), new[] { Lot((7, 100, 0)) }, _ => 0).Enter(10);
        Assert.Null(hoard.At(2, new(101, 0, 0), 270));
        Assert.Null(hoard.At(2, new(90, 101, 0), 270));
        Assert.Null(hoard.At(2, new(-90, 0, 0), 90));   // from behind
        Assert.Null(hoard.At(2, new(60, 0, 60), 270));  // from the side
        Assert.Null(hoard.At(2, new(90, 0, 0), 90));    // with one's back to it
        Assert.Null(hoard.At(3, new(90, 0, 0), 270));
        var chest = hoard.At(2, new(90, 0, 10), 280)!;
        Assert.Equal(7, hoard.Take(chest));
        Assert.Equal(1, hoard.Bag[7]);
        Assert.Null(hoard.At(2, new(90, 0, 0), 270));
        Assert.Single(hoard.In(2)); // it stays there, open
    }

    /// <summary>0x0021E888: for something one already has ninety-nine of, it says it is one too many, and it is not taken; the chest stays open.</summary>
    [Fact]
    public void The_hundredth_is_left_behind()
    {
        var hoard = new Hoard(Read(Row(10, 2, default, 90, 4), Row(10, 2, new(500, 0, 0), 90, 4)), new[] { Lot((7, 100, 0)) }, _ => 0).Enter(10);
        hoard.Bag[7] = 98;
        Assert.Equal(7, hoard.Take(hoard.At(2, new(90, 0, 10), 280)!));
        Assert.Equal((99, false), (hoard.Bag[7], hoard.Spilled));
        Assert.Equal(7, hoard.Take(hoard.At(2, new(590, 0, 10), 280)!));
        Assert.Equal((99, true), (hoard.Bag[7], hoard.Spilled));
        Assert.Null(hoard.At(2, new(590, 0, 10), 280));
    }

    [Fact]
    public void One_crystal_per_zone_and_time_brings_another()
    {
        int next = 1;
        var memory = new HoardMemory();
        var hoard = new Hoard(Read(Row(10, 2, default, 0, 6), Row(10, 2, new(500, 0, 0), 0, 6), Row(10, 3, default, 0, 0)), new[] { Lot((7, 100, 0)) }, last => Math.Min(last, next), memory: memory).Enter(10);
        var here = Assert.Single(hoard.In(2));
        Assert.Equal(1, here.Row);
        Assert.Single(hoard.In(3));
        Assert.NotNull(hoard.At(2, new(560, 0, 0), 90)); // with the back to it too
        hoard.Take(here);
        Assert.Empty(hoard.In(2));
        next = 0;
        memory.Pass(Hoard.Regrows - 1);
        Assert.Empty(hoard.Enter(10).In(2)); // one step is missing
        memory.Pass(1);
        Assert.Empty(hoard.In(2)); // and anyway they are only remade on entering
        Assert.Equal(0, Assert.Single(hoard.Enter(10).In(2)).Row);
    }

    /// <summary>0x002F364C: every map has its own clock.</summary>
    [Fact]
    public void Each_map_keeps_its_own_time()
    {
        var memory = new HoardMemory();
        var hoard = new Hoard(Read(Row(10, 1, default, 0, 6), Row(1, 1, default, 0, 6)), new[] { Lot((7, 100, 0)) }, _ => 0, memory: memory).Enter(1, 1);
        hoard.Take(Assert.Single(hoard.In(1)));
        memory.Pass(900);
        var there = Assert.Single(hoard.Enter(10).In(1));
        Assert.Equal(0, there.Row);
        hoard.Take(there);
        memory.Pass(900);
        Assert.Empty(hoard.Enter(10).In(1));
        Assert.Equal(1, Assert.Single(hoard.Enter(1, 1).In(1)).Row);
    }

    [Fact]
    public void A_keepsake_goes_with_its_flag()
    {
        var hoard = new Hoard(Read(Row(10, 2, default, 0, 2, until: 513, raises: 513, fixedItem: 892), Row(10, 2, default, 0, 4, after: 513)), Array.Empty<TreasureLot>(), _ => 0).Enter(10);
        Assert.Equal(892, hoard.Take(Assert.Single(hoard.In(2))));
        Assert.Equal(TreasureKind.ChestChained, Assert.Single(hoard.In(2)).Kind);
    }

    /// <summary>The chest of the third quest is there only between two flags, which the events turn on and the chest does not.</summary>
    [Fact]
    public void A_chest_follows_the_flags_of_the_story()
    {
        var story = new HashSet<int>();
        var hoard = new Hoard(Read(Row(10, 3, default, 270, 4, after: 26, until: 28, fixedItem: 831)), Array.Empty<TreasureLot>(), _ => 0, story).Enter(10);
        Assert.Empty(hoard.In(3));
        story.Add(26);
        Assert.Equal(831, hoard.Take(Assert.Single(hoard.In(3))));
        story.Add(28);
        Assert.Empty(hoard.In(3));
    }

    [Fact]
    public void Things_are_numbered_in_their_own_order()
    {
        byte[] Name(int size, string name, int at = 0, byte value = 0) { var r = new byte[size]; Encoding.ASCII.GetBytes(name).CopyTo(r, 0); if (at > 0) r[at] = value; return r; }
        var all = Thing.ReadAll(TbcrFile.Parse(Fake.Tbcr((88, Name(88, "chiave")), (128, Name(128, "erba", 0x6C, 10)), (168, Name(168, "spada", 0x52, 2)), (60, Name(60, "coccio")), (48, Name(48, "topo")), (44, Name(44, "fiamma")))));
        Assert.Equal(new[] { (1, "erba", 1), (61, "spada", 2), (831, "chiave", 0), (951, "coccio", 9), (1151, "topo", 10), (1951, "fiamma", 11) }, all.Values.OrderBy(t => t.Id).Select(t => (t.Id, t.Name, t.Family)));
        Assert.Equal(10, all[1].Element);
    }

    /// <summary>The rustle on the second step for all, the lid only for chests and lockers (0x00270DC0).</summary>
    [Theory]
    [InlineData(TreasureKind.Crystal, false)]
    [InlineData(TreasureKind.Chest, true)]
    [InlineData(TreasureKind.ChestChained, true)]
    [InlineData(TreasureKind.Locker, true)]
    public void Lids_are_heard_when_they_open(TreasureKind kind, bool lid)
    {
        var walker = new Walker(Vector3.Zero, 270);
        var f = new Finding(Read(Row(10, 2, new(-78, -5, 1), 90, 4))[0] with { Kind = kind }, 22, walker, new FieldCamera(FieldTests.Room(), walker, 270));
        var (bends, opens) = (new List<int>(), new List<int>());
        for (int i = 1; i <= 60; i++) { f.Step(Press.None); if (f.Bends) bends.Add(i); if (f.Unlocks) opens.Add(i); }
        Assert.Equal(new[] { 2 }, bends);
        Assert.Equal(lid ? new[] { Finding.Opens } : Array.Empty<int>(), opens);
    }

    /// <summary>The rows of the panel, one every thirteen steps; A works only when they are all there (0x001E5448).</summary>
    [Fact]
    public void Findings_are_listed_one_by_one()
    {
        var walker = new Walker(Vector3.Zero, 270);
        var f = new Finding(Read(Row(10, 2, new(-78, -5, 1), 90, 4))[0], new[] { (22, 1), (23, 2) }, walker, new FieldCamera(FieldTests.Room(), walker, 270));
        var (rows, ready, told) = (new List<int>(), 0, new List<int>());
        for (int i = 1; i <= 90 && ready == 0; i++)
        {
            f.Step(Press.Act);
            if (f.Announces) told.Add(i - Finding.Opens);
            while (rows.Count < f.Listed) rows.Add(i - Finding.Opens);
            if (f.Ready) ready = i - Finding.Opens;
        }
        Assert.Equal(new[] { 21, 34 }, rows);
        Assert.Equal(new[] { -6 }, told);
        Assert.Equal(47, ready);
        Assert.True(f.Quits);
    }

    /// <summary>The numbers of the original, brought back to the origin: Flynn one step from the chest, after 62 steps the camera has come down.</summary>
    [Fact]
    public void The_gesture_follows_the_measured_camera()
    {
        var walker = new Walker(Vector3.Zero, 270);
        var camera = new FieldCamera(FieldTests.Room(), walker, 270);
        var f = new Finding(Read(Row(10, 2, new(-78, -5, 1), 90, 4))[0], 22, walker, camera);
        for (int i = 1; i <= 10; i++) f.Step(Press.Act);
        Assert.Equal(13.5f, f.At.X, 1f); // in the original, at twenty frames: from 2006 to 1994
        for (int i = 11; i <= 62; i++) f.Step(i < 40 ? Press.Act : Press.None);
        Near(new(22, -5, 1), f.At);
        Near(new(169, 220, -60), f.Eye - f.At);
        Near(new(-40, 20, 0), f.Look - f.At);
        Assert.Equal(Gesture.Crawl, f.Gesture);
        f.Step(Press.Act);
        Assert.False(f.Closed);
        for (int i = 0; i < 3; i++) f.Step(Press.None);
        Assert.True(f.Closed && !f.Over);
        for (int i = 0; i < 2; i++) f.Step(Press.None);
        Assert.True(f.Over);

        static void Near(Vector3 expected, Vector3 real) => Assert.True((expected - real).Length() < 2, $"{real} instead of {expected}");
    }
}
