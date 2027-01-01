using System;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Fusions, with six made-up demons: two parents, one child, a strong one, one that asks for a flag and a beaten demon, one that is never born.</summary>
public class FusionTests
{
    private const int Mother = 1, Father = 2, Child = 3, Strong = 4, Hidden = 5, Barred = 6, Wild = 7, Flag = 90, Gift = 100;
    private const int Fire = 10, Ice = 11, Own = 12, Secret = 13, Third = 14;

    private static byte[] U16(byte[] row, int at, int value) { BitConverter.GetBytes((ushort)value).CopyTo(row, at); return row; }
    private static byte[] U32(byte[] row, int at, uint value) { BitConverter.GetBytes(value).CopyTo(row, at); return row; }
    private static byte[] Join(params byte[][] rows) => rows.SelectMany(r => r).ToArray();

    private static byte[] Demon(int level, int race = 1, params int[] skills)
    {
        var row = new byte[Formats.Demon.MinRow];
        (row[2], row[3], row[6]) = ((byte)race, (byte)level, 1);
        U16(U16(row, 0x14, 40), 0x16, 20);
        for (int i = 0; i < 5; i++) U16(row, 0x1A + i * 2, 5);
        for (int i = 0; i < skills.Length; i++) U16(row, 0x3C + i * 2, skills[i]);
        return row;
    }

    private static byte[] Heir(int skill, int rank, bool passes) => new byte[] { (byte)skill, 0, 1, (byte)(rank | (passes ? 0x20 : 0)) };

    private static TbcrFile Demons()
    {
        var rows = new[] { new byte[Formats.Demon.MinRow], Demon(2, skills: Fire), Demon(2, skills: Ice), Demon(3, skills: new[] { Own, Secret }), Demon(50), U16(U16(Demon(4), 0x36, Flag), 0x34, Wild << 1 | 1), U32(Demon(3), 0x2C, 0x200000), Demon(3, skills: Secret) };
        return TbcrFile.Parse(Fake.Tbcr((Formats.Demon.MinRow, Join(rows)), (168, Join(rows.Select(_ => U32(new byte[168], 0x70, Gift)).ToArray()))));
    }

    /// <summary>0x003C8B18: with one parent down one time in 32, with both one in 21.</summary>
    [Theory]
    [InlineData(0, 64)]
    [InlineData(1, 32)]
    [InlineData(2, 21)]
    public void Fallen_parents_make_a_mishap_likelier(int fallen, int odds)
    {
        var (rules, dice, twin) = (Rules(), new GameRandom(7), new GameRandom(7));
        for (int i = 0; i < 2000; i++) Assert.Equal(twin.UpTo(odds - 1) == 1, rules.Slips(Mother, Father, dice, fallen));
    }

    /// <summary>0x003A8CC0 who is in Analyze, 0x0022CB88 in what order: with the enemy values, and the reversed direction reverses the ties too.</summary>
    [Fact]
    public void Analyze_lists_the_known_foes_with_their_own_numbers()
    {
        var rows = Enumerable.Range(0, 6).Select(i => { var r = new byte[168]; r[0x16] = (byte)(i == Strong ? 0 : 1); r[2] = (byte)(10 + i); U16(U16(r, 4, 500 - 10 * i), 8, 7 * i); return r; }).ToArray();
        var demons = Demons();
        var game = New();
        game.Roster = PlaythroughTests.Tables(TbcrFile.Parse(Fake.Tbcr((Formats.Demon.MinRow, Join(Enumerable.Range(0, demons.Tables[0].RowCount).Select(i => demons.Tables[0].Row(i).ToArray()).ToArray())), (168, Join(rows)))));
        Assert.Empty(game.Analyzed());
        game.Beaten.UnionWith(new[] { Father, Mother, Child, Strong });
        int[] By(int key) { game.Sorts[Playthrough.StudySlot] = key; return game.Analyzed().Select(f => f.Demon).ToArray(); }
        int[] race = By((int)SortKey.Race);
        Assert.Equal(new[] { Father, Mother, Child }.OrderBy(d => d), race.OrderBy(d => d)); // whoever is not in the list is not there
        Assert.Equal((500 - 10 * Child, 7 * Child, 10 + Child), game.Analyzed().Where(f => f.Demon == Child).Select(f => (f.MaxHp, f.MaxMp, f.Level)).Single());
        Assert.Equal(race.OrderByDescending(d => d), By((int)SortKey.Hp));
        Assert.Equal(race.OrderBy(d => d), By((int)SortKey.Hp | 0x80));
        Assert.Equal(race.OrderBy(d => d), By((int)SortKey.Mp));
        Assert.Equal(Child, By((int)SortKey.Level)[0]); // from the strongest
        Assert.Equal(race.Reverse(), By((int)SortKey.Price | 0x80)); // a sort criterion of the shops becomes the race, the direction stays
        Assert.Equal((int)SortKey.Race | 0x80, game.Sorts[Playthrough.StudySlot]);
    }

    private static byte[] Pairs(params (int A, int B, int Child)[] all)
    {
        var rows = Join(all.Select(p => U16(U16(U16(new byte[8], 0, p.A), 2, p.B), 4, p.Child)).ToArray());
        return Join(BitConverter.GetBytes(rows.Length + 4), rows);
    }

    private static TbcrFile Unite(byte odds = 64)
    {
        var special = U16(U16(U16(U16(new byte[28], 0, 1), 2, Mother), 4, Father), 26, Barred);
        return TbcrFile.Parse(Fake.Tbcr((8, new byte[] { 0, odds, 0, 0, 0, 0, 0, 94 }), (4, new byte[4]), (4, new byte[4]), (4, new byte[4]), (28, special), (4, new byte[4]), (4, new byte[4]),
            (4, BitConverter.GetBytes(5u << 8)), (4, new byte[4]), (4, BitConverter.GetBytes((uint)Hidden))));
    }

    /// <param name="odds">One time in how many the fusion goes wrong. With 2, half of the times.</param>
    private static Cathedral Rules(byte odds = 64)
    {
        var unite = Unite(odds);
        var inherit = TbcrFile.Parse(Fake.Tbcr((4, new byte[4]), (4, Join(Heir(Fire, 3, true), Heir(Ice, 9, true), Heir(Own, 1, true), Heir(Secret, 5, false), Heir(Third, 2, true)))));
        return new(FusionTable.Parse(Pairs((Father, Mother, Child), (Child, Mother, Strong), (Child, Father, Hidden), (Strong, Mother, Barred))), Demons(), unite, inherit);
    }

