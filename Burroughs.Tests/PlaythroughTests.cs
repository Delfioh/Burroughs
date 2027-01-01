using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Burroughs.Events;
using Burroughs.Field;
using Burroughs.Formats;
using Burroughs.Play;
using Xunit;

namespace Burroughs.Tests;

/// <summary>A whole playthrough in one object: what remains from one scene to the next, on disk, after a defeat and with New Game. Made-up data.</summary>
public class PlaythroughTests
{
    private const int Imp = 1;
    private static byte[] U16(byte[] row, int at, int value) { BitConverter.GetBytes((ushort)value).CopyTo(row, at); return row; }
    private static byte[] Join(IEnumerable<byte[]> rows) => rows.SelectMany(r => r).ToArray();
    private static TbcrFile Table(params (int, byte[])[] tables) => TbcrFile.Parse(Fake.Tbcr(tables));

    /// <summary>Two cards, ninety-eight levels of a hundred points each, no items and no passives.</summary>
    internal static Roster Tables()
    {
        var imp = new byte[Demon.MinRow];
        (imp[2], imp[3]) = (1, 2);
        U16(U16(imp, 0x14, 40), 0x16, 20);
        for (int i = 0; i < 5; i++) U16(imp, 0x1A + i * 2, 5);
        return Tables(Table((Demon.MinRow, Join(new[] { new byte[Demon.MinRow], imp })), (168, new byte[336])));
    }

    /// <summary>The same tables with other demons, which are all called Imp.</summary>
    internal static Roster Tables(TbcrFile demons)
    {
        var name = new byte[32];
        "Imp"u8.CopyTo(name);
        return new(demons, Table((4, new byte[4]), (32, Join(Enumerable.Repeat(name, demons.Tables[0].RowCount - 1).Prepend(new byte[32]))), (4, new byte[4]), (2, new byte[4])),
            Table((16, new byte[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 50, 5, 20, 3, 0, 0 }), (4, Join(Enumerable.Repeat(BitConverter.GetBytes(100u), 98))), (2, Join(Enumerable.Range(1, 10).Select(i => BitConverter.GetBytes((ushort)(i * 10))))),
                (2, Join(Enumerable.Repeat(BitConverter.GetBytes((ushort)100), 10)))),
            Table((GearRow, new byte[GearRow]), (GearRow, new byte[GearRow]), (GearRow, new byte[GearRow])), Table((SkillRow, new byte[SkillRow]), (SkillRow, new byte[SkillRow])));
    }

    private const int GearRow = 128, SkillRow = 128;
    private static Playthrough New() => new() { Roster = Tables() };

    /// <summary>Demon 1 becomes 2 at the fifth level, and 2 is born knowing 9.</summary>
    private static Playthrough Changing()
    {
        byte[] Row(int id, int level)
        {
            var r = new byte[Demon.MinRow];
            U16(U16(r, 0x14, 40), 0x16, 20);
            for (int i = 0; i < 5; i++) U16(r, 0x1A + i * 2, 5);
            (r[2], r[3]) = (1, (byte)level);
            return r;
        }
        var (young, grown) = (Row(1, 2), Row(2, 6));
        young[0x29] = 5;
        U16(young, 0x2A, 2);
        U16(grown, 0x3C, 9);
        return new() { Roster = Tables(Table((Demon.MinRow, Join(new[] { new byte[Demon.MinRow], young, grown })), (168, new byte[504]))) };
    }

    [Fact]
    public void A_new_game_starts_with_every_list_already_sorted()
    {
        // 0x002CF308, the same in all the save states of the original (P+0x1EC18): the stock from the strongest, the quests from the most recent.
        var game = new Playthrough();
        Assert.Equal(((int)SortKey.Level, (int)SortKey.Time, (int)SortKey.Race), (game.Sorts[Playthrough.StockSlot], game.Sorts[QuestLog.SortSlot], game.Sorts[Playthrough.LineageSlot]));
        foreach (int slot in new[] { Shelving.Skills, Shelving.Expendables, Shelving.Valuables, Shelving.Apps }.Concat(Enumerable.Range(5, 7)))
            Assert.Equal((int)Shelving.KeysOf(slot)[0], game.Sorts[slot]);
        game.Sorts[Playthrough.StockSlot] = 0x83;
        SortMenu.Forget(game.Sorts);
        Assert.Equal(2, game.Sorts[Playthrough.StockSlot]);
        Assert.False(game.Sorts.ContainsKey(20));
    }

