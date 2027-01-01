using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Made-up numbers: the real ones are in the player's own dump.</summary>
public class MaturingTests
{
    private static readonly Func<int, bool> No = _ => false, Yes = _ => true;

    private static Fighter Demon(int mutates = 0, int gives = 0, int evolves = 0, int at = 0, int level = 5, int[]? skills = null, params (int, int)[] lessons)
    {
        var f = Fighter.From(new Demon(7, 1, level, 40, 20, 5, 10, new[] { 5, 5, 5, 5, 5 }, new int[8], Enumerable.Repeat(new Resistance(0, 100), Resistance.Count).ToArray())
            { Lessons = lessons, Mutates = mutates, Gives = gives, Gift = 3, Evolves = evolves, EvolvesAt = at }, "Imp");
        f.Skills = skills ?? new[] { 1 };
        return f;
    }

    private static Maturing Rules(int[] odds, params Heirloom[] worth) => new(new GrowEvents(new Dictionary<int, int[]> { [5] = odds, [1] = odds },
        new Dictionary<int, int[]> { [3] = Enumerable.Range(100, 24).ToArray() }), worth.ToDictionary(h => h.Skill));

    private static Heirloom Old(int skill, int rank = 5) => new(skill, 0, rank, true, Mutable: true);
    private static Heirloom New(int skill, int rank) => new(skill, 0, rank, true, Mutation: true);
    private static readonly int[] Same = { 0, 0, 100, 0, 0 };

    [Fact]
    public void ChiNonSaleNonHaPresagi()
    {
        Assert.Equal(Omens.None, Rules(Same, Old(1)).Read(Demon(100, 100), 5, Array.Empty<int>(), 0, No, No, new GameRandom(1)));
        Assert.True(Rules(Same, Old(1)).Read(Demon(100, 100), 4, Array.Empty<int>(), 0, No, No, new GameRandom(1)) is { Mutates: true, Gives: true });
    }

    [Fact]
    public void MutaSoloSeHaUnAbilitaCheLoPermette() =>
        Assert.False(Rules(Same, New(1, 5)).Read(Demon(100), 4, Array.Empty<int>(), 0, No, No, new GameRandom(1)).Mutates);

    [Fact]
    public void LAffettoELeAppAlzanoLeProbabilita()
    {
        int Hits(int fondness, Func<int, bool> bought) => Enumerable.Range(0, 400).Count(i =>
            Rules(Same, Old(1)).Read(Demon(10, 10), 4, Array.Empty<int>(), fondness, bought, No, new GameRandom((uint)i * 7919 + 1)) is { Gives: true });
        Assert.InRange(Hits(0, No), 15, 75);
        Assert.InRange(Hits(8000, No), 80, 160); // 8000 / 400 are twenty more
        Assert.InRange(Hits(0, Yes), 160, 240);
    }

    [Theory]
    [InlineData(2, Change.None)]
    [InlineData(3, Change.Near)]
    [InlineData(5, Change.Ready)]
    public void AvvisaDueLivelliPrimaDiTrasformarsi(int level, Change expected)
    {
        var f = Demon(evolves: 9, at: 5, level: level);
        Assert.Equal(expected, Maturing.Turns(f, No));
        Assert.Equal(Change.None, Maturing.Turns(f, d => d == 9)); // there is already one
    }

    [Fact]
    public void InsegnaQuandoNonHaPiuNienteDaImparare()
    {
        bool Whispers(int level, int[] knew, bool before = false)
        {
            var f = Demon(level: level, lessons: new[] { (4, 28), (6, 29) });
            f.Whispered = before;
            return Rules(Same).Read(f, level - 1, knew, 0, No, No, new GameRandom(1)).Whispers;
        }
        Assert.False(Whispers(5, new[] { 1, 28 }));
        Assert.True(Whispers(6, new[] { 1, 28 }));
        Assert.False(Whispers(6, new[] { 1, 28 }, before: true));
        Assert.True(Whispers(4, new[] { 1, 29 })); // it already knows 29, and 28 arrives now
    }

    [Fact]
    public void LaMutazioneTieneIlValoreEEscludeCioCheSaOImparera()
    {
        var rules = Rules(Same, Old(1), New(2, 5), New(3, 5), New(4, 6), New(5, 5), New(6, 5), New(7, 5));
        var f = Demon(lessons: new[] { (9, 3) });
        f.Skills = new[] { 1, 2 };
        var got = Enumerable.Range(1, 200).Select(i => rules.Mutation(f, No, new GameRandom((uint)i * 7919))).ToArray();
        Assert.All(got, g => Assert.Equal(0, g.Slot));
        // 5, 6 and 7 remain: the zero of the die finds nothing and the last one never comes out
        Assert.Equal(new[] { 0, 5, 6 }, got.Select(g => g.Skill).Distinct().Order());
    }

