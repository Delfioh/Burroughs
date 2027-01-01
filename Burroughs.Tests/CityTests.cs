using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Burroughs.Events;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>The town: who appears in the lists, where one goes, how long it takes. Places, rooms and people are made up.</summary>
public class CityTests
{
    private static void Text(byte[] row, int at, string text) => Encoding.ASCII.GetBytes(text).CopyTo(row, at);
    private static void U16(byte[] row, int at, int value) => BitConverter.GetBytes((ushort)value).CopyTo(row, at);

    private static byte[] Map(byte number, byte list, string name, int points = -1)
    {
        var r = new byte[136];
        (r[0], r[1]) = (number, list);
        Text(r, 2, name);
        Text(r, 0x40, "plastico");
        BitConverter.GetBytes(points).CopyTo(r, 0x60);
        U16(r, 0x64, 90);
        Text(r, 0x68, "rovine");
        return r;
    }

    private static byte[] Place(string name, byte id, PlaceKind kind, int to = 0, int needs = 0, int unless = 0, string check = "0", string asks = "0", int happens = 0)
    {
        var r = new byte[208];
        Text(r, 0, name);
        (r[0x20], r[0x21]) = (id, (byte)kind);
        U16(r, 0x28, 3);
        Text(r, 0x2C, check);
        U16(r, 0x3C, needs);
        U16(r, 0x3E, unless);
        BitConverter.GetBytes(happens).CopyTo(r, 0x40);
        Text(r, 0x44, "e077_01");
        U16(r, 0x54, to);
        Text(r, 0x5C, "0");
        Text(r, 0x6C, asks);
        Text(r, 0x80, "Un posto.");
        r[0x7C] = (byte)(happens != 0 ? 1 : 0); // the story
        return r;
    }

    private static byte[] Person(int room, int figure, int side, string procedure, int group = 0, int needs = 0, int unless = 0)
    {
        var r = new byte[212];
        U16(r, 0, room);
        U16(r, 2, figure);
        BitConverter.GetBytes((short)side).CopyTo(r, 6);
        U16(r, 0xA, group);
        U16(r, 0xE, needs);
        U16(r, 0x12, unless);
        Text(r, 0x16, procedure);
        Text(r, 0x26, $"Tizio {figure}");
        return r;
    }

    private static byte[] Room(int number, int from = 0, int until = 0)
    {
        var r = new byte[108];
        U16(r, 0, number);
        U16(r, 0x22, 11);
        U16(r, 0x24, from);
        U16(r, 0x26, until);
        U16(r, 0x28, 88);
        Text(r, 0x2A, "e088_02");
        return r;
    }

    private static CityTable City()
    {
        var none = (208, Array.Empty<byte>());
        byte[] one = new[]
        {
            Place("Chiuso", 1, PlaceKind.Event, unless: 5), Place("Aperto", 1, PlaceKind.Event, happens: 77), Place("Mai", 1, PlaceKind.Map), Place("Prova", 2, PlaceKind.Map, check: "vietato"),
            Place("Stanza", 3, PlaceKind.Room, to: 6), Place("Altrove", 4, PlaceKind.Map, to: 9, asks: "m001_01"), Place("Nulla", 5, PlaceKind.Nothing), Place("Grotta", 6, PlaceKind.Dungeon, to: 10, needs: 8),
        }.SelectMany(r => r).ToArray();
        var points = new byte[64];
        Text(points, 32, "segno_B");
        return new CityTable(Fake.Tbcr((136, Map(1, 0, "Paese", 9).Concat(Map(9, 1, "Castello")).ToArray()), (208, one), (208, Place("Ritorno", 1, PlaceKind.Map, to: 1)), none, none, none, none, none, none, (32, points)));
    }

    [Fact]
    public void Entering_a_screen_plays_its_own_procedure_only_if_the_city_has_it()
    {
        foreach (bool has in new[] { true, false })
        {
            var trip = new Trip();
            trip.Town.Knows = (file, _) => has && file == "m001";
            trip.Town.Enter(1);
            trip.Run(60);
            Assert.Equal(has ? 1 : 0, trip.Played.Count);
            Assert.Equal(has ? Town.Phases.Welcoming : Town.Phases.Choosing, trip.Town.Phase);
            trip.Talking = false;
            trip.Run(2);
            Assert.Equal(Town.Phases.Choosing, trip.Town.Phase);
        }
    }