    [Fact]
    public void A_dismissed_demon_leaves_but_Flynn_never_does()
    {
        var game = New();
        game.Gather();
        var imp = game.Roster!.Follower(Imp);
        game.Enroll(imp);
        Assert.False(game.Dismiss(game.Hero));
        Assert.True(game.Dismiss(imp));
        Assert.False(game.Dismiss(imp));
        Assert.Equal(new[] { game.Hero }, game.Squad);
    }

    [Fact]
    public void A_demon_that_transforms_keeps_its_place_and_what_it_knew()
    {
        var game = Changing();
        game.Gather();
        var (young, other) = (game.Roster!.Follower(1), game.Roster.Follower(1));
        game.Enroll(young);
        game.Enroll(other);
        game.Post(young, 0);
        game.Post(young, 2);
        young.Skills = new[] { 3, 4, 5, 6 };
        Assert.Null(game.Evolve(young)); // at level 2 it is early
        young.Level = 5;
        var born = game.Evolve(young)!;
        Assert.Equal((2, 6), (born.Demon, born.Level));
        Assert.Equal(1, Assert.Single(born.Lineage).Value); // who was there before, once (0x001EC0CC)
        Assert.Equal(new[] { 9, 3, 4, 5 }, born.Skills);
        Assert.Equal(new[] { 6 }, born.Waiting); // there is no room: the player decides
        Assert.Equal(born, game.Posts[2]);
        Assert.Equal(1, Array.IndexOf(game.Squad, born));
        Assert.True(game.Ledger.ContainsKey(2));
        other.Level = 5;
        Assert.Null(game.Evolve(other)); // there is already one
    }

    /// <summary>The three seats next to Flynn: whoever arrives takes the first empty one, the Stock swaps them, a seat can stay empty and the save remembers it.</summary>
    [Fact]
    public void The_three_seats_beside_the_hero_are_chosen_by_who_plays()
    {
        var game = New();
        game.Gather();
        var imps = Enumerable.Range(0, 5).Select(_ => game.Roster!.Follower(Imp)).ToArray();
        game.Squad = game.Squad.Concat(imps.Take(4)).ToArray();
        Assert.Equal(imps.Take(3), game.Posts);
        Assert.True(game.Post(imps[3], 1)); // swap: whoever was there goes back to the stock
        Assert.Equal(new[] { imps[0], imps[3], imps[2] }, game.Posts);
        Assert.False(game.Post(imps[0], 2)); // it is already on the field, elsewhere
        Assert.False(game.Post(game.Hero!, 0));
        Assert.True(game.Post(imps[0], 0)); // the same demon in its own seat goes back to the stock
        Assert.Equal(new Burroughs.Battle.Fighter?[] { null, imps[3], imps[2] }, game.Posts);
        Assert.Equal(new[] { game.Hero, imps[3], imps[2] }, game.Afield); // and the empty one stays empty in battle too

        var again = New();
        again.Resume(game.Record(new(1)));
        Assert.Equal(new[] { -1, 4, 3 }, again.Posts.Select(p => Array.IndexOf(again.Squad, p)));

        imps[3].Hp = 0; // whoever has fallen goes back to the stock, the seat stays empty and nobody takes it by itself
        game.Bury();
        Assert.Equal(new[] { game.Hero, imps[2] }, game.Afield);
        Assert.False(game.Post(imps[3], 1)); // and as long as it is down it is not fielded
        imps[3].Hp = 1;
        Assert.True(game.Post(imps[3], 1));
        game.Squad = game.Squad.Append(imps[4]).ToArray();
        Assert.Equal(new[] { imps[4], imps[3], imps[2] }, game.Posts); // the new one fills the gap
        game.Squad = game.Squad.Where(f => f != imps[2]).ToArray();
        Assert.Equal(new[] { imps[4], imps[3], null }, game.Posts);
    }

