using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>The queue of targets: who is hit first, who is skipped, and what is shown over someone being healed.</summary>
public class QueueTests
{
    private static Fighter One(int hp, bool enemy = false, int ailments = 0) =>
        new() { Hp = hp, MaxHp = 500, Mp = 20, MaxMp = 20, Ailments = ailments, Enemy = enemy, Stats = new[] { 20, 20, 20, 20, 20 }, Strike = new Strike(0, 1, 1, 100, 60, 50) };

    private static (Battlefield Field, BattleRules Rules) With(params Fighter[] all)
    {
        var field = new Battlefield(77);
        field.Join(all);
        return (field, new BattleRules(field.Random, BattleNumbers.Guess));
    }

    [Fact]
    public void A_cure_skips_who_does_not_need_it_and_a_boost_does_not()
    {
        Fighter hurt = One(100), well = One(500), other = One(300);
        well.Boosts[0] = 3;
        var (field, rules) = With(hurt, well, other);
        var all = new[] { hurt, well, other };
        Assert.Equal(new[] { hurt, other }, rules.Line(hurt, null, new Skill(1, "", 0, 3, Reach.AllAllies, 0, 0, 100, 0, 0) { Heal = 60 }, all, field).Select(q => q.On));
        Assert.Equal(all, rules.Line(hurt, null, new Skill(1, "", 0, 4, Reach.AllAllies, 0, 0, 100, 0, 0) { Boosts = new[] { 1, 0, 0 } }, all, field).Select(q => q.On));
    }

    [Fact]
    public void Everyone_waits_for_the_place_and_for_the_blows_already_taken()
    {
        Fighter a = One(100), b = One(100), c = One(100);
        var line = new[] { a, b, c }.Select(f => new Queued(f, false)).ToArray();
        Hit On(Fighter f, bool back = false) => new(f, f, Outcome.Normal, -1) { Back = back };
        Assert.Equal(new[] { 0, 1, 2 }, BattleRules.Places(line, new[] { On(a), On(b), On(c) }, false));
        Assert.Equal(new[] { 0, 1, 0, 1, 2 }, BattleRules.Places(line, new[] { On(a), On(a), On(c, true), On(b), On(b) }, false));
        Assert.Equal(new[] { 0, 1, 2 }, BattleRules.Places(line, new[] { On(c), On(a), On(c) }, true)); // random: one after another
    }

    [Fact]
    public void Blows_at_random_are_known_before_they_land()
    {
        for (uint seed = 1; seed < 40; seed++)
        {
            Fighter who = One(500), a = One(60, true), b = One(400, true), c = One(400, true);
            var (field, rules) = With(who, a, b, c);
            field.Random.State = seed;
            var skill = new Skill(1, "", 0, 0, Reach.RandomFoes, 0, 60, 90, 0, 0) { MinHits = 3, MaxHits = 6 };
            var foes = new[] { a, b, c };
            var line = rules.Line(who, null, skill, foes, field);
            Assert.Equal((seed, 500, 60, 400, 400), (field.Random.State, who.Hp, a.Hp, b.Hp, c.Hp)); // trying costs nothing
            Assert.Equal(rules.Perform(who, skill, foes, field).Hits.Where(h => !h.Back).Select(h => h.Target), line.Select(q => q.On));
        }
    }

    [Fact]
    public void A_cure_writes_all_it_is_worth_if_any_of_it_is_needed()
    {
        const int Poison = 1 << (int)Ailment.Poison;
        var full = One(500);
        full.Mp = 3;
        Assert.Equal((500, 20), Told(full, 500, 20, 0)); // Soma on someone with full HP
        Assert.Equal((70, 0), Told(One(500, ailments: Poison), 70, 0, Poison));
        Assert.Equal((0, 0), Told(One(500), 70, 0, Poison)); // they do not need it: no number

        static (int, int) Told(Fighter on, int hp, int mp, int cures)
        {
            var (_, rules) = With(on);
            var hit = rules.Use(on, new Item(1, "", 0, hp, mp, 0, 0, cures, false, true, false, 1, 0), null, new[] { on }).Hits.Single();
            return (hit.Hp, hit.Mp);
        }
    }
}
