using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Field;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class RummageTests
{
    private static readonly Sack[] Sacks = { new(951, 1, 9), new(952, 2, 9), new(953, 1, 4), new(954, 3, 9) };

    private static Func<int, int> Dice(params int[] rolls)
    {
        var left = new Queue<int>(rolls);
        return most => left.TryDequeue(out int roll) ? Math.Min(roll, most) : 0;
    }

    [Fact]
    public void Sure_things_come_first_and_sacks_fill_the_rest()
    {
        var yield = new RummageYield(1, 3, 1, 2, new[] { (1, 10), (5, 10), (0, 0) }, new[] { 9, 0, 0, 0 });
        // Three things; the first item comes out up to 10 in 100, the second does not; then two sacks between 951 and 952.
        Assert.Equal(new[] { 1, 952, 951 }, yield.Draw(Sacks, Dice(2, 9, 10, 1, 0)));
    }

    [Fact]
    public void A_place_is_emptied_until_the_clock_of_its_map_runs_out()
    {
        var spot = new RummageSpot(7, "Lumines", 0x00102204, 0, 1);
        var memory = new HoardMemory();
        var hoard = new Hoard(Array.Empty<Treasure>(), Array.Empty<TreasureLot>(), Dice(), memory: memory)
        {
            Spots = new[] { spot }, Sacks = Sacks, Yields = new[] { new RummageYield(2, 2, 1, 1, Array.Empty<(int, int)>(), new[] { 9 }) },
        }.Enter(1, 1);
        var door = new Doorway(spot.Door, 0, 1, 2, DoorwayKind.Rummage, 0, 0, 0, Vector3.Zero, 0, 0);
        Assert.Same(spot, hoard.Untouched(door));
        Assert.Equal(new[] { (951, 2) }, hoard.Rummage(spot));
        Assert.Equal(2, hoard.Bag[951]);
        Assert.Null(hoard.Untouched(door));
        Assert.Contains(7, memory.Named);
        hoard.Enter(1, 1);
        Assert.True(hoard.Emptied(door));
        Assert.Null(hoard.Untouched(door)); // no time has passed
        memory.Pass(1800);
        hoard.Enter(1, 1);
        Assert.False(hoard.Emptied(door));
        Assert.NotNull(hoard.Untouched(door));
    }

    [Fact]
    public void Outdoors_a_chest_opens_from_any_side()
    {
        var chest = new Treasure(341, 101, 1, Vector3.Zero, 180, TreasureKind.Chest, 0, 0, 0, 13, 0, "");
        Hoard In(int map) => new Hoard(new[] { chest with { Map = map } }, Array.Empty<TreasureLot>(), Dice()).Enter(map);
        Assert.NotNull(In(101).At(1, new Vector3(0, 0, 50), 180));
        Assert.Null(In(10).At(1, new Vector3(0, 0, 50), 180));
    }
}
