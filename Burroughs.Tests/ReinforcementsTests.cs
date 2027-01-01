using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class ReinforcementsTests
{
    private static double Rate(int relief, int sides, int waves)
    {
        var dice = new GameRandom(7);
        return Enumerable.Range(0, 20000).Count(_ => Reinforcements.Come(relief, sides, waves, dice)) / 200.0;
    }

    /// <summary>Five in a hundred, three more each time the turn passes, never more than three waves, never where the group says zero (0x003BF2CC).</summary>
    [Theory]
    [InlineData(5, 0, 0, 5)]
    [InlineData(5, 4, 2, 17)]
    [InlineData(5, 40, 0, 100)]
    [InlineData(100, 0, 3, 0)]
    [InlineData(0, 9, 0, 0)]
    public void QuantoSpessoArrivano(int relief, int sides, int waves, double wanted) => Assert.InRange(Rate(relief, sides, waves), wanted - 1, wanted + 1);

    /// <summary>The horde does not weigh in the sum but it is in the list: whoever comes after it only comes out on what remains (0x00253634).</summary>
    [Fact]
    public void LeSchiereNonContanoNellaSomma()
    {
        var area = new EncounterArea(10, 2, (1, 1), new[] { (7, 50), (8, 30), (9, 50) });
        var dice = new GameRandom(3);
        var many = Enumerable.Range(0, 5000).Select(_ => Reinforcements.Draw(area, g => g == 8, dice)).GroupBy(g => g).ToDictionary(g => g.Key, g => g.Count() / 50.0);
        Assert.InRange(many[7], 47, 53);
        Assert.InRange(many[8], 27, 33);
        Assert.InRange(many[9], 17, 23);
        Assert.Equal(0, Reinforcements.Draw(new EncounterArea(10, 2, (1, 1), Array.Empty<(int, int)>()), _ => false, dice));
    }

    [Fact]
    public void LaProbabilitaStaNelGruppo()
    {
        var row = new byte[28];
        (row[12], row[0x18], row[0x1A]) = (9, 5, 11);
        var one = Formation.Read(4, row);
        Assert.Equal((5, 11), (one.Relief, one.Next));
    }
}
