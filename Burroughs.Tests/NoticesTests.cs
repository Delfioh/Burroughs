using Burroughs.Battle;
using Burroughs.Formats;
using System.Linq;
using Xunit;

namespace Burroughs.Tests;

/// <summary>The battle notices, and the attacks that weaken: what they say comes from what they do.</summary>
public class NoticesTests
{
    private static Fighter One(string name = "x", bool enemy = false) => new()
    {
        Name = name, Enemy = enemy, Hp = 5000, MaxHp = 5000, Mp = 500, MaxMp = 500, Stats = new[] { 20, 20, 20, 20, 20 },
        Resistances = System.Linq.Enumerable.Range(0, 18).Select(_ => new Resistance(0, 100)).ToArray(),
    };
    private static BattleRules Rules() => new(new GameRandom(7), BattleNumbers.Guess) { Steady = true };
    private static readonly Skill Jihad = new(41, "jihad", 10, 1, Reach.AllFoes, 16, 40, 255, 0, 0) { Boosts = new[] { -1, -1, -1 } };

    [Fact]
    public void UnAttaccoPuoIndebolire()
    {
        var (who, foe) = (One(), One("y", true));
        var first = Rules().Perform(who, Jihad, new[] { foe });
        Assert.Equal(new[] { -1, -1, -1 }, foe.Boosts);
        Assert.False(first.Hits[0].Full);
        Assert.Equal(new[] { 0, 0, 0 }, who.Boosts);
        Rules().Perform(who, Jihad, new[] { foe });
        Rules().Perform(who, Jihad, new[] { foe });
        Assert.True(Rules().Perform(who, Jihad, new[] { foe }).Hits[0].Full);
        Assert.Equal(new[] { -3, -3, -3 }, foe.Boosts);
    }

    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(4, 0, 0)]
    [InlineData(3, 0, -1)]
    public void ChiLoFermaNonSiIndebolisce(int fate, int foe, int own)
    {
        var (who, target) = (One(), One("y", true));
        target.Resistances[2] = new Resistance(fate, 100);
        Rules().Perform(who, Jihad with { Element = 2 }, new[] { target });
        Assert.Equal((foe, own), (target.Boosts[0], who.Boosts[0]));
    }

    [Theory]
    [InlineData(Will.Acts, Ailment.Third, BattleNotices.Branded)]
    [InlineData(Will.Acts, Ailment.Sick, BattleNotices.Ill)]
    [InlineData(Will.Acts, Ailment.Poison, BattleNotices.Poisoned)]
    [InlineData(Will.Loses, Ailment.Sleep, BattleNotices.Asleep)]
    [InlineData(Will.Loses, Ailment.Bind, BattleNotices.Bound)]
    [InlineData(Will.Loses, Ailment.Panic, BattleNotices.Stares)]
    [InlineData(Will.Whim, Ailment.Panic, BattleNotices.LosesControl)]
    public void CominciaIlTurno(Will will, Ailment ailment, int notice)
    {
        var f = One();
        Assert.Equal(will == Will.Acts ? null : BattleNotices.Stares, BattleNotices.Turn(f, will, false, (0, 0)));
        f.Ailments = 1 << (int)ailment;
        Assert.Equal(notice, BattleNotices.Turn(f, will, will == Will.Whim, (0, 0)));
    }

    /// <summary>With Flynn down only the demons say it, and only if they have nothing worse (0x003C0788).</summary>
    [Fact]
    public void FlynnATerra()
    {
        int? Of(Fighter f) => BattleNotices.Turn(f, Will.Acts, false, (0, 0), true);
        Assert.Equal((BattleNotices.Alone, (int?)null, (int?)null, BattleNotices.Poisoned), (Of(new Fighter { Hp = 1 }), Of(new Fighter { Hp = 1, Enemy = true }), Of(new Fighter { Hp = 1, Guest = true }),
            Of(new Fighter { Hp = 1, Ailments = 1 << (int)Ailment.Poison })));
    }

    [Theory]
    [InlineData(1, 1, BattleNotices.Gossips)]
    [InlineData(2, 2, BattleNotices.Chats)]
    [InlineData(1, 2, BattleNotices.StillChats)]
    public void Chiacchiere(int left, int of, int notice) => Assert.Equal(notice, BattleNotices.Turn(One(), Will.Loses, false, (left, of)));

    [Fact]
    public void QualeFrase()
    {
        var jihad = new BattleNotices.Row(0, 41, 1000, 0);
        Assert.Equal((0, 41, 1000, 0), (BattleNotices.Pick(jihad, 0), BattleNotices.Pick(jihad, 3), BattleNotices.Pick(jihad, 2), BattleNotices.Pick(jihad, 1)));
        Assert.Equal(101, BattleNotices.Pick(new BattleNotices.Row(101, 0, 0, 0), 3));
        var (who, foe) = (One(), One("y", true));
        Assert.Equal(BattleNotices.Done, BattleNotices.How(Jihad, Rules().Perform(who, Jihad, new[] { foe })));
        for (int i = 0; i < 3; i++) foe.Boosts[i] = -3;
        Assert.Equal(BattleNotices.Full, BattleNotices.How(Jihad, Rules().Perform(who, Jihad, new[] { foe })));
        foe.Boosts[1] = 0; // it is enough that one of them moves
        Assert.Equal(BattleNotices.Done, BattleNotices.How(Jihad, Rules().Perform(who, Jihad, new[] { foe })));
    }

    [Fact]
    public void QuattroSorrisiUnaFrase()
    {
        var party = new[] { One("a"), One("b"), One("c"), One("d") };
        party[0].Smirking = true;
        Assert.Equal(new[] { (BattleNotices.Smirks, (Fighter?)party[0]) }, BattleNotices.Grins(new[] { party[0] }, party));
        foreach (var f in party) f.Smirking = true;
        Assert.Equal(new[] { (BattleNotices.AllSmirk, (Fighter?)null) }, BattleNotices.Grins(new[] { party[0] }, party));
    }

    [Fact]
    public void ChiResisteLoDice()
    {
        var (who, f) = (One(), One("y", true));
        (f.Hp, f.Passives) = (1, new[] { new Passive(1, 0, 0, 0, 0, 0, 0, 0, 0) { Endure = 1 } });
        Rules().Perform(who, Jihad, new[] { f });
        Assert.Equal((1, 1), (f.Hp, f.Held));
    }
}
