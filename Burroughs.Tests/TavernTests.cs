using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Burroughs.Events;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Where quests are taken: the blackboard, the chats, the deliveries, the hunts. Names and numbers are made up, except the event flags.</summary>
public class TavernTests
{
    private const int Yarn = 40, Wolf = 9;

    private static Quest Fetch(int number, params (int Item, int Many)[] needs) => new(number, $"q{number}", "", "", 1, false, new QuestPay(PayKind.Item, 7, 2, 0))
        { Hall = 1, Needs = needs.Select(n => (QuestNeed.Item, n.Item, n.Many)).ToArray() };

    private static Quest Chase(int number, int foe) => new(number, $"q{number}", "", "", 1, false, new QuestPay(PayKind.Money, 0, 90, 0)) { Kind = QuestKind.Hunt, Hall = 1, Needs = new[] { (QuestNeed.Foe, foe, 1) } };

    private static byte[] Guest(int hall, int number, string name, string says, int after, int until)
    {
        var r = new byte[136];
        void S(int at, int v) => BitConverter.GetBytes((ushort)v).CopyTo(r, at);
        Encoding.ASCII.GetBytes(name).CopyTo(r, 0);
        Encoding.ASCII.GetBytes(says).CopyTo(r, 0x6C);
        S(0x60, hall); S(0x62, number); S(0x66, after); S(0x68, until);
        return r;
    }

    private static Patron[] Guests() => Patron.ReadAll(TbcrFile.Parse(Fake.Tbcr((136, new[]
    {
        Guest(1, 5, "Oste", "n001_01", 0, 0), Guest(1, 2, "Gobbo", "n001_07", 32, 37), Guest(1, 1, "Muto", "n001_03", 50, 0), Guest(2, 1, "Altrove", "n002_01", 0, 0), Guest(9, 1, "Altrove", "n009_01", 0, 0), Guest(13, 1, "Altrove", "n013_01", 0, 0),
    }.SelectMany(r => r).ToArray()))));

    private static Rankings Names(int many)
    {
        var subject = new byte[32];
        Encoding.ASCII.GetBytes("Funghi").CopyTo(subject, 0);
        byte[] Row(int i)
        {
            var r = new byte[32];
            Encoding.ASCII.GetBytes($"s{i}").CopyTo(r, 0);
            BitConverter.GetBytes((ushort)i).CopyTo(r, 0x16);
            r.AsSpan(0x1A, 5).Fill(1);
            return r;
        }
        var rows = Enumerable.Range(1, many).SelectMany(Row).ToArray();
        var hunts = new[] { "a", "b", "c", "d", "Torneo", "Finale" }.SelectMany(t => { var r = new byte[32]; Encoding.ASCII.GetBytes(t).CopyTo(r, 0); return r; }).ToArray();
        return new Rankings(TbcrFile.Parse(Fake.Tbcr((32, subject), (32, rows), (32, hunts), (32, rows))));
    }

    /// <summary>A tavern with fake phrases: every procedure ends at once, except the delivery, which is the real one (0FD).</summary>
    private sealed class Visit
    {
        public readonly List<string> Said = new();
        public readonly Dictionary<int, int> Bag = new();
        public readonly HashSet<int> Flags = new() { 32 };
        public readonly EventStage Stage;
        public readonly Tavern Tavern;
        private Script? _script;

        public Visit(bool back, int[] flags, params Quest[] quests) : this(1, back, flags, quests) { }

        public Visit(int hall, bool back, int[] flags, params Quest[] quests) : this(hall, back, flags, null, 0, quests) { }