    private static Playthrough New(byte odds = 64, uint seed = 0, params int[] demons)
    {
        var game = new Playthrough(null, seed) { Roster = PlaythroughTests.Tables(Demons()), Cathedral = Rules(odds) };
        game.Gather();
        game.Hero!.Rise(10, game.Roster.Growth, new GameRandom(1));
        game.Squad = game.Squad.Concat(demons.Select(game.Roster.Follower)).ToArray();
        return game;
    }

    [Fact]
    public void The_table_says_who_is_born_in_either_order()
    {
        var rules = Rules();
        Assert.Equal((Child, Child, 0, 0), (rules.Child(Mother, Father), rules.Child(Father, Mother), rules.Child(Mother, Mother), rules.Child(Strong, Hidden)));
        Assert.Throws<InvalidDataException>(() => FusionTable.Parse(new byte[] { 9, 0, 0, 0 }));
        var special = Assert.Single(rules.Specials);
        Assert.Equal(new[] { Mother, Father }, special.From);
        Assert.Equal(Barred, special.Child);
    }

    /// <summary>0x0029ED44, 0x003C8FDC.</summary>
    [Fact]
    public void Level_flags_beaten_demons_and_the_squad_decide_what_can_be_made()
    {
        var game = New();
        Refusal Judge(int child) => game.Cathedral!.Judge(child, game.Progress);
        Assert.Equal((Refusal.None, Refusal.TooStrong, Refusal.Barren, Refusal.Barren), (Judge(Child), Judge(Strong), Judge(Barred), Judge(0)));
        Assert.Equal(Refusal.Unmet, Judge(Hidden));
        game.Flags.Add(Flag);
        game.Registered.Add(Wild); // having had it with us is not enough
        Assert.Equal(Refusal.Unmet, Judge(Hidden));
        game.Beaten.Add(Wild);
        Assert.Equal(Refusal.None, Judge(Hidden));
        game.Squad = game.Squad.Append(game.Roster!.Follower(Child)).ToArray();
        Assert.Equal(Refusal.Owned, Judge(Child));
    }

    /// <summary>0x003C27C4: fifty per level, up to 9999; not for Flynn.</summary>
    [Fact]
    public void Every_level_makes_a_demon_fonder()
    {
        var game = New(demons: new[] { Mother });
        var mother = game.Squad[1];
        game.Cherish(new[] { new Gain(mother, 0, mother.Level - 3), new Gain(game.Hero!, 0, 0) });
        Assert.Equal((mother.Demon, 150), (Assert.Single(game.Fondness).Key, game.Fondness[mother.Demon]));
        game.Cherish(new[] { new Gain(mother, 5, mother.Level) });
        Assert.Equal(150, game.Fondness[mother.Demon]);
        game.Fondness[mother.Demon] = 9990;
        game.Cherish(new[] { new Gain(mother, 0, mother.Level - 1) });
        Assert.Equal(9999, game.Fondness[mother.Demon]);
    }

    /// <summary>0x0029C084: a skill is seen if a demon of ours has had it, even if it has since left or dropped it.</summary>
    [Fact]
    public void A_skill_once_had_stays_known()
    {
        var game = New(demons: new[] { Mother, Father });
        var mother = game.Squad[1];
        Assert.True(game.Skilled(Ice) && game.Skilled(Fire));
        Assert.False(game.Skilled(Third));
        game.Seen.Add(Third); // a piece of merchandise with the same number has nothing to do with it
        Assert.False(game.Skilled(Third));
        foreach (var f in game.Squad.Where(f => !f.Hero).ToArray()) game.Dismiss(f);
        Assert.True(game.Skilled(Ice) && game.Skilled(Fire));
        var again = New();
        again.Resume(game.Record(null));
        Assert.True(again.Skilled(Ice));
        Assert.False(again.Skilled(Third));
        mother.Waiting.Add(Third);
        again.Enroll(mother);
        mother.Learn(Third, 0);
        mother.Waiting.Add(Own);
        mother.Learn(Own, 0);
        Assert.True(again.Skilled(Third) && again.Skilled(Own));
    }

    [Fact]
    public void Two_demons_become_one_with_the_chosen_skills_and_a_gift()
    {
        var game = New(demons: new[] { Mother, Father });
        var (mother, father) = (game.Squad[1], game.Squad[2]);
        Assert.Equal(new[] { Ice, Fire }, game.Cathedral!.Choices(mother.Skills.Concat(father.Skills), Child, Array.Empty<int>())); // the highest first
        Assert.Equal(new[] { Ice }, game.Cathedral.Choices(new[] { Ice, Own, Secret }, Child, Array.Empty<int>())); // it already has its own, and one is not inherited
        Assert.Equal(new[] { Own, Secret, Ice, Fire }, game.Offered(Child, mother, father)); // its own first, including the one that is not inherited
        Assert.Null(game.Fuse(mother, father, new[] { Third })); // nobody knows it
        Assert.Null(game.Fuse(mother, father, Array.Empty<int>())); // at least one
        Assert.Null(game.Fuse(mother, father, new[] { Fire, Fire }));
        Assert.Null(game.Fuse(mother, mother, new[] { Fire }));
        Assert.Null(game.Fuse(game.Hero!, father, new[] { Fire }));
        Assert.Equal(3, game.Squad.Length);

        var birth = game.Fuse(mother, father, new[] { Ice, Own })!;
        Assert.False(birth.Stray);
        Assert.Equal(new[] { game.Hero, birth.Child }, game.Squad);
        Assert.Equal((Child, true), (birth.Child.Demon, game.Registered.Contains(Child)));
        Assert.Equal(new[] { Ice, Own }, birth.Child.Skills); // only the chosen ones, in the order in which they were chosen: even an innate one can be left out
        Assert.Equal((birth.Child.MaxHp, birth.Child.MaxMp), (birth.Child.Hp, birth.Child.Mp));
        Assert.Equal(115, birth.Gift); // 100, one ancestor in seven, plus 0.9
        Assert.Equal(new[] { game.Hero, birth.Child }, birth.Gains.Select(g => g.Who)); // everybody gets it
        Assert.Equal(115, birth.Gains[1].Experience);
        Assert.Equal(14, birth.Child.Level); // just born, it pays a tenth of each level, ten points
        Assert.True(birth.Was[birth.Child].Level < 14);
        Assert.Equal(new Fighter?[] { null, null, null }, game.Posts); // it stays in the stock
        Assert.Equal(new[] { (Mother, 1), (Father, 1) }.OrderBy(p => p.Item1), birth.Child.Lineage.Select(p => (p.Key, p.Value)));
    }