    private static CityRooms Rooms() => new(Fake.Tbcr((108, Room(6, from: 50, until: 51).Concat(Room(7)).ToArray()),
        (212, new[] { Person(6, 20, -40, "n006_01"), Person(6, 21, 40, "n006_02", group: 3), Person(6, 22, 60, "n006_02", group: 3), Person(6, 23, 0, "n006_03", needs: 4), Person(7, 24, 0, "n007_01") }.SelectMany(r => r).ToArray())));

    private sealed class Trip
    {
        public HashSet<int> Flags { get; } = new() { 5 };
        public List<string> Played { get; } = new();
        public bool Talking;
        public int Reply;
        public Town Town { get; }

        public Trip() => Town = new Town(City(), Rooms(), Flags, name => name != "vietato") { Play = (file, name) => { Played.Add($"{file}/{name}"); Talking = true; }, Talks = () => Talking, Reply = () => Reply,
            Ask = whom => { if (whom != null) _stage.Ask("", whom); else _stage.Dismiss(); }, Show = (_, _, who) => Lit = who };
        private readonly EventStage _stage = new();
        public int Lit;
        public string? Asks => _stage.Message == null ? null : "";

        public TownExit? Run(int steps)
        {
            for (int i = 0; i < steps; i++) { _stage.Tick(); if (Town.Step() is { } exit) return exit; }
            return null;
        }
    }

    /// <summary>A door on the map leads straight into a room; on leaving there is no town to go back to.</summary>
    [Fact]
    public void A_room_entered_from_a_map_is_over_when_one_leaves()
    {
        var trip = new Trip();
        Assert.Null(trip.Town.Call(7));
        trip.Run(60);
        Assert.Equal("n007/n007_01", Assert.Single(trip.Played)); // it is alone: it is spoken to at once
        trip.Talking = false;
        Assert.Null(trip.Run(60));
        Assert.Equal((Town.Phases.Gone, null, null), (trip.Town.Phase, trip.Town.Room, trip.Town.Map));

        trip.Flags.Add(50); // now something happens in there
        Assert.Equal((88, "e088_02"), (trip.Town.Call(6)!.Event!.Event, trip.Town.Call(6)!.Event!.Name));
        Assert.Null(trip.Town.Call(99));
        Assert.Equal(Town.Phases.Gone, trip.Town.Phase);
    }

    [Fact]
    public void The_list_stays_while_the_light_comes_and_the_question_rises_after_it()
    {
        var town = new Town(City(), Rooms(), new HashSet<int> { 5 }, _ => true) { Knows = (_, _) => true }; // the entry script is there, and says nothing
        town.Enter(1);
        int opened = 0, still = 0;
        for (int i = 1; i <= 60; i++)
        {
            town.Step();
            Assert.True(town.Lists, $"step {i}: the list must never disappear");
            Assert.Equal(i > Town.Fades, town.Points);
            if (opened == 0 && town.Strip.Open) opened = i;
            if (still == 0 && town.Strip.Open && town.Strip.Drop == 0 && town.Strip.Shift == 0) still = i;
        }
        Assert.Equal((12, 31), (opened, still)); // the original: still at step 31; at 18 16 pixels are missing, so it opens at 12
        town.Press();
        for (int i = 0; i < 9; i++) town.Step();
        Assert.True(town.Lists);
        Assert.False(town.Strip.Open);
    }

    [Fact]
    public void A_room_is_lit_in_two_steps_and_not_in_ten()
    {
        var town = new Town(City(), Rooms(), new HashSet<int> { 5 }, _ => true);
        town.Call(6);
        Assert.Equal(Town.Phases.Entering, town.Phase);
        var dark = new List<float>();
        for (int i = 0; i < 2; i++) { town.Step(); dark.Add(town.Dark); }
        Assert.Equal(new[] { 0.8f, 0 }, dark); // The original, at the castle of Mikado: 0.18 of light, then full
        Assert.NotEqual(Town.Phases.Entering, town.Phase);
    }

    [Theory]
    [InlineData(3, 170)]
    [InlineData(4, 130)]
    [InlineData(5, 95)]
    [InlineData(6, 65)]
    [InlineData(10, 0)]
    public void The_picture_slides_in_slowing_down(int came, float aside) => Assert.Equal(aside, Town.Aside(came));

