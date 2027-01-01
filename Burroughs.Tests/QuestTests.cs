using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using Burroughs.Events;
using Burroughs.Field;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Quests and the Gauntlet scanning a new place. Names and numbers are made up.</summary>
public class QuestTests
{
    [Fact]
    public void Burroughs_says_how_many_are_missing()
    {
        const int Wolf = 40, Ogre = 41, Claw = 300, Horn = 301;
        Quest Of(int number, QuestKind kind, params (QuestNeed, int, int)[] needs) => new(number, "", "", "", 2, false, default) { Kind = kind, Needs = needs };
        var hunt = Of(110, QuestKind.Hunt, (QuestNeed.Foe, Wolf, 2), (QuestNeed.Foe, Ogre, 1));
        var bring = Of(120, QuestKind.Delivery, (QuestNeed.Item, Claw, 3));
        var both = Of(121, QuestKind.Delivery, (QuestNeed.Item, Claw, 4), (QuestNeed.Item, Horn, 1), (QuestNeed.Item, Horn + 1, 1));
        var all = new[] { hunt, bring, both };
        var bag = new Dictionary<int, int>();
        var log = new QuestLog { Book = () => all };
        void Get(int item, int many = 1) { log.Found(item, bag.GetValueOrDefault(item), many); bag[item] = bag.GetValueOrDefault(item) + many; }
        Tally? Count() => log.Count(i => bag.GetValueOrDefault(i), _ => false);

        log.Slay(Wolf, all); Get(Claw);
        Assert.Null(Count()); // nobody has asked for them yet
        log.Begin(hunt); log.Give(bring);
        log.Slay(Wolf, all);
        Assert.Equal(new Tally(TallyKind.Demon, Wolf, 1), Count());
        Assert.Null(Count()); // said once
        log.Slay(Wolf, all);
        Assert.Equal(new Tally(TallyKind.Demon, Ogre, 1), Count()); // once the first are done, it tells of the others
        log.Slay(Wolf, all);
        Assert.Null(Count()); // extra ones do not count
        log.Slay(Ogre, all); Get(Claw);
        Assert.Null(Count()); // hunt over: its script speaks, and all the rest is silent

        Get(Claw);
        Assert.Equal(new Tally(TallyKind.Obtained, Claw, 0), Count());
        log.End(bring);
        log.Give(both);
        Get(Claw);
        Assert.Equal(new Tally(TallyKind.ItemTypes, Claw, 2), Count());
        Get(Horn);
        Assert.Equal(new Tally(TallyKind.Item, Horn + 1, 1), Count());
        Get(Horn + 1);
        Assert.Equal(new Tally(TallyKind.AllItems, Horn + 1, 0), Count());
    }

    /// <summary>A single pass, by number: the last one speaks, and a finished hunt silences whoever came before.</summary>
    [Fact]
    public void The_last_in_line_speaks()
    {
        const int Wolf = 40, Claw = 300;
        Quest Of(int number, QuestKind kind, QuestNeed need, int what, int many) => new(number, "", "", "", 2, false, default) { Kind = kind, Needs = new[] { (need, what, many) } };
        var bring = Of(110, QuestKind.Delivery, QuestNeed.Item, Claw, 3);
        var hunt = Of(120, QuestKind.Hunt, QuestNeed.Foe, Wolf, 2);
        var all = new[] { hunt, bring };
        int claws = 0;
        var log = new QuestLog { Book = () => all };
        log.Give(bring); log.Begin(hunt);
        void Both() { log.Slay(Wolf, all); log.Found(Claw, claws++, 1); }
        Both();
        Assert.Equal(new Tally(TallyKind.Demon, Wolf, 1), log.Count(_ => claws, _ => false));
        Both();
        Assert.Null(log.Count(_ => claws, _ => false));
    }

    [Theory]
    [InlineData(TallyKind.Demon, 1, 502000)]
    [InlineData(TallyKind.Demon, 5, 502004)]
    [InlineData(TallyKind.Demon, 10, 502005)]
    [InlineData(TallyKind.Demon, 7, 502008)]
    [InlineData(TallyKind.Item, 20, 502016)]
    [InlineData(TallyKind.ItemTypes, 2, 400063)]
    [InlineData(TallyKind.Obtained, 0, 502022)]
    public void Every_number_has_its_voice(TallyKind kind, int left, int voice) => Assert.Equal(voice, new Tally(kind, 1, left).Voice);

    [Fact]
    public void Words_go_to_their_place()
    {
        var said = new[] { "%s kinds of demon", "%s: %s left", "%s kinds of thing", "%s - %s left", "Got %s", "All" };
        string Say(TallyKind kind, int left) => new Tally(kind, 7, left).Text(said, d => $"demon{d}", i => $"%s{i}");
        Assert.Equal(new[] { "2 kinds of demon", "demon7: 3 left", "Got %s7", "All" }, new[] { Say(TallyKind.DemonTypes, 2), Say(TallyKind.Demon, 3), Say(TallyKind.Obtained, 0), Say(TallyKind.AllItems, 0) });
    }

