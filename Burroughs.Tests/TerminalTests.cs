using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Terminals: where one can go, when one cannot, and the journey step by step. The places are made up, the flags are those of the game.</summary>
public class TerminalTests
{
    private static TerminalSpot[] Spots() => Enumerable.Range(0, TerminalSpot.Many)
        .Select(i => new TerminalSpot(i, i == 0 ? 203 : i == 18 ? 22 : i == 19 ? 23 : 40 + i, 1, 2, i is >= 8 and < 12 ? 1 : i is >= 12 and < 16 ? 2 : 0, i % 2 == 1, $"Luogo {i}", i + 1)).ToArray();

    private sealed class Ride
    {
        public readonly List<int> Said = new(), Heard = new();
        public readonly HashSet<int> Reached = new(), Flags = new();
        public readonly List<(int, int)> Acts = new();
        public bool Talking;
        public Terminal At = null!;

        public Ride Open(int number)
        {
            At = new Terminal(number, Spots(), Reached, Flags.Contains) { Play = Said.Add, Talks = () => Talking, Sound = Heard.Add };
            return this;
        }

        public void Until(Terminal.Phases phase, int most = 1000)
        {
            for (int i = 0; i < most && At.Phase != phase; i++) At.Step();
            Assert.Equal(phase, At.Phase);
            if (phase == Terminal.Phases.Choosing) while (!At.Ready) At.Step();
        }
    }

    [Fact]
    public void The_table_is_read_from_the_program_and_survives_the_disk()
    {
        var code = new byte[0x432CF8 - 0x100000 + 20 * 36];
        for (int i = 0; i < 20; i++)
        {
            int at = 0x432CF8 - 0x100000 + 36 * i;
            BitConverter.GetBytes((short)(i == 0 ? 203 : i)).CopyTo(code, at);
            (code[at + 2], code[at + 3], code[at + 4], code[at + 5]) = (9, 5, (byte)(i / 8), (byte)(i % 2));
            Encoding.ASCII.GetBytes($"Luogo {i}").CopyTo(code, at + 6);
            BitConverter.GetBytes(20 - i).CopyTo(code, at + 0x20);
        }
        var all = TerminalSpot.Read(code)!;
        Assert.Equal(new TerminalSpot(9, 9, 9, 5, 1, true, "Luogo 9", 11), all[9]);
        Assert.Equal((3, (int?)null), (all[0].Town, all[1].Town));
        var disk = new StringWriter();
        TerminalSpot.Save(disk, all);
        Assert.Equal(all, TerminalSpot.Load(new StringReader(disk.ToString())));
        Assert.Throws<FormatException>(() => TerminalSpot.Load(new StringReader("1;2;3")));
        code[0x432CF8 - 0x100000 + 4] = 7;
        Assert.Null(TerminalSpot.Read(code));
        Assert.Null(TerminalSpot.Read(new byte[100]));
    }

    [Fact]
    public void One_goes_only_where_one_has_been_and_always_to_Mikado()
    {
        var ride = new Ride();
        Assert.Empty(ride.Open(0).At.Ways);
        Assert.Equal(new[] { 0 }, ride.Open(4).At.Ways.Select(w => w.Number));
        Assert.Equal(new[] { 0, 4 }, ride.Open(1).At.Ways.Select(w => w.Number));
        Assert.Equal(new[] { 1, 4 }, ride.Open(0).At.Ways.Select(w => w.Number));
    }