    /// <summary>0x0029B3CC: first what the party has less of, then the value; a passive goes with the attack it boosts; at the end what the child will learn by itself.</summary>
    [Fact]
    public void Mido_puts_first_what_the_party_lacks()
    {
        const int blaze = 21, frost = 22, boost = 23, lesson = 24, cure = 25;
        static byte[] Row(int skill, int kind, int rank) => new byte[] { (byte)skill, 0, (byte)kind, (byte)(rank | 0x20) };
        var inherit = TbcrFile.Parse(Fake.Tbcr((4, new byte[4]), (4, Join(Row(blaze, 3, 2), Row(frost, 4, 9), Row(boost, 17, 1), Row(lesson, 5, 30), Row(cure, 10, 4)))));
        var child = U16(U16(Demon(3), 0x4C, 9), 0x4E, lesson);
        var demons = TbcrFile.Parse(Fake.Tbcr((Formats.Demon.MinRow, Join(new byte[Formats.Demon.MinRow], child)), (168, new byte[168 * 2])));
        var actives = Enumerable.Range(1, 30).Select(i => U32(new byte[104], 0x28, i == blaze ? 2u << 12 : i == frost ? 3u << 12 : 4u << 12)).ToArray();
        var passive = U32(U16(new byte[60], 0x20, boost), 0x38, 5u << 6 | 2u << 11 | 5u << 16); // fire, a quarter more
        var rules = new Cathedral(FusionTable.Parse(Pairs((1, 1, 1))), demons, Unite(), inherit,
            TbcrFile.Parse(Fake.Tbcr((104, Join(actives)), (60, passive))));
        int[] pool = { lesson, boost, frost, cure, blaze };
        Assert.Equal(new[] { frost, cure, blaze, boost, lesson }, rules.Choices(pool, 1, Array.Empty<int>()));
        Assert.Equal(new[] { cure, frost, blaze, boost, lesson }, rules.Choices(pool, 1, new[] { frost, frost, blaze }));
        Assert.Equal(new[] { lesson, frost }, rules.Hurried(pool, 1, Array.Empty<int>(), 2)); // in battle it is not known who is born
    }

    /// <summary>0x0029C7C8, 0x003C8BA8: the parents' counts add up, plus one for each parent, and do not go over 255. The save keeps them, and old saves have none.</summary>
    [Fact]
    public void Who_ended_up_in_the_fusions_is_counted()
    {
        var game = New(demons: new[] { Mother, Father });
        var (mother, father) = (game.Squad[1], game.Squad[2]);
        mother.Lineage[Wild] = 3;
        mother.Lineage[Mother] = 2;
        father.Lineage[Wild] = 253;
        var child = game.Fuse(mother, father, new[] { Ice })!.Child;
        Assert.Equal((255, 3, 1), (child.Lineage[Wild], child.Lineage[Mother], child.Lineage[Father]));
        Assert.Equal((3, 253), (mother.Lineage[Wild], father.Lineage[Wild])); // theirs do not change
        var kept = System.Text.Json.JsonSerializer.Deserialize<FighterRecord>(System.Text.Json.JsonSerializer.Serialize(child.Record()))!;
        Assert.Equal(new[] { Wild, Mother, Father }.OrderBy(d => d), kept.Lineage!.Select(p => p[0]));
        Assert.Equal(child.Lineage, Fighter.From(kept, null, _ => null, new System.Collections.Generic.Dictionary<int, Passive>()).Lineage);
        Assert.Null(game.Roster!.Follower(Wild).Record().Lineage);

        // The stock: first the strongest, then by race and by number; the other entries start from their value. 0x80 reverses, 0 leaves the order of arrival.
        var stock = new[] { mother, father, child };
        Fighter[] Stock(int key) { game.Sorts[Playthrough.StockSlot] = key; return game.Stocked(stock); }
        Assert.Equal(stock, Stock(0));
        Assert.Equal(stock.Select(f => f.Level).OrderByDescending(l => l), Stock(2).Select(f => f.Level));
        Assert.Equal(stock.Select(f => f.MaxHp).OrderByDescending(h => h), Stock(4).Select(f => f.MaxHp));
        Assert.Equal(stock.Select(f => f.MaxMp).OrderByDescending(h => h), Stock(5).Select(f => f.MaxMp));
        Assert.Equal(stock.Select(f => game.Roster!.KinOf(f.Demon)).OrderBy(r => r), Stock(1).Select(f => game.Roster!.KinOf(f.Demon)));
        foreach (int key in new[] { 1, 2, 3, 4, 5, 31 }) Assert.Equal(Stock(key).Reverse(), Stock(key | 0x80));

        // History: race, times, level, name; 0x80 reverses everything. Without a choice it stays by number.
        int[] By(int key) { game.Sorts[Playthrough.LineageSlot] = key; return game.Ancestors(child).Select(p => p.Key).ToArray(); }
        int LevelOf(int d) => game.Cathedral!.Sheet(d)!.Level;
        Assert.Equal(child.Lineage.Keys, By(0));
        Assert.Equal(child.Lineage.OrderBy(p => p.Value).Select(p => p.Value), By(8).Select(d => child.Lineage[d]));
        Assert.Equal(child.Lineage.Keys.Select(LevelOf).OrderByDescending(l => l), By(2).Select(LevelOf));
        foreach (int key in new[] { 1, 2, 3, 8 }) Assert.Equal(By(key).Reverse(), By(key | 0x80));
    }