    private static readonly Dictionary<int, int> Takes = new() { [0x061] = 1, [0x062] = 1, [0x063] = 1, [0x064] = 2, [0x067] = 0, [0x06B] = 0, [0x065] = 1, [0x06A] = 1, [0x276] = 2, [0x0E7] = 1, [0x0A9] = 2 };

    private static byte[] Row(int number, bool main, int mask, int prize, int amount, int lesson)
    {
        var r = new byte[436];
        void S(int at, int v) => BitConverter.GetBytes((ushort)v).CopyTo(r, at);
        S(0, number); r[7] = (byte)(main ? 1 : 0);
        Encoding.ASCII.GetBytes("Trova il gatto").CopyTo(r, 8);
        Encoding.ASCII.GetBytes("Oste").CopyTo(r, 0xB8);
        Encoding.ASCII.GetBytes("Un gatto\ngrigio").CopyTo(r, 0xE8);
        S(0x150, mask); S(0x154, prize); S(0x158, amount); S(0x15A, lesson);
        return r;
    }

    private static Quest[] Read(params byte[][] rows) => Quest.ReadAll(TbcrFile.Parse(Fake.Tbcr((436, rows.SelectMany(r => r).ToArray())))).ToArray();

    [Fact]
    public void A_quest_is_read_from_its_row()
    {
        var all = Read(Row(7, true, 8, 3, 500, 25), Row(9, false, 2, 1, 44, 0), new byte[436]);
        Assert.Equal(new Quest(7, "Trova il gatto", "Oste", "Un gatto\ngrigio", 8, true, new QuestPay(PayKind.Money, 0, 500, 25)) { Written = false }, all[0] with { Needs = Array.Empty<(QuestNeed, int, int)>(), Follows = Array.Empty<int>(), Terms = QuestTerms.None });
        Assert.Equal((1, false, 0), (all[1].Halves / 2, all[1].Main, all[1].First.Macca)); // the reward is another thing: that 44 is not money
        Assert.Equal(2, all.Length);
        Assert.Equal(31, all[0].First.Worth(127)); // it is truncated
        Assert.Equal(500, (all[0].First with { Percent = 0, Flat = 500 }).Worth(127)); // without a percentage the fixed figure counts
    }

    [Fact]
    public void The_menu_lists_the_known_quests_in_their_order_and_marks_the_new_ones()
    {
        byte[] Placed(int number, bool main, int order) { var r = Row(number, main, 2, 3, 1, 0); r[4] = (byte)order; return r; }
        var all = Read(Placed(1, true, 9), Placed(2, true, 3), Placed(3, true, 1), Placed(104, false, 7), Placed(105, false, 4));
        var log = new QuestLog();
        foreach (int q in new[] { 1, 2, 104, 105 }) log.Give(q, begins: true);
        Assert.Equal(new[] { 2, 1 }, log.Listed(all, main: true).Select(q => q.Number)); // 3 is not known yet
        Assert.Equal(new[] { 104, 105 }, log.Listed(all, main: false).Select(q => q.Number)); // these are ordered by number
        Assert.True(log.Fresh(1));
        log.Look(1);
        Assert.False(log.Fresh(1));
        Assert.True(log.Is(1, 1));
        log.End(2);
        Assert.True(log.Is(2, 3) && log.Fresh(2)); // finishing it is not enough: NEW goes away by looking at it
        var later = new QuestLog();
        later.Restore(log.Record());
        Assert.True(later.Fresh(2) && !later.Fresh(1));
    }

    [Fact]
    public void A_side_quest_says_what_it_wants_who_gives_it_and_when()
    {
        var r = Row(8, false, 2, 1, 2, 0);
        void S(int at, int v) => BitConverter.GetBytes((ushort)v).CopyTo(r, at);
        r[6] = 1;
        S(0x156, 21); S(0x16C, 2); S(0x16E, 77); r[0x170] = 1; S(0x184, 1); S(0x186, 40); r[0x188] = 3;
        S(0x19C, 1); S(0x19E, 35); S(0x1A2, 5); S(0x1A8, 90);
        var q = Read(r)[0];
        Assert.Equal((QuestKind.Hunt, (21, 2), 1, 35, 90), (q.Kind, (q.First.What, q.First.Many), q.Hall, q.After, q.Unless));
        Assert.Equal(new[] { (QuestNeed.Foe, 77, 1), (QuestNeed.Item, 40, 3) }, q.Needs);
        Assert.Equal(new[] { 5 }, q.Follows);
        Assert.True(q.Met(i => i == 40 ? 3 : 0, f => f == 77 ? 1 : 0));
        Assert.False(q.Met(_ => 2, _ => 1));
    }

    [Fact]
    public void A_quest_goes_from_known_to_ended()
    {
        var log = new QuestLog();
        bool[] Marks(int q) => Enumerable.Range(0, 6).Select(w => log.Is(q, w)).ToArray();
        log.End(3); // never started: it is not concluded
        Assert.DoesNotContain(true, Marks(3));
        log.Give(3, begins: false);
        Assert.Equal(new[] { true, false, false, false, false, false }, Marks(3));
        log.Begin(3);
        Assert.Equal(new[] { true, true, false, false, false, false }, Marks(3));
        log.End(3);
        Assert.Equal(new[] { true, false, true, true, true, false }, Marks(3));
    }