    [Fact]
    public void The_other_worlds_keep_to_themselves()
    {
        var ride = new Ride();
        ride.Reached.UnionWith(new[] { 1, 2, 3 });
        Assert.Equal(new[] { 10 }, ride.Open(8).At.Ways.Select(w => w.Number));
        ride.Flags.Add(631);
        Assert.Equal(new[] { 10, 11 }, ride.Open(8).At.Ways.Select(w => w.Number));
        Assert.Equal(new[] { 12 }, ride.Open(13).At.Ways.Select(w => w.Number));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true, 1640)]
    [InlineData(0, false, 1640, 471)]
    [InlineData(0, true, 1640, 471, 611)]
    [InlineData(0, true, 315)]
    [InlineData(0, true, 416)]
    [InlineData(0, true, 442)]
    [InlineData(0, false, 442, 396)]
    [InlineData(0, false, 315, 472)]
    [InlineData(19, true, 500)]
    [InlineData(19, true, 481)]
    [InlineData(18, true, 499)]
    [InlineData(18, true, 472)]
    [InlineData(5, false, 499, 500, 611, 315)]
    public void Some_places_close_as_the_story_goes(int to, bool shut, params int[] flags)
    {
        var ride = new Ride();
        ride.Flags.UnionWith(flags);
        Assert.Equal(shut, ride.Open(4).At.Blocked(Spots()[to]));
    }

    [Fact]
    public void The_list_stays_with_the_chosen_entry_until_the_final_fade()
    {
        var ride = new Ride();
        ride.Reached.Add(4);
        var at = ride.Open(0).At;
        ride.Until(Terminal.Phases.Choosing);
        Assert.Equal((true, false), (at.Listed, at.Picked));
        Assert.True(at.Press());
        ride.Until(Terminal.Phases.Travelling);
        Assert.Equal((true, true, 1f), (at.Listed, at.Picked, at.Alpha(0)));
        ride.Until(Terminal.Phases.Dimming);
        Assert.True(at.Picked);
        ride.Until(Terminal.Phases.Arriving);
        Assert.Equal((false, 0), (at.Listed, at.Opened));
        ride.Until(Terminal.Phases.Greeting);
        at.Step();
        Assert.Equal((Terminal.Phases.Choosing, 0f), (at.Phase, at.Alpha(0))); // on the other side another one opens
    }

    [Fact]
    public void A_whole_ride()
    {
        var ride = new Ride();
        ride.Reached.Add(4);
        var at = ride.Open(0).At;
        (at.Act, at.Lasts) = ((n, from, _) => ride.Acts.Add((n, from)), n => n == Terminal.Leaps ? 110 : n == Terminal.Lands ? 35 : 120);
        ride.Talking = true;
        for (int i = 0; i < 50; i++) at.Step();
        Assert.Equal((Terminal.Phases.Greeting, 0f), (at.Phase, at.Dark));
        Assert.False(at.Press());
        ride.Talking = false;
        at.Step();
        Assert.Equal((Terminal.Phases.Choosing, false, 0f), (at.Phase, at.Ready, at.Alpha(0)));
        Assert.False(at.Press()); // the list is still opening
        ride.Until(Terminal.Phases.Choosing);
        Assert.True(at.Title.Shown);
        Assert.True(at.Press());
        ride.Until(Terminal.Phases.Travelling);
        Assert.Equal(1f, at.Dark);
        Assert.Equal(new[] { Terminal.Launch }, ride.Heard);
        Assert.Equal((Terminal.Leaving, true), (at.Shot, at.Seen));
        int steps = 0;
        var flashes = new List<(int, int)>();
        at.Strikes = n => flashes.Add((n, at.Reel));
        while (at.Phase == Terminal.Phases.Travelling) { at.Step(); steps++; Assert.Equal(steps < 324, at.Seen); }
        Assert.Equal(new[] { (Terminal.Leaps, 20), (Terminal.Rests, 0) }, ride.Acts);
        Assert.Equal((Terminal.Journey, 0), (steps, at.Here.Number));
        ride.Until(Terminal.Phases.Arriving);
        Assert.Equal((4, 1, Terminal.Coming, false), (at.Here.Number, at.Reel, at.Shot, at.Seen));
        Assert.Equal(0.6f, at.Light); // the room is low until the glow comes down
        Assert.False(at.Title.Shown);
        Assert.Equal(new[] { 0 }, at.Ways.Select(w => w.Number));
        ride.Until(Terminal.Phases.Greeting);
        Assert.Equal(1f, at.Light);
        Assert.Equal((Terminal.Landing + 1, Terminal.Coming, true), (at.Reel, at.Shot, at.Seen)); // Flynn is still settling
        Assert.Equal(new[] { Terminal.Launch, Terminal.Descent, Terminal.Landed }, ride.Heard);
        Assert.Equal(new[] { (1, 180), (2, 319), (3, 90), (4, 123) }, flashes);
        Assert.Equal((Terminal.Lands, 0), ride.Acts.Last());
        for (int i = 0; i < 35; i++) at.Step();
        Assert.Equal((Terminal.Still, (Terminal.Rests, 0)), (at.Shot, ride.Acts.Last()));
        Assert.Equal(new[] { 1, Terminal.Departs, Terminal.Arrived }, ride.Said);
        ride.Until(Terminal.Phases.Choosing);
        Assert.True(at.Back());
        ride.Until(Terminal.Phases.Gone);
        Assert.Equal((1f, 4), (at.Dark, at.Here.Number));
    }

    [Fact]
    public void The_trip_can_be_cut_short_but_not_at_once()
    {
        var ride = new Ride();
        var at = ride.Open(4).At;
        ride.Until(Terminal.Phases.Choosing);
        at.Press();
        ride.Until(Terminal.Phases.Travelling);
        for (int i = 0; i < 6; i++) { at.Hurry(); at.Step(); }
        at.Hurry();
        Assert.Equal(Terminal.Phases.Travelling, at.Phase);
        at.Step();
        Assert.False(at.Press()); // A does not skip
        at.Hurry();
        Assert.Equal(Terminal.Phases.Dimming, at.Phase);
        ride.Until(Terminal.Phases.Arriving, 60);
        Assert.Equal((Terminal.Still, false), (at.Shot, at.Seen)); // whoever skips sees the arrival from the fixed shot
        ride.Until(Terminal.Phases.Greeting, 60);
        Assert.Equal(new[] { Terminal.Launch, Terminal.Landed }, ride.Heard); // the light coming down has already passed
        Assert.Equal(0, at.Here.Number);
    }

    [Fact]
    public void Where_one_cannot_go_one_is_told_and_stays()
    {
        var ride = new Ride();
        ride.Flags.Add(611);
        var at = ride.Open(4).At;
        ride.Until(Terminal.Phases.Choosing);
        at.Press();
        Assert.Equal((Terminal.Phases.Refusing, Terminal.Fails), (at.Phase, ride.Said.Last()));
        ride.Until(Terminal.Phases.Choosing);
        Assert.Equal(4, at.Here.Number);
        at.Missing = t => t.Number == 0;
        ride.Flags.Clear();
        Assert.True(at.Blocked(at.Ways[0]));
    }

    [Fact]
    public void Alone_there_is_nothing_to_choose()
    {
        var ride = new Ride();
        ride.Open(0);
        ride.Until(Terminal.Phases.Gone);
        Assert.Equal(new[] { 1, Terminal.Alone }, ride.Said);
    }

    [Fact]
    public void The_choice_wraps_around()
    {
        var ride = new Ride();
        ride.Reached.UnionWith(new[] { 1, 2 });
        var at = ride.Open(0).At;
        at.Move(1);
        Assert.Equal(0, at.Chosen); // one cannot choose yet
        ride.Until(Terminal.Phases.Choosing);
        at.Move(-1);
        Assert.Equal(1, at.Chosen);
        at.Move(1);
        Assert.Equal(0, at.Chosen);
    }

    [Fact]
    public void The_places_seen_are_saved()
    {
        var game = new Playthrough();
        game.Terminals.UnionWith(new[] { 0, 4 });
        var saved = game.Record(null);
        game.Terminals.Clear();
        game.Resume(saved);
        Assert.Equal(new[] { 0, 4 }, game.Terminals.OrderBy(t => t));
        game.Resume(saved with { Terminals = null });
        Assert.Empty(game.Terminals);
    }
}
