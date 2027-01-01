using System;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Those who must be brought through safe and sound: the rules of the table, who acts, and when they leave.</summary>
public class EscortTests
{
    private static byte[] Row(int demon, byte hidden, byte still, int flags, int shares, int burns = 0, int every = 0)
    {
        var row = new byte[16];
        void U16(int at, int value) => BitConverter.GetBytes((ushort)value).CopyTo(row, at);
        (row[2], row[3]) = (hidden, still);
        U16(0, demon); U16(4, flags); U16(6, shares); U16(8, 7); U16(10, burns); U16(12, 3); U16(14, every);
        return row;
    }

    /// <summary>The real table declares 8 bytes per row, and each guest takes two.</summary>
    [Fact]
    public void Two_short_rows_make_one_guest()
    {
        var file = TbcrFile.Parse(Fake.Tbcr((4, new byte[4]), (4, new byte[4]), (8, Row(1, 1, 1, 3, 50).Concat(Row(2, 0, 1, 2, 0, 300, 1)).ToArray())));
        var all = Escort.ReadAll(file);
        Assert.Equal(new Escort(1, true, true, true, 50, 0, 0) { Says = (1, 7, 3) }, all[1]);
        Assert.Equal(new Escort(2, false, true, false, 0, 300, 1) { Says = (1, 7, 3) }, all[2]);
        Assert.Empty(Escort.ReadAll(TbcrFile.Parse(Fake.Tbcr((4, new byte[4])))));
    }

    [Fact]
    public void A_guest_leaves_with_the_quest()
    {
        var log = new QuestLog();
        var quest = new Quest(7, "Prova", "", "", 2, false, default) { Kind = QuestKind.Hunt };
        log.Give(quest);
        log.Begin(quest);
        log.Escorted = (671, 900);
        var again = new QuestLog();
        again.Restore(log.Record());
        Assert.Equal((671, 900), again.Escorted);
        again.Restore(log.Record() with { Escorted = null });
        Assert.Null(again.Escorted);
        log.Abandon();
        Assert.Null(log.Escorted);
        log.Begin(quest);
        log.Escorted = (671, 900);
        log.End(quest);
        Assert.Null(log.Escorted);
    }

    /// <summary>A candle does not act; whoever is not standing still does, after the party.</summary>
    [Fact]
    public void A_still_guest_never_acts()
    {
        var hero = new Fighter { Name = "Flynn", Hero = true, Hp = 10, MaxHp = 10 };
        var foe = new Fighter { Name = "Nemico", Enemy = true, Hp = 10, MaxHp = 10 };
        var guest = new Fighter { Name = "Candela", Guest = true, Hp = 10, MaxHp = 10, Ward = new Escort(1, false, true, false, 0, 1, 1) };
        var field = new Battlefield(1);
        field.Join(new[] { hero, guest, foe });
        var rounds = new Rounds(new GameRandom(1));
        Assert.Null(rounds.Guest(field));
        guest.Ward = guest.Ward with { Still = false };
        Assert.Equal(guest, rounds.Guest(field));
    }

    /// <summary>069: the quest of the other path disappears, accepted or not; the one already settled stays.</summary>
    [Fact]
    public void A_discarded_quest_leaves_the_list()
    {
        var log = new QuestLog();
        var quest = new Quest(23, "Prova", "", "", 2, false, default) { Kind = QuestKind.Hunt };
        Assert.False(log.Discard(23));
        log.Give(quest);
        log.Begin(quest);
        Assert.True(log.Discard(23));
        Assert.Equal((0, false, false), (log.Active, log.Is(23, 0), log.Is(23, 1)));
        log.Give(quest);
        log.Begin(quest);
        log.End(quest);
        Assert.False(log.Discard(23));
        Assert.True(log.Is(23, 0));
    }
}