    private static Quest Side(int number, QuestKind kind, bool repeats = false, int halves = 2, QuestTerms? terms = null, int order = 0) =>
        new(number, $"q{number}", "", "", halves, false, default) { Kind = kind, Repeats = repeats, Counts = true, Order = order, Needs = new[] { (kind == QuestKind.Hunt ? QuestNeed.Foe : QuestNeed.Item, 40, 3) }, Terms = terms ?? QuestTerms.None };

    /// <summary>0x00348C20, 0x0028F15C, 0x00290410: deliveries start by themselves, of the hunts one is kept, and dropping it makes the prey forgotten.</summary>
    [Fact]
    public void Only_one_hunt_at_a_time_and_only_if_taken()
    {
        var (hunt, other, delivery) = (Side(103, QuestKind.Hunt), Side(104, QuestKind.Hunt), Side(101, QuestKind.Delivery));
        int wiped = 0;
        var log = new QuestLog { Wipe = () => wiped++ };
        foreach (var q in new[] { hunt, other, delivery }) log.Give(q);
        Assert.Equal((false, false, true, 0), (log.Is(103, 1), log.Is(104, 1), log.Is(101, 1), log.Active));
        log.Slay(40, new[] { hunt });
        Assert.Equal(0, log.Beaten(103, 40)); // not taken: it does not count
        Assert.True(log.Begin(hunt));
        Assert.False(log.Begin(other));
        log.Slay(40, new[] { hunt });
        Assert.Equal((103, 1), (log.Active, log.Beaten(103, 40)));
        var later = new QuestLog();
        later.Restore(log.Record());
        Assert.Equal(103, later.Active);
        log.Abandon();
        Assert.Equal((0, false, true, 0, 2), (log.Active, log.Is(103, 1), log.Is(103, 0), log.Beaten(103, 40), wiped));
        Assert.True(log.Begin(other));
        log.End(other);
        Assert.Equal((0, true), (log.Active, log.Is(104, 3)));
    }

    /// <summary>0x0029025C: the note is there from when the story has moved on, and for a side quest that is not a delivery only while it is in progress.</summary>
    [Fact]
    public void The_note_opens_when_the_story_moves_on()
    {
        var (hunt, main) = (Side(103, QuestKind.Hunt), Side(10, QuestKind.Delivery) with { Main = true, Counts = false });
        var log = new QuestLog();
        log.Give(10, begins: false);
        log.Give(hunt);
        Assert.Equal(new[] { QuestLeaf.Info }, log.Leaves(main));
        log.Advance(10);
        log.Advance(103);
        Assert.Equal(new[] { QuestLeaf.Info, QuestLeaf.Note }, log.Leaves(main));
        Assert.Equal(new[] { QuestLeaf.Info }, log.Leaves(hunt));
        log.Begin(hunt);
        Assert.Equal(new[] { QuestLeaf.Info, QuestLeaf.Brief, QuestLeaf.Note }, log.Leaves(hunt));
        var (sent, late) = (Side(101, QuestKind.Delivery), Side(350, QuestKind.Delivery));
        log.Restore(new(new[] { new[] { 101, 29 }, new[] { 350, 29 } }, Array.Empty<int[]>())); // done and concluded
        Assert.Equal(new[] { QuestLeaf.Info }, log.Leaves(sent));
        Assert.Equal(new[] { QuestLeaf.Info, QuestLeaf.Brief }, log.Leaves(late));
        log.Give(10, begins: false); // given again, it starts over
        Assert.Equal(new[] { QuestLeaf.Info }, log.Leaves(main));
    }

    /// <summary>Saves from when hunts all started by themselves.</summary>
    [Fact]
    public void An_old_save_keeps_only_its_first_hunt()
    {
        var quests = new[] { Side(103, QuestKind.Hunt), Side(104, QuestKind.Hunt), Side(101, QuestKind.Delivery) };
        var log = new QuestLog();
        foreach (var q in quests) log.Give(q.Number, begins: true);
        log.Settle(quests);
        Assert.Equal((103, true, false, true), (log.Active, log.Is(103, 1), log.Is(104, 1), log.Is(101, 1)));
    }

    /// <summary>Quests that arrived with downloadable content cannot be taken in a Domain (0x0028F660).</summary>
    [Fact]
    public void TheAddedOnesWaitOutsideADomain()
    {
        var log = new QuestLog();
        Quest Of(int number, QuestKind kind) => new(number, "", "", "", 2, false, default) { Kind = kind };
        var (added, plain) = (Of(351, QuestKind.Added), Of(361, QuestKind.Hunt));
        bool None(int flag) => false;
        Assert.True(log.Takes(added, None));
        Assert.False(log.Takes(added, None, true));
        Assert.True(log.Takes(plain, None, true));
        Assert.Equal((QuestBadge.Closed, QuestInk.Faded), log.BadgeOf(added, None, _ => 0, deep: true));
        Assert.Equal((5, QuestTalk.Refused), (log.HelpOf(added, None, true), log.Talks(added, None, 99, true).Talk));
    }