        public Visit(int hall, bool back, int[] flags, Slates? slates, int seconds, params Quest[] quests)
        {
            Flags.UnionWith(flags);
            Stage = new EventStage { Lines = new Dictionary<int, DialoguePage[]> { [5] = new DialoguePage[] { new("", "Bevo\nNo, grazie", 0) } }, Quests = quests.ToDictionary(q => q.Number), Paid = q => { foreach (var (item, many) in q.Goods) Bag[item] = Bag.GetValueOrDefault(item) + many; } };
            Tavern = new Tavern(hall, back, Stage, Flags, Guests(), Names(30), n => n - 1, slates)
            {
                Seconds = seconds,
                Talks = () => _script != null, Owned = i => Bag.GetValueOrDefault(i), Take = (i, n) => Bag[i] -= n, Named = i => $"cosa{i}",
                Play = (_, name) =>
                {
                    Said.Add(name);
                    if (name is "qc_start" or "qc_confirm") Stage.Ask("", new(hall == 1 ? new[] { "Lavagna", "Parla", "Consegna" } : new[] { "Cura", "Lavagna", "Parla", "Consegna" }));
                    if (name == "qc_HealingYN") _script = Asks();
                    if (name == "qc_NpcSelect") Stage.Ask("", new(Stage.Patrons, chosen: Stage.Met));
                    if (name == "qc_DeliveryItem") _script = new(Flw0File.Parse(Fake.Flw0("p", (Op.Comm, 0x0FD, 0u), (Op.End, 0, 0u))), "p", Stage, new Shared(), new Dictionary<int, int> { [0x0FD] = 0 });
                },
            };
        }

        /// <summary>The real question, with the real command (005): the answer is the one the engine remembers.</summary>
        private Script Asks() => new(Flw0File.Parse(Fake.Flw0("p", (Op.PushIS, 5, 0u), (Op.Comm, 0x005, 0u), (Op.End, 0, 0u))), "p", Stage, new Shared(), new Dictionary<int, int> { [0x005] = 1 });

        public NextEvent? Run(int steps, Func<bool>? until = null)
        {
            for (int i = 0; i < steps; i++)
            {
                if (until?.Invoke() == true) return null;
                if (_script?.Step() == false) _script = null;
                if (Tavern.Step() is { } next) return next;
                Stage.Tick();
                if (Tavern.Phase == Tavern.Phases.Paying) Stage.Press();
            }
            return null;
        }

        public void Choose(int which)
        {
            Run(400, () => Tavern.Phase is (Tavern.Phases.Choosing or Tavern.Phases.Picking) && Stage.Choice is { Lettered: true });
            for (int i = 0; i < which; i++) Stage.Move(1);
            Run(10);
            Assert.True(Tavern.Press());
            Assert.False(Tavern.Press());
            Run(20, () => Tavern.Phase != Tavern.Phases.Shutting); // what was chosen starts once the window is gone
        }
    }

    [Fact]
    public void The_roster_says_whether_a_man_or_a_woman_is_shown_there()
    {
        var here = new[] { new Patron(2, 1, "Hunter man", "n002_01", 0, 0) { Kind = 1 }, new Patron(2, 3, "Hunter woman", "n002_02", 0, 0) { Kind = 2 }, new Patron(2, 5, "Bartender", "n002_03", 0, 0) };
        Assert.Equal(new[] { 1, 0, 2, 0, 1, 0 }, new[] { 1, 2, 3, 4, 5, 6 }.Select(seat => Patron.LookAt(here, seat)));
    }

    [Fact]
    public void New_trials_are_announced_before_the_host_greets()
    {
        var trial = new Quest(221, "sfida", "", "", 1, false, default) { Kind = QuestKind.Challenge, Trial = 260 };
        var early = new Visit(5, false, Array.Empty<int>(), null, 899, trial);
        early.Run(60);
        Assert.DoesNotContain("qc_sysque_add", early.Said);
        var visit = new Visit(5, false, Array.Empty<int>(), null, 900, trial);
        visit.Run(60);
        Assert.Equal(new[] { "qc_sysque_add", "qc_start" }, visit.Said.Take(2));
        Assert.True(visit.Stage.Log.Is(221, 0));
        var back = new Visit(5, true, Array.Empty<int>(), null, 5000, trial);
        back.Run(60);
        Assert.Equal("qc_confirm", back.Said[0]); // coming back from a chat one does not look
    }

