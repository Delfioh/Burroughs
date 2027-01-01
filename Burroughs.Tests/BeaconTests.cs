using System.Numerics;
using Burroughs.Field;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class BeaconTests
{
    private static readonly Vector3 Here = new(980, 0, 1700);
    private static Vector3 At(float away, float up = 0) => Here + new Vector3(0, up, away);
    private static Beacon New(DoorwayKind kind, bool known = false) => new(BeaconLook.Of(kind, 10)!, Here, known);

    /// <summary>The timings seen in the original on the Naraku room: at 300 it is examined, 31 steps, 9 of burst, and then one knows what it is.</summary>
    [Fact]
    public void ANewSignIsStudiedOnceAndThenKnown()
    {
        var sign = New(DoorwayKind.Room);
        Assert.Equal(0, sign.Step(At(701), false));
        Assert.Equal(Beacon.Phase.Unknown, sign.Now);
        sign.Step(At(699), false);
        Assert.Equal(Beacon.Phase.Question, sign.Now);
        Assert.Equal(0, sign.Step(At(301), false));
        Assert.Equal(Beacon.Studied, sign.Step(At(299), false));
        int steps = 1;
        for (; sign.Step(At(299), false) == 0; steps++) Assert.Equal(Beacon.Phase.Checking, sign.Now);
        Assert.Equal((Beacon.Checks, Beacon.Phase.Opening), (steps, sign.Now));
        for (steps = 1; !sign.Learned; steps++) sign.Step(At(299), false);
        Assert.Equal((Beacon.Opens, Beacon.Phase.Shown), (steps - 1, sign.Now));
        sign.Step(At(2499), false);
        Assert.Equal(Beacon.Phase.Shown, sign.Now);
        sign.Step(At(2501), false);
        Assert.Equal(Beacon.Phase.Distant, sign.Now);
        sign.Step(At(2499), false);
        Assert.Equal(Beacon.Phase.Shown, sign.Now);
    }

    /// <summary>Wide arrows and entrances disappear below 210 from the camera, the others below 165 (0x001E85E4).</summary>
    [Theory]
    [InlineData(0x01, 210)]
    [InlineData(0x03, 210)]
    [InlineData(0x0A, 210)]
    [InlineData(0x25, 210)]
    [InlineData(0x0B, 165)]
    [InlineData(0x04, 165)]
    [InlineData(0x08, 165)]
    public void TooCloseToTheEyeASignIsNotDrawn(int kind, float least) => Assert.Equal(least, BeaconLook.Of((DoorwayKind)kind, 10)!.Closest);

    [Fact]
    public void ArrowsAreSeenFromFurtherAndOpenWithoutABurst()
    {
        var sign = New(DoorwayKind.Along);
        sign.Step(At(1099), false);
        Assert.Equal(Beacon.Studied, sign.Step(At(799), false));
        for (int i = 0; i < Beacon.Checks; i++) Assert.Equal(0, sign.Step(At(799), false));
        Assert.Equal(Beacon.Phase.Shown, sign.Now);
    }

    [Fact]
    public void WalkingAwayStartsTheCheckAgain()
    {
        var sign = New(DoorwayKind.Room);
        sign.Step(At(600), false);
        sign.Step(At(200), false);
        for (int i = 0; i < 20; i++) sign.Step(At(200), false);
        sign.Step(At(500), false);
        Assert.Equal(Beacon.Phase.Question, sign.Now);
        sign.Step(At(800), false);
        Assert.Equal(Beacon.Phase.Unknown, sign.Now);
    }

    [Fact]
    public void AnotherFloorDoesNotCount()
    {
        var sign = New(DoorwayKind.Room);
        sign.Step(At(100, 201), false);
        Assert.Equal(Beacon.Phase.Unknown, sign.Now);
    }

    [Fact]
    public void StandingBeforeItUnrollsTheBoard()
    {
        var sign = New(DoorwayKind.Room, known: true);
        sign.Step(At(100), false);
        Assert.Equal(Beacon.Unrolled, sign.Step(At(100), true));
        Assert.Equal(0, sign.Unroll);
        for (int i = 0; i < Beacon.Unrolls; i++) sign.Step(At(100), true);
        Assert.Equal((Beacon.Phase.Open, 1f), (sign.Now, sign.Unroll));
        sign.Step(At(100), false);
        Assert.Equal((Beacon.Phase.Shown, 0f), (sign.Now, sign.Unroll));
    }

    [Fact]
    public void EveryPointHasTheSignTheGameGivesIt()
    {
        static string? Icon(DoorwayKind kind) => BeaconLook.Of(kind, 10)?.Icon;
        Assert.Equal(("facility_event", "are_enter", "area_exit2", "scan_exclamation"), (Icon(DoorwayKind.Room), Icon(DoorwayKind.Door), Icon(DoorwayKind.DoorOut), Icon(DoorwayKind.Crawl)));
        Assert.Null(Icon(DoorwayKind.Event));
        Assert.Equal("action_talk", BeaconLook.Of(DoorwayKind.Armoury, 10)!.Board);
        Assert.Equal("action_in", BeaconLook.Of(DoorwayKind.Armoury, 0x1A)!.Board);
    }

    [Fact]
    public void TreasuresAreKnownFromAfarAndNeverAQuestionMark()
    {
        Assert.Equal(("test_icon009", 110f), (BeaconLook.Of(TreasureKind.Crystal).Icon, BeaconLook.Of(TreasureKind.Crystal).Up));
        Assert.Equal(("treasure_chest", 110f), (BeaconLook.Of(TreasureKind.Chest).Icon, BeaconLook.Of(TreasureKind.Body).Up));
        Assert.Equal(140f, BeaconLook.Of(TreasureKind.Locker).Up);
        var chest = new Treasure(3, 10, 2, default, 0, TreasureKind.Chest, 0, 0, 0, 0, 0, "");
        Assert.Equal(-1, chest.Spot.Row); // it is not a door: nothing to record among the seen marks
        var sign = new Beacon(BeaconLook.Of(chest.Kind), chest.At, known: true);
        sign.Step(new(2400, 0, 0), false);
        Assert.Equal(Beacon.Phase.Shown, sign.Now);
    }

    /// <summary>0x0027D67C: an elevator, a scene or the twin door make it known from afar, and the question mark does not come back.</summary>
    [Fact]
    public void A_way_learned_elsewhere_loses_its_question_mark()
    {
        var sign = New(DoorwayKind.Room);
        sign.Step(At(600), false);
        Assert.Equal(Beacon.Phase.Question, sign.Now);
        sign.Reveal();
        sign.Step(At(600), false);
        Assert.Equal(Beacon.Phase.Shown, sign.Now);
        sign.Reveal();
        Assert.Equal(Beacon.Phase.Shown, sign.Now);
    }

    [Fact]
    public void A_way_in_rises_over_the_head_of_who_stands_before_it()
    {
        var sign = New(DoorwayKind.Door, known: true);
        for (int i = 0; i < 60; i++) sign.Step(At(40), false);
        Assert.InRange(sign.Lift, -6, 6);
        for (int i = 0; i < 60; i++) sign.Step(At(40), true);
        Assert.InRange(sign.Lift, 49, 61);
    }
}