    /// <summary>0x001AF748, 0x002906A8 and 0x001AFEE0.</summary>
    [Fact]
    public void The_list_says_how_each_quest_stands()
    {
        var log = new QuestLog();
        var (hunt, hard, delivery, story) = (Side(103, QuestKind.Hunt), Side(104, QuestKind.Hunt, halves: 6), Side(101, QuestKind.Delivery), new Quest(5, "", "", "", 2, true, default) { Kind = QuestKind.Hunt });
        foreach (var q in new[] { hunt, hard, delivery, story }) log.Give(q);
        log.Begin(story);
        Func<int, bool> none = _ => false;
        QuestBadge Badge(Quest q, int owned = 0, Func<int, bool>? flag = null) => log.BadgeOf(q, flag ?? none, _ => owned).Badge;
        Assert.Equal((QuestBadge.None, QuestBadge.Active, QuestBadge.None, QuestBadge.Delivery), (Badge(hunt), Badge(story), Badge(delivery, 2), Badge(delivery, 3)));
        Assert.Equal((1, 0, 0), (log.HelpOf(hunt, none), log.HelpOf(story, none), log.HelpOf(delivery, none)));
        Assert.Equal(((false, QuestTalk.Accept), (true, QuestTalk.Accept), (false, QuestTalk.Accept)), (log.Talks(hunt, none, 1), log.Talks(hard, none, 19), log.Talks(hard, none, 20)));
        log.Begin(hunt);
        Assert.Equal((QuestBadge.Taken, QuestBadge.Hold, 0, 6), (Badge(hunt), Badge(story), log.HelpOf(hunt, none), log.HelpOf(story, none)));
        Assert.Equal((QuestTalk.Abandon, QuestTalk.Replace, QuestTalk.Delivered), (log.Talks(hunt, none, 1).Talk, log.Talks(hard, none, 99).Talk, log.Talks(delivery, none, 1).Talk));
        bool Split(int f) => f == 0x223; // the story has taken a path: whoever is on none is closed
        Assert.Equal((QuestBadge.Closed, QuestBadge.Undeliverable, QuestTalk.Refused), (Badge(hard, flag: Split), Badge(delivery, 3, Split), log.Talks(hard, Split, 99).Talk));
        log.End(hunt);
        log.End(delivery);
        Assert.Equal((QuestBadge.Done, 3, QuestTalk.Completed), (Badge(hunt), log.HelpOf(hunt, none), log.Talks(hunt, none, 1).Talk));
        Assert.Equal((QuestBadge.Done, QuestTalk.Completed), (Badge(delivery, 3), log.Talks(delivery, none, 1).Talk));
    }

    [Theory]
    [InlineData(1, -9, true)] [InlineData(1, -8, false)] [InlineData(2, 9, true)] [InlineData(3, 9, false)] [InlineData(3, 0, true)] [InlineData(5, 799, false)]
    public void Some_quests_look_at_which_side_Flynn_takes(int side, int leaning, bool offered)
    {
        var log = new QuestLog { Leaning = () => leaning };
        var q = Side(120, QuestKind.Hunt, terms: QuestTerms.None with { Side = side, Rivals = new[] { 121 } });
        Assert.Equal(offered, log.Offers(q, q.Hall, _ => false));
        log.Begin(121); log.End(121);
        Assert.False(log.Offers(q, q.Hall, _ => false)); // the other one is already done
    }

    /// <summary>The comparisons of 0x0032ACB8.</summary>
    [Fact]
    public void The_side_quests_can_be_sorted()
    {
        var log = new QuestLog();
        var all = new[] { Side(1, QuestKind.Delivery, order: 1), Side(2, QuestKind.Hunt, halves: 4, order: 2), Side(3, QuestKind.Hunt, repeats: true, order: 3), Side(4, QuestKind.Hunt, order: 4) };
        foreach (var q in all) log.Give(q);
        log.Begin(all[3]); log.End(all[3]);
        int[] By(SortKey key, bool rising = true) => log.Sorted(all, key, rising).Select(q => q.Number).ToArray();
        Assert.Equal(new[] { 1, 2, 3, 4 }, By(SortKey.Time));
        Assert.Equal(new[] { 4, 3, 2, 1 }, By(SortKey.Time, rising: false));
        Assert.Equal(new[] { 2, 3, 4, 1 }, By(SortKey.Sort));
        Assert.Equal(new[] { 3, 4, 1, 2 }, By(SortKey.Difficulty));
        Assert.Equal(new[] { 1, 2, 3, 4 }, By(SortKey.Incomplete));
        Assert.Equal(new[] { 3, 1, 2, 4 }, By(SortKey.Repeatable));
    }

    private static int Until(Inquiry ask, Func<bool> what) { int n = 0; while (!what()) { ask.Step(); Assert.True(++n < 200); } return n; }