    [Fact]
    public void Hope_fills_with_quests_and_a_full_cup_opens_its_scene_at_the_door()
    {
        Quest Kind(int number, bool hopes = true) => new(number, $"q{number}", "", "", 1, false, new QuestPay(PayKind.Money, 0, 0, 0, 0)) { Hopes = hopes };
        var stage = new EventStage { Quests = new[] { Kind(1), Kind(2), Kind(3), Kind(4), Kind(5, false) }.ToDictionary(q => q.Number) };
        var flags = new HashSet<int> { 445 };
        NextEvent? Enter(int hall) => new Tavern(hall, false, stage, flags, Guests(), null, n => n) { Talks = () => false }.Step();

        Assert.Null(Enter(1)); // not in Mikado
        Assert.Equal("e270_02", Enter(3)?.Name);
        flags.UnionWith(new[] { 446, 565 });
        foreach (int q in new[] { 1, 5 }) { stage.Log.Give(q, begins: true); stage.Log.End(q); }
        Assert.Null(Enter(3)); // one in four: the one that gives none does not count
        Assert.Equal(new[] { 0x533, 0x534, 0x535 }, flags.Where(f => f is 529 or 530 or 531 or >= 0x533 and <= 0x535).Order());
        foreach (int q in new[] { 2, 3, 4 }) { stage.Log.Give(q, begins: true); stage.Log.End(q); }
        Assert.Equal("e271_01", Enter(3)?.Name);
        Assert.Contains(529, flags);
        flags.Add(448);
        Assert.Null(Enter(3));
    }

    [Fact]
    public void Guests_come_and_go_with_the_story()
    {
        Assert.Equal(new[] { "Gobbo", "Oste" }, Patron.In(Guests(), 1, f => f == 32).Select(p => p.Name));
        Assert.Equal(new[] { "Oste" }, Patron.In(Guests(), 1, f => f is 32 or 37).Select(p => p.Name));
        Assert.Equal(new[] { "Muto", "Oste" }, Patron.In(Guests(), 1, f => f == 50).Select(p => p.Name));
    }

    [Fact]
    public void The_ranking_has_twenty_names_the_leader_first_and_no_prentices_yet()
    {
        var names = Names(30).Samurai(_ => false, n => 0).Names;
        Assert.Equal((20, 20, "s8"), (names.Length, names.Distinct().Count(), names[0]));
        Assert.DoesNotContain("s3", names);
        var later = Names(30).Samurai(f => f == 0x25, n => 0).Names;
        Assert.Equal(("s8", 6), (later[0], Array.IndexOf(later, "s3"))); // the seventh is the first seat that opens to the allies
        Assert.Equal(4, Names(4).Samurai(f => f is 0x25 or 0x55, n => 0).Names.Count(n => n != "")); // when the names run out it stops
    }

    [Fact]
    public void The_first_look_at_the_blackboard_is_an_event()
    {
        var visit = new Visit(back: false, new[] { 35 });
        visit.Choose(0);
        Assert.Equal((21, "e021_01"), visit.Run(60) is { } next ? (next.Event, next.Name) : default);
        Assert.Equal(new[] { "qc_start" }, visit.Said);
        Assert.Equal(Tavern.Phases.Gone, visit.Tavern.Phase);
    }