    /// <summary>0x00333F9C: from 99 up the measure is that of 98, and whoever is below still learns.</summary>
    [Fact]
    public void At_ninety_nine_a_quest_still_teaches_the_demons()
    {
        var game = New();
        game.Gather();
        game.Squad = game.Squad.Append(game.Roster!.Follower(Imp)).ToArray();
        game.Hero!.Rise(99, game.Roster.Growth, new Burroughs.Battle.GameRandom(1));
        game.Hero.Hp = game.Hero.MaxHp;
        var gains = game.Study(new QuestPay(PayKind.Money, 0, 500, 5));
        Assert.Equal((game.Squad[1], 5), gains.Where(g => !g.Who.Hero).Select(g => (g.Who, g.Experience)).Single());
        Assert.Equal((99, 5L), (game.Hero.Level, game.Squad[1].Experience));
    }

    /// <summary>A battle, a level, a demon, HP not full; then the town and back, which for the playthrough means writing it and reopening it.</summary>
    [Fact]
    public void The_party_survives_the_town()
    {
        var game = New();
        Assert.Equal(0, game.Followers);
        game.Squad = game.Squad.Append(game.Roster!.Follower(Imp)).ToArray();
        game.Rise(3);
        (game.Hero!.Hp, game.Squad[1].Hp) = (7, 0);
        (game.Hero.Experience, game.Macca) = (42, 300);
        game.Give(1, 2);

        string file = Path.Combine(Path.GetTempPath(), $"smt4-{Guid.NewGuid():N}", "partita.json");
        try
        {
            game.Record(new(3)).Write(file);
            var again = New();
            again.Resume(SavedGame.Read(file));
            Assert.Equal((3, true, 300, 2), (again.Town!.Value, again.Playing, again.Macca, again.Bag[1]));
            Assert.Equal(new[] { ("Flynn", 3, 7), ("Imp", 3, 0) }, again.Squad.Select(f => (f.Name, f.Level, f.Hp)));
            Assert.Equal((42, 1), (again.Hero!.Experience, again.Followers)); // the fallen one is always with us
            again.Rest();
            Assert.All(again.Squad, f => Assert.Equal(f.MaxHp, f.Hp));
        }
        finally { if (Directory.Exists(Path.GetDirectoryName(file))) Directory.Delete(Path.GetDirectoryName(file)!, true); }
    }

    [Theory]
    [InlineData(1.0, true, true)]
    [InlineData(0.5, true, true)]
    [InlineData(0.4, true, false)] // the protagonist is below half
    [InlineData(1.0, false, true)] // one fallen out of two: it can be done
    public void The_automatic_save_wants_a_squad_on_its_feet(double hero, bool companion, bool fit)
    {
        var game = New().Begin();
        Fill(game);
        foreach (var f in game.Squad) f.Hp = f.Hero ? (int)Math.Ceiling(f.MaxHp * hero) : companion ? f.MaxHp : 0;
        Assert.Equal(fit, game.Fit);
    }

    /// <summary>F5, then one goes on and the automatic save is newer: both can be reopened. With the party in pieces the automatic one stays the earlier one.</summary>
    [Fact]
    public void The_automatic_save_never_hides_the_one_asked_for() => OnShelf((shelf, folder, warned) =>
    {
        var game = New().Begin();
        Fill(game);
        Assert.True(shelf.Store(SaveShelf.Auto, game.Record(new(1)), fit: false)); // the first time it is made anyway
        Assert.True(shelf.Store(SaveShelf.Kept, game.Record(new(2)), fit: false));
        File.SetLastWriteTimeUtc(Path.Combine(folder, "salvataggio.json"), DateTime.UtcNow.AddMinutes(-5));
        game.Macca = 777;
        Assert.True(shelf.Store(SaveShelf.Auto, game.Record(new(3)), fit: true));
        game.Macca = 1;
        Assert.False(shelf.Store(SaveShelf.Auto, game.Record(new(4)), fit: false));
        Assert.Equal(new[] { (SaveShelf.Auto, 3, 777), (SaveShelf.Kept, 2, 500) }, shelf.All().Select(s => (s.Name, s.Game.Place!.Town!.Value, s.Game.Macca)));
        Assert.Empty(warned);
    });

    /// <summary>A file that is damaged, incomplete or of another version gives a message, and the other opens all the same.</summary>
    [Theory]
    [InlineData("{}", "incomplete")]
    [InlineData("null", "empty")]
    [InlineData("{", "")]
    [InlineData("{\"Version\":2}", "version 2")]
    public void A_save_that_cannot_be_resumed_says_so(string text, string why) => OnShelf((shelf, folder, warned) =>
    {
        shelf.Store(SaveShelf.Kept, New().Begin().Record(new(2)), fit: true);
        File.WriteAllText(Path.Combine(folder, "automatico.json"), text);
        Assert.Equal(SaveShelf.Kept, Assert.Single(shelf.All()).Name);
        Assert.Contains(why, Assert.Single(warned));
    });