    [Fact]
    public void A_side_quest_keeps_the_town_from_telling_the_story()
    {
        int asked = 0;
        bool busy = true;
        var town = new Town(City(), Rooms(), new HashSet<int> { 5 }, _ => true) { Halts = () => { asked++; return busy; } };
        town.Enter(1);
        for (int i = 0; i < 60; i++) town.Step();
        Assert.Equal("Aperto", town.Place!.Name);
        Assert.True(town.Press());
        Assert.Equal(Town.Phases.Welcoming, town.Phase);
        town.Step();
        Assert.Equal((Town.Phases.Choosing, 1), (town.Phase, asked)); // one is still here
        busy = false;
        Assert.True(town.Press());
        Assert.Equal(Town.Phases.Shutting, town.Phase);
        for (int i = 0; i < 60; i++) town.Step();
        town.Enter(1);
        for (int i = 0; i < 60; i++) town.Step();
        town.Move(1);
        busy = true;
        Assert.True(town.Press()); // any room
        Assert.Equal((Town.Phases.Shutting, 2), (town.Phase, asked));
    }

    [Fact]
    public void The_first_row_that_can_be_shown_takes_the_place()
    {
        var city = City();
        Assert.Equal(new[] { "Aperto", "Stanza", "Altrove" }, city.Open(0, f => f == 5, n => n != "vietato").Select(p => p.Name));
        Assert.Equal(new[] { "Chiuso", "Prova", "Stanza", "Altrove", "Grotta" }, city.Open(0, f => f == 8, _ => true).Select(p => p.Name));
        Assert.Equal((3, "Un posto.", null), (city.List(0)[0].Shot, city.List(0)[0].About, city.List(0)[0].Asks));
        Assert.Equal("segno_B", city.Point(city.Maps[0], 1));
        Assert.Null(city.Point(city.Maps[1], 1));
        Assert.Null(city.Point(city.Maps[0], -1));
    }

    [Fact]
    public void The_model_falls_in_ruins_with_its_flag()
    {
        var trip = new Trip();
        trip.Town.Enter(1);
        Assert.Equal("plastico", trip.Town.Model);
        trip.Flags.Add(90);
        Assert.Equal("rovine", trip.Town.Model);
        Assert.Throws<ArgumentOutOfRangeException>(() => trip.Town.Enter(3));
    }

    [Fact]
    public void Leaving_takes_the_list_away_moves_closer_and_goes_dark()
    {
        var trip = new Trip();
        trip.Town.Enter(1);
        Assert.False(trip.Town.Move(1)); // while it opens one cannot choose
        trip.Run(Town.Fades);
        Assert.Equal((Town.Phases.Choosing, 0f), (trip.Town.Phase, trip.Town.Dark));
        Assert.True(trip.Town.Press());
        trip.Run(Town.Shuts);
        Assert.Equal((Town.Phases.Departing, 0), (trip.Town.Phase, trip.Town.Leaving));
        trip.Run(Town.Departs);
        Assert.Equal((Town.Phases.Darkening, 0f), (trip.Town.Phase, trip.Town.Dark));
        var exit = trip.Run(Town.Fades + 1);
        Assert.Equal((77, "e077_01"), (exit!.Event!.Event, exit.Event.Name));
        Assert.Equal((Town.Phases.Gone, 1f), (trip.Town.Phase, trip.Town.Dark));
    }

    [Fact]
    public void A_no_keeps_you_where_you_are_and_a_yes_lets_you_go()
    {
        var trip = new Trip { Reply = 1 };
        trip.Town.Enter(1);
        trip.Run(Town.Fades);
        trip.Town.Move(-1);
        Assert.Equal(("Altrove", 0), (trip.Town.Place!.Name, trip.Town.Looking));
        trip.Town.Press();
        trip.Run(100);
        Assert.Equal((Town.Phases.Asking, "m001/m001_01"), (trip.Town.Phase, trip.Played.Single()));
        trip.Talking = false;
        trip.Run(1);
        Assert.Equal(Town.Phases.Choosing, trip.Town.Phase);
        trip.Reply = 0;
        trip.Town.Press();
        trip.Run(20);
        trip.Talking = false;
        trip.Run(1 + Town.Departs + Town.Fades + 1);
        Assert.Equal(("Castello", "Ritorno"), (trip.Town.Map!.Name, trip.Town.Place!.Name));
        // On return the chosen entry is still that one.
        trip.Run(Town.Fades);
        trip.Town.Press();
        trip.Run(Town.Shuts + Town.Departs + Town.Fades + 1);
        Assert.Equal(("Paese", 2), (trip.Town.Map!.Name, trip.Town.Chosen));
    }