    [Fact]
    public void A_menu_asks_in_the_message_window()
    {
        var ask = new Inquiry();
        int said = -9;
        void Begin(bool waits, bool last = true) => ask.Ask(new[] { new DialoguePage("", "Sicuro?", 0) }, new[] { "Si", "No" }, 0, a => said = a, waits, last);
        Begin(waits: true);
        Until(ask, () => ask.Listens);
        Assert.Null(ask.Stage.Choice); // the sentence waits for the button
        ask.Press();
        Until(ask, () => ask.Stage.Choice is { Ready: true });
        ask.Press();
        Until(ask, () => !ask.Busy);
        Assert.Equal(0, said);
        Begin(waits: false);
        Until(ask, () => ask.Stage.Choice is { Ready: true }); // this one does not
        ask.Back();
        Until(ask, () => !ask.Busy);
        Assert.Equal(1, said);
        Begin(waits: false, last: false);
        Until(ask, () => ask.Stage.Choice is { Ready: true });
        ask.Back();
        Until(ask, () => !ask.Busy);
        Assert.Equal(-1, said);
        ask.Ask(new[] { new DialoguePage("", "Fatto.", 0) }, Array.Empty<string>(), 0, _ => said = 7);
        Until(ask, () => ask.Listens);
        ask.Press();
        Until(ask, () => !ask.Busy);
        Assert.Equal(7, said);
    }

    /// <summary>0x001964C0.</summary>
    [Fact]
    public void Abandoned_shakes_then_lets_go()
    {
        var drop = new QuestDrop(Side(103, QuestKind.Hunt));
        int steps = 0;
        while (!drop.Lands) { drop.Press(); drop.Step(); steps++; }
        Assert.Equal((43, 0), (steps, drop.Slide));
        Assert.Equal(0, drop.Turn, 3); // it starts rotated by 0.2088 and ends up straight
        drop.Step();
        drop.Press();
        for (int i = 0; i < 6; i++) drop.Step();
        Assert.True(drop.Gone);
    }

    /// <summary>0x00333DA8: whoever redoes a quest gets the second reward, if there is one.</summary>
    [Fact]
    public void Done_again_a_quest_pays_its_second_prize()
    {
        var r = Row(8, false, 2, 3, 300, 5);
        Assert.Equal(300, Read(r)[0].Pay(true).Macca);
        BitConverter.GetBytes((ushort)3).CopyTo(r, 0x160); BitConverter.GetBytes((ushort)30).CopyTo(r, 0x164); BitConverter.GetBytes((ushort)2).CopyTo(r, 0x166);
        var q = Read(r)[0];
        var earned = new List<int>();
        var stage = new EventStage { Quests = new Dictionary<int, Quest> { [8] = q }, Earn = earned.Add };
        for (int i = 0; i < 2; i++)
        {
            stage.Log.Begin(8);
            var script = Run(stage, 0x063, 8);
            for (int n = 0; n < 200 && script.Step(); n++) { stage.Tick(); stage.Press(); }
        }
        Assert.Equal(new[] { 300, 30 }, earned);
    }

    /// <summary>0x00333910 and 0x0028EFE0.</summary>
    [Fact]
    public void An_unwritten_task_is_told_from_what_it_asks()
    {
        var r = Row(8, false, 2, 1, 2, 0);
        void S(int at, int v) => BitConverter.GetBytes((ushort)v).CopyTo(r, at);
        S(0x16C, 1); S(0x16E, 40); S(0x170, 3); S(0x174, 2); S(0x176, 77); S(0x178, 1);
        var q = Read(r)[0];
        Assert.Equal((19, 47, 23), (q.Phrase, (q with { Needs = q.Needs.Reverse().ToArray() }).Phrase, (q with { Kind = QuestKind.Hunt }).Phrase));
        string Word(int code, int at) => q.Word(code, at, i => $"cosa{i}", d => $"demone{d}");
        Assert.Equal(new[] { "cosa40", "3", "", "demone77", "1", "", "" }, new[] { Word(0x72, 1), Word(0x78, 1), Word(0x73, 1), Word(0x73, 2), Word(0x78, 2), Word(0x72, 3), Word(0x72, 0) });
        r[7] = 0x10;
        Assert.Null(Read(r)[0].Phrase);
    }

    /// <summary>0x00333EAC: from three to eight draws, six items at most; an empty slot with its weight makes the roll lost.</summary>
    [Fact]
    public void A_lot_is_drawn_again_and_again()
    {
        var lot = new QuestLot("sacco", new[] { (1, 35), (0, 5), (9, 0), (2, 60) });
        Func<int, int> Dice(params int[] rolls) { var left = new Queue<int>(rolls); return upTo => { int roll = left.Dequeue(); Assert.InRange(roll, 0, upTo); return roll; }; }
        Assert.Equal(new[] { 1, 2 }, lot.Draw(Dice(0, 34, 35, 40)));
        Assert.Equal(new[] { 2, 2, 2, 2, 2, 2 }, lot.Draw(Dice(5, 99, 99, 99, 99, 99, 99, 99, 0)));
        var pay = new QuestPay(PayKind.Lot, 0, 1, 5);
        Assert.Equal(new[] { (1, 1), (1, 1) }, pay.Goods(new[] { lot }, Dice(0, 0, 39, 0)));
        Assert.Empty(pay.Goods(Array.Empty<QuestLot>(), Dice()));
    }

