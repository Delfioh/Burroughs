using System;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class RulesTests
{
    private static readonly Skill Fire = new(1, "fuoco", 5, 1, Reach.OneFoe, 2, 80, 120, 0, 0);

    private static Fighter One(bool enemy = false) => new() { Name = enemy ? "nemico" : "noi", Enemy = enemy, Hp = 5000, MaxHp = 5000, Mp = 50, MaxMp = 50, Stats = new[] { 8, 8, 8, 8, 8 } };

    private static BattleRules Rules(uint seed = 1) => new(new GameRandom(seed), BattleNumbers.Guess);

    [Theory]
    // whole and total before, outcome, whole and total after
    [InlineData(4, 4, Outcome.Normal, 3, 3)]
    [InlineData(3, 4, Outcome.Normal, 3, 3)] // the blinking one first
    [InlineData(4, 4, Outcome.Weak, 3, 4)]
    [InlineData(3, 4, Outcome.Critical, 2, 4)] // another weak point makes another one blink
    [InlineData(0, 2, Outcome.Weak, 0, 1)]
    [InlineData(4, 4, Outcome.Passed, 3, 4)]
    [InlineData(3, 4, Outcome.Passed, 3, 3)]
    [InlineData(4, 4, Outcome.Missed, 2, 2)]
    [InlineData(3, 4, Outcome.Blocked, 2, 2)]
    [InlineData(1, 4, Outcome.Blocked, 1, 2)]
    [InlineData(1, 1, Outcome.Missed, 0, 0)]
    [InlineData(4, 4, Outcome.Reflected, 0, 0)]
    [InlineData(4, 4, Outcome.Nothing, 3, 3)]
    public void Icone(int whole, int total, Outcome outcome, int wholeAfter, int totalAfter) =>
        Assert.Equal(new TurnIcons(wholeAfter, totalAfter), new TurnIcons(whole, total).After(outcome));

    /// <summary>After 126, missing and being nullified cost three icons (0x0026C234); the rest as before.</summary>
    [Theory]
    [InlineData(4, 4, Outcome.Missed, 1, 1)]
    [InlineData(2, 4, Outcome.Blocked, 1, 1)]
    [InlineData(0, 4, Outcome.Missed, 0, 1)]
    [InlineData(2, 2, Outcome.Missed, 0, 0)]
    [InlineData(4, 4, Outcome.Normal, 3, 3)]
    [InlineData(4, 4, Outcome.Weak, 3, 4)]
    public void IconePiuCare(int whole, int total, Outcome outcome, int wholeAfter, int totalAfter) =>
        Assert.Equal(new TurnIcons(wholeAfter, totalAfter), new TurnIcons(whole, total).After(outcome, true));

    /// <summary>126 tells the battle so, another skill does not.</summary>
    [Fact]
    public void Azzardo()
    {
        var (field, who) = (new Battlefield(1), new Fighter { Hp = 10, MaxHp = 10 });
        var skill = new Skill(1, "prova", 0, 5, Reach.OneAlly, 17, 0, 100, 0, 0);
        new BattleRules(field.Random, BattleNumbers.Guess).Perform(who, skill, new[] { who }, field);
        Assert.False(field.Dearer);
        new BattleRules(field.Random, BattleNumbers.Guess).Perform(who, skill with { Gambles = true }, new[] { who }, field);
        Assert.True(field.Dearer);
    }

    /// <summary>An action that hits nobody, like standing still or passing, ends the Smirk too (0x003CB060); where Smirks are neither gained nor lost it stays.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnyActionEndsTheSmirk(bool rooted)
    {
        var who = One();
        who.Smirking = true;
        who.Ailments |= 1 << (int)Ailment.Third;
        new BattleRules(new Battlefield(1).Random, BattleNumbers.Guess) { Rooted = rooted }.Acted(who);
        Assert.Equal(rooted, who.Smirking);
        Assert.True(who.Has((int)Ailment.Third));
    }

    /// <summary>Four Smirks together give back half of HP and MP, one point to whoever has ailment 3, and only once as long as there are still four (0x003CBDA4, 0x003CA558; measured).</summary>
    [Fact]
    public void QuattroSmirkRidannoMetaDiTutto()
    {
        var party = Enumerable.Range(0, 4).Select(_ => One()).ToArray();
        foreach (var f in party) (f.Hp, f.MaxHp, f.Mp, f.MaxMp, f.Smirking) = (10, 75, 0, 25, true);
        party[3].Ailments |= 1 << (int)Ailment.Third;
        party[2].Smirking = false;
        bool done = false;
        Assert.Empty(BattleRules.Compose(party, ref done));
        party[2].Smirking = true;
        Assert.Equal(new[] { (37, 12), (37, 12), (37, 12), (1, 1) }, BattleRules.Compose(party, ref done).Select(h => (h.Hp, h.Mp)));
        Assert.Empty(BattleRules.Compose(party, ref done));
        party[0].Smirking = false;
        Assert.Empty(BattleRules.Compose(party, ref done));
        party[0].Smirking = true;
        Assert.Equal(4, BattleRules.Compose(party, ref done).Count);
    }

    /// <summary>Instant death is announced only if it is not Light or Dark (0x003CE1B0), and if the damage had not already brought the target down.</summary>
    [Theory]
    [InlineData(1, 5000, true)]
    [InlineData(6, 5000, false)]
    [InlineData(1, 1, false)]
    public void LaMorteSulColpoSiAnnuncia(int element, int hp, bool said)
    {
        var target = One(true);
        target.Hp = hp;
        var result = Rules().Perform(One(), Fire with { Element = element, Accuracy = 255, Ailment = 1, AilmentChance = 255 }, new[] { target });
        Assert.False(target.Standing);
        Assert.Equal(said, result.Hits.Any(h => h.Slain));
    }

    /// <summary>In panic certain skills do nothing, but the MP are spent (0x00228448).</summary>
    [Fact]
    public void NelPanicoCerteAbilitaVannoSprecate()
    {
        Assert.False(Fire.Vain);
        Assert.True((Fire with { Kind = 7 }).Vain && (Fire with { Aim = 8 }).Vain && (Fire with { Ailment = 4 }).Vain);
        var who = One();
        var result = BattleRules.Waste(who, Fire, new[] { One(true) });
        Assert.Equal((45, Outcome.Nothing), (who.Mp, result.Outcome));
    }

    [Fact]
    public void IconeDellaSquadra()
    {
        var boss = One(true);
        boss.Icons = 3;
        var down = One(true);
        down.Hp = 0;
        Assert.Equal(new TurnIcons(4, 4), BattleRules.IconsOf(new[] { boss, One(true), down }));
    }

    /// <summary>(80 + 8 × 4.5) / 3 = 38, plus a number from 0 to 15; what an enemy does is worth 80%.</summary>
    [Theory]
    [InlineData(false, 38)]
    [InlineData(true, 30)]
    public void DannoDiUnaMagia(bool enemy, int least)
    {
        int low = int.MaxValue, high = 0;
        for (uint seed = 1; seed < 400; seed++)
        {
            var hit = Rules(seed).Perform(One(enemy), Fire, new[] { One(!enemy) }).Hits.Single();
            if (hit.Outcome == Outcome.Missed) continue;
            (low, high) = (Math.Min(low, -hit.Hp), Math.Max(high, -hit.Hp));
        }
        Assert.Equal((least, least + 15), (low, high));
    }

    [Fact]
    public void ResistenzeEDebolezze()
    {
        ActionResult Against(int kind, int percent, out Fighter who, out Fighter target)
        {
            (who, target) = (One(), One(true));
            target.Hp = 1000;
            target.Resistances[2] = new Resistance(kind, percent);
            for (uint seed = 1; ; seed++)
            {
                (who.Hp, target.Hp) = (5000, 1000);
                var r = Rules(seed).Perform(who, Fire, new[] { target });
                if (r.Outcome != Outcome.Missed) return r;
            }
        }
        Assert.Equal(Outcome.Blocked, Against(1, 100, out _, out var t).Outcome);
        Assert.Equal(1000, t.Hp);
        Assert.Equal(Outcome.Weak, Against(2, 125, out _, out t).Outcome);
        Assert.InRange(1000 - t.Hp, 60, 60 + 15); // 38.67 × 1.25 × 1.25
        Assert.Equal(Outcome.Reflected, Against(3, 100, out var w, out t).Outcome);
        Assert.Equal((1000, true), (t.Hp, w.Hp < 5000));
        Assert.Equal(Outcome.Absorbed, Against(4, 100, out _, out t).Outcome);
        Assert.True(t.Hp > 1000);
        Assert.Equal(Outcome.Normal, Against(5, 50, out _, out t).Outcome);
        Assert.InRange(1000 - t.Hp, 9, 9 + 15); // the 50 of the table is still halved
    }

    /// <summary>
    /// The game halves the percentage of one who resists in integers (0x002462A0): 25 becomes 12, not 12.5. Measured by running
    /// it: with 25 in the table 0x003BDCD8 receives 0.12. Here (3 × 1000 + 36) / 3 = 1012, which makes 121 and not 126.
    /// </summary>
    [Fact]
    public void ChiResisteDimezzaInInteri()
    {
        var strong = Fire with { Power = 3000 };
        int low = int.MaxValue;
        for (uint seed = 1; seed < 400; seed++)
        {
            var target = One(true);
            target.Resistances[2] = new Resistance(5, 25);
            var hit = Rules(seed).Perform(One(), strong, new[] { target }).Hits.Single();
            if (hit.Outcome != Outcome.Missed) low = Math.Min(low, -hit.Hp);
        }
        Assert.Equal(121, low);
    }

    /// <summary>Reflected hits: they always reach whoever threw them, even if that one nullifies (0x003CD00C; 37 HP measured in the game). Only Light and Dark fizzle.</summary>
    [Theory]
    [InlineData(2, true)]
    [InlineData(6, false)]
    public void IlRiflessoArriva(int element, bool hurts)
    {
        for (uint seed = 1; seed < 50; seed++)
        {
            Fighter who = One(), target = One(true);
            target.Resistances[element] = new Resistance(3, 100);
            who.Resistances[element] = new Resistance(1, 100);
            var hit = Rules(seed).Perform(who, Fire with { Element = element }, new[] { target }).Hits.Single();
            Assert.Equal((who, Outcome.Reflected, hurts, 5000), (hit.On, hit.Outcome, who.Hp < 5000, target.Hp));
        }
    }

    /// <summary>A single roll to hit and one for the critical count for the whole multi-hit, and only the first hit is critical.</summary>
    [Fact]
    public void Raffica()
    {
        var burst = new Skill(2, "raffica", 0, 0, Reach.OneFoe, 0, 3000, 100, 0, 0) { MinHits = 3, MaxHits = 3, Critical = 60 };
        bool missed = false, critical = false;
        for (uint seed = 1; seed < 200; seed++)
        {
            var hits = Rules(seed).Perform(One(), burst, new[] { One(true) }).Hits;
            if (hits[0].Outcome == Outcome.Missed) { Assert.Single(hits); missed = true; continue; }
            Assert.Equal(3, hits.Count);
            if (hits[0].Outcome != Outcome.Critical) continue;
            critical = true;
            Assert.InRange(-hits[0].Hp, 509, 509 + 15); // (3000 + 54) / 3 / 3 × 1.5
            Assert.All(hits.Skip(1), h => Assert.InRange(-h.Hp, 339, 339 + 15));
        }
        Assert.True(missed && critical);
    }

    [Fact]
    public void BersagliACaso()
    {
        var rain = Fire with { Reach = Reach.RandomFoes, MinHits = 4, MaxHits = 4 };
        var foes = new[] { One(true), One(true), One(true) };
        var all = Enumerable.Range(1, 60).SelectMany(s => Rules((uint)s).Perform(One(), rain, foes).Hits.Select(h => (s, h.Target))).ToArray();
        Assert.All(all.GroupBy(x => x.s), g => Assert.Equal(4, g.Count()));
        Assert.Equal(3, all.Select(x => x.Target).Distinct().Count());
    }

    /// <summary>90% base; never below half nor above double; then the resistance of slot 11, poison (0x003BD508).</summary>
    [Theory]
    [InlineData(0, 100, 0, 83, 97)]
    [InlineData(5, 50, 0, 17, 30)]
    [InlineData(0, 100, -500, 38, 53)]
    [InlineData(1, 100, 0, 0, 0)]
    public void Veleno(int kind, int percent, int luck, int least, int most)
    {
        var poison = new Skill(61, "poizm", 0, 2, Reach.OneFoe, 11, 0, 100, 5, 90);
        int done = 0;
        for (uint seed = 1; seed <= 1000; seed++)
        {
            Fighter who = One(), target = One(true);
            who.Stats[4] += luck;
            target.Resistances[11] = new Resistance(kind, percent);
            var r = Rules(seed * 7919).Perform(who, poison, new[] { target });
            if (target.Has((int)Ailment.Poison)) done++;
            Assert.Equal(target.Has((int)Ailment.Poison) ? Outcome.Normal : kind == 1 ? Outcome.Blocked : Outcome.Nothing, r.Outcome);
            Assert.Equal(5000, target.Hp);
        }
        Assert.InRange(done / 10, least, most);
    }

    [Fact]
    public void Smirk()
    {
        var who = One();
        var target = One(true);
        var rules = Rules();
        Assert.InRange(rules.Chance(who, Fire, target), 97.9f, 98);
        target.Smirking = true;
        Assert.Equal(15, rules.Chance(who, Fire, target));
        (who.Smirking, target.Smirking) = (true, false);
        Assert.Equal(100, rules.Chance(who, Fire, target));
        int damage = -rules.Perform(who, Fire, new[] { target }).Hits[0].Hp;
        Assert.InRange(damage, 61, 61 + 15); // × 1.6
        Assert.False(who.Smirking); // it counts only once

        // a weak point gives one about three times in ten
        int smirks = 0;
        for (uint seed = 1; seed <= 1000; seed++)
        {
            var (a, b) = (One(), One(true));
            b.Resistances[2] = new Resistance(2, 125);
            Rules(seed * 7919).Perform(a, Fire, new[] { b });
            if (a.Smirking) smirks++;
        }
        Assert.InRange(smirks, 230, 370);
    }

    [Fact]
    public void CureEPotenziamenti()
    {
        var who = One();
        var hurt = One();
        hurt.Hp = 4960;
        var cure = new Skill(81, "dia", 5, 3, Reach.OneAlly, 10, 0, 120, 0, 0) { Heal = 70 };
        Assert.Equal(70, Rules().Perform(who, cure, new[] { hurt }).Hits[0].Hp); // how much it is worth, not how much was missing
        Assert.Equal((5000, 45), (hurt.Hp, who.Mp));
        var again = Rules().Perform(who, cure, new[] { hurt });
        Assert.Equal((Outcome.Nothing, 0), (again.Outcome, again.Hits[0].Hp)); // whoever is full has no number
        var stronger = new Skill(101, "tkaja", 15, 4, Reach.AllAllies, 11, 0, 120, 0, 0) { Boosts = new[] { 1, 0, 0 } };
        for (int i = 0; i < 4; i++) Rules().Perform(who, stronger, new[] { who });
        Assert.Equal(3, who.Boosts[0]);
    }

    [Fact]
    public void NumeriNelProgramma()
    {
        var code = new byte[0x33A000];
        void Put(int address, params float[] values) { for (int i = 0; i < values.Length; i++) BitConverter.TryWriteBytes(code.AsSpan(address - 0x100000 + i * 4), values[i]); }
        Assert.Null(BattleNumbers.Read(code));
        Put(0x439A94, 0.4f, 0.6f, 0.8f, 1, 1.1f, 1.2f, 1.6f);
        Put(0x439AB0, 0.7f, 0.8f, 0.9f, 1, 1.1f, 1.2f, 1.3f);
        Put(0x439AE8, 1.5f, 1.1f, 0.5f, 0.9f, 1, 1.3f, 0.7f, 0.6f, 1);
        var n = BattleNumbers.Read(code)!;
        Assert.Equal(new Difficulty(1.5f, 1.1f, 0.5f, 0.9f, 1.3f, 0.7f, 0.6f), n.Difficulties.Single());
        using var text = new StringWriter();
        n.Save(text);
        var again = BattleNumbers.Load(new StringReader(text.ToString()));
        Assert.Equal((1.6f, 0.7f, false), (again.Power[6], again.Agility[0], again.Estimated));
        Assert.Equal(n.Difficulties, again.Difficulties);
    }

    [Fact]
    public void SchedaDelNemico()
    {
        var row = new byte[168];
        void Put(int at, int value) => BitConverter.TryWriteBytes(row.AsSpan(at), (ushort)value);
        row[2] = 12; Put(4, 300); Put(8, 90);
        for (int i = 0; i < 5; i++) Put(0x0C + i * 2, 20 + i);
        row[0x18] = 3 | 4 << 3; row[0x19] = 1; row[0x1A] = 90; Put(0x1E, 130); Put(0x20, 58); Put(0x22, 2);
        for (int i = 0; i < 8; i++) Put(0x24 + i * 2, 100);
        Put(0x28, 2 << 10 | 125);
        var e = EnemySheet.Read(7, row);
        Assert.True(e.Plausible);
        Assert.Equal((12, 300, 90, 2, new Strike(1, 3, 4, 90, 130, 58)), (e.Level, e.Hp, e.Mp, e.Icons, e.Strike));
        Assert.Equal(new Resistance(2, 125), e.Resistances[2]);
        Assert.Equal(new[] { 20, 21, 22, 23, 24 }, e.Stats);
    }

    [Fact]
    public void The_menu_announces_reflection_before_anything_else()
    {
        var foe = One(enemy: true);
        foe.Resistances = foe.Resistances.ToArray();
        foe.Resistances[2] = new Resistance(2, 125);
        Assert.Equal((2, false), BattleRules.Facing(foe, 2, 1, One()));
        foe.Makarakarn = true;
        Assert.Equal((3, false), BattleRules.Facing(foe, 2, 1, One()));
        Assert.Equal((0, false), BattleRules.Facing(foe, 0, 0, One()));
        Assert.Equal((0, false), BattleRules.Facing(foe, 17, 2, One()));
    }

    [Theory]
    [InlineData(-5, 2, 0)]
    [InlineData(-5, -2, -2)]
    [InlineData(-6, 2, 2)]
    [InlineData(-6, -2, 0)]
    [InlineData(-7, -3, 0)]
    [InlineData(-9, 1, -3)]
    [InlineData(-1, -3, -3)]
    [InlineData(2, 2, 3)]
    public void Some_boosts_are_codes_not_steps(int code, int now, int then) => Assert.Equal(then, Skill.Shifted(now, code));

    [Fact]
    public void A_cure_nobody_needs_is_grey()
    {
        Fighter me = One(), friend = One(), foe = One(enemy: true);
        bool Idle(Skill s) => BattleRules.Idle(s, me, new[] { me, friend }, new[] { foe });
        var dia = new Skill(81, "dia", 3, 3, Reach.OneAlly, 17, 0, 100, 0, 0) { Heal = 70 };
        Assert.True(Idle(dia));
        friend.Hp--;
        Assert.False(Idle(dia));
        friend.Hp = 0;
        Assert.True(Idle(dia)); // a fallen one is not healed
        Assert.False(Idle(dia with { Cures = Cure.Death }));
        var recarm = new Skill(93, "recam", 20, 3, Reach.OneAlly, 9, 0, 100, 0, 0) { Aim = 7, HealPercent = 50, Cures = 1 << 1 };
        Assert.False(Idle(recarm)); // there is one down
        var call = new Skill(125, "syraibu", 0, 7, Reach.OneAlly, 9, 0, 100, 0, 0) { Aim = 7, Heal = 4000 };
        Assert.True(call.Summons && call.Beyond && !recarm.Summons && recarm.Beyond);
        Assert.False(Idle(call)); // having one demon is enough
        bool Alone(bool hero, int stock) => BattleRules.Idle(call, new Fighter { Hero = hero, Hp = 1, MaxHp = 1 }, new[] { me }, new[] { foe }, new Odds(true, false, 0, stock));
        Assert.Equal((true, false, true, false), (Alone(true, 0), Alone(true, 1), Alone(false, 1), Alone(false, 2))); // even if they are all in the stock; a demon needs another one
        var dekaja = new Skill(105, "dekaja", 5, 4, Reach.AllFoes, 17, 0, 100, 0, 0) { Aim = 1, Boosts = new[] { -5, -5, -5 } };
        foe.Boosts[0] = -2;
        Assert.True(Idle(dekaja));
        foe.Boosts[1] = 1;
        Assert.False(Idle(dekaja));
        var charge = new Skill(121, "charge", 5, 4, Reach.OneAlly, 17, 0, 100, 0, 0) { Aim = 4, Grants = Ward.Charge };
        Assert.False(Idle(charge));
        me.Charged = true;
        Assert.True(Idle(charge));
        Assert.False(Idle(charge with { Opaque = true }));
        Assert.False(Idle(new Skill(1, "agi", 3, 1, Reach.OneFoe, 2, 100, 100, 0, 0)));
    }

    private static BattleRules Still(int side = 1) => new(new GameRandom(3), BattleNumbers.Guess) { Steady = true, Side = _ => side };

    /// <summary>A third of the damage, at most 100, goes back to whoever hit (0x003BE214, 0x003CEBA8).</summary>
    [Fact]
    public void Prosciuga()
    {
        (Fighter Who, Fighter Foe, ActionResult Told) Cast(Skill skill, int ailments = 0, int foeMp = 50)
        {
            var (who, foe) = (One(), One(true));
            (who.Hp, who.Mp, who.Ailments, foe.Mp) = (1000, 20, ailments, foeMp);
            return (who, foe, Still().Perform(who, skill, new[] { foe }));
        }
        int plain = 5000 - Cast(Fire).Foe.Hp;
        var life = Cast(Fire with { DrainHp = 100 });
        Assert.Equal((5000 - plain / 3, 50), (life.Foe.Hp, life.Foe.Mp));
        Assert.Equal((1000 + plain / 3, 15), (life.Who.Hp, life.Who.Mp));
        Assert.True(life.Told.Hits[^1] is { Back: true } back && back.Hp == plain / 3 && back.On == life.Who);
        Assert.Equal(1000 + plain / 3 / 2, Cast(Fire with { DrainHp = 50 }).Who.Hp);
        Assert.Equal((4900, 1100), Cast(Fire with { DrainHp = 100, Power = 3000 }) is var big ? (big.Foe.Hp, big.Who.Hp) : default);

        var spirit = Cast(Fire with { DrainMp = 100 });
        Assert.Equal((5000, 50 - plain / 3, 1000, 15 + plain / 3), (spirit.Foe.Hp, spirit.Foe.Mp, spirit.Who.Hp, spirit.Who.Mp));
        Assert.Equal((0, 20), Cast(Fire with { DrainMp = 100 }, foeMp: 5) is var few ? (few.Foe.Mp, few.Who.Mp) : default); // never more than one has
        Assert.Single(Cast(Fire with { DrainMp = 100 }, foeMp: 0).Told.Hits); // nothing comes back
        Assert.Equal((1001, 16), Cast(Fire with { DrainHp = 100, DrainMp = 100 }, 1 << (int)Ailment.Third) is var marked ? (marked.Who.Hp, marked.Who.Mp) : default);
        Assert.Equal((5000, 26), Cast(Fire with { HalvesMp = true }, foeMp: 51) is var ray ? (ray.Foe.Hp, ray.Foe.Mp) : default);
    }

    /// <summary>Macca Beam leaves 80%, Wastrel Beam half, and neither of them does damage (0x003BCE40).</summary>
    [Fact]
    public void Ruba()
    {
        var foe = One(true);
        Still().Perform(One(), Fire with { Robs = 80 }, new[] { foe });
        Assert.Equal((5000, 50), (foe.Hp, foe.Mp));
        Assert.Equal((200, 500, 0, 0), (BattleRules.Robbed(1000, 80), BattleRules.Robbed(1000, 50), BattleRules.Robbed(1, 80), BattleRules.Robbed(1000, 0)));
    }

    /// <summary>A skill does 333 for every element the target stops: resisting or being weak does not count (0x003BDFE8).</summary>
    [Theory]
    [InlineData(0, new[] { 2, 5 })]
    [InlineData(333, new[] { 1, 5 })]
    [InlineData(666, new[] { 1, 3 })]
    [InlineData(999, new[] { 1, 3, 4, 1 })]
    public void ContaLeDifese(int expected, int[] kinds)
    {
        var foe = One(true);
        for (int i = 0; i < kinds.Length; i++) foe.Resistances[i + 3] = new Resistance(kinds[i], 100);
        Still().Perform(One(), Fire with { FixedDamage = 333, CountsGuards = true }, new[] { foe });
        Assert.Equal(expected, 5000 - foe.Hp);
    }

    /// <summary>117: magic times 1.25, for the current turn and the two after it (0x003BFF78, 0x001FCEDC, 0x0022A9BC).</summary>
    [Fact]
    public void CresceLaMagia()
    {
        var (who, foe) = (One(), One(true));
        var swell = new Skill(117, "", 0, 4, Reach.OneAlly, 0, 0, 100, 0, 0) { Swells = true };
        int plain = Still().Perform(who, Fire, new[] { foe }).Hits[0].Hp;
        Assert.True(BattleRules.Helps(swell, who));
        Still().Perform(who, swell, new[] { who });
        Assert.False(BattleRules.Helps(swell, who));
        Assert.Equal(BattleNotices.Swells, BattleNotices.Turn(who, Will.Acts, false, (0, 0)));
        Assert.InRange(Still().Perform(who, Fire, new[] { foe }).Hits[0].Hp, plain * 1.25f - 2, plain * 1.25f + 2);
        var rounds = new Rounds(new GameRandom(1));
        for (int left = 2; left >= 0; left--) { rounds.Begin(new[] { who }); Assert.Equal(left, who.Swollen); }
        Assert.Equal(plain, Still().Perform(who, Fire, new[] { foe }).Hits[0].Hp);
    }

    /// <summary>The ailments of those who hit nobody (0x003CCD84): 117 sends its user into panic, 139 makes them smirk.</summary>
    [Fact]
    public void ChiNonColpisceDaStati()
    {
        var who = One();
        var skill = new Skill(139, "", 0, 4, Reach.OneAlly, 0, 0, 100, (int)Ailment.Smirk, 255);
        Assert.Contains(who, Still().Perform(who, skill, new[] { who }).Smirks);
        Assert.True(who.Smirking);
        Still().Perform(who, skill with { Id = 117, Ailment = (int)Ailment.Panic, Swells = true }, new[] { who });
        Assert.True(who.Has((int)Ailment.Panic));
        Assert.False(who.Smirking);
        Assert.Equal(3, who.Swollen);
    }

    /// <summary>138: maximum HP at 130%, only once, and at the end of the battle the earlier ones come back (0x003C0154, 0x003C1224).</summary>
    [Fact]
    public void AllargaIPv()
    {
        var who = One();
        int most = who.MaxHp, now = who.Hp;
        var skill = new Skill(138, "", 0, 4, Reach.OneAlly, 0, 0, 100, 0, 0) { Stretches = 130 };
        Assert.True(BattleRules.Helps(skill, who));
        Assert.Equal(Outcome.Normal, Still().Perform(who, skill, new[] { who }).Hits[0].Outcome);
        Assert.Equal((most * 130 / 100, now), (who.MaxHp, who.Hp));
        Assert.False(BattleRules.Helps(skill, who));
        Assert.Equal(Outcome.Nothing, Still().Perform(who, skill, new[] { who }).Hits[0].Outcome);
        who.Hp = who.MaxHp;
        who.Leave();
        Assert.Equal((most, most), (who.MaxHp, who.Hp));
    }

    /// <summary>The bosses' wall (272-275): everything bounces back until its element arrives (0x002464F0, 0x003CDE74).</summary>
    [Fact]
    public void MuroDeiBoss()
    {
        var (who, foe) = (One(), One(true));
        Still().Perform(foe, new Skill(272, "", 0, 4, Reach.OneAlly, 0, 0, 100, 0, 0) { Walls = 3 }, new[] { foe });
        Assert.Equal(3, foe.Wall);
        var ice = Still().Perform(who, Fire with { Element = 3 }, new[] { foe }).Hits[0];
        Assert.Equal((Outcome.Reflected, who, BattleNotices.Repelled), (ice.Outcome, ice.On, ice.Wall));
        Assert.Equal(3, foe.Wall);
        var fire = Still().Perform(who, Fire with { Critical = 0 }, new[] { foe }).Hits[0];
        Assert.Equal((foe, BattleNotices.Broken), (fire.On, fire.Wall));
        Assert.Equal(0, foe.Wall);
        Assert.Equal(foe, Still().Perform(who, Fire with { Element = 3 }, new[] { foe }).Hits[0].On);
    }

    /// <summary>It is said only of one who resists: whoever nullifies or drains has 100 in the table, and for the game nothing has been reduced (0x003BD4B4).</summary>
    [Theory]
    [InlineData(0, 100, false)]
    [InlineData(1, 100, false)]
    [InlineData(2, 125, false)]
    [InlineData(3, 100, false)]
    [InlineData(4, 100, false)]
    [InlineData(5, 50, true)]
    public void Perfora(int kind, int percent, bool told)
    {
        var (who, foe) = (One(), One(true));
        foe.Resistances[2] = new Resistance(kind, percent);
        Assert.DoesNotContain(Still().Perform(who, Fire, new[] { foe }).Hits, h => h.Pierced);
        who.Passives = new[] { new Passive(1, 0, 0, 0, 0, 2, 0, 0, 0) };
        Assert.Equal(told, Still().Perform(who, Fire, new[] { foe }).Hits.Any(h => h.Pierced));
    }

    /// <summary>137, 127 and 321 do not look at who receives them; 139 requires no ailments (0x0023D99C, 0x0033FE88, 0x0023DA08, 0x0023D9F4).</summary>
    [Fact]
    public void QuandoServonoLeRare()
    {
        var me = One();
        bool Idle(Skill s, Odds odds) => BattleRules.Idle(s, me, new[] { me }, new[] { One(true) }, odds);
        var plain = new Skill(1, "", 5, 4, Reach.AllAllies, 0, 0, 120, 0, 0) { Aim = 3 };
        Assert.Equal((false, true), (Idle(plain with { Escapes = true }, new(true, false, 9)), Idle(plain with { Escapes = true }, new(false, true, 1))));
        Assert.Equal((false, true), (Idle(plain with { Recalls = true }, new(false, true, 9)), Idle(plain with { Recalls = true }, new(true, false, 1))));
        Assert.Equal((false, true), (Idle(plain with { Icons = 3 }, new(true, true, 7)), Idle(plain with { Icons = 3 }, new(true, true, 8))));
        Assert.False(Idle(plain with { Beams = true }, default));
        me.Ailments = 1 << (int)Ailment.Poison;
        Assert.True(Idle(plain with { Beams = true }, default));
    }

    /// <summary>Sophia's Sword weighs 30% more on whoever is of Law, and on nobody else (0x003BF020).</summary>
    [Fact]
    public void A_sword_can_weigh_on_a_single_alignment()
    {
        static int Cut(int law, int side)
        {
            var on = new Fighter { Enemy = true, Hp = 9999, MaxHp = 9999, Stats = new[] { 5, 5, 5, 5, 5 } };
            var who = new Fighter { Hero = true, Hp = 9, MaxHp = 9, Stats = new[] { 90, 20, 20, 20, 20 }, Strike = new Strike(0, 1, 1, 200, 100, 400) { Tilts = new[] { law, 0, 0 } } };
            new BattleRules(new GameRandom(3), BattleNumbers.Guess) { Steady = true, Side = _ => side }.Perform(who, null, new[] { on });
            return 9999 - on.Hp;
        }
        Assert.InRange(Cut(130, 0) / (double)Cut(0, 0), 1.28, 1.32);
        Assert.Equal(Cut(0, 2), Cut(130, 2));
    }

    /// <summary>Blood Ritual leaves its user one point; Recarmdra revives the allies and kills its user, who does not benefit from it (0x003D5410, 0x003D54AC).</summary>
    [Fact]
    public void Some_skills_are_paid_with_HP()
    {
        static Fighter One(int hp) => new() { Hp = hp, MaxHp = 300, Mp = 50, MaxMp = 50, Stats = new[] { 20, 20, 20, 20, 20 } };
        var rules = new BattleRules(new GameRandom(3), BattleNumbers.Guess);
        var (who, friend) = (One(200), One(0));
        var result = rules.Perform(who, new Skill(123, "", 1, 4, Reach.OneAlly, 0, 0, 100, 0, 0) { Exhausts = true, Boosts = new[] { 1, 1, 1 } }, new[] { who });
        Assert.Equal((1, -199), (who.Hp, result.Paid!.Hp));
        Assert.All(who.Boosts, b => Assert.Equal(1, b));
        who = One(200);
        result = rules.Perform(who, new Skill(95, "", 1, 3, Reach.AllAllies, 0, 0, 100, 0, 0) { Dies = true, Heal = 999, Cures = Cure.Death }, new[] { who, friend });
        Assert.Equal((0, 300, -200), (who.Hp, friend.Hp, result.Paid!.Hp));
        Assert.DoesNotContain(result.Hits, h => h.On == who);
    }

    /// <summary>Death's Door: one with an ailment can be left at one point, the others lose one (0x00228F44, 0x003BE40C).</summary>
    [Theory]
    [InlineData(100, true, 1)]
    [InlineData(0, true, 4999)]
    [InlineData(100, false, 4999)]
    public void AlleSoglieDellaMorte(int doomed, bool sick, int left)
    {
        var foe = One(true);
        (foe.Hp, foe.MaxHp, foe.Doomed, foe.Ailments) = (5000, 5000, doomed, sick ? 1 << (int)Ailment.Sick : 0);
        Still().Perform(One(), new Skill(77, "", 0, 8, Reach.AllFoes, 17, 1, 100, 0, 0) { Dooms = (int)Ailment.Sick }, new[] { foe });
        Assert.Equal(left, foe.Hp);
    }

    /// <summary>A hit that kills without being Light or Dark also rolls against the Death's Door percentage: whoever has zero never dies (0x003BDB68).</summary>
    [Theory]
    [InlineData(100, 0, true)]
    [InlineData(0, 0, false)]
    [InlineData(0, 7, true)]
    public void LaMorteSulColpo(int doomed, int element, bool dies)
    {
        var foe = One(true);
        (foe.Hp, foe.MaxHp, foe.Doomed) = (5000, 5000, doomed);
        int fell = Enumerable.Range(1, 60).Count(seed =>
        {
            (foe.Hp, foe.Ailments) = (5000, 0);
            new BattleRules(new GameRandom((uint)seed), BattleNumbers.Guess).Perform(One(), new Skill(9, "", 0, 0, Reach.OneFoe, element, 10, 200, 1, 90), new[] { foe });
            return !foe.Standing;
        });
        Assert.Equal(dies, fell > 0);
    }

    /// <summary>Training 2: ailment 5 never takes hold, on anybody (EventEncountData +8 and +0xA).</summary>
    [Fact]
    public void LoStatoCheNonPrendeMai()
    {
        var row = new byte[96];
        (row[8], row[9], row[10], row[20]) = (5, 3, 0x9C, 1);
        Assert.Equal((5, -100), Formation.ReadEvent(261, row).Tilt);
    }

    /// <summary>Flynn with an ailment always falls for it (0x00337B00), as in the original: six times out of six.</summary>
    [Fact]
    public void FlynnAlleSoglieDellaMorte() => Assert.Equal(100, Fighter.Novice("Flynn", 1, (50, 20), new int[5], Array.Empty<int>()).Doomed);

    /// <summary>266 sends an unhurt demon back; with Flynn it does nothing (0x003D4214).</summary>
    [Theory]
    [InlineData(false, Outcome.Normal)]
    [InlineData(true, Outcome.Missed)]
    public void RimandaInRiserva(bool hero, Outcome outcome)
    {
        var foe = One();
        foe.Hero = hero;
        int hp = foe.Hp;
        var told = Still().Perform(One(true), new Skill(266, "", 0, 1, Reach.RandomFoes, 17, 100, 100, 0, 0) { Banishes = true }, new[] { foe });
        Assert.Equal((outcome, !hero, hp), (told.Outcome, told.Hits.Single().Sent, foe.Hp));
    }

    /// <summary>318 brings its user to the maximum, whatever happens to the target (0x003D5350).</summary>
    [Fact]
    public void AlMassimoLeProprie()
    {
        var (who, foe) = (One(), One(true));
        who.Boosts[1] = -2;
        Still().Perform(who, new Skill(318, "", 0, 4, Reach.OneFoe, 0, 0, 120, 0, 0) { Aim = 0, Peaks = true, Boosts = new[] { -9, -9, -9 } }, new[] { foe });
        Assert.Equal(new[] { 3, 3, 3, -3, -3, -3 }, who.Boosts.Concat(foe.Boosts));
    }

    /// <summary>The extra icons blink, and in all there are nine at most (0x0026C2F4).</summary>
    [Theory]
    [InlineData(2, 3, 2, 6)]
    [InlineData(1, 7, 1, 9)]
    public void IconeInPiu(int whole, int total, int wholeThen, int totalThen) => Assert.Equal(new TurnIcons(wholeThen, totalThen), new TurnIcons(whole, total).Plus(3));

    /// <summary>With 127 the three strongest standing ones come in (0x003D0F48, order 0x0032B580).</summary>
    [Fact]
    public void RichiamaIPiuForti()
    {
        Fighter F(string name, int level, int race, int hp = 9) => new() { Name = name, Level = level, Race = race, Hp = hp, MaxHp = 9 };
        var lost = F("smarrito", 90, 1);
        lost.Ailments = 1 << (int)Ailment.Lost;
        var squad = new[] { new Fighter { Hero = true, Level = 99, Hp = 9, MaxHp = 9 }, F("a", 5, 8), F("b", 20, 7), F("c", 20, 3), F("caduto", 80, 1, 0), lost, F("d", 9, 1) };
        Assert.Equal(new[] { "c", "b", "d" }, BattleRules.Strongest(squad, 3).Select(f => f.Name));
    }

    /// <summary>Whoever arrives in the middle of a turn already acts in it, behind whoever is acting, in the place that Agility gives (0x0033B3E0).</summary>
    [Fact]
    public void IRinforziEntranoInFila()
    {
        Fighter F(int speed) => new() { Enemy = true, Hp = 9, MaxHp = 9, Stats = new[] { 5, 5, 5, speed, 5 } };
        var field = new Battlefield(7);
        Fighter fast = F(90), slow = F(20), fresh = F(50);
        field.Join(new[] { slow, fast });
        var rounds = new Rounds(field.Random);
        rounds.Begin(field.Side(true));
        Assert.Same(fast, rounds.Current(field.Side(true)));
        field.Join(new[] { fresh });
        rounds.Joins(fresh);
        Assert.Same(fast, rounds.Current(field.Side(true)));
        rounds.Done(fast, field);
        Assert.Same(fresh, rounds.Current(field.Side(true)));
        rounds.Done(fresh, field);
        Assert.Same(slow, rounds.Current(field.Side(true)));
    }

    /// <summary>The seats change together: whoever moves from one to another is not doubled, and the queue follows the seat.</summary>
    [Fact]
    public void ISeatiCambianoInsieme()
    {
        Fighter F(string name) => new() { Name = name, Hp = 9, MaxHp = 9, Stats = new[] { 5, 5, 5, 5, 5 }, Charged = true };
        var field = new Battlefield(7);
        Fighter a = F("a"), b = F("b"), c = F("c");
        field.Join(new[] { a, b });
        field.Relieve(new Fighter?[] { a, b, null }, new Fighter?[] { b, c, a });
        Assert.Equal(new[] { b, c, a }, field.Fighters);
        Assert.False(b.Charged || a.Charged);
    }

    /// <summary>Nullified, drained or repelled, nothing comes back to a draining attacker (0x003CD118, 0x003CD164).</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    public void ProsciugaInvano(int kind)
    {
        var (who, foe) = (One(), One(true));
        (who.Hp, who.Mp, foe.Hp, foe.Mp) = (1000, 40, 1000, 10);
        foe.Resistances[2] = new Resistance(kind, 100);
        var told = Still().Perform(who, Fire with { DrainHp = 100, DrainMp = 100 }, new[] { foe });
        Assert.DoesNotContain(told.Hits, h => h.Back);
        Assert.Equal((kind == 3, kind == 4), (who.Hp < 1000 && who.Mp < 35, foe.Hp > 1000 && foe.Mp > 10));
    }

    /// <summary>Judgement and the like weigh half as much again on a single nature (+0x40; 0x003BED18).</summary>
    [Fact]
    public void PesaSullIndole()
    {
        int Against(int side) { var foe = One(true); Still(side).Perform(One(), Fire with { Tilts = new[] { 0, 0, 150 } }, new[] { foe }); return 5000 - foe.Hp; }
        Assert.Equal(Against(0), Against(1));
        Assert.InRange(Against(2), Against(1) * 3 / 2, Against(1) * 3 / 2 + 1);
        Assert.Equal((0, 1, 2), (BattleRules.SideFrom(4), BattleRules.SideFrom(1), BattleRules.SideFrom(5)));
        Assert.Equal((0, 1, 1, 2), (BattleRules.SideOf(9), BattleRules.SideOf(8), BattleRules.SideOf(-8), BattleRules.SideOf(-9)));
    }
}