    [Fact]
    public void Afterwards_the_blackboard_shows_the_ranking_and_gives_new_quests_once()
    {
        var visit = new Visit(back: true, new[] { 35, 36 }, Fetch(1, (Yarn, 1)), Fetch(2, (Yarn, 1)) with { After = 99 }, Fetch(3, (Yarn, 1)) with { Follows = new[] { 1 } }, Fetch(4, (Yarn, 1)) with { Hall = 2 });
        visit.Choose(0);
        visit.Run(100, () => visit.Tavern.Phase == Tavern.Phases.Ranking);
        Assert.Equal("Funghi", visit.Tavern.Board?.Subject);
        Assert.False(visit.Tavern.Press()); // it is still opening
        visit.Run(Tavern.Unrolls + 1);
        Assert.True(visit.Tavern.Press());
        visit.Choose(0);
        Assert.Equal(new[] { "qc_confirm", "qc_LookBoard", "qc_RankOut_KBar", "qc_GetQuest", "qc_confirm", "qc_LookBoard" }, visit.Said);
        Assert.Equal(new[] { true, false, false, false }, new[] { 1, 2, 3, 4 }.Select(q => visit.Stage.Log.Is(q, 1)));
        visit.Run(100, () => visit.Tavern.Phase == Tavern.Phases.Ranking);
        visit.Run(Tavern.Unrolls + 1);
        visit.Tavern.Press();
        visit.Run(60);
        Assert.Contains("qc_NoneQuest", visit.Said);
    }

    /// <summary>
    /// The tournament is there only with the cup (0x002355AC): Flynn's place is decided by hope, and the host comments on that. Without it, the hunters' subjects, with
    /// Flynn from sixth place with 108. In the other two worlds there is only the sign.
    /// </summary>
    [Theory]
    [InlineData(2, false, 0, "d", -1, "qc_LookBoard", "qc_RankOut_Hunter")]
    [InlineData(2, true, 1, "Torneo", 2, "qc_N_Route", "qc_N_RouteReAct")]
    [InlineData(5, true, 2, "Finale", 0, "qc_N_Route", "qc_N_RouteReAct")]
    [InlineData(9, true, 0, null, -1, "qc_L_Tokyo", "qc_NoneQuest")]
    [InlineData(12, true, 0, null, -1, "qc_C_Tokyo", "qc_NoneQuest")]
    public void The_blackboard_of_Tokyo_shows_the_tournament(int hall, bool cup, int done, string? subject, int place, string sign, string then)
    {
        var visit = new Visit(hall, back: true, cup ? new[] { 565, 448 } : Array.Empty<int>(), Fetch(150, (Yarn, 1)) with { Hopes = true }, Fetch(151, (Yarn, 1)) with { Hopes = true });
        for (int q = 0; q < done; q++) { visit.Stage.Log.Begin(150 + q); visit.Stage.Log.End(150 + q); }
        visit.Choose(1); // the first entry, here, is healing
        visit.Run(60, () => visit.Tavern.Phase == Tavern.Phases.Ranking);
        Assert.Equal(subject, visit.Tavern.Board?.Subject);
        Assert.Equal(place, visit.Tavern.Board is { } board ? Array.IndexOf(board.Names, "Flynn") : -1);
        visit.Run(Tavern.Unrolls + 1);
        visit.Tavern.Press();
        visit.Run(30);
        Assert.Equal(new[] { "qc_confirm", sign, then }, visit.Said.Take(3));
        Assert.Equal(place == 0, visit.Flags.Contains(1060));
    }

    /// <summary>The entries of Mikado, and those of Tokyo where the first is healing (0x0038315C).</summary>
    [Theory]
    [InlineData(1, "qc_LookBoard,qc_NpcSelect,qc_DeliveryNG")]
    [InlineData(2, "qc_HealingYN,qc_LookBoard,qc_NpcSelect,qc_DeliveryNG")]
    [InlineData(9, "qc_HealingYN,qc_L_Tokyo,qc_NpcSelect,qc_DeliveryNG")]
    [InlineData(13, "qc_HealingYN,qc_C_Tokyo,qc_NpcSelect,qc_DeliveryNG")]
    public void Every_line_of_the_menu_does_what_it_says(int hall, string says)
    {
        foreach (var (what, i) in says.Split(',').Select((s, i) => (s, i)))
        {
            var visit = new Visit(hall, back: true, Array.Empty<int>());
            visit.Choose(i);
            Assert.Equal(new[] { "qc_confirm", what }, visit.Said.Take(2));
        }
    }