    private static Script Run(EventStage stage, int command, params int[] with)
    {
        var code = with.Reverse().Select(v => (Op.PushIS, (ushort)v, 0u)).Append((Op.Comm, (ushort)command, 0u)).Append((Op.End, (ushort)0, 0u)).ToArray();
        return new(Flw0File.Parse(Fake.Flw0("prova", Array.Empty<int>(), code)), "prova", stage, new Shared(), Takes);
    }

    private static EventStage Stage(params Quest[] quests) => new() { Quests = quests.ToDictionary(q => q.Number) };

    [Fact]
    public void The_sheet_slides_in_waits_and_slides_out()
    {
        var stage = Stage(new Quest(7, "a", "b", "c", 1, true, default));
        var script = Run(stage, 0x065, 7);
        for (int i = 0; i < 60; i++) { Assert.True(script.Step()); stage.Tick(); }
        Assert.Equal(0, stage.Sheet!.Slide);
        stage.Press();
        int left = 0;
        while (script.Step()) { stage.Tick(); Assert.True(++left < 20); }
        Assert.Null(stage.Sheet);
    }

    /// <summary>A quest moves forward only once, and the script waits until the card, open on the new note, is closed (0x002231FC, 0x0031C418).</summary>
    [Theory]
    [InlineData(0x06A, 2)]
    [InlineData(0x276, 4)]
    public void A_quest_that_goes_on_shows_its_new_note(int command, int step)
    {
        var stage = Stage(new Quest(7, "a", "b", "c", 1, true, default));
        stage.Noted = (_, at) => new DialoguePage("", $"nota {at}", 0);
        stage.Log.Begin(7);
        var script = command == 0x276 ? Run(stage, command, 7, 4) : Run(stage, command, 7);
        for (int i = 0; i < 60; i++) { Assert.True(script.Step()); stage.Tick(); }
        Assert.Equal((step, $"nota {step}"), (stage.Log.StepOf(7), stage.Sheet!.Page.Text));
        Assert.True(stage.Leaf(1));
        stage.Press(); // while it is turning it cannot be closed
        for (int i = 0; i < 20; i++) { Assert.True(script.Step()); stage.Tick(); }
        Assert.Equal((0, 0), (stage.Sheet.Tab, stage.Sheet.Fold));
        stage.Press();
        for (int i = 0; i < 20 && script.Step(); i++) stage.Tick();
        Assert.Null(stage.Sheet);
        Assert.Equal(step, stage.Log.StepOf(7));
    }

    [Fact]
    public void An_ended_quest_pays_once_and_only_after_the_tally()
    {
        int purse = 0, paid = 0, tallies = 0;
        bool closed = false;
        var stage = new EventStage { Quests = new Dictionary<int, Quest> { [7] = new(7, "a", "b", "c", 1, true, new QuestPay(PayKind.Money, 0, 500, 25)) }, Earn = m => purse += m, Paid = _ => paid++, Tally = _ => { tallies++; return () => closed; } };
        stage.Log.Begin(7);
        var who = Run(stage, 0x0A9, 40, 0);
        while (who.Step()) stage.Tick();
        Assert.Single(stage.Shown);
        var script = Run(stage, 0x063, 7);
        int steps = 0;
        while (script.Step())
        {
            stage.Tick();
            if (stage.Ended != null) Assert.Empty(stage.Shown); // whoever was there disappears until the count is over
            Assert.Equal(0, purse);
            if (stage.Ended is { Age: 200 }) { Assert.False(stage.Ended.Gone); stage.Press(); } // it waits for A, without limit
            if (steps++ > 300) closed = true;
            Assert.True(steps < 400);
        }
        Assert.Equal(1, tallies);
        Assert.Equal((500, 1, true), (purse, paid, stage.Log.Is(7, 4)));
        Assert.Single(stage.Shown);
    }

    [Fact]
    public void The_complete_band_ignores_a_press_until_the_flash_is_over()
    {
        var stage = new EventStage { Quests = new Dictionary<int, Quest> { [7] = new(7, "a", "b", "c", 1, true, new QuestPay(PayKind.Money, 0, 500, 25)) } };
        stage.Reward(7);
        var band = stage.Ended!;
        while (band.Age < QuestEnd.Listens) { stage.Press(); stage.Tick(); }
        Assert.Equal((QuestEnd.Tall, 0, 0), band.Strip);
        stage.Press();
        for (int i = 0; i < QuestEnd.Shuts; i++) { Assert.False(band.Gone); stage.Tick(); }
        Assert.True(band.Gone);
    }

    /// <summary>The fake phrases of QuestSys.mbm: each one says its number and what is put into it.</summary>
    private static Dictionary<int, DialoguePage[]> Said() => new[] { 8, 9, 10, 12, 16, 58, 59 }.ToDictionary(n => n, n => new[] { new DialoguePage("", $"{n} {{what}} {{many}}", 0) })
        .Append(new(11, new[] { new DialoguePage("", "Si\nNo", 0) })).ToDictionary(p => p.Key, p => p.Value);

