using System;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class RoundsTests
{
    private static Fighter One(bool enemy = false, int speed = 8) => new() { Enemy = enemy, Hp = 500, MaxHp = 500, Stats = new[] { 8, 8, 8, speed, 0 } };
    private static Passive Knows(int element = 0, int effect = 0, int endure = 0, int protects = 0, int pierces = -1) => new(1, element, effect, endure, protects, pierces, 0, 0, 0);
    private static readonly Skill Fire = new(1, "fuoco", 5, 1, Reach.OneFoe, 2, 80, 120, 0, 0);

    /// <summary>With a gap of 7 points no roll changes the order; with 2 sometimes it does. The protagonist has 5 more.</summary>
    [Fact]
    public void Ordine()
    {
        Fighter slow = One(speed: 1), fast = One(speed: 8), hero = One(speed: 10);
        hero.Hero = true;
        var orders = Enumerable.Range(1, 200).Select(s => new Rounds(new GameRandom((uint)s)).Order(new[] { slow, fast, hero })).ToArray();
        Assert.All(orders, o => Assert.Equal(new[] { hero, fast, slow }, o));
        Fighter a = One(speed: 8), b = One(speed: 10);
        Assert.Equal(2, Enumerable.Range(1, 200).Select(s => new Rounds(new GameRandom((uint)s * 7919)).Order(new[] { a, b })[0]).Distinct().Count());
    }

    [Fact]
    public void FinitoIlGiroSiRicomincia()
    {
        var field = new Battlefield(3);
        Fighter a = One(), b = One();
        field.Fighters.AddRange(new[] { a, b, One(true) });
        var rounds = new Rounds(field.Random);
        rounds.Begin(field.Side(false));
        var first = rounds.Current(field.Side(false))!;
        rounds.Done(first, field);
        var second = rounds.Current(field.Side(false))!;
        Assert.NotSame(first, second);
        second.Hp = 0;
        Assert.Same(first, rounds.Current(field.Side(false)));
    }

    [Theory]
    [InlineData(Ailment.Sleep, 0, 0, 30)]
    [InlineData(Ailment.Panic, 100, 0, 50)]
    [InlineData(Ailment.Bind, 0, 2, 60)]
    [InlineData(Ailment.Sleep, 900, 1, 100)] // Luck stops at 80, the turns do not
    public void Guarire(Ailment what, int luck, int turns, float chance)
    {
        var f = One();
        (f.Stats[4], f.Since[(int)what]) = (luck, turns);
        Assert.Equal(chance, Rounds.RecoveryOf(f, what), 3);
    }

    [Theory]
    [InlineData(80, 10, 10)]
    [InlineData(800, 100, 100)]
    [InlineData(808, 100, 115)]
    public void Veleno(int most, int least, int top)
    {
        for (uint seed = 1; seed < 60; seed++)
        {
            var field = new Battlefield(seed);
            var who = One();
            (who.Hp, who.MaxHp, who.Ailments) = (most, most, 1 << (int)Ailment.Poison);
            field.Fighters.AddRange(new[] { who, One(true) });
            var rounds = new Rounds(field.Random);
            rounds.Begin(field.Side(false));
            Assert.InRange(rounds.Done(who, field), least, top);
        }
    }

    [Fact]
    public void ChiDormePerdeIlTurno()
    {
        int lost = 0;
        for (uint seed = 1; seed <= 1000; seed++)
        {
            var f = One();
            f.Ailments = 1 << (int)Ailment.Sleep;
            var will = new Rounds(new GameRandom(seed * 7919)).Wakes(f);
            Assert.Equal(f.Has((int)Ailment.Sleep) ? Will.Loses : Will.Acts, will);
            if (will == Will.Loses) lost++;
        }
        Assert.InRange(lost, 650, 750);
    }

    [Theory]
    [InlineData(0, Outcome.Normal)]
    [InlineData(1, Outcome.Normal)]
    [InlineData(2, Outcome.Blocked)]
    [InlineData(3, Outcome.Reflected)]
    [InlineData(4, Outcome.Absorbed)]
    public void Passive(int effect, Outcome outcome)
    {
        Hit[] Strike(int pierces) => Enumerable.Range(1, 80).Select(s =>
        {
            Fighter who = One(), target = One(true);
            (who.Passives, target.Passives) = (new[] { Knows(pierces: pierces) }, new[] { Knows(2, effect) });
            return new BattleRules(new GameRandom((uint)s * 7919), BattleNumbers.Guess).Perform(who, Fire, new[] { target }).Hits[0];
        }).Where(h => h.Outcome != Outcome.Missed).ToArray();
        var hits = Strike(-1);
        Assert.NotEmpty(hits);
        Assert.All(hits, h => Assert.Equal(outcome, h.Outcome));
        // whoever pierces gets through anyway, but not against someone who repels
        var pierced = Strike(2);
        Assert.All(pierced, h => Assert.Equal(effect == 3 ? Outcome.Reflected : Outcome.Normal, h.Outcome));
        // half of the base 38; the roll from 0 to 15 is added afterwards and is not halved
        if (effect == 1) Assert.InRange(hits.Average(h => (double)h.Hp) - pierced.Average(h => (double)h.Hp), 17, 21);
    }

    [Fact]
    public void EndureUnaVolta()
    {
        var target = One(true);
        target.Passives = new[] { Knows(endure: 1), Knows(endure: 2) };
        var rules = new BattleRules(new GameRandom(1), BattleNumbers.Guess);
        int Strike() { target.Hp = 1; Hit h; do h = rules.Perform(One(), Fire, new[] { target }).Hits[0]; while (h.Outcome == Outcome.Missed); return target.Hp; }
        Assert.Equal((500, 1, 0), (Strike(), Strike(), Strike()));
    }

    [Fact]
    public void EndureSiDividePerSpecie()
    {
        var field = new Battlefield(1);
        Fighter[] three = { One(true), One(true), One(true) };
        three[2].Demon = 7;
        foreach (var f in three) f.Passives = new[] { Knows(endure: 1) };
        field.Join(three);
        int Fell(Fighter f)
        {
            f.Hp = 1;
            f.Resistances = Enumerable.Repeat(new Resistance(0, 100), 20).ToArray();
            for (int i = 0; i < 50; i++) if (new BattleRules(field.Random, BattleNumbers.Guess).Perform(One(), Fire, new[] { f }).Hits[0].Outcome != Outcome.Missed) break;
            return f.Hp;
        }
        Assert.Equal((1, 0, 1), (Fell(three[0]), Fell(three[1]), Fell(three[2])));
    }

    private static readonly Skill Punch = new(2, "pugno", 0, 0, Reach.OneFoe, 0, 80, 120, 0, 0);
    private static Passive Counters(int own, int ally = 0) => Knows() with { Counter = own, AllyCounter = ally, CounterPower = 120 };

    private static ActionResult Attack(Skill? skill, Fighter target, params Fighter[] others)
    {
        for (uint seed = 7919; ; seed += 7919)
        {
            var field = new Battlefield(seed);
            var who = One();
            field.Join(new[] { who, target }.Concat(others));
            var result = new BattleRules(field.Random, BattleNumbers.Guess).Perform(who, skill, new[] { target }, field);
            if (result.Hits[0].Outcome != Outcome.Missed) return result;
            Assert.Empty(result.Replies);
        }
    }

    [Fact]
    public void SiRispondeSoloAiColpiFisici()
    {
        Fighter Target() { var f = One(true); f.Passives = new[] { Counters(100) }; return f; }
        Assert.Single(Attack(null, Target()).Replies);
        Assert.Single(Attack(Punch, Target()).Replies);
        Assert.Empty(Attack(Fire, Target()).Replies);
        var asleep = Target();
        asleep.Ailments = 1 << (int)Ailment.Sleep;
        Assert.Empty(Attack(Punch, asleep).Replies);
        var saved = Target();
        (saved.Hp, saved.Passives) = (1, new[] { Counters(100), Knows(endure: 1) });
        Assert.Single(Attack(Punch, saved).Replies);
        Assert.Equal(1, saved.Hp);
        var fallen = Target();
        fallen.Hp = 1;
        Assert.Empty(Attack(Punch, fallen).Replies);
    }

    /// <summary>First whoever is hit books, then the allies; they answer in reverse order.</summary>
    [Fact]
    public void RispondePrimaIlCompagno()
    {
        Fighter target = One(true), friend = One(true);
        target.Passives = friend.Passives = new[] { Counters(100, 100) };
        Assert.Equal(new[] { friend, target }, Attack(Punch, target, friend).Replies.Select(r => r.Who));
    }

    [Theory]
    [InlineData(0, Outcome.Normal)]
    [InlineData(3, Outcome.Blocked)]
    [InlineData(4, Outcome.Blocked)]
    public void LaRisposta(int effect, Outcome outcome)
    {
        for (uint seed = 7919; seed < 7919 * 60; seed += 7919)
        {
            Fighter who = One(true), against = One();
            against.Passives = new[] { Knows(0, effect), Counters(100) };
            var result = new BattleRules(new GameRandom(seed), BattleNumbers.Guess).Answer(new Reply(who, Counters(100)), against)!;
            Assert.Empty(result.Replies);
            Assert.Equal(500, who.Hp);
            if (result.Outcome is Outcome.Missed or Outcome.Critical) continue;
            Assert.Equal(outcome, result.Outcome);
            Assert.Equal(outcome == Outcome.Normal, against.Hp < 500);
        }
        var gone = One();
        gone.Hp = 0;
        Assert.Null(new BattleRules(new GameRandom(1), BattleNumbers.Guess).Answer(new Reply(One(true), Counters(100)), gone));
    }

    /// <summary>0x003D30CC: whoever is distracted loses the turn, as many times as the negotiation says.</summary>
    [Fact]
    public void A_distracted_foe_loses_that_many_turns()
    {
        var f = new Fighter { Name = "x", Enemy = true, Hp = 10, MaxHp = 10, Stats = new[] { 5, 5, 5, 5, 5 }, Distracted = 2 };
        var rounds = new Rounds(new GameRandom(1));
        Assert.Equal(new[] { Will.Loses, Will.Loses, Will.Acts }, new[] { rounds.Wakes(f), rounds.Wakes(f), rounds.Wakes(f) });
    }
}