    /// <summary>Healing costs a hundred: it is paid while counting, then one drinks. Whoever refuses or does not have it keeps it.</summary>
    [Theory]
    [InlineData(450, 0, 350, "qc_Healing")]
    [InlineData(100, 0, 0, "qc_Healing")]
    [InlineData(99, 0, 99, "qc_HealingNoMoney")]
    [InlineData(450, 1, 450, "qc_confirm")]
    public void The_bartender_heals_for_a_hundred_macca(int macca, int answer, int left, string then)
    {
        var visit = new Visit(2, back: true, Array.Empty<int>());
        (visit.Stage.Purse, visit.Stage.Earn) = (() => macca, n => macca += n);
        var bar = visit.Tavern;
        visit.Run(400, () => bar.Phase == Tavern.Phases.Choosing && bar.Purse.Seen == 1);
        Assert.Equal((macca, -Tavern.Fee), (bar.Left, bar.Owed)); // the price is seen already when looking at the entry
        visit.Stage.Move(1);
        visit.Run(6);
        Assert.Equal(0, bar.Purse.Seen);
        visit.Stage.Move(-1);
        visit.Choose(0);
        visit.Run(200, () => visit.Stage.Choice is { Ready: true });
        Assert.Equal(1, bar.Purse.Seen);
        visit.Stage.Move(answer);
        visit.Run(1);
        visit.Stage.Press();
        int least = macca;
        visit.Run(200, () => { if (bar.Phase == Tavern.Phases.Counting) least = Math.Min(least, bar.Left); return visit.Said.Count > 2; });
        Assert.Equal(then, visit.Said[2]);
        Assert.Equal((left, left), (macca, least)); // the count gets as far as the money goes
        visit.Run(60, () => bar.Phase == Tavern.Phases.Choosing);
        Assert.Equal("qc_confirm", visit.Said[^1]);
    }

    [Fact]
    public void Flynn_gets_among_the_samurai_by_what_he_has_done()
    {
        Assert.Equal((0, 5, 13, 80), (Rankings.Renown(1, 9, 100), Rankings.Renown(0, 9, 50), Rankings.Renown(2, 30, 100), Rankings.Renown(0, 9999, 0)));
        Assert.Equal(-1, Names(30).Samurai(_ => false, n => 0, 80, "Flynn").Mine);
        Assert.Equal(5, Names(30).Samurai(f => f == 37, n => 0, 80, "Flynn").Mine);
        var (names, mine) = Names(30).Samurai(f => f is 37 or 85, n => 0, 80, "Flynn");
        Assert.Equal((0, "Flynn", 1), (mine, names[0], names.Count(n => n == "Flynn")));
    }

    [Fact]
    public void Flynn_gets_among_the_hunters_with_other_flags_and_nobody_is_first_by_right()
    {
        Assert.Equal(-1, Names(30).Ranked(f => f is 37 or 85, n => 0, 80, "Flynn").Mine);
        Assert.Equal(5, Names(30).Ranked(f => f == 108, n => 0, 80, "Flynn").Mine);
        Assert.Equal(0, Names(30).Ranked(f => f is 108 or 124, n => 0, 80, "Flynn").Mine);
        Assert.NotEqual("s8", Names(30).Ranked(_ => false, n => 0).Names[0]);
    }

    /// <summary>Once the tournament is won, the result stays for a quarter hour of play, then the subjects come back.</summary>
    [Theory]
    [InlineData(0, "Finale", "qc_N_RouteReAct")]
    [InlineData(1000, "d", "qc_RankOut_Hunter")]
    public void The_tournament_goes_away_after_the_result(int later, string subject, string then)
    {
        var slates = new Slates();
        slates.Hunters.Of(Rankings.Tournament, () => (new[] { "Flynn" }, 0));
        var visit = new Visit(2, back: true, new[] { 565, 448, 1060 }, slates, later, Fetch(150, (Yarn, 1)) with { Hopes = true });
        visit.Stage.Log.Begin(150);
        visit.Stage.Log.End(150);
        visit.Choose(1);
        visit.Run(60, () => visit.Tavern.Phase == Tavern.Phases.Ranking);
        Assert.Equal(subject, visit.Tavern.Board?.Subject);
        visit.Run(Tavern.Unrolls + 1);
        visit.Tavern.Press();
        visit.Run(30);
        Assert.Equal(then, visit.Said[2]);
    }

