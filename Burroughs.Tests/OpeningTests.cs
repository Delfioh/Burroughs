using System;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Who starts, and escaping. The expected percentages are those the original shows or respects with the same stats.</summary>
public class OpeningTests
{
    private static readonly BattleNumbers Numbers = BattleNumbers.Guess with
    {
        Difficulties = new[] { new Difficulty(1, 1, 1, 1, 1, 1), new Difficulty(1, 1, 1, 1, 1, 1), new Difficulty(1, 1, 1, 1, 1, 1, 0.5f) },
    };

    private static Fighter One(int agility, int luck, bool enemy = false) =>
        new() { Hp = 10, MaxHp = 10, Enemy = enemy, Stats = new[] { 1, 1, 1, agility, luck } };

    private static Battlefield Field(params (int Agility, int Luck)[] ours)
    {
        var field = new Battlefield(1);
        field.Join(ours.Select(o => One(o.Agility, o.Luck)));
        field.Join(new[] { One(4, 4, true) });
        return field;
    }

    private static BattleRules Rules(Battlefield field, int difficulty = 0) => new(field.Random, Numbers, difficulty);

    /// <summary>The seed after which the first number from 0 to <paramref name="last"/> is the wanted one.</summary>
    private static uint SeedFor(int last, int wanted)
    {
        for (uint seed = 0; ; seed++) if (new GameRandom(seed * 2654435761).UpTo(last) == wanted) return seed * 2654435761;
    }

    [Theory]
    [InlineData(7, 7, 0, 46)]
    [InlineData(60, 60, 0, 67)]
    [InlineData(99, 99, 0, 70)]
    [InlineData(1, 1, 0, 44)]
    [InlineData(7, 7, 1, 80)]
    [InlineData(7, 7, 2, 23)]
    public void ChiCominciaCambiaAlPuntoEsatto(int agility, int luck, int difficulty, int chance)
    {
        var field = Field((agility, luck));
        Assert.Equal(chance, Rules(field, difficulty).OpeningChance(field));
        field.Random.State = SeedFor(100, chance);
        Assert.False(Rules(field, difficulty).EnemiesBegin(field));
        field.Random.State = SeedFor(100, chance + 1);
        Assert.True(Rules(field, difficulty).EnemiesBegin(field));
        Assert.True(field.EnemiesFirst);
    }

    /// <summary>Between one wave and the next the enemies start three times in ten, however they are made (0x00338FA4).</summary>
    [Fact]
    public void Between_waves_it_is_three_in_ten()
    {
        var field = new Battlefield(5);
        var rules = Rules(field);
        Assert.InRange(Enumerable.Range(0, 10000).Count(_ => rules.EnemiesBegin(field, wave: true)), 2850, 3150);
        Assert.True(rules.EnemiesBegin(field, Opening.Enemies, true));
        Assert.False(rules.EnemiesBegin(field, Opening.Party, true));
    }

    [Fact]
    public void SeEDecisoNonSiTira()
    {
        var field = Field((7, 7));
        Assert.True(Rules(field).EnemiesBegin(field, Opening.Enemies));
        Assert.False(Rules(field).EnemiesBegin(field, Opening.Party));
        Assert.Equal(1u, field.Random.State);
    }

    /// <summary>The rolls are those seen in the original: with those two seeds, 13 and 8%, then 11 and 14%.</summary>
    [Theory]
    [InlineData(2654435761u, 130, 80)]
    [InlineData(1013904226u, 110, 140)]
    public void ColpitiConLaSpadaPartonoFeriti(uint seed, int first, int second)
    {
        var field = Field((7, 7));
        field.Fighters.RemoveAll(f => f.Enemy);
        field.Join(new[] { new Fighter { Enemy = true, Hp = 1000, MaxHp = 1000 }, new Fighter { Enemy = true, Hp = 1000, MaxHp = 1000 } });
        var rules = Rules(field);
        field.Random.State = seed;
        Assert.False(rules.EnemiesBegin(field, Opening.Ambush));
        Assert.Equal(new[] { -first, -second }, rules.Ambush(field).Hits.Select(h => h.Hp));
        Assert.Equal(new[] { 1000 - first, 1000 - second }, field.Team(true).Select(f => f.Hp));
    }

    [Fact]
    public void UnFiendNonSiFaSorprendere()
    {
        var field = Field((7, 7));
        field.Team(true).First().Race = 39;
        var rules = Rules(field);
        rules.EnemiesBegin(field, Opening.Ambush);
        Assert.False(field.Ambushed);
        Assert.NotEqual(1u, field.Random.State);
        Assert.Empty(rules.Ambush(field).Hits);
    }

    [Theory]
    [InlineData(7, 7, 54)]
    [InlineData(30, 7, 77)]
    [InlineData(7, 18, 60)]
    [InlineData(7, 2, 52)]
    [InlineData(7, 1, 52)] // the half is truncated toward zero
    [InlineData(1, 1, 46)]
    [InlineData(70, 7, 100)]
    public void QuantoEProbabileFuggire(int agility, int luck, int chance)
    {
        var field = Field((agility, luck));
        Assert.Equal(chance, Rules(field).FleeChance(field));
        Assert.Equal((100, 0), (Rules(field, 1).FleeChance(field), Rules(field, 2).FleeChance(field)));
        Assert.Equal(100, new BattleRules(field.Random, Numbers) { Rooted = true }.FleeChance(field)); // flag 24 (0x003BF430)
    }

    [Theory]
    [InlineData(8, 11, 52)]
    [InlineData(60, 60, 71)]
    [InlineData(7, 99, 63)]
    [InlineData(1, 1, 50)]
    public void InSquadraContanoLeMedie(int agility, int luck, int chance)
    {
        var field = Field((agility, luck), (5, 5), (6, 5), (4, 4));
        Assert.Equal(chance, Rules(field).FleeChance(field));
    }

    [Fact]
    public void ChiEATerraEGliOspitiNonContano()
    {
        var field = Field((60, 60), (5, 5), (6, 5), (4, 4));
        field.Fighters[2].Hp = 0;
        field.Join(new[] { new Fighter { Hp = 10, MaxHp = 10, Guest = true, Stats = new[] { 1, 1, 1, 99, 99 } } });
        Assert.Equal(78, Rules(field).FleeChance(field));
    }

    [Fact]
    public void OgniTentativoAggiungeDieci()
    {
        var field = Field((7, 7));
        field.Random.State = SeedFor(99, 54);
        Assert.False(Rules(field).Flee(field));
        Assert.Equal(64, Rules(field).FleeChance(field));
        field.Random.State = SeedFor(99, 63);
        Assert.True(Rules(field).Flee(field));
    }
}