    /// <summary>Closes a quest with 063, answering the questions with the given entries.</summary>
    private static (int Answer, List<string> Told) Close(EventStage stage, int number, params int[] choices)
    {
        var told = new List<string>();
        var left = new Queue<int>(choices);
        var script = Run(stage, 0x063, number);
        StageMessage? last = null;
        for (int n = 0; script.Step(); n++)
        {
            Assert.True(n < 3000);
            if (stage.Message is { } m && m != last) told.Add((last = m).Page.Text);
            stage.Tick();
            if (stage.Choice is { Lettered: true, Chosen: 0 } && left.Count > 0) for (int i = left.Dequeue(); i > 0; i--) stage.Move(1);
            stage.Press();
        }
        return (script.Answered, told);
    }

    private static (EventStage Stage, Dictionary<int, int> Bag, HashSet<int> Squad, List<int> Purse) Closing(params Quest[] quests)
    {
        var (bag, squad, purse) = (new Dictionary<int, int>(), new HashSet<int>(), new List<int>());
        var stage = new EventStage
        {
            Quests = quests.ToDictionary(q => q.Number), Notices = Said(), Count = i => bag.GetValueOrDefault(i), Give = (i, n) => bag[i] = bag.GetValueOrDefault(i) + n, Follows = squad.Contains,
            Release = d => squad.Remove(d), ThingOf = i => $"cosa{i}", DemonOf = d => $"demone{d}", Earn = purse.Add,
        };
        foreach (var q in quests) stage.Log.Give(q.Number, begins: q.Kind == QuestKind.Delivery);
        return (stage, bag, squad, purse);
    }

    private static Quest Asking(int number, QuestKind kind, params (QuestNeed, int, int)[] needs) => new(number, $"q{number}", "", "", 2, false, new QuestPay(PayKind.Money, 0, 70, 0)) { Kind = kind, Needs = needs };

    /// <summary>0x00213B24: without the things it answers 0; saying no answers 2 and nothing is touched; with all yes they are taken away and it answers 1.</summary>
    [Fact]
    public void Handing_things_to_someone_asks_for_each_and_takes_them()
    {
        var (stage, bag, squad, purse) = Closing(Asking(155, QuestKind.Delivery, (QuestNeed.Item, 40, 1), (QuestNeed.Item, 41, 3), (QuestNeed.Foe, 77, 1)));
        (bag[40], bag[41]) = (1, 5);
        Assert.False(stage.Fulfilled(155));
        Assert.Equal(0, Close(stage, 155).Answer);
        squad.Add(77);
        Assert.True(stage.Fulfilled(155));
        var (answer, told) = Close(stage, 155, 0, 1);
        Assert.Equal((2, 1, 5, true), (answer, bag[40], bag[41], stage.Log.Is(155, 1)));
        Assert.Equal(new[] { "8 cosa40 1", "9 cosa41 3" }, told.Take(2));
        Assert.StartsWith("12", told[^1]);
        Assert.Empty(purse);
        (answer, told) = Close(stage, 155);
        Assert.Equal((1, 0, 2, 0, true), (answer, bag[40], bag[41], squad.Count, stage.Log.Is(155, 3)));
        Assert.Equal("10 demone77 1", told[2]);
        Assert.StartsWith("59", told[3]);
        Assert.Equal(new[] { 70 }, purse);
    }

    /// <summary>0x00251100: whoever is escorted must be alive; and a taken quest, once closed, discards those of the opposite path (0x00333C6C).</summary>
    [Fact]
    public void An_escort_ends_only_with_the_guest_alive_and_shuts_the_other_road()
    {
        var (stage, _, _, _) = Closing(Asking(161, QuestKind.Escort), Asking(162, QuestKind.Errand) with { Terms = QuestTerms.None with { Rivals = new[] { 161 } } });
        Assert.True(stage.Log.Begin(stage.Quests[161]));
        Assert.Equal(0, Close(stage, 161).Answer);
        stage.Log.Escorted = (300, 0);
        Assert.False(stage.Fulfilled(161));
        stage.Log.Escorted = (300, 12);
        var (answer, told) = Close(stage, 161);
        Assert.Equal((1, false, true), (answer, stage.Log.Is(162, 0), stage.Log.Is(161, 3)));
        Assert.StartsWith("16", Assert.Single(told));
        Assert.Null(stage.Log.Escorted);
    }