    /// <summary>0x001D1728: in the middle of a battle the skills pass by themselves, there are no accidents and the child goes into the chosen seat.</summary>
    [Fact]
    public void In_battle_the_child_takes_what_fits_and_the_chosen_post()
    {
        for (uint seed = 0; seed < 200; seed++)
        {
            var game = New(2, seed * 7919, Mother, Father, Wild);
            var (mother, father, wild) = (game.Squad[1], game.Squad[2], game.Squad[3]);
            Assert.Equal(new[] { mother, father, wild }, game.Posts);
            Assert.Equal(new[] { Own, Secret, Ice, Fire }, game.Foretell(mother, father)!.Skills);
            Assert.Null(game.Foretell(mother, mother));
            Assert.Null(game.Merge(mother, father, 3));
            Assert.Null(game.Merge(game.Hero!, father, 0));
            var child = game.Merge(mother, father, 2)!.Child;
            Assert.Equal(Child, child.Demon);
            Assert.Equal(new[] { null, null, child }, game.Posts);
            Assert.Equal(new[] { game.Hero, wild, child }, game.Squad); // whoever was there is in the stock
            Assert.Equal((1, 0), (game.TakeGifts().Length, game.TakeGifts().Length)); // it is paid once, with the rewards
        }
    }

    /// <summary>Measured in the original: choosing the entry of a parent in the Stock, the child stays in the stock and their seats stay empty. The others do not move.</summary>
    [Fact]
    public void In_battle_the_child_may_stay_in_stock()
    {
        var game = New(2, 0, Mother, Wild, Father);
        var (mother, wild, father) = (game.Squad[1], game.Squad[2], game.Squad[3]);
        Assert.Equal(new[] { mother, wild, father }, game.Posts);
        Assert.Null(game.Merge(mother, father, -2));
        var child = game.Merge(mother, father, -1)!.Child;
        Assert.Equal(new[] { null, wild, null }, game.Posts);
        Assert.Contains(child, game.Squad);
        Assert.DoesNotContain(mother, game.Squad);
    }

    /// <summary>0x001C3ED4: the card of who would be born is seen even if it is already with us or is too strong; the fusion is not allowed. Whoever gives birth to nothing has no card (0x001D1728).</summary>
    [Fact]
    public void In_battle_the_child_is_shown_even_when_it_cannot_be_made()
    {
        var game = New(2, 0, Mother, Father, Child);
        Assert.Equal(Refusal.Owned, game.Cathedral!.Judge(Child, game.Progress));
        Assert.Equal(Child, game.Foretell(game.Squad[1], game.Squad[2])!.Demon);
        Assert.Null(game.Merge(game.Squad[1], game.Squad[2], 0));
        Assert.Equal(4, game.Squad.Length);
    }

    /// <summary>0x00402AA0, motions 3 and 4: the circle grows in 8 steps, then fades in 24 while one of the two layers widens by half.</summary>
    [Fact]
    public void The_green_circle_grows_then_fades()
    {
        Assert.Equal((0f, 0f, 0f), Burroughs.Events.Beats.Melting(-1));
        Assert.Equal((1f, 1f, 1f), Burroughs.Events.Beats.Melting(8));
        Assert.Equal((0.5f, 1.25f, 1f), Burroughs.Events.Beats.Melting(21));
        Assert.Equal((0f, 1.5f, 1f), Burroughs.Events.Beats.Melting(33));
        Assert.Equal((0f, 1f, 0f), (Burroughs.Events.Beats.MeltDark(2), Burroughs.Events.Beats.MeltDark(20), Burroughs.Events.Beats.MeltDark(45)));
    }

    /// <summary>0x0029C360: the highest App counts, not the sum. 0x0029CB94: one seat per App.</summary>
    [Fact]
    public void The_apps_raise_the_gift_and_the_slots()
    {
        var rules = Rules();
        Assert.Equal((115, 138, 343), (rules.Gift(Child, _ => false), rules.Gift(Child, a => a == 33), rules.Gift(Child, a => a is 33 or 34 or 36)));
        Assert.Equal((4, 6, 8), (Cathedral.Slots(_ => false), Cathedral.Slots(a => a is 123 or 126), Cathedral.Slots(_ => true)));
    }

    /// <summary>0x003C8B18, 0x003C94E0: it goes wrong one time in so many, and who is born is neither the wanted one nor one of the parents.</summary>
    [Fact]
    public void Now_and_then_someone_else_is_born()
    {
        int strays = 0;
        const int tries = 400;
        for (uint seed = 0; seed < tries; seed++)
        {
            var game = New(2, seed * 7919, Mother, Father);
            var birth = game.Fuse(game.Squad[1], game.Squad[2], new[] { Fire })!;
            if (!birth.Stray) { Assert.Equal(Child, birth.Child.Demon); continue; }
            strays++;
            Assert.DoesNotContain(birth.Child.Demon, new[] { Mother, Father, Child });
            Assert.Contains(Fire, birth.Child.Skills); // here one does not choose: it receives the whole pile
        }
        Assert.InRange(strays, 1, tries - 1);
    }

    /// <summary>0x00183670: one is added as long as there is a free seat, and the seats are given by the Apps.</summary>
    [Fact]
    public void Skills_are_added_while_there_is_room()
    {
        var game = New(demons: new[] { Mother, Father });
        game.Squad[1].Skills = new[] { Fire, Third };
        Assert.Null(game.Fuse(game.Squad[1], game.Squad[2], new[] { Own, Secret, Fire, Ice, Third })); // five, and there are four seats
        game.Apps.Add(123);
        Assert.Equal(5, game.Fuse(game.Squad[1], game.Squad[2], new[] { Own, Secret, Fire, Ice, Third })!.Child.Skills.Length);
    }

    /// <summary>0x0029E080: the last Booster one has counts, and Booster X removes the limit.</summary>
    [Fact]
    public void Boosters_raise_the_ceiling()
    {
        Assert.Equal((10, 12, 25, 99), (Cathedral.Ceiling(10, _ => false), Cathedral.Ceiling(10, a => a is 37 or 38), Cathedral.Ceiling(10, a => a is 37 or 3), Cathedral.Ceiling(10, a => a == 41)));
        var game = New();
        Assert.Equal(Refusal.TooStrong, game.Cathedral!.Judge(Strong, game.Progress));
        game.Apps.Add(41);
        Assert.Equal(Refusal.None, game.Cathedral.Judge(Strong, game.Progress));
    }

