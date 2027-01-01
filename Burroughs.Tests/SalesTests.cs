using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Events;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class SalesTests
{
    private const int Phase = Sales.PhaseSeconds, Closed = 1640, Reopened = 471;

    private static SaleRow Row(int shop, bool goods, params (int At, SaleChance What)[] phases)
    {
        var all = Enumerable.Repeat(new SaleChance(0, 0, 0), SaleRow.PhasesInDay).ToArray();
        foreach (var (at, what) in phases) all[at] = what;
        return new(shop, goods, 0, all);
    }

    /// <summary>The discounts of twelve moon phases, with the rolls given.</summary>
    private static int[] Day(SaleRow row, Func<int, bool> flag, params int[] rolls)
    {
        var (sales, dice) = (new Sales(), new Queue<int>(rolls));
        var seen = Enumerable.Range(0, 6).Select(p => { sales.Reach(p * Phase, new[] { row }, flag, last => last == 99 ? dice.Dequeue() : throw new InvalidOperationException()); return sales.Percent(row.Shop, row.Goods, 0); }).ToArray();
        Assert.Empty(dice);
        return seen;
    }

    private static readonly SaleChance Half = new(70, 1050, 2);

    [Fact]
    public void AGroupComesOnceADayAndSurelyByItsLastPhase()
    {
        var row = Row(2, false, (0, Half), (1, Half));
        Assert.Equal(new[] { 70, 70, 100, 100, 100, 100 }, Day(row, _ => false, 49));
        Assert.Equal(new[] { 100, 70, 70, 100, 100, 100 }, Day(row, _ => false, 50, 99)); // 50 and 50 make a hundred
    }

    [Fact]
    public void APlainChanceIsRolledEveryTime() =>
        Assert.Equal(new[] { 100, 100, 80, 80, 100, 100 }, Day(Row(2, false, (1, new(80, 30, 1)), (2, new(80, 30, 1)), (3, new(80, 30, 1))), _ => false, 30, 29, 99));

    [Fact]
    public void MikadoHasNoSalesWhileItsShopsAreAway()
    {
        var smith = Row(8, false, (0, Half));
        Assert.Equal(100, Day(smith, f => f == Closed, 0)[0]);
        Assert.Equal(70, Day(smith, f => f is Closed or Reopened, 0)[0]);
        Assert.Equal(70, Day(Row(9, false, (0, Half)), f => f == Closed, 0)[0]); // the 9 of the weapons is another shop
    }

    [Fact]
    public void ASavedDayGoesOnFromWhereItWas()
    {
        var rows = new[] { Row(2, false, (0, Half), (1, Half)) };
        var (first, then, older) = (new Sales(), new Sales(), new Sales());
        first.Reach(0, rows, _ => false, _ => 0);
        then.Restore(first.Record(), 0);
        then.Reach(Phase, rows, _ => false, _ => throw new InvalidOperationException());
        Assert.Equal(70, then.Percent(2, false, 0));
        then.Reach(2 * Phase, rows, _ => false, _ => throw new InvalidOperationException());
        Assert.Equal(100, then.Percent(2, false, 0));
        int rolls = 0;
        older.Restore(null, 25 * Phase); // an older save starts from the phase it is in
        older.Reach(25 * Phase, rows, _ => false, _ => ++rolls);
        Assert.Equal((1, 70), (rolls, older.Percent(2, false, 0)));
    }
}