    [Fact]
    public void A_ranking_stays_for_a_quarter_of_an_hour_and_no_subject_comes_back_before_the_others()
    {
        var slates = new Slates();
        slates.Enter(10_000);
        var seen = Enumerable.Range(0, 4).Select(_ => slates.Next(4, n => 1)).ToArray();
        Assert.Equal(new[] { 0, 1, 2, 3 }, seen.Order());
        Assert.NotEqual(seen[3], slates.Next(4, n => 3));
        int drawn = 0;
        (string[], int) Draw() => (new[] { $"{++drawn}" }, -1);
        slates.Of(2, Draw); slates.Enter(10_900); slates.Of(2, Draw);
        Assert.Equal(1, drawn);
        slates.Enter(10_901); slates.Of(2, Draw);
        Assert.Equal(2, drawn);
    }

    [Fact]
    public void The_name_of_the_place_slides_in_and_fades_out()
    {
        var bar = new TitleBar();
        Assert.False(bar.Shown);
        bar.Enter();
        var way = Enumerable.Range(0, TitleBar.Comes + 1).Select(_ => { bar.Step(); return bar.Offset; }).ToArray();
        Assert.Equal(new[] { -265, -215, -170, -130, -95, -65, -40, -20, -5, 0, 0 }, way);
        bar.Leave();
        for (int i = 0; i < TitleBar.Fades; i++) { Assert.True(bar.Shown); bar.Step(); Assert.Equal(0, bar.Offset); }
        Assert.False(bar.Shown);
    }

    /// <summary>First the scene darkens, then the subject and the rows come in, from third to first; and the camera stays there until K has finished.</summary>
    [Fact]
    public void The_ranking_comes_in_the_way_the_game_moves_it()
    {
        var visit = new Visit(back: true, new[] { 35, 36 });
        var board = visit.Tavern;
        visit.Choose(0);
        visit.Run(100, () => board.Phase == Tavern.Phases.Ranking);
        visit.Run(4);
        Assert.Equal((1f, false), (board.Shade, board.Shown));
        visit.Run(1);
        Assert.Equal((true, -49, 245, 245, 400, 400), (board.Shown, board.SubjectDrop, board.ListRise, board.RowSlide(2), board.RowSlide(1), board.RowSlide(0)));
        visit.Run(2);
        Assert.Equal((-30, 110, 110, 175, 245), (board.SubjectDrop, board.ListRise, board.RowSlide(2), board.RowSlide(1), board.RowSlide(0)));
        visit.Run(4);
        Assert.Equal((-4, 0, 0, false), (board.SubjectDrop, board.ListRise, board.RowSlide(0), board.Press()));
        visit.Run(1);
        Assert.Equal((0, true), (board.SubjectDrop, board.Press()));
        visit.Run(100, () => board.Phase == Tavern.Phases.Leaving);
        visit.Run(2);
        Assert.Equal((0.5f, true), (board.Shade, board.AtBoard));
        visit.Run(100, () => board.Phase == Tavern.Phases.Checking);
        Assert.True(board.AtBoard && !board.Shown);
        visit.Run(100, () => board.Phase == Tavern.Phases.Choosing);
        Assert.False(board.AtBoard);
    }