    /// <summary>0x001DE238: among the suggestions only what can be done right away, the highest score first, never the same demon twice.</summary>
    [Fact]
    public void Mido_recommends_what_can_be_made_now()
    {
        var game = New(demons: new[] { Mother, Father });
        var one = Assert.Single(game.Cathedral!.Recommended(game.Squad.Skip(1).ToArray(), game.Progress));
        Assert.Equal((Child, 3 * 20 + 5 * 5 + 5 * (3 + 9 + 1)), (one.Child, game.Cathedral.Score(one)));
        game = New(demons: new[] { Mother, Child });
        Assert.Empty(game.Cathedral!.Recommended(game.Squad.Skip(1).ToArray(), game.Progress));
        Assert.Equal(Strong, Assert.Single(game.Cathedral.Unions(game.Squad.Skip(1).ToArray(), game.Progress)).Child); // in the search it is there, and why is said when choosing it
    }

    /// <summary>0x00282C44, 0x0026E690.</summary>
    [Fact]
    public void An_app_shows_up_with_its_flag_and_costs_points()
    {
        byte[] App(int id, int cost, int level = 0, int flag = 0, int needs = 0)
        {
            var row = new byte[GauntletApp.Row];
            "Prova"u8.CopyTo(row);
            row[0x2B] = (byte)level;
            return U16(U16(U16(U16(U16(row, 0x20, id), 0x24, 200 - id), 0x26, cost), 0x2C, flag), 0x32, needs);
        }
        var all = GauntletApp.ReadAll(TbcrFile.Parse(Fake.Tbcr((GauntletApp.Row, Join(App(24, 2, flag: Flag), App(33, 10, level: 11, needs: 24), App(123, 20))))));
        Assert.Equal(new[] { 123, 33, 24 }, all.Select(a => a.Id));
        var (slot, gift, fusion) = (all[0], all[1], all[2]);
        var game = New(demons: new[] { Mother });
        AppState State(GauntletApp app) => app.StateFor(game.Hero!.Level, game.AppPoints, game.Flags.Contains, game.Apps.Contains);
        Assert.Equal((AppState.Dear, AppState.Hidden, AppState.Hidden), (State(slot), State(gift), State(fusion)));
        game.Flags.Add(Flag);
        game.AppPoints = 22;
        Assert.True(game.Buy(fusion));
        Assert.False(game.Buy(fusion));
        Assert.Equal((AppState.Owned, AppState.Hidden, 20), (State(fusion), State(gift), game.AppPoints)); // for the other one a level is missing
        Assert.True(game.Buy(slot));
        Assert.Equal((5, 0), (game.Squad[1].Slots, game.AppPoints));
        var again = New();
        again.Resume(game.Record(null));
        Assert.Equal(new[] { 24, 123 }, again.Apps.Order());
    }

    /// <summary>0x0026E690, 0x00329404: the lesson shows only its App and ends by buying it. 0x002DFE88: a new App is talked about once.</summary>
    [Fact]
    public void A_lesson_ends_with_its_app_and_news_are_told_once()
    {
        var scout = new GauntletApp(Playthrough.Scout, "Prova", 4, 50, 1, 0, new[] { 0x520 }, new int[0]);
        var dear = new GauntletApp(12, "Cara", 1, 35, 20, 0, new int[0], new int[0]);
        var game = New();
        game.AppPoints = 3;
        Assert.True(game.Notice(new[] { scout, dear })); // the expensive one is already visible
        Assert.False(game.Notice(new[] { scout, dear }));
        Assert.Null(game.Taught);
        game.Flags.Add(0x520);
        Assert.Equal(Playthrough.Scout, game.Taught);
        Assert.True(game.Notice(new[] { scout, dear }));
        Assert.True(game.Buy(scout));
        Assert.Null(game.Taught);
        Assert.DoesNotContain(0x520, game.Flags);
        game.Flags.Add(0x520); // whoever had bought it before the lesson existed
        game.Unteach();
        Assert.Null(game.Taught);
        // A game saved before the lessons has turned them all on: none is left.
        foreach (int flag in new[] { 533, 0x520, 0x527 }) game.Flags.Add(flag);
        game.Unteach();
        Assert.DoesNotContain(new[] { 533, 0x520, 0x527 }, f => game.Flags.Contains(f));
        game.Flags.Add(533);
        game.Unteach();
        Assert.True(game.Flags.Contains(533)); // only one is a real lesson
        var again = New();
        again.Resume(game.Record(null));
        Assert.Equal(new[] { 12, 46 }, again.Noticed.Order());
    }

    [Fact]
    public void A_stray_keeps_what_cannot_be_inherited_and_takes_the_best_of_the_rest()
    {
        var skills = Rules().StraySkills(Child, new[] { Fire, Ice }, 3, new GameRandom(1));
        Assert.Equal(new[] { Secret, Ice, Fire }, skills);
    }

    [Fact]
    public void A_save_remembers_who_was_beaten_and_an_older_one_still_opens()
    {
        var game = New();
        game.Beaten.Add(Wild);
        var again = New();
        again.Resume(game.Record(null));
        Assert.Contains(Wild, again.Beaten);
        again.Resume(game.Record(null) with { Beaten = null });
        Assert.Empty(again.Beaten);
    }

    // ---- compendium and special fusions

    /// <summary>Made-up but easy numbers: HP and MP count one to one, the rest is zero or little more.</summary>
    private static Grimoire Prices(Cathedral rules)
    {
        byte[] Column(params int[] values) => Join(values.Select(BitConverter.GetBytes).ToArray());
        var demons = Join(Enumerable.Range(0, 8).Select(_ => U16(new byte[Formats.Demon.MinRow], 0x3A, 20)).ToArray()); // double
        return new(TbcrFile.Parse(Fake.Tbcr((4, Column(100, 100, 100, 100, 100)), (4, Column(-100, 0, 100, 300, 500, 500, 200)), (4, Column(Enumerable.Range(0, 32).ToArray())), (4, Column(1, 1, 10, 100)))),
            TbcrFile.Parse(Fake.Tbcr((Formats.Demon.MinRow, demons))), rules);
    }