    [Fact]
    public void The_two_slots_are_apart_from_the_quick_save() => OnShelf((shelf, folder, warned) =>
    {
        var game = New().Begin();
        string first = SaveShelf.Slots[0], second = SaveShelf.Slots[1];
        Assert.Null(shelf.Find(second));
        Assert.True(shelf.Store(SaveShelf.Kept, game.Record(new(1)), fit: true));
        Assert.True(shelf.Store(second, game.Record(new(2)), fit: false)); // the party in pieces stops only the automatic one
        Assert.Equal((false, true), (shelf.Taken(first), shelf.Taken(second)));
        Assert.Equal((1, 2), (shelf.Find(SaveShelf.Kept)!.Game.Place!.Town, shelf.Find(second)!.Game.Place!.Town));
        Assert.Equal(new[] { second, SaveShelf.Kept }.OrderBy(n => n), shelf.All().Select(s => s.Name).OrderBy(n => n));

        // A damaged file cannot be reopened, but the slot shows as taken: whoever saves there must know.
        File.WriteAllText(Path.Combine(folder, first + ".json"), "{");
        Assert.Null(shelf.Find(first));
        Assert.True(shelf.Taken(first));
        Assert.Single(warned);
    });

    private static void OnShelf(Action<SaveShelf, string, List<string>> test)
    {
        string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var warned = new List<string>();
        try { test(new SaveShelf(folder, warned.Add), folder, warned); }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    /// <summary>The next playthrough inherits nothing, because it is another object.</summary>
    [Fact]
    public void A_new_game_starts_from_nothing()
    {
        var old = New();
        Fill(old);
        var next = New();
        Assert.Equal(Text(new Playthrough { Roster = Tables() }.Record(null)), Text(next.Record(null)));
        Assert.NotEqual(Text(old.Record(null)), Text(next.Record(null)));
        Assert.False(next.Underway);
        Assert.Equal((0, null, null, 0), (next.Duel, next.AfterBattle, next.Travel, next.Fallen.Count));
    }

    [Theory] // 0x00299874: law from 9 up, chaos from -9 down
    [InlineData(1, true, false, false)]
    [InlineData(2, false, true, false)]
    [InlineData(4, false, false, true)]
    [InlineData(7, true, true, true)]
    public void A_piece_of_the_other_side_does_not_fit(int sides, bool law, bool middle, bool chaos)
    {
        var row = new byte[168];
        (row[0], row[0x60]) = ((byte)'a', (byte)sides);
        var piece = Gear.Read(200, row);
        Assert.Equal((law, middle, middle, chaos), (piece.Suits(9), piece.Suits(8), piece.Suits(-8), piece.Suits(-9)));
    }

    [Fact]
    public void Affinities_show_once_a_demon_was_had_or_beaten()
    {
        EnemySheet Foe(int id, int listed, int kin)
        {
            var row = new byte[168];
            row[0x16] = (byte)listed; row[0x7C] = (byte)kin; row[0x7D] = (byte)(kin >> 8);
            return EnemySheet.Read(id, row);
        }
        var p = new Playthrough();
        Assert.False(p.Knows(Foe(70, 1, 0)));
        p.Beaten.Add(70);
        Assert.True(p.Knows(Foe(70, 1, 0)));
        Assert.True(p.Knows(Foe(71, 1, 70)));
        Assert.False(p.Knows(Foe(70, 0, 0))); // whoever is not in the list is never known
        p.Registered.Add(90);
        Assert.True(p.Knows(Foe(90, 1, 0)));
        Assert.True(p.Knows(Foe(335, 1, 801)));
    }

    [Fact]
    public void After_an_ending_only_what_was_chosen_comes_along()
    {
        var play = new Playthrough { Macca = 5000, AppPoints = 30 };
        play.Bag[3] = 7; play.Bag[900] = 1;
        foreach (int app in new[] { 46, 0x77, 0x7E }) play.Apps.Add(app);
        foreach (int flag in new[] { 33, 0x426, 0x452, 0x678, 0x800, 0xA20 }) play.Flags.Add(flag);
        play.Registered.Add(12); play.Beaten.Add(40); play.Fondness[12] = 350;

        var same = play.Reborn(Rebirth.Reincarnation);
        Assert.Equal((5000, 30, true, 0), (same.Macca, same.AppPoints, same.Cleared, same.Cycle));
        Assert.Equal(new[] { 3, 7 }, Assert.Single(same.Bag)); // relics and key items are not
        Assert.Equal(new[] { 0x77, 0x7E }, same.Apps);
        Assert.Equal(new[] { 0x410, 0x426, 0x466, 0x555, 0x556, 0x565, 0x678, 0x800 }, same.Flags.Order());
        Assert.Null(same.Place);
        Assert.Equal(new[] { 12, 350 }, Assert.Single(same.Fondness));

        var bare = play.Reborn(Rebirth.NewLife);
        Assert.Equal((0, 0), (bare.Macca, bare.AppPoints));
        Assert.Empty(bare.Bag);
        Assert.Empty(bare.Squad);
        Assert.Empty(bare.Fondness);
        Assert.Equal((12, 40), (Assert.Single(bare.Registered), Assert.Single(bare.Beaten!)));
        Assert.DoesNotContain(0x410, bare.Flags);

        var again = new Playthrough();
        again.Resume(bare);
        Assert.Equal((1, true), (again.Cycle, again.Playing));
        Assert.Equal(1, again.Record(null).Cycle);
        Assert.False(again.Record(null).Cleared); // from here on it is a playthrough like the others
    }

    [Fact]
    public void The_jailers_give_the_easy_level_and_an_ending_the_hard_one()
    {
        var play = new Playthrough();
        Assert.Equal(new[] { 0 }, play.Grades);
        Assert.False(play.Grade(2));
        play.Flags.Add(Playthrough.Expert);
        Assert.Equal(new[] { 0, 2 }, play.Grades);
        play.Flags.Add(Charon.Warned);
        Assert.Equal(new[] { 1, 0, 2 }, play.Grades);
        Assert.True(play.Grade(2));
        Assert.Equal(2, play.Difficulty);
        Assert.Equal(0, play.Deeds[(int)Deed.GivenUp]);
        Assert.True(play.Grade(1));
        Assert.False(play.Grade(1)); // it is already that one: one does not give up twice
        Assert.Equal(1, play.Deeds[(int)Deed.GivenUp]);
    }

    /// <summary>A file that can be read but not reopened is not offered, and this is said; the others stay.</summary>
    [Fact]
    public void A_save_that_reads_but_does_not_open_is_not_offered()
    {
        string folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            var said = new List<string>();
            var shelf = new SaveShelf(folder, said.Add, g => New().Resume(g));
            var good = New().Begin().Record(new(1));
            Assert.True(shelf.Store(SaveShelf.Auto, good, fit: true));
            Assert.True(shelf.Store(SaveShelf.Kept, good with { Bag = new[] { new[] { 20 } } }, fit: true)); // an incomplete pair
            Assert.Equal(SaveShelf.Auto, Assert.Single(shelf.All()).Name);
            Assert.Contains("damaged", Assert.Single(said));
            Assert.True(shelf.Taken(SaveShelf.Kept)); // it stays there: writing over it is asked first
        }
        finally { Directory.Delete(folder, true); }
    }

