using System;
using System.Linq;
using System.Text;
using Burroughs.Formats;
using Burroughs.Play;
using Xunit;

namespace Burroughs.Tests;

public class DeedsTests
{
    [Fact]
    public void Earning_counts_and_spending_or_loading_does_not()
    {
        var game = new Playthrough { Roster = PlaythroughTests.Tables() };
        game.Gather();
        game.Macca += 300;
        game.Macca -= 100;
        game.Macca += 50;
        Assert.Equal(350, game.Deeds[(int)Deed.Earned]);
        var kept = game.Record(new SavedPlace(1));
        var again = new Playthrough { Roster = PlaythroughTests.Tables() };
        again.Resume(kept);
        Assert.Equal((250, 350), (again.Macca, again.Deeds[(int)Deed.Earned]));
        again.Resume(kept with { Deeds = null }); // older playthroughs did not have them
        Assert.Equal(0, again.Deeds[(int)Deed.Earned]);
    }

    [Fact]
    public void Counters_only_rise_and_some_keep_the_highest()
    {
        var deeds = new Deeds();
        deeds.Add(8, 2);
        deeds.Add(8, -5);
        deeds.Add(99, 1);
        deeds.Peak(0x10, 700);
        deeds.Peak(0x10, 300);
        for (int i = 0; i < 30; i++) deeds.Walk(10_000);
        Assert.Equal((2, 700, 2, 0), (deeds[8], deeds[0x10], deeds[(int)Deed.Kilometres], deeds[99]));
        deeds.Add(0, int.MaxValue);
        deeds.Add(0, int.MaxValue);
        Assert.Equal(int.MaxValue, deeds[0]);
    }

    [Fact]
    public void The_log_shows_only_what_happened_with_its_unit()
    {
        static byte[] Line(short what, string name, string unit, bool time)
        {
            var r = new byte[64];
            BitConverter.GetBytes(what).CopyTo(r, 0);
            Encoding.ASCII.GetBytes(name).CopyTo(r, 2);
            Encoding.ASCII.GetBytes(unit).CopyTo(r, 0x37);
            r[0x3F] = (byte)(time ? 1 : 0);
            return r;
        }
        var lines = PlayLogLine.ReadAll(TbcrFile.Parse(Fake.Tbcr((64, Line(-1, "Total play time", "0", true).Concat(Line(0, "Total earnings", "Macca", false)).Concat(Line(2, "Encounters", "0", false))
            .Concat(Line(0x29, "Times given up", "0", false)).ToArray())))).ToArray();
        var deeds = new Deeds();
        deeds.Add(Deed.Encounters, 12);
        deeds.Add(Deed.GivenUp);
        Assert.Equal(new[] { ("Total play time", "2H 5M"), ("Encounters", "12") }, PlayLogLine.Shown(lines, deeds, 7530).Select(l => (l.Line.Name, l.Value)));
        deeds.Add(Deed.Earned, 40);
        deeds.Add(Deed.GivenUp);
        Assert.Equal(new[] { "2H 5M", "40 Macca", "12", "1" }, PlayLogLine.Shown(lines, deeds, 7530).Select(l => l.Value));
    }

    /// <summary>0x002CE020: paid Challenge Quests count with money and items, story ones do not.</summary>
    [Fact]
    public void Only_challenge_quests_are_counted()
    {
        var deeds = new Deeds();
        var pay = new QuestPay(PayKind.Money, 0, 500, 25);
        deeds.Pay(new QuestPaid(new Quest(7, "Prova", "", "", 2, true, pay), pay, new[] { (3, 2) }));
        Assert.Equal(0, deeds[(int)Deed.Challenges]);
        deeds.Pay(new QuestPaid(new Quest(8, "Prova", "", "", 2, false, pay), pay, new[] { (3, 2), (4, 1) }));
        Assert.Equal((1, pay.Macca, 3), (deeds[(int)Deed.Challenges], deeds[(int)Deed.ChallengeMacca], deeds[(int)Deed.ChallengeItems]));
        Assert.True(pay.Macca > 0);
    }
}
