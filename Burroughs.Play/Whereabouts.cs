using System;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Play;

/// <summary>
/// The flags that no script raises, but the game itself does: which Tokyo you are in, where you have been, who accompanies you, and the Fiends. Doors, people, quests and scripts look at them
/// like all the others.
/// </summary>
public sealed partial class Playthrough
{
    /// <summary>You are in the Tokyo of Law, in that of Chaos, in the forest of map 21, or in map 22 (0x0021BB08).</summary>
    public const int Lawful = 0x223, Chaotic = 0x224, Wooded = 0x295, Purged = 0x465;

    /// <summary>You arrive in a place, or in a part of the world map (0x0021BB08): you know which world you are in, and that you have been there.</summary>
    /// <param name="maze">The number of the Domain, 0 if it is not one: some are in one world or the other.</param>
    /// <param name="places">map/all/MapSystemTable.tbb: the flag of each place.</param>
    public void Reach(int map, int maze, TbcrFile? places)
    {
        if (places != null && PlaceNames.Seen(places, map) is > 0 and var seen) Flags.Add(seen);
        if (maze is >= 6 and <= 10) { (this[Lawful], this[Chaotic]) = (maze < 8, maze >= 8); return; } // the other two stay as they were
        (this[Lawful], this[Chaotic]) = (map is >= 25 and <= 30 or 102, map is >= 31 and <= 35 or 103);
        (this[Wooded], this[Purged]) = (map == 21, map == 22);
    }

    private bool this[int flag] { set { if (value) Flags.Add(flag); else Flags.Remove(flag); } }

    /// <summary>The two that, by accompanying you, change what is found around: the demon and its flag (0x002562E4, 0x00290374).</summary>
    private static readonly (int Demon, int Flag)[] Guests = { (675, 0x262), (677, 0x263) };

    /// <summary>
    /// The seven Fiends: where they are, and the flag that makes them found; the next one keeps them away forever, and no script raises it (0x0026FD14). The last one also wants
    /// the story to have reached a certain flag.
    /// </summary>
    public static readonly (int Map, int Part, int Flag, int After)[] Fiends =
        { (14, 1, 0x570, 0), (3, 8, 0x572, 0), (5, 6, 0x574, 0), (7, 1, 0x576, 0), (8, 1, 0x578, 0), (12, 1, 0x57A, 0), (13, 1, 0x57C, 0x648) };

    /// <summary>
    /// On opening a game each Fiend is drawn on its own, one in 256. The exception is the one of the place where you saved, which stays as it was: otherwise it would be enough to save in front
    /// and reload until it is not there.
    /// </summary>
    /// <param name="upTo">A random number from 0 to the given one, included.</param>
    public void Haunt(Func<int, int>? upTo = null)
    {
        upTo ??= _dice.UpTo;
        foreach (var (map, part, flag, after) in Fiends)
        {
            int roll = upTo(255);
            if (Place is { } here && (here.Map, here.Part) == (map, part)) continue;
            this[flag] = roll == 0 && !Flags.Contains(flag + 1) && (after == 0 || Flags.Contains(after));
        }
    }
}