    private static Playthrough Rich(params int[] demons)
    {
        var game = New();
        game.Grimoire = Prices(game.Cathedral!);
        foreach (int d in demons) game.Enroll(game.Roster!.Follower(d));
        game.Macca = 100_000;
        return game;
    }

    /// <summary>0x0029D100: body and stats, innate skills, the highest of those added; then card, difficulty and the best discount.</summary>
    [Fact]
    public void A_summon_costs_what_the_demon_is_worth()
    {
        var game = Rich(Mother);
        var f = game.Squad[1];
        int Price(int difficulty = 0, params int[] apps) => game.Grimoire!.Price(f, difficulty, apps.Contains);
        int body = f.MaxHp + f.MaxMp + f.Stats.Sum();
        Assert.Equal((body + 3 * 10) * 2, Price());
        f.Skills = f.Skills.Append(Ice).ToArray();
        int all = (body + 3 * 10 + 9 * 100) * 2;
        Assert.Equal((all, all * 3, all / 2, all * 9 / 10), (Price(), Price(2), Price(0, 42, 45), Price(0, 43)));
    }

    /// <summary>0x0029C178: by itself only once, then only if asked.</summary>
    [Fact]
    public void The_compendium_writes_itself_once_and_then_only_by_hand()
    {
        var game = Rich(Mother);
        var f = game.Squad[1];
        f.Skills = new[] { Fire, Ice };
        Assert.Equal(new[] { Fire }, game.Recorded(Mother)!.Skills);
        Assert.True(game.Register(f));
        Assert.Equal(new[] { Fire, Ice }, game.Recorded(Mother)!.Skills);
        Assert.False(game.Register(game.Hero!));
        Assert.Null(game.Recorded(Father));

        // 0x002CD2CC: only what differs from how it is written needs rewriting.
        Assert.Empty(game.Changed);
        f.Skills = new[] { Ice };
        Assert.Empty(game.Changed); // one skill fewer does not count, one more does
        f.Skills = new[] { Ice, Third };
        Assert.Equal(new[] { f }, game.Changed);
        f.Skills = new[] { Fire, Ice };

        Assert.Equal(Hindrance.Owned, game.WhyNot(Mother));
        Assert.Null(game.Summon(Mother));
        game.Squad = new[] { game.Hero! };
        int price = game.PriceOf(game.Recorded(Mother)!);
        f = game.Summon(Mother)!;
        Assert.Equal((100_000 - price, 2, f.MaxHp), (game.Macca, game.Squad.Length, f.Hp));
        Assert.Equal(new[] { Fire, Ice }, f.Skills);
        game.Squad = new[] { game.Hero! };
        game.Macca = price - 1;
        Assert.Equal((Hindrance.Macca, Hindrance.Unknown), (game.WhyNot(Mother), game.WhyNot(Father)));
        game.Macca = price;
        game.Squad = game.Squad.Concat(Enumerable.Range(0, Playthrough.LeastStock).Select(_ => game.Roster!.Follower(Father))).ToArray();
        Assert.Equal(Hindrance.Room, game.WhyNot(Mother));
    }

    [Fact]
    public void A_save_keeps_the_compendium_and_an_older_one_gets_the_squad()
    {
        var game = Rich(Mother, Father);
        game.Squad[1].Skills = new[] { Fire, Third };
        game.Register(game.Squad[1]);
        game.Squad = new[] { game.Hero!, game.Squad[2] };
        var again = Rich();
        again.Resume(game.Record(null));
        Assert.Equal(new[] { Fire, Third }, again.Recorded(Mother)!.Skills);
        again.Resume(game.Record(null) with { Ledger = null });
        Assert.Equal(new[] { Father }, again.Ledger.Keys);
        Assert.Equal(new[] { Fire }, again.Recorded(Mother)!.Skills); // one has had it, but nobody wrote down what it was like: it is as innate
    }

    /// <summary>0x0029FCAC for the list, 0x0018588C for the refusals: whoever is missing is paid for, and the child never goes wrong.</summary>
    [Fact]
    public void A_special_fusion_takes_who_is_here_and_pays_for_the_rest()
    {
        var game = Rich();
        var recipe = game.Cathedral!.Specials[0];
        Assert.Empty(game.Cathedral.Visible(game.Progress));
        game.Enroll(game.Roster!.Follower(Mother));
        Assert.Equal(new[] { recipe }, game.Cathedral.Visible(game.Progress));
        Assert.Equal(Hindrance.Unknown, game.WhyNot(recipe));
        Assert.Null(game.Fuse(recipe, new[] { Fire }));

        game.Enroll(game.Roster.Follower(Father));
        Assert.Equal(0, game.PriceOf(recipe));
        game.Squad = game.Squad[..2];
        int price = game.PriceOf(recipe);
        Assert.Equal(game.PriceOf(game.Recorded(Father)!), price);
        Assert.Equal(new[] { true, false }, game.Ingredients(recipe).Select(i => i.Here));
        game.Macca = price - 1;
        Assert.Equal(Hindrance.Macca, game.WhyNot(recipe));
        game.Macca = price + 5;
        Assert.Null(game.Fuse(recipe, new[] { Third }));
        Assert.Equal(price + 5, game.Macca); // if it is not done, it is not paid
        var birth = game.Fuse(recipe, new[] { Ice, Fire })!; // one from who is here, one from who is in the compendium
        Assert.Equal((Barred, false, 5), (birth.Child.Demon, birth.Stray, game.Macca));
        Assert.Equal(new[] { game.Hero, birth.Child }, game.Squad);
        Assert.Equal(new[] { Mother, Father }.OrderBy(d => d), birth.Child.Lineage.Keys); // also one coming from the compendium
        Assert.Equal(birth.Child.Lineage, game.Recorded(Barred)!.Lineage);
        Assert.Contains(Barred, game.Ledger.Keys);
        Assert.Equal(Refusal.Barren, game.Cathedral.Judge(Barred, game.Progress)); // it stays out of the pairs
    }

    // ---- the other Apps