    [Fact]
    public void One_talks_to_who_is_there_then_goes_back_and_leaves()
    {
        var visit = new Visit(back: true, new[] { 36 });
        visit.Choose(1);
        visit.Choose(1);
        visit.Run(60, () => visit.Tavern.Phase == Tavern.Phases.Picking && visit.Stage.Choice is { Lettered: true });
        Assert.Equal(new[] { "qc_confirm", "qc_NpcSelect", "n001_01", "qc_NpcSelect" }, visit.Said); // the second in the list is the host
        Assert.Equal((1, visit.Tavern.People[1].Number), (visit.Stage.Choice!.Chosen, visit.Tavern.Aimed)); // the cursor goes back to whoever spoke
        Assert.True(visit.Tavern.Back());
        Assert.Equal(visit.Tavern.People[1].Number, visit.Tavern.Aimed);
        visit.Run(60, () => visit.Tavern.Phase == Tavern.Phases.Choosing && visit.Stage.Choice is { Lettered: true });
        Assert.True(visit.Tavern.Back());
        Assert.Null(visit.Run(60));
        Assert.Equal((Tavern.Phases.Gone, "qc_end"), (visit.Tavern.Phase, visit.Said[^1]));
    }

    [Fact]
    public void Without_the_goods_nothing_can_be_delivered()
    {
        var visit = new Visit(back: true, new[] { 36 }, Fetch(1, (Yarn, 3)));
        visit.Stage.Log.Give(1, begins: true);
        visit.Bag[Yarn] = 2;
        visit.Choose(2);
        Assert.Equal("qc_DeliveryNG", visit.Said[^1]);
        visit.Run(60);
        Assert.Equal((2, true), (visit.Bag[Yarn], visit.Stage.Log.Is(1, 1)));
    }

    [Fact]
    public void A_delivery_takes_the_goods_pays_and_after_the_last_of_the_three_the_story_goes_on()
    {
        var visit = new Visit(back: true, new[] { 36 }, Fetch(101, (Yarn, 3)), Fetch(102, (Yarn + 1, 1)), Chase(103, Wolf));
        foreach (int q in new[] { 101, 102, 103 }) visit.Stage.Log.Give(q, begins: true);
        visit.Bag[Yarn] = 5;
        visit.Choose(2);
        visit.Run(60, () => visit.Tavern.Phase == Tavern.Phases.Listing);
        Assert.Equal(new[] { 101 }, visit.Tavern.Ready.Select(q => q.Number)); // the screen is there even for only one
        visit.Tavern.Pick(visit.Tavern.Ready[0]);
        visit.Run(300, () => visit.Said[^1] == "qc_confirm" && visit.Said.Count > 2);
        Assert.Equal((2, 2, true), (visit.Bag[Yarn], visit.Bag[7], visit.Stage.Log.Is(101, 3)));
        Assert.Contains("qc_QuestClear", visit.Said); // one is still missing, and one stays here

        visit.Stage.Log.End(103);
        visit.Bag[Yarn + 1] = 1;
        visit.Choose(2);
        visit.Run(60, () => visit.Tavern.Phase == Tavern.Phases.Listing);
        visit.Tavern.Pick(visit.Tavern.Ready[0]);
        Assert.Equal("e022_02", visit.Run(400)?.Name);
    }

    [Fact]
    public void The_list_comes_back_as_long_as_there_is_more_to_deliver()
    {
        var visit = new Visit(back: true, new[] { 36, 37 }, Fetch(1, (Yarn, 3)) with { Repeats = true }, Fetch(2, (Yarn + 1, 1)), Fetch(3, (Yarn, 1)) with { Hall = 2 });
        foreach (int q in new[] { 1, 2, 3 }) visit.Stage.Log.Give(q, begins: true);
        (visit.Bag[Yarn], visit.Bag[Yarn + 1]) = (6, 1);
        int[] Listed() { visit.Run(400, () => visit.Tavern.Phase == Tavern.Phases.Listing); return visit.Tavern.Ready.Select(q => q.Number).ToArray(); }
        visit.Choose(2);
        Assert.Equal(new[] { 1, 2 }, Listed()); // the one of another establishment is not there
        visit.Tavern.Pick(visit.Tavern.Ready[1]);
        Assert.Equal(new[] { 1 }, Listed()); // the one that does not repeat goes away
        visit.Tavern.Pick(visit.Tavern.Ready[0]);
        Assert.Equal(new[] { 1 }, Listed()); // the other starts again, and there is still enough stuff
        visit.Tavern.Pick(null);
        visit.Run(5);
        Assert.Equal((3, "qc_confirm", 1), (visit.Bag[Yarn], visit.Said[^1], visit.Said.Count(s => s == "qc_DeliveryStart")));
    }