    private static string Text(SavedGame game) => JsonSerializer.Serialize(game);

    private static void Fill(Playthrough p)
    {
        p.Gather();
        p.Flags.Add(40);
        p.Beside.Add(2);
        p.Registered.Add(Imp);
        p.Beaten.Add(Imp);
        p.Fondness[Imp] = 5;
        p.Fallen.Add(Imp);
        p.Quests.Give(101, begins: true);
        p.Hoarded.Opened.Add(3);
        p.Seen.Add(20);
        p.Give(9, 4);
        (p.Macca, p.AppPoints, p.Leaning, p.Debt, p.Defeats, p.Ambush, p.Duel) = (500, 20, -1, 60, 2, 7, 8);
        (p.AfterBattle, p.Travel, p.OnArrival, p.Town) = ("e027_03", (10, 4, 1), "e001_01", 3);
    }

    /// <summary>Losing an encounter wanted by an event goes back to before the event: the flag it had raised is down again.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_a_game_begun_or_resumed_is_saved_and_going_back_does_not_change_it(bool begun)
    {
        var game = begun ? New().Begin() : New();
        Assert.Equal(begun, game.Playing);
        game.Rewind(game.Record(null));
        Assert.Equal(begun, game.Playing);
        game.Resume(game.Record(null));
        Assert.True(game.Playing);
    }