    [Fact]
    public void In_a_room_you_choose_whom_to_talk_to_and_go_back_to_the_town()
    {
        var trip = new Trip();
        trip.Town.Enter(1);
        trip.Run(Town.Fades);
        trip.Town.Move(1);
        trip.Town.Press();
        trip.Run(Town.Shuts + Town.Departs + Town.Fades + 1);
        Assert.Equal((Town.Phases.Entering, 11), (trip.Town.Phase, trip.Town.Room!.Backdrop));
        trip.Run(Town.Fades);
        Assert.Equal(new[] { 1, 2 }, trip.Town.People.Select(p => p.Length)); // the two of the same group are a single entry
        Assert.False(trip.Town.Move(1)); // while the list is coming in nobody answers, and nobody is lit
        Assert.Equal(2, trip.Lit);
        trip.Run(StageChoice.Opens + 1);
        Assert.Equal(0, trip.Lit);
        trip.Town.Move(1);
        Assert.Equal(1, trip.Lit);
        trip.Town.Press();
        trip.Run(StageChoice.Shuts + StageMessage.Closes - 1);
        Assert.Equal((Town.Phases.Answering, 0), (trip.Town.Phase, trip.Played.Count));
        trip.Run(1);
        Assert.Equal((Town.Phases.Talking, "n006/n006_02", null), (trip.Town.Phase, trip.Played.Single(), trip.Asks));
        trip.Flags.Add(4); // while talking someone has arrived
        trip.Talking = false;
        trip.Run(1);
        Assert.Equal((Town.Phases.Meeting, 3), (trip.Town.Phase, trip.Town.People.Count));
        Assert.Equal(1, trip.Lit);
        trip.Run(StageChoice.Opens);
        Assert.True(trip.Town.Back());
        trip.Run(StageChoice.Shuts + 1);
        Assert.Equal((Town.Phases.Closing, 0.1f), (trip.Town.Phase, trip.Town.Dark)); // on leaving, the band goes out while it gets dark (seen in the original)
        trip.Run(Town.Fades);
        Assert.Equal((Town.Phases.Rising, null, "Stanza"), (trip.Town.Phase, trip.Town.Room, trip.Town.Place!.Name));
    }

    [Fact]
    public void An_event_can_stand_in_for_a_room()
    {
        var trip = new Trip();
        trip.Flags.Add(50);
        trip.Town.Enter(1);
        trip.Run(Town.Fades);
        trip.Town.Move(1);
        trip.Town.Press();
        Assert.Equal((88, "e088_02"), trip.Run(100) is { Event: { } e } ? (e.Event, e.Name) : default);
    }

    [Fact]
    public void Whoever_is_alone_is_spoken_to_at_once()
    {
        var rooms = Rooms();
        Assert.Single(CityRooms.Entries(rooms.In(7, _ => false)));
        Assert.Empty(rooms.In(8, _ => true));
        var stage = new EventStage();
        stage.Furnish(11, CityRooms.Entries(rooms.In(6, _ => false)), 0);
        Assert.Equal(new[] { (20, true), (21, false), (22, false) }, stage.Figures.Select(f => (f.Number, f.Speaks)));
        stage.Ask("Con chi?", new(new[] { "Uno", "Due" }, chosen: 1));
        Assert.Equal((1, false, true), (stage.Choice!.Chosen, stage.Message!.Written, stage.Message.Narrates));
        for (int i = 1; i < StageChoice.Opens; i++) stage.Tick();
        Assert.False(stage.Message.Written || stage.Choice.Lettered);
        stage.Tick();
        Assert.True(stage.Message.Written && stage.Choice.Lettered);
        stage.Furnish(null, Array.Empty<CityPerson[]>(), 0);
        Assert.Empty(stage.Figures);
    }
}