    /// <summary>0x00201998: a requested demon is given like an item, and leaves us; if it has gone missing the host says so and the delivery is not made.</summary>
    [Fact]
    public void A_demon_asked_for_leaves_us_unless_it_is_lost()
    {
        var visit = new Visit(back: true, new[] { 36, 37 }, Fetch(121) with { Needs = new[] { (QuestNeed.Foe, Wolf, 1) } });
        visit.Stage.Log.Give(121, begins: true);
        Assert.Empty(visit.Tavern.Ready);
        bool ours = true, lost = true;
        (visit.Stage.Follows, visit.Stage.Release, visit.Stage.Astray) = (d => ours && d == Wolf, _ => ours = false, _ => lost);
        visit.Choose(2);
        for (int i = 0; i < 2; i++)
        {
            visit.Run(400, () => visit.Tavern.Phase == Tavern.Phases.Listing);
            visit.Tavern.Pick(Assert.Single(visit.Tavern.Ready));
            visit.Run(300, () => visit.Tavern.Phase != Tavern.Phases.Handing);
            Assert.Equal((lost, !lost), (ours, visit.Tavern.Phase == Tavern.Phases.Paying));
            lost = false;
        }
        visit.Run(300, () => visit.Said[^1] == "qc_confirm");
        Assert.True(visit.Stage.Log.Is(121, 3));
    }

    [Fact]
    public void The_quests_can_be_read_from_the_counter_and_then_one_is_asked_again()
    {
        var visit = new Visit(back: true, new[] { 36 });
        visit.Run(400, () => visit.Tavern.Phase == Tavern.Phases.Choosing && visit.Stage.Choice is { Lettered: true });
        visit.Run(10);
        Assert.True(visit.Tavern.Read());
        visit.Run(30);
        Assert.Equal(Tavern.Phases.Reading, visit.Tavern.Phase);
        visit.Tavern.Pick(null);
        Assert.Equal(new[] { "qc_confirm", "qc_confirm" }, visit.Said);
    }

    [Fact]
    public void A_hunt_counts_only_its_prey_and_only_while_it_is_on()
    {
        var log = new QuestLog();
        var quests = new[] { Chase(3, Wolf), Fetch(4, (Yarn, 1)) };
        log.Slay(Wolf, quests);
        log.Give(3, begins: true);
        log.Slay(Wolf + 1, quests);
        Assert.Null(log.Hunted(quests));
        log.Slay(Wolf, quests);
        Assert.Equal((3, true), (log.Hunted(quests)?.Number, log.Caught(quests[0])));
        log.End(3);
        Assert.Null(log.Hunted(quests));
    }

    [Fact]
    public void The_prey_stands_there_only_during_the_hunt()
    {
        var prey = new Sentry(10, 3, default, 0, 1, 101, 103, 0, 0, false);
        Assert.False(prey.Holds(_ => true));
        Assert.False(prey.Holds(_ => true, q => q == 102));
        Assert.False(prey.Holds(_ => true, q => q == 103)); // with all the flags raised its own is there too: it has already been beaten
        Assert.True(prey.Holds(_ => false, q => q == 103));
    }

    [Fact]
    public void A_quest_that_asks_what_we_do_not_understand_is_never_ready()
    {
        var odd = Fetch(1) with { Needs = new[] { ((QuestNeed)5, 1, 1) } };
        Assert.False(odd.Met(_ => 99, _ => 99));
        Assert.True((odd with { Needs = Array.Empty<(QuestNeed, int, int)>() }).Met(_ => 0, _ => 0)); // one that asks for nothing is closed by its script
    }
}
