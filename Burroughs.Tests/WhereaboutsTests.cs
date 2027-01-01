using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;
using Xunit;

namespace Burroughs.Tests;

public class WhereaboutsTests
{
    private static int[] Worlds(Playthrough game) => new[] { Playthrough.Lawful, Playthrough.Chaotic, Playthrough.Wooded, Playthrough.Purged }.Where(game.Flags.Contains).ToArray();

    /// <summary>0x0021BB08: only where one is now counts; a Domain is given by its number, and of the other two it touches nothing.</summary>
    [Fact]
    public void The_place_tells_which_Tokyo_this_is()
    {
        var game = new Playthrough();
        int[] At(int map, int maze = 0) { game.Reach(map, maze, null); return Worlds(game); }
        Assert.Empty(At(10));
        Assert.Equal(new[] { Playthrough.Lawful }, At(25));
        Assert.Equal(new[] { Playthrough.Lawful }, At(24, 7));
        Assert.Equal(new[] { Playthrough.Chaotic }, At(24, 8));
        Assert.Equal(new[] { Playthrough.Chaotic }, At(35));
        Assert.Equal(new[] { Playthrough.Lawful }, At(102));
        Assert.Equal(new[] { Playthrough.Chaotic }, At(103));
        Assert.Equal(new[] { Playthrough.Wooded }, At(21));
        Assert.Equal(new[] { Playthrough.Lawful, Playthrough.Wooded }, At(24, 6));
        Assert.Equal(new[] { Playthrough.Purged }, At(22));
        Assert.Empty(At(24));
    }

    [Fact]
    public void A_place_remembers_it_has_been_seen()
    {
        byte[] Line(int map, int flag) { var r = new byte[44]; BitConverter.GetBytes((short)map).CopyTo(r, 0x20); BitConverter.GetBytes((short)flag).CopyTo(r, 0x22); return r; }
        var places = TbcrFile.Parse(Fake.Tbcr((4, new byte[4]), (4, new byte[4]), (44, Line(5, 1748).Concat(Line(9, 0)).ToArray())));
        var game = new Playthrough();
        game.Reach(9, 0, places);
        Assert.Empty(game.Flags);
        game.Reach(5, 0, places);
        game.Reach(9, 0, places);
        Assert.Equal(new[] { 1748 }, game.Flags);
    }

    [Fact]
    public void Two_guests_are_seen_by_everyone_around()
    {
        var game = new Playthrough();
        game.Quests.Escorted = (675, 10);
        Assert.Equal(new[] { 0x262 }, game.Flags);
        game.Quests.Escorted = (677, 10);
        Assert.Equal(new[] { 0x263 }, game.Flags);
        game.Quests.Escorted = (300, 10);
        Assert.Empty(game.Flags);
        game.Quests.Escorted = (675, 10);
        game.Quests.Escorted = null;
        Assert.Empty(game.Flags);
    }

    /// <summary>0x0026FD14: one in 256 each; the one of the place where the game was saved stays as it was; those defeated do not come back; the last one waits for the story.</summary>
    [Fact]
    public void Fiends_are_drawn_when_a_save_is_opened()
    {
        var game = new Playthrough();
        int[] Around(int roll) { game.Haunt(upTo => { Assert.Equal(255, upTo); return roll; }); return Playthrough.Fiends.Select(f => f.Flag).Where(game.Flags.Contains).ToArray(); }
        Assert.Empty(Around(1));
        Assert.Equal(new[] { 0x570, 0x572, 0x574, 0x576, 0x578, 0x57A }, Around(0));
        game.Flags.Add(0x648);
        game.Flags.Add(0x573);
        Assert.Equal(new[] { 0x570, 0x574, 0x576, 0x578, 0x57A, 0x57C }, Around(0));
        game.Resume(game.Record(new SavedPlace(null, 7, 1)));
        Assert.Equal(new[] { 0x576 }, Around(9));
        game.Flags.Remove(0x576);
        Assert.DoesNotContain(0x576, Around(0));
    }
}