    /// <summary>0x0033522C, 0x0029ABC0: one seat per App, one MP less per App but never below one, and only for demons.</summary>
    [Fact]
    public void Apps_make_room_and_save_mp()
    {
        var game = Rich(Mother);
        var (hero, demon) = (game.Hero!, game.Squad[1]);
        Assert.Equal((8, 0), (game.StockSize, demon.Thrift));
        game.Apps.UnionWith(new[] { 73, 74, 88, 12, 13 });
        game.Widen();
        Assert.Equal(11, game.StockSize);
        Skill Costing(int mp) => new(1, "", mp, 0, Reach.OneFoe, 0, 0, 0, 0, 0);
        Assert.Equal((3, 1, 0, 5), (demon.CostOf(Costing(5)), demon.CostOf(Costing(2)), demon.CostOf(Costing(0)), hero.CostOf(Costing(5))));
        game.Apps.UnionWith(Enumerable.Range(73, 16));
        Assert.Equal(24, game.StockSize);
    }

    /// <summary>0x003C26D0: one more at every level, beyond the five random ones; also when the level comes from the gift of a fusion.</summary>
    [Fact]
    public void Enhancers_push_a_statistic_at_every_level()
    {
        var game = Rich(Mother, Father);
        int Sum(Fighter f) => f.Stats.Sum();
        var plain = game.Roster!.Follower(Mother);
        var pushed = game.Squad[1];
        game.Apps.UnionWith(new[] { 7, 9 });
        game.Widen();
        plain.Rise(6, game.Roster.Growth, new GameRandom(5));
        pushed.Rise(6, game.Roster.Growth, new GameRandom(5));
        Assert.Equal(Sum(plain) + 2 * 4, Sum(pushed)); // from 2 to 6 is four levels
        Assert.Equal((plain.Stats[0] + 4, plain.Stats[4] + 4), (pushed.Stats[0], pushed.Stats[4]));
        Assert.Equal(new[] { 0, 4 }, game.Draft(Child, new[] { Own })!.Pushed);
    }

    /// <summary>Gifted stats remain after a level too.</summary>
    [Fact]
    public void A_gift_of_statistics_lasts()
    {
        var game = Rich(Mother);
        var (given, plain) = (game.Squad[1], game.Roster!.Follower(Mother));
        given.Strengthen(2);
        Assert.Equal(plain.Stats.Select(s => s + 2), given.Stats);
        foreach (var f in new[] { given, plain }) f.Rise(4, game.Roster.Growth, new GameRandom(3));
        Assert.Equal(plain.Stats.Sum() + 10, given.Stats.Sum());
    }

    /// <summary>It used to be possible to talk to demons without buying anything: whoever resumes a game from then must not lose Scout.</summary>
    [Fact]
    public void An_older_save_keeps_scout()
    {
        var game = Rich();
        game.Flags.Add(1034);
        var again = Rich();
        again.Resume(game.Record(null));
        Assert.DoesNotContain(Playthrough.Scout, again.Apps);
        again.Resume(game.Record(null) with { Ledger = null });
        Assert.Contains(Playthrough.Scout, again.Apps);
    }

    // ---- Mido's search

    /// <summary>0x003C8FDC: who is born, from whom, and who is not wanted.</summary>
    [Fact]
    public void A_search_looks_at_the_child_and_at_who_makes_it()
    {
        var game = New(demons: new[] { Mother, Father });
        var rules = game.Cathedral!;
        var (mother, father) = (game.Squad[1], game.Squad[2]);
        var union = new Union(father, mother, Child);
        bool Fits(FusionSearch search, params int[] known) => search.Fits(union, rules, known.Contains);

        Assert.True(Fits(new()));
        Assert.True(Fits(new() { Demon = Child }));
        Assert.False(Fits(new() { Demon = Strong }));
        Assert.True(Fits(new() { Race = 1 }));
        Assert.False(Fits(new() { Race = 2 }));
        Assert.True(Fits(new() { Race = 2, Demon = Child })); // a chosen demon counts more than the race
        Assert.True(Fits(new() { NewOnly = true }, Mother));
        Assert.False(Fits(new() { NewOnly = true }, Child));
        Assert.True(Fits(new() { With = new[] { Mother, Father } }));
        Assert.False(Fits(new() { With = new[] { Mother, Strong } }));
        Assert.True(Fits(new() { Without = new[] { Strong } }));
        Assert.False(Fits(new() { Without = new[] { Father } }));
    }

    /// <summary>0x003C997C: the innate skills and those of the parents, but only if they can be inherited.</summary>
    [Fact]
    public void A_search_for_a_skill_looks_at_what_can_be_passed_on()
    {
        var game = New(demons: new[] { Mother, Father });
        var rules = game.Cathedral!;
        var union = new Union(game.Squad[1], game.Squad[2], Child);
        bool Fits(FusionSearch search) => search.Fits(union, rules, _ => false);

        Assert.Equal(new[] { Fire, Ice, Own }, rules.Pool(union).Order());
        Assert.True(Fits(new() { Skill = Ice }));
        Assert.True(Fits(new() { Skill = Own }));
        Assert.False(Fits(new() { Skill = Secret })); // it is its own, but is not inherited
        Assert.False(Fits(new() { Skill = Third }));
        int kind = rules.KindOf(Fire)!.Value;
        Assert.True(Fits(new() { SkillType = kind }));
        Assert.False(Fits(new() { SkillType = kind + 1 }));
        Assert.False(Fits(new() { Affinity = 1 })); // nobody resists, and no passive
        Assert.Equal(new[] { Fire, Ice, Own, Third }, rules.Inheritable(null).Order());
        Assert.Empty(rules.Inheritable(kind + 1));
        Assert.Equal((401, 404), FusionSearch.Guards(0));
        Assert.Equal((421, 424), FusionSearch.Guards(5));
        Assert.Equal((427, 428), FusionSearch.Guards(6));
        Assert.Equal((425, 426), FusionSearch.Guards(7));
    }

