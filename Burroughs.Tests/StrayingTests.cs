using System.Linq;
using Burroughs.Battle;
using Xunit;

namespace Burroughs.Tests;

public class StrayingTests
{
    private const int Lost = 1 << (int)Ailment.Lost;
    private static Fighter Demon(int ailments = 0) => new() { Name = "Mokoi", Demon = 82, Hp = 20, MaxHp = 40, Mp = 5, MaxMp = 9, Ailments = ailments };

    [Fact]
    public void WhoIsAstrayIsNotThereButHasNotFallen()
    {
        var gone = Demon(Lost | 1 << (int)Ailment.Poison);
        Assert.Equal((false, false, true), (gone.Standing, gone.Fallen, gone.Astray));
        gone.Leave();
        Assert.Equal((20, Lost), (gone.Hp, gone.Ailments)); // the battle ends, the poison passes, they are still missing
        gone.Rest();
        Assert.Equal((20, 5, Lost), (gone.Hp, gone.Mp, gone.Ailments)); // not even the terminal brings them back
        var other = Demon(1 << (int)Ailment.Poison);
        other.Rest();
        Assert.Equal((40, 9, 0), (other.Hp, other.Mp, other.Ailments));
    }

    [Fact]
    public void TheLongerHeIsAwayTheSurerHeComesBack()
    {
        Assert.Equal(new[] { 25, 75, 90, 99, 99 }, Enumerable.Range(1, 5).Select(Straying.ChanceAfter));
        int first = 0;
        for (uint seed = 1; seed <= 2000; seed++) if (Straying.Next(new[] { Demon(Lost) }, true, new GameRandom(seed)) != null) first++;
        Assert.InRange(first, 420, 580);
    }

    [Fact]
    public void OneAtATimeAndNeverInAStoryBattle()
    {
        var dice = new GameRandom(3);
        var (here, one, two) = (Demon(), Demon(Lost), Demon(Lost));
        (here.Missed, one.Missed, two.Missed) = (4, 9, 9);
        Assert.Null(Straying.Next(new[] { here, one, two }, false, dice));
        Assert.Equal((0, 10, 10), (here.Missed, one.Missed, two.Missed)); // but the battle counts all the same
        Fighter? back = null;
        for (int i = 0; i < 20 && back == null; i++) back = Straying.Next(new[] { here, one, two }, true, dice);
        Assert.Same(one, back);
        Straying.Return(one);
        Assert.Equal((true, 0, true), (one.Standing, one.Missed, two.Astray));
    }

    [Fact]
    public void ASavedPartyRemembersIt()
    {
        var gone = Demon(Lost);
        gone.Missed = 3;
        Assert.Equal((Lost, 3), (gone.Record().Ailments, gone.Record().Missed));
    }
}
