using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class TributeTests
{
    private static Fighter One(int demon, bool hero = false) => new() { Name = $"d{demon}", Demon = demon, Hero = hero, MaxHp = 10, Hp = 10 };

    /// <summary>0x00318A34: first the stock, then who is on the field; never Flynn, the fallen, the lost or demons of the same kind as the one asking.</summary>
    [Fact]
    public void The_enemy_asks_for_someone_in_reserve_first()
    {
        var squad = new[] { One(0, hero: true), One(5), One(6), One(7), One(8), One(9) };
        var field = squad.Take(3).ToArray();
        int Pick(int but, int roll, int most) => Tribute.Pick(squad, field, but, upTo => { Assert.Equal(most, upTo); return roll; });
        squad[3].Hp = 0;
        Assert.Equal(new[] { 4, 5 }, new[] { Pick(1, 0, 1), Pick(1, 1, 1) });
        Assert.Equal(5, Pick(8, 0, 0));
        squad[4].Ailments = squad[5].Ailments = 1 << (int)Ailment.Lost;
        Assert.Equal(new[] { 1, 2 }, new[] { Pick(1, 0, 1), Pick(1, 1, 1) });
        Assert.Equal(-1, Tribute.Pick(squad.Take(2).ToArray(), field, 5, _ => 0));
    }
}