    /// <summary>With the compendium cards: whoever is not there is paid for, and whoever is already there is not taken twice.</summary>
    [Fact]
    public void The_compendium_can_lend_a_parent()
    {
        var game = Rich(Mother, Father);
        game.Squad = game.Squad[..2];
        var (mother, record) = (game.Squad[1], game.Recorded(Father)!);
        int price = game.PriceOf(mother, record);
        Assert.Equal(game.PriceOf(record), price);
        Assert.True(price > 0);
        game.Macca = price - 1;
        Assert.Null(game.Fuse(mother, record, new[] { Own }));
        Assert.Equal(price - 1, game.Macca);
        game.Macca = price + 7;
        var birth = game.Fuse(mother, record, new[] { Own });
        Assert.NotNull(birth);
        Assert.Equal(7, game.Macca);
        Assert.Equal(new[] { game.Hero, birth!.Child }, game.Squad);

        var other = Rich(Mother, Father);
        Assert.Null(other.Fuse(other.Squad[1], other.Recorded(Father)!, new[] { Own })); // Father is already here: that one is used
    }

    [Fact]
    public void The_pages_of_mido_are_read_from_the_table()
    {
        static byte[] Say(byte[] row, int at, string text) { System.Text.Encoding.ASCII.GetBytes(text).CopyTo(row, at); return row; }
        var line = Say(Say(new byte[144], 4, "Race"), 64, "Search by race.");
        line[0] = 2;
        var fold = Say(new byte[144], 4, "More");
        fold[0] = 10;
        var topic = Say(U32(U16(U16(new byte[64], 0, 3), 2, 1048), 4, 9), 8, "About fusion");
        var file = TbcrFile.Parse(Fake.Tbcr((144, Join(line, fold)), (64, topic)));
        var lines = SearchLine.ReadAll(file);
        Assert.Equal(new SearchLine(SearchKind.Race, "Race", "Search by race."), lines[0]);
        Assert.Equal((false, false, true), (lines[0].Folds, lines[0].Toggles, lines[1].Folds));
        Assert.Equal(new[] { new MidoTopic(3, 1048, 9, "About fusion") }, MidoTopic.ReadAll(file));
    }

    /// <summary>Command 0FB, 0x0031172C: first the demons with a condition, then the recipes; and each thing only once.</summary>
    [Fact]
    public void Mido_tells_once_what_has_become_possible()
    {
        var game = Rich(Mother);
        Assert.Empty(game.News()); // an ingredient of the recipe is still missing
        game.Enroll(game.Roster!.Follower(Father));
        Assert.Equal(new[] { (3, (int?)null), (4, Barred) }, game.News());
        Assert.Empty(game.News());

        game.Flags.Add(Flag);
        Assert.Empty(game.News()); // having beaten it is missing
        game.Beaten.Add(Wild);
        Assert.Equal(new[] { (1, (int?)null), (2, Hidden) }, game.News());
        game.Heard.Add(3);
        var again = Rich();
        again.Resume(game.Record(null));
        Assert.Empty(again.News());
        Assert.Equal(new[] { 3 }, again.Heard); // and what has already been heard stays in the save
        again.Resume(game.Record(null) with { Told = null });
        Assert.Equal(4, again.News().Length);
    }

    /// <summary>The search results (0x00191CF4) and the pairs (0x00196C70): four orders each, and reversed everything flips.</summary>
    [Fact]
    public void Results_and_pairs_are_sorted_four_ways()
    {
        var game = Rich(Mother, Father, Child);
        int[] all = { Father, Child, Mother };
        int[] Ranked(SortKey? key = null, bool rising = true)
        {
            if (key is { } by) game.Sorts[Playthrough.ResultSlot] = (int)by | (rising ? 0 : 0x80);
            return game.Ranked(all, d => d, Playthrough.ResultSlot);
        }
        Assert.Equal(new[] { Child, Mother, Father }, Ranked()); // same race: from the strongest
        Assert.Equal(new[] { Father, Mother, Child }, Ranked(SortKey.Race, false));
        Assert.Equal(new[] { Mother, Father, Child }, Ranked(SortKey.Level)); // same level: whoever comes first
        Assert.Equal(new[] { Child, Father, Mother }, Ranked(SortKey.Level, false));
        game.Registered.Remove(Father);
        Assert.Equal(new[] { Father, Child, Mother }, Ranked(SortKey.Unregistered));
        Assert.Equal(new[] { Mother, Child, Father }, Ranked(SortKey.Unregistered, false));
        // In the choice of special fusions nothing has changed: each list has its own.
        Assert.Equal(new[] { Child, Mother, Father }, game.Ranked(all, d => d, Playthrough.SpecialSlot));

        game.Registered.Add(Father);
        var (m, f, c) = (game.Recorded(Mother)!, game.Recorded(Father)!, game.Recorded(Child)!);
        Union[] pairs = { new(f, m, Child), new(m, c, Child), new(m, f, Child), new(c, f, Child) };
        Assert.Equal(new[] { pairs[3], pairs[1], pairs[2], pairs[0] }, game.Paired(pairs)); // the first of the two, then the second
        game.Sorts[Playthrough.PairSlot] = (int)SortKey.Level;
        Assert.Equal(new[] { pairs[2], pairs[1], pairs[0], pairs[3] }, game.Paired(pairs));
        game.Sorts[Playthrough.PairSlot] = (int)SortKey.Price | 0x80;
        Assert.Equal(pairs.Max(u => game.PriceOf(u.First, u.Second)), game.PriceOf(game.Paired(pairs)[0].First, game.Paired(pairs)[0].Second));
    }

    /// <summary>The four orders of the compendium (0x0022D5C8), and reversed the ties too.</summary>
    [Fact]
    public void The_compendium_is_sorted_four_ways()
    {
        var game = Rich(Mother, Father, Child);
        int[] all = { Child, Father, Mother };
        Assert.Equal(new[] { Child, Mother, Father }, game.Leafed(all)); // same race: from the strongest
        void By(SortKey key, bool rising) => game.Sorts[Playthrough.BookSlot] = (int)key | (rising ? 0 : 0x80);
        By(SortKey.Level, true);
        Assert.Equal(new[] { Mother, Father, Child }, game.Leafed(all));
        By(SortKey.Level, false);
        Assert.Equal(new[] { Child, Father, Mother }, game.Leafed(all));
        By(SortKey.Price, true);
        Assert.Equal(all.OrderByDescending(d => game.PriceOf(game.Recorded(d)!)).ThenBy(d => d), game.Leafed(all));
    }
}
