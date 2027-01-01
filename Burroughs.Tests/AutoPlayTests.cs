using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>The battle that runs by itself, and switching it halfway.</summary>
public class AutoPlayTests
{
    private const int Fire = 2, Ice = 3;
    private static readonly Dictionary<int, Skill> Book = new()
    {
        [1] = new(1, "agi", 5, 1, Reach.OneFoe, Fire, 50, 100, 0, 0),
        [2] = new(2, "bufu", 4, 1, Reach.OneFoe, Ice, 50, 100, 0, 0),
        [3] = new(3, "maragi", 9, 1, Reach.AllFoes, Fire, 50, 100, 0, 0),
        [4] = new(4, "dia", 1, 3, Reach.OneAlly, 9, 0, 100, 0, 0),
    };

    /// <param name="affinities">Pairs of element and type: 1 nullifies, 2 weak, 3 repels, 4 drains.</param>
    private static Fighter Foe(string name, int hp, params (int Element, int Kind)[] affinities)
    {
        var table = Enumerable.Repeat(new Resistance(0, 100), Resistance.Count).ToArray();
        foreach (var (element, kind) in affinities) table[element] = new(kind, 100);
        return new() { Name = name, Enemy = true, Hp = hp, MaxHp = hp, Resistances = table };
    }

    /// <summary>Whoever has Smirk has no weak points (0x00228CAC).</summary>
    [Fact]
    public void Smirk_hides_the_weak_point()
    {
        var foe = Foe("a", 50, (Fire, 2));
        Assert.Equal(1, Play(Demon(1, 2), new[] { foe }).Skill?.Id);
        foe.Smirking = true;
        Assert.Null(Play(Demon(1, 2), new[] { foe }).Skill);
    }

    /// <summary>Skills are looked at from the cheapest, but nothing jumps over a passive in between (0x002196A4).</summary>
    [Fact]
    public void A_passive_in_the_middle_stops_the_cost_count()
    {
        var foes = new[] { Foe("a", 50, (Fire, 2), (Ice, 2)) };
        Assert.Equal(2, Play(Demon(1, 2), foes).Skill?.Id);
        Assert.Equal(1, Play(Demon(1, 450, 2), foes).Skill?.Id);
    }

    /// <summary>Whoever nullifies the ailment that a skill gives stops that skill too, and whoever already has it does not deserve it (0x002287C4, 0x00227B28).</summary>
    [Fact]
    public void Ailment_skills_look_at_ailment_resistances()
    {
        Book[5] = new(5, "dormina", 3, 2, Reach.OneFoe, 17, 0, 100, 5, 60);
        Fighter One(int kind) => Foe("a", 50, (0, 1), (11, kind));
        Assert.Equal(5, Play(Demon(5), new[] { One(0) }).Skill?.Id);
        Assert.Empty(Play(Demon(5), new[] { One(1) }).Targets);
        var asleep = One(0);
        asleep.Ailments = 1 << 5;
        Assert.Empty(Play(Demon(5), new[] { asleep }).Targets);
    }

    /// <summary>In battle the bag is Flynn's; a demon only uses the items of its skill, 471 the remedies and 475 the stones (0x00394FAC).</summary>
    [Fact]
    public void A_demon_uses_only_the_items_of_its_skill()
    {
        Item Of(int trade) => new(1, "", 0, 0, 0, 0, 0, 0, false, true, false, 1, 0) { Trade = trade };
        var medic = new Fighter { Passives = new[] { new Passive(471, 0, 0, 0, 0, -1, 0, 0, 0) { Handles = 1 } } };
        Assert.True(medic.Handles() && medic.Handles(Of(1)) && !medic.Handles(Of(5)) && !medic.Handles(Of(0)));
        Assert.False(Demon(1).Handles());
        Assert.True(new Fighter { Hero = true }.Handles(Of(0)));
    }

    private static Fighter Demon(params int[] skills) => new() { Name = "Imp", Hp = 50, MaxHp = 50, Mp = 20, MaxMp = 20, Skills = skills };
    private static AutoMove Play(Fighter who, IEnumerable<Fighter> foes, AutoMode mode = AutoMode.Pinpoint, Func<Fighter, bool>? knows = null) =>
        AutoPlay.Choose(mode, who, foes, id => Book.GetValueOrDefault(id), knows ?? (_ => true));