    [Fact]
    public void Paying_the_ferryman_undoes_everything_but_the_debt()
    {
        double now = 0;
        var game = new Playthrough(() => now) { Roster = Tables() };
        Fill(game);
        game.Flags.Add(Charon.Warned);
        Assert.True(game.Ease());
        var before = game.Record(new(null, 10, 4, new[] { 1f, 2, 3 }));
        var flags = game.Flags;

        now = 90;
        game.Flags.Add(41);
        (game.Hero!.Hp, game.Macca, game.Debt, game.Defeats) = (0, 1, 165, 3);
        game.Quests.End(101);
        game.Rewind(before);
        Assert.Same(flags, game.Flags); // the opened scenes always look at the same ones
        Assert.Equal((true, false), (game.Flags.Contains(40), game.Flags.Contains(41)));
        Assert.Equal((500, 165, 3, 90, 1), (game.Macca, game.Debt, game.Defeats, game.Seconds, game.Difficulty));
        Assert.Equal(game.Hero!.MaxHp, game.Hero.Hp);
        Assert.True(game.Quests.Is(101, 1));
        Assert.Null(game.Place);
    }

    /// <summary>0x003A68E0, 0x003A6BA4: every fifteen meters, depending on the Apps.</summary>
    [Fact]
    public void Walking_heals_who_has_the_app()
    {
        var game = New();
        game.Gather();
        var imp = game.Roster!.Follower(Imp);
        game.Squad = game.Squad.Append(imp).ToArray();
        var hero = game.Hero!;
        (hero.MaxHp, hero.MaxMp, hero.Hp, hero.Mp, imp.MaxHp, imp.MaxMp, imp.Hp, imp.Mp) = (200, 100, 50, 10, 100, 100, 10, 10);
        bool Fifteen() { for (int i = 0; i < 75; i++) if (game.Stroll(20)) return true; return game.Stroll(1) | game.Stroll(-1); }
        Assert.False(Fifteen()); // without the App nothing happens
        game.Apps.Add(104);
        Assert.True(Fifteen());
        Assert.Equal((54, 10, 10), (hero.Hp, hero.Mp, imp.Hp));
        game.Apps.Add(105);
        Assert.True(Fifteen());
        Assert.Equal((64, 10), (hero.Hp, imp.Hp));
        game.Apps.UnionWith(new[] { 107, 100 });
        Assert.True(Fifteen());
        Assert.Equal((74, 12, 15, 10), (hero.Hp, hero.Mp, imp.Hp, imp.Mp));
        (hero.Hp, imp.Hp) = (199, 0); // never beyond the maximum, and a fallen one stays down
        Assert.True(Fifteen());
        Assert.Equal((200, 0), (hero.Hp, imp.Hp));
        imp.Hp = 1;
        imp.Skills = imp.Skills.Append(455).ToArray();
        Assert.True(Fifteen());
        Assert.Equal(12, imp.Mp);
        hero.Hp = 0;
        Assert.False(Fifteen());
    }

    /// <summary>The same map opened twice, as it is when going through the town.</summary>
    [Fact]
    public void An_open_chest_stays_open_coming_back()
    {
        var game = New();
        var chest = new Treasure(5, 10, 2, Vector3.Zero, 0, TreasureKind.Chest, 0, 0, 0, 7, 0, "");
        Hoard Enter() => new Hoard(new[] { chest }, Array.Empty<TreasureLot>(), _ => 0, game.Flags, game.Hoarded) { Bag = game.Bag }.Enter(10);
        Assert.Equal(7, Enter().Take(chest));
        Assert.True(Enter().Opened(chest));
        Assert.Null(Enter().At(2, Vector3.Zero, 180));
        Assert.Equal(new[] { 5 }, game.Record(null).Hoarded!.Skip(2)); // and it ends up in the save
    }

