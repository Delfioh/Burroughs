using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>How the automatic player fights: Press Turn, healing, buffs.</summary>
public class TacticianTests
{
    private const int Sword = 0, Fire = 2, Ice = 3;
    private static readonly Dictionary<int, Skill> Book = new()
    {
        [1] = new(1, "agi", 3, 1, Reach.OneFoe, Fire, 60, 100, 0, 0) { Usable = true },
        [2] = new(2, "bufu", 3, 1, Reach.OneFoe, Ice, 60, 100, 0, 0) { Usable = true },
        [3] = new(3, "maragi", 8, 1, Reach.AllFoes, Fire, 55, 100, 0, 0) { Usable = true },
        [4] = new(4, "dia", 3, 3, Reach.OneAlly, 9, 0, 100, 0, 0) { Usable = true, Heal = 100 },
        [5] = new(5, "tarukaja", 5, 4, Reach.AllAllies, 17, 0, 100, 0, 0) { Usable = true, Boosts = new[] { 1, 0, 0 } },
    };

    private static Fighter One(string name, bool enemy, int hp, int[] skills, params (int Element, int Kind)[] affinities)
    {
        var table = Enumerable.Repeat(new Resistance(0, 100), Resistance.Count).ToArray();
        foreach (var (element, kind) in affinities) table[element] = new(kind, 100);
        return new() { Name = name, Enemy = enemy, Hp = hp, MaxHp = hp, Mp = 50, MaxMp = 50, Skills = skills, Stats = new[] { 10, 10, 10, 10, 10 }, Resistances = table };
    }
    private static Fighter Ours(string name, params int[] skills) => One(name, false, 200, skills);
    private static Fighter Foe(string name, int hp, params (int, int)[] affinities) => One(name, true, hp, Array.Empty<int>(), affinities);

    private static Ploy Play(TurnIcons icons, params Fighter[] all)
    {
        var field = new Battlefield(1);
        field.Join(all);
        var line = all.Where(f => !f.Enemy && f.Standing).ToArray();
        return new Tactician(new BattleRules(field.Random, BattleNumbers.Guess), id => Book.GetValueOrDefault(id)).Choose(line[0], line, icons, field);
    }

    [Fact]
    public void Whoever_knows_the_weak_point_uses_it()
    {
        var move = Play(new(2, 2), Ours("a", 1, 2), Ours("b"), Foe("x", 900), Foe("y", 900, (Ice, 2)));
        Assert.Equal(("bufu", "y"), (move.Skill?.Name, move.Targets.Single().Name));
    }

    /// <summary>Passing costs half an icon: the ally with the weak point still finds two.</summary>
    [Fact]
    public void It_passes_if_the_next_one_knows_the_weak_point()
    {
        var foe = Foe("x", 3000, (Sword, 5), (Fire, 2));
        foe.Resistances[Sword] = new(5, 25);
        Assert.True(Play(new(2, 2), Ours("a"), Ours("b", 1), foe).Passes);
    }

    /// <summary>With a single blinking icon, passing throws it away.</summary>
    [Fact]
    public void It_does_not_pass_when_nobody_has_anything_left() => Assert.False(Play(new(0, 1), Ours("a"), Ours("b", 1), Foe("x", 3000, (Fire, 2))).Passes);

    [Fact]
    public void It_does_not_hit_all_if_one_repels_or_drains()
    {
        foreach (int kind in new[] { 3, 4 })
            Assert.NotEqual("maragi", Play(new(4, 4), Ours("a", 3), Ours("b"), Foe("x", 500, (Fire, 2)), Foe("y", 500, (Fire, kind))).Skill?.Name);
        Assert.Equal("maragi", Play(new(4, 4), Ours("a", 3), Ours("b"), Foe("x", 500, (Fire, 2)), Foe("y", 500, (Fire, 2))).Skill?.Name);
    }

    [Fact]
    public void It_heals_who_is_about_to_fall_but_not_a_scratch()
    {
        var (weak, foe) = (Ours("b"), Foe("x", 300));
        foe.Stats[0] = 60;
        foe.Icons = 2;
        weak.Hp = 15;
        var move = Play(new(2, 2), Ours("a", 4), weak, foe);
        Assert.Equal(("dia", "b"), (move.Skill?.Name, move.Targets.Single().Name));
        weak.Hp = 190;
        Assert.NotEqual("dia", Play(new(2, 2), Ours("a", 4), weak, foe).Skill?.Name);
    }

    [Fact]
    public void It_buffs_against_those_who_last_and_not_against_those_about_to_fall()
    {
        Assert.Equal("tarukaja", Play(new(4, 4), Ours("a", 5), Ours("b"), Ours("c"), Ours("d"), Foe("x", 5000)).Skill?.Name);
        Assert.NotEqual("tarukaja", Play(new(4, 4), Ours("a", 5), Ours("b"), Ours("c"), Ours("d"), Foe("x", 20)).Skill?.Name);
    }

    /// <summary>Thinking makes no random rolls and leaves no traces: the battle afterwards is the same.</summary>
    [Fact]
    public void Deciding_changes_nothing()
    {
        var field = new Battlefield(7);
        var (a, x) = (Ours("a", 1, 2, 3, 4, 5), Foe("x", 900, (Fire, 2)));
        field.Join(new[] { a, x });
        new Tactician(new BattleRules(field.Random, BattleNumbers.Guess), id => Book.GetValueOrDefault(id)).Choose(a, new[] { a }, new(1, 1), field);
        Assert.Equal(new Battlefield(7).Random.UpTo(9999), field.Random.UpTo(9999));
        Assert.Equal((200, 50, 900, 0, 0), (a.Hp, a.Mp, x.Hp, a.Boosts.Sum(), x.Boosts.Sum()));
    }

    /// <summary>What is expected is the average of what happens: a thousand real hits against one forecast.</summary>
    [Fact]
    public void Forecasts_are_the_average_of_real_hits()
    {
        var field = new Battlefield(3);
        var (a, x) = (Ours("a", 1), Foe("x", 100000, (Ice, 2)));
        field.Join(new[] { a, x });
        var rules = new BattleRules(field.Random, BattleNumbers.Guess);
        foreach (var skill in new[] { null, Book[1], Book[2] })
        {
            var see = rules.Foresee(a, skill, false, x);
            double all = 0;
            for (int i = 0; i < 4000; i++)
            {
                (x.Hp, a.Mp, a.Smirking, x.Smirking) = (x.MaxHp, 50, false, false);
                rules.Perform(a, skill, new[] { x }, field);
                all += x.MaxHp - x.Hp;
            }
            Assert.InRange(see.Damage * see.Lands / (all / 4000), 0.95, 1.05);
        }
    }
}