    [Fact]
    public void ConLAppLaMutazioneValeUnoDiPiu()
    {
        var rules = Rules(new[] { 0, 0, 0, 100, 0 }, Old(1), New(10, 6), New(11, 6), New(20, 7), New(21, 7));
        int[] All(Func<int, bool> bought) => Enumerable.Range(1, 60).Select(i => rules.Mutation(Demon(), bought, new GameRandom((uint)i * 7919)).Skill).Where(s => s != 0).Distinct().ToArray();
        Assert.Equal(new[] { 10 }, All(No));
        Assert.Equal(new[] { 20 }, All(Yes));
    }

    [Fact]
    public void IDoniRariSonoRari()
    {
        var got = Enumerable.Range(1, 1400).Select(i => Rules(Same).Present(Demon(), No, new GameRandom((uint)i * 7919))).ToArray();
        Assert.All(got, g => Assert.InRange(g, 100, 123));
        Assert.InRange(got.Count(g => g >= 112), 50, 160);
    }

    // ---- Flynn's skills

    private static readonly Skill Agi = new(3, "agi", 10, 1, Reach.OneFoe, 2, 50, 100, 0, 0) { Whispers = true, Steps = new[] { (Upgrade.Power, 8), (Upgrade.Mp, 3), (Upgrade.Power, 4) } };

    private static Fighter Flynn(params int[] skills) => Fighter.Novice("Flynn", 5, (50, 20), new[] { 7, 7, 7, 7, 7 }, skills);

    [Fact]
    public void RisentireUnAbilitaLaMigliora()
    {
        var f = Flynn(3);
        Assert.Equal((4, 1), (Agi.Highest, f.RankOf(3)));
        Assert.Equal((0, 10), (f.Bonus(Agi, Upgrade.Power), f.CostOf(Agi)));
        Assert.True(f.Hear(3, Agi.Highest));
        Assert.Equal((8, 10), (f.Bonus(Agi, Upgrade.Power), f.CostOf(Agi)));
        Assert.True(f.Hear(3, Agi.Highest) && f.Hear(3, Agi.Highest));
        Assert.Equal((12, 7), (f.Bonus(Agi, Upgrade.Power), f.CostOf(Agi)));
        Assert.False(f.Hear(3, Agi.Highest));
    }

    [Fact]
    public void ChiPrendeIlPostoDiUnAltraRicominciaDaUno()
    {
        var f = Flynn(3, 4, 5, 6);
        f.Hear(3, 4);
        Assert.False(f.Hear(9, 4)); // four slots, all taken
        Assert.True(f.Hear(9, 4, 0));
        Assert.Equal(new[] { 9, 4, 5, 6 }, f.Skills);
        Assert.True(f.Hear(3, 4, 1));
        Assert.Equal(1, f.RankOf(3));
    }

    [Fact]
    public void ILivelliDelleAbilitaSiSalvano()
    {
        var f = Flynn(3);
        f.Hear(3, 4);
        var back = Fighter.From(f.Record(), null, _ => null, new Dictionary<int, Passive>());
        Assert.Equal(2, back.RankOf(3));
        Assert.Equal(1, Fighter.From(f.Record() with { Ranks = null }, null, _ => null, new Dictionary<int, Passive>()).RankOf(3)); // older saves
    }

    [Fact]
    public void UnDemoneNonHaLivelli() => Assert.Equal(0, Demon(skills: new[] { 3 }).Bonus(Agi, Upgrade.Power));

    /// <summary>0x0033BB94: from the best grade down, never what it knows or will learn by itself; without empty slots, nothing.</summary>
    [Fact]
    public void A_new_recruit_may_learn_something_as_good_as_its_best()
    {
        var sheet = new Demon(7, 1, 5, 40, 20, 5, 10, new[] { 5, 5, 5, 5, 5 }, new[] { 1, 2, 0, 0, 0, 0, 0, 0 }, Enumerable.Repeat(new Resistance(0, 100), Resistance.Count).ToArray()) { Lessons = new[] { (9, 22) } };
        int Learn(Fighter f, params Heirloom[] worth) => Rules(Same, worth).Lesson(f, new GameRandom(5));
        Fighter One(params int[] skills) { var f = Fighter.From(sheet, "Imp"); f.Skills = skills; return f; }
        var who = One(1, 2, 0, 0, 0, 0, 0, 0);
        Assert.Equal(20, Learn(who, Old(1, 2), Old(2, 4), New(20, 4), New(21, 2), New(22, 4)));
        Assert.Equal(new[] { 1, 2, 20, 0 }, who.Skills.Take(4));
        Assert.Equal(21, Learn(One(1, 2), Old(1, 2), Old(2, 4), New(21, 2), New(22, 4), Old(23, 4)));
        Assert.Equal(0, Learn(One(1, 2, 3, 4, 5, 6, 7, 8), Old(2, 4), New(20, 4)));
        Assert.Equal(0, Learn(One(1, 2), Old(2, 4), New(22, 4)));
    }
}