    [Fact]
    public void Without_the_App_a_normal_attack_on_whoever_has_least_HP()
    {
        var foes = new[] { Foe("a", 30, (Fire, 2)), Foe("b", 10), Foe("c", 20) };
        var move = Play(Demon(1), foes, AutoMode.Plain);
        Assert.Equal((null, "b"), (move.Skill, move.Targets.Single().Name));
    }

    [Fact]
    public void With_targeting_it_looks_for_the_weak_point_and_spends_as_little_as_possible()
    {
        var foes = new[] { Foe("a", 30, (Fire, 2), (Ice, 2)), Foe("b", 10) };
        var move = Play(Demon(1, 2), foes);
        Assert.Equal(("bufu", "a"), (move.Skill?.Name, move.Targets.Single().Name));
        var poor = Demon(1, 2);
        poor.Mp = 3; // it cannot afford anything: normal attack
        Assert.Equal((null, "b"), (Play(poor, foes).Skill, Play(poor, foes).Targets.Single().Name));
    }

    [Fact]
    public void One_hit_for_everyone_only_if_nobody_stops_it()
    {
        var weak = Foe("a", 30, (Fire, 2));
        Assert.Equal(2, Play(Demon(3), new[] { weak, Foe("b", 10) }).Targets.Count);
        Assert.Null(Play(Demon(3), new[] { weak, Foe("b", 10, (Fire, 3)) }).Skill);
    }

    [Fact]
    public void Whoever_is_unknown_cannot_be_looked_at()
    {
        var move = Play(Demon(1), new[] { Foe("a", 30, (Fire, 2)) }, knows: _ => false);
        Assert.Equal((null, 1), (move.Skill, move.Targets.Count));
    }

    [Fact]
    public void If_nothing_works_it_passes()
    {
        Assert.Empty(Play(Demon(4), new[] { Foe("a", 30, (0, 1)) }).Targets);
        Assert.Equal("agi", Play(Demon(1), new[] { Foe("a", 30, (0, 1)) }).Skill?.Name); // the normal attack is nullified, fire is not
    }

    [Fact]
    public void Whoever_comes_in_takes_the_turn_of_whoever_leaves()
    {
        var field = new Battlefield(1);
        var (hero, old, fresh) = (new Fighter { Name = "Flynn", Hero = true, Hp = 10, MaxHp = 10, Stats = new[] { 5, 5, 5, 99, 5 } }, Demon(), Demon());
        old.Boosts[0] = 2;
        field.Join(new[] { hero, old, Foe("a", 30) });
        var rounds = new Rounds(field.Random);
        rounds.Begin(field.Side(false));
        Assert.Equal(hero, rounds.Current(field.Side(false)));
        field.Relieve(old, fresh);
        rounds.Relieve(old, fresh);
        rounds.Done(hero, field);
        Assert.Equal(fresh, rounds.Current(field.Side(false)));
        Assert.Equal(0, old.Boosts[0]);
        Assert.Equal(new[] { hero, fresh }, field.Side(false));
    }

    [Fact]
    public void Whoever_is_fused_leaves_the_field_and_the_turn_order()
    {
        var field = new Battlefield(1);
        var (hero, gone, stays) = (new Fighter { Name = "Flynn", Hero = true, Hp = 10, MaxHp = 10, Stats = new[] { 1, 1, 1, 99, 1 } }, Demon(), Demon());
        field.Join(new[] { hero, gone, stays, Foe("a", 30) });
        var rounds = new Rounds(field.Random);
        rounds.Begin(field.Side(false));
        rounds.Current(field.Side(false));
        field.Relieve(gone, null);
        rounds.Relieve(gone, null);
        rounds.Done(hero, field);
        Assert.Equal(stays, rounds.Current(field.Side(false)));
        Assert.Equal(new[] { hero, stays }, field.Side(false));
    }

    [Fact]
    public void In_an_empty_place_one_waits_for_the_next_round()
    {
        var field = new Battlefield(1);
        var (hero, fresh) = (new Fighter { Name = "Flynn", Hero = true, Hp = 10, MaxHp = 10 }, Demon());
        field.Join(new[] { hero, Foe("a", 30) });
        var rounds = new Rounds(field.Random);
        rounds.Begin(field.Side(false));
        rounds.Current(field.Side(false));
        field.Relieve(null, fresh);
        rounds.Relieve(null, fresh);
        Assert.Equal(hero, rounds.Current(field.Side(false)));
        rounds.Done(hero, field);
        Assert.Contains(fresh, field.Side(false));
    }
}
