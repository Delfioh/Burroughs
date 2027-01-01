using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Training challenges (type 6): they arrive by themselves at the counter, are fought as soon as the menu closes, and whoever loses does not die.</summary>
public class TrialTests
{
    private static Quest Trial(int number, int after, int encounter) => new(number, $"sfida {number}", "", "", 1, false, default) { Kind = QuestKind.Challenge, After = after, Trial = encounter };

    [Fact]
    public void The_row_says_which_battle_puts_you_to_the_test()
    {
        var row = new byte[436];
        BitConverter.GetBytes((ushort)221).CopyTo(row, 0);
        (row[6], row[8]) = (6, (byte)'T');
        BitConverter.GetBytes((ushort)260).CopyTo(row, 0x148);
        var quest = Quest.ReadAll(TbcrFile.Parse(Fake.Tbcr((436, row)))).Single();
        Assert.Equal((QuestKind.Challenge, 260), (quest.Kind, quest.Trial));
    }

    [Fact]
    public void Trials_come_by_themselves_when_the_story_allows_them_and_not_at_every_visit()
    {
        var log = new QuestLog();
        var flags = new HashSet<int>();
        var all = new[] { Trial(221, 1740, 260), Trial(223, 147, 262), new Quest(7, "caccia", "", "", 1, false, default) { Kind = QuestKind.Hunt } };
        Assert.False(log.Challenged(all, flags.Contains, 899));
        Assert.False(log.Challenged(all, flags.Contains, 900));
        flags.Add(1740);
        Assert.False(log.Challenged(all, flags.Contains, 1799)); // it was looked at at 900: until 1800 it is not looked at again
        Assert.True(log.Challenged(all, flags.Contains, 1800));
        Assert.Equal(new[] { true, false, false }, all.Select(q => log.Is(q.Number, 0)));
        Assert.False(log.Challenged(all, flags.Contains, 9000)); // that one is already known
        var again = new QuestLog();
        again.Restore(log.Record());
        flags.Add(147);
        Assert.False(again.Challenged(all, flags.Contains, 9899));
        Assert.True(again.Challenged(all, flags.Contains, 9900));
    }

    [Fact]
    public void A_trial_counts_only_if_its_battle_was_won()
    {
        var log = new QuestLog();
        var trial = Trial(221, 0, 260);
        var all = new Dictionary<int, Quest> { [221] = trial, [7] = new(7, "caccia", "", "", 1, false, default) { Kind = QuestKind.Hunt } };
        Assert.Null(log.Tried(all));
        log.Give(trial);
        Assert.True(log.Begin(trial));
        Assert.Same(trial, log.Tried(all));
        Assert.False(log.Fulfills(trial, _ => 99, _ => true));
        log.Passed = true;
        Assert.True(log.Fulfills(trial, _ => 0, null));
        log.End(trial);
        Assert.Null(log.Tried(all));
        log.Begin(all[7]);
        Assert.Null(log.Tried(all));
    }

    [Fact]
    public void How_a_won_battle_is_left_is_written_in_its_row()
    {
        var row = new byte[96];
        Assert.Equal(Parting.Dark, Formation.ReadEvent(1, row).Parts);
        row[0x0B] = 1;
        Assert.Equal(Parting.Smoke, Formation.ReadEvent(1, row).Parts);
        row[0x0B] = 3;
        Assert.Equal(Parting.Cut, Formation.ReadEvent(1, row).Parts);
    }

    [Fact]
    public void The_scripts_of_a_battle_may_ask_what_the_foes_ask()
    {
        var field = new Battlefield(1);
        var self = new Fighter { Name = "io", Enemy = true, Demon = 1001, Hp = 40, MaxHp = 100, Level = 2 };
        field.Fighters.Add(self);
        field.Fighters.Add(new Fighter { Name = "noi", Hero = true, Hp = 10, MaxHp = 10, Level = 2 });
        int? Ask(int command, params int[] with) => new EnemyMind(field, self, _ => null).Answer(command, i => with[i]);
        Assert.Equal((1, 0), (Ask(0x16D, 1001), Ask(0x16D, 1002)));
        Assert.Equal((1, 0), (Ask(0x1A5, 1001, 40), Ask(0x1A5, 1001, 39)));
        Assert.Equal((0, 1), (Ask(0x15F, 0, 0), Ask(0x15F, 1, 0)));
        Assert.Null(Ask(0x14A)); // a move is not a question
        Assert.Null(Ask(0x1D2));
        self.Hp = 0;
        Assert.Equal(0, Ask(0x16D, 1001));
    }

    [Fact]
    public void A_battle_script_gets_its_answers_and_an_open_window_can_be_shut()
    {
        var cues = new BattleCues { Asks = (command, argument) => command == 0x16D ? argument(0) == 9 ? 1 : 0 : null };
        var stage = new EventStage { Battle = cues };
        var script = new Script(Flw0File.Parse(Fake.Flw0("p", (Op.PushIS, 9, 0), (Op.Comm, 0x16D, 0), (Op.Comm, 0x041, 0), (Op.End, 0, 0))), "p", stage, new Shared(), new Dictionary<int, int> { [0x16D] = 1, [0x041] = 0 });
        bool runs = true;
        for (int i = 0; i < 5 && runs; i++) runs = script.Step();
        Assert.False(runs);
    }

    [Fact]
    public void A_drill_says_who_fights_with_what_and_for_how_long()
    {
        var row = new byte[DrillSheet.Size];
        void U(int at, params int[] v) { for (int i = 0; i < v.Length; i++) BitConverter.GetBytes((ushort)v[i]).CopyTo(row, at + i * 2); }
        U(2, 10); U(4, 500); U(8, 61, 188, 788, 361, 449, 601, 717); U(0x16, 100, 150, 1, 2, 3, 4, 5, 118, 0, 7); U(0x34, 20); U(0x48, 1020, 0, 1019); U(0x4E, 1019, 1020); U(0x60, 28, 1, 9, 0);
        var file = TbcrFile.Parse(Fake.Tbcr((DrillSheet.Size, new byte[DrillSheet.Size].Concat(row).ToArray())));
        Assert.Null(DrillSheet.Read(file, 0));
        Assert.Null(DrillSheet.Read(file, 2));
        var sheet = DrillSheet.Read(file, 1)!;
        Assert.Equal((10, 500, 20, 100, 150), (sheet.Limit, sheet.Macca, sheet.Level, sheet.Hp, sheet.Mp));
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, sheet.Stats);
        Assert.Equal(new[] { 118, 7 }, sheet.Skills);
        Assert.Equal(new[] { 1020, 0, 1019 }, sheet.Afield);
        Assert.Equal(new[] { 1019, 1020 }, sheet.Stock);
        Assert.Equal(new[] { (28, 1) }, sheet.Bag);
    }

    [Fact]
    public void Only_a_battle_without_chance_names_a_drill()
    {
        var row = new byte[96];
        row[4] = 3;
        Assert.Equal(0, Formation.ReadEvent(260, row).Drill);
        row[3] = 1;
        Assert.Equal(3, Formation.ReadEvent(260, row).Drill);
    }
}