    /// <summary>One raised and one lowered in the same step leave the count the same, but not the version.</summary>
    [Fact]
    public void Flags_know_when_they_change()
    {
        var flags = new FlagSet(new[] { 1, 2 });
        int was = flags.Version;
        flags.Add(1);
        flags.Remove(9);
        flags.UnionWith(new[] { 1, 2 });
        flags.Restore(new[] { 2, 1 });
        Assert.Equal(was, flags.Version); // nothing has changed
        flags.Add(3);
        flags.Remove(1);
        Assert.Equal(2, flags.Count);
        Assert.NotEqual(was, flags.Version);
        was = flags.Version;
        ISet<int> asSet = flags;
        asSet.Add(8);
        flags.Restore(new[] { 4 });
        flags.Clear();
        flags.Clear();
        Assert.Equal((was + 3, 0), (flags.Version, flags.Count));
    }

    /// <summary>Flynn falls in the first wave: in the second there are the same ones, and he is down. A new battle instead is fought by whoever is standing.</summary>
    [Fact]
    public void A_second_wave_keeps_the_hero_who_fell()
    {
        var game = new Playthrough { Roster = Tables() };
        game.Gather();
        var first = game.Into(false, Array.Empty<Burroughs.Battle.Fighter>());
        game.Hero!.Hp = 0;
        Assert.Same(first, game.Into(true, first));
        Assert.Contains(game.Into(true, first), f => f.Hero);
        Assert.Contains(game.Into(false, first), f => f.Hero); // in a new battle too: down, but there
    }

    [Fact]
    public void Estoma_Sword_lasts_three_hundred_metres_and_says_so_once()
    {
        var game = new Playthrough();
        Assert.False(game.TakeEstomaOver());
        game.Brandish();
        for (int i = 0; i < 300; i++) game.Stroll(100);
        Assert.False(game.EstomaOver);
        game.Stroll(1);
        Assert.False(game.Estoma);
        Assert.True(game.TakeEstomaOver());
        Assert.False(game.TakeEstomaOver());
    }

    [Fact]
    public void A_buyer_who_has_just_bought_wants_nothing_for_a_while_even_after_loading()
    {
        double now = 100;
        var game = new Playthrough(() => now);
        Assert.True(game.Rested(0));
        game.Rest(0, 15);
        var again = new Playthrough(() => now);
        again.Resume(game.Record(null));
        Assert.False(again.Rested(0));
        Assert.True(again.Rested(1));
        now += 15 * 60;
        Assert.True(again.Rested(0));
    }

    [Fact]
    public void A_stray_domain_comes_back_after_its_minutes_or_never()
    {
        double now = 0;
        var play = new Playthrough();
        play.Doze(3, 2); play.Doze(4, 0);
        var again = new Playthrough(clock: () => now);
        again.Resume(play.Record(null));
        Assert.Equal((true, false, false), (again.Dozes(3), again.Spent(3), again.Dozes(5)));
        Assert.Equal((false, true), (again.Dozes(4), again.Spent(4))); // this one is still there, but there is nothing left inside
        now = 120;
        Assert.False(again.Dozes(3));
        Assert.Null(play.Reborn(Rebirth.Reincarnation).Dens);
    }

    [Fact]
    public void After_a_drill_squad_and_bag_are_as_they_were()
    {
        var p = new Playthrough { Roster = Tables() };
        p.Gather();
        p.Bag[7] = 3;
        int hp = p.Squad[0].Hp;
        int macca = p.Macca = 90, level = p.Squad[0].Level;
        var back = p.Rehearse();
        p.Borrow(new DrillSheet(10, 5, Array.Empty<int>(), 33, 250, 0, new[] { 9, 9, 9, 9, 9 }, Array.Empty<int>(), new[] { 0, 0, 0 }, Array.Empty<int>(), new[] { (8, 2) }));
        Assert.Equal((33, 250, 250, 5, 2, false), (p.Squad.Single().Level, p.Squad[0].Hp, p.Squad[0].MaxHp, p.Macca, p.Bag[8], p.Bag.ContainsKey(7)));
        (p.Squad[0].Hp, p.Bag[8]) = (0, 5);
        back();
        Assert.Equal(level, p.Squad[0].Level);
        Assert.Equal((hp, 3, false, macca), (p.Squad[0].Hp, p.Bag[7], p.Bag.ContainsKey(8), p.Macca));
    }
}