    /// <summary>067 (0x00223090) says so, then leaves them; and whoever waits for the permission of 018 does not start their script (0x002904EC).</summary>
    [Fact]
    public void Giving_up_is_told_and_some_quests_mind_only_when_allowed()
    {
        var quest = Asking(211, QuestKind.Escort) with { Quits = "e711_05", Waits = true };
        var stage = new EventStage { Quests = new Dictionary<int, Quest> { [211] = quest }, Notices = new Dictionary<int, DialoguePage[]> { [2] = new[] { new DialoguePage("", "{0} lasciato", 0) } } };
        Assert.False(Run(stage, 0x067).Step()); // nobody to leave
        stage.Log.Begin(quest);
        Assert.Null(stage.Log.Quitting(quest));
        stage.Log.Minds(211, true);
        Assert.Equal("e711_05", stage.Log.Quitting(quest));
        Assert.Equal("e711_05", (quest with { Waits = false }).Quits);
        var script = Run(stage, 0x067);
        string? told = null;
        for (int n = 0; script.Step(); n++) { Assert.True(n < 400); told ??= stage.Message?.Page.Text; Assert.Equal(211, stage.Log.Active); stage.Tick(); stage.Press(); }
        Assert.Equal(("q211 lasciato", 0), (told, stage.Log.Active));
    }

    /// <summary>06B (0x002F6038): between two allies and Burroughs, who has two chances in four.</summary>
    [Fact]
    public void Whoever_is_beside_may_wake_Flynn()
    {
        int Ask(int roll, params int[] beside)
        {
            var stage = new EventStage { Beside = beside.ToList(), Dice = upTo => { Assert.Equal(beside.Length + 1, upTo); return roll; } };
            var s = Run(stage, 0x06B);
            while (s.Step()) { }
            return s.Answered;
        }
        Assert.Equal(new[] { 4, 3, 2, 2 }, Enumerable.Range(0, 4).Select(n => Ask(n, 4, 3)));
        Assert.Equal(2, Ask(0));
    }

    /// <summary>In a hunt a demon counts as beaten, in a delivery as being with us: and 064 with question 5 knows it (0x0029923C).</summary>
    [Fact]
    public void Whether_all_is_there_is_answered_to_scripts()
    {
        var (stage, bag, squad, _) = Closing(Asking(103, QuestKind.Hunt, (QuestNeed.Foe, 9, 2)), Asking(121, QuestKind.Delivery, (QuestNeed.Foe, 9, 1)));
        int Ask(int number) { var s = Run(stage, 0x064, number, 5); while (s.Step()) { } return s.Answered; }
        stage.Log.Begin(stage.Quests[103]);
        squad.Add(9);
        Assert.Equal((0, 1, 0), (Ask(103), Ask(121), Ask(999)));
        squad.Clear();
        for (int i = 0; i < 2; i++) stage.Log.Slay(9, stage.Quests.Values);
        Assert.Equal((1, 0), (Ask(103), Ask(121)));
    }

    [Fact]
    public void The_gauntlet_scans_then_the_screen_goes_dark_and_comes_back()
    {
        var sounds = new List<int>();
        var stage = new EventStage { Sound = sounds.Add };
        int placed = 0;
        stage.Straightens = () => placed++;
        var script = Run(stage, 0x0E7, 0);
        for (int i = 0; i < StageScan.Waits; i++) { Assert.True(script.Step()); Assert.Null(stage.Scan); stage.Tick(); }
        Assert.Equal((1, 0), (placed, sounds.Count)); // twenty-two steps still, and meanwhile it is put back in its place
        var dark = new List<float>();
        while (script.Step())
        {
            if (dark.Count < StageScan.Lasts && stage.Scan is { } now) Assert.Equal((Math.Max(0, 320 - 40 * dark.Count), ((dark.Count + 1) / 4 + 5) % 8), (now.Aside, now.Lights[1].Soft));
            if (dark.Count < StageScan.Lasts) Assert.Equal((dark.Count, StageScan.Pose), (stage.Scan!.Age, stage.Pose!.Value.Number));
            stage.Tick();
            dark.Add(stage.Curtain);
            Assert.True(dark.Count < 400);
        }
        Assert.Equal(5, sounds.Count);
        Assert.Equal(0, dark[StageScan.Lasts - 1]);
        Assert.Contains(1f, dark);
        Assert.Null(stage.Scan);
        for (int i = 0; i < 12; i++) stage.Tick();
        Assert.Equal(0, stage.Curtain);
    }

    [Fact]
    public void The_scan_that_asks_for_it_leaves_the_screen_dark() // e070_01 in the original: black from the end of the scan until 008
    {
        var stage = new EventStage();
        var script = Run(stage, 0x0E7, 1);
        for (int i = 0; i < 400 && script.Step(); i++) stage.Tick();
        for (int i = 0; i < 30; i++) stage.Tick();
        Assert.Null(stage.Scan);
        Assert.Equal(1, stage.Curtain);
    }

    [Fact]
    public void The_scan_camera_ends_behind_the_shoulder()
    {
        var at = new Vector3(100, 10, -50);
        var shot = new ScanShot(at, 90, new Vector3(-300, 200, 0), at);
        int steps = 0;
        while (!shot.Over) { shot.Step(); steps++; }
        Assert.Equal(30 + 90 + 10 + 80 + 15 + 105 + 6, steps);
        Assert.Equal(at + Turn.Forward(90 - 165) * 120 + new Vector3(0, 150, 0), shot.Eye);
        Assert.Equal(at + Turn.Forward(90 - 18) * 350 + new Vector3(0, 140, 0), shot.Look);
        var still = shot.Eye;
        shot.Step();
        Assert.Equal(still, shot.Eye);
    }
}
