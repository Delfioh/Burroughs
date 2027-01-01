using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Play;

/// <summary>How you start again after an ending: the first two answers of clearSaveProc. The third repeats the explanation.</summary>
public enum Rebirth { Reincarnation, NewLife }

public sealed partial class Playthrough
{
    /// <summary>Raised by an ending: credits seen once can be skipped, and the difficulty is chosen from the start (0x001C35D8, 0x001B0FE0).</summary>
    public const int CreditsSeen = 0x565, Expert = 0x555, Cleared = 0x556;
    /// <summary>With reincarnation the menu shows at once what the story unlocks later.</summary>
    private static readonly int[] Awake = { 0x410, 0x466 };

    /// <summary>The last item of the list that carries over: after it come the key items and the relics (0x003951F4).</summary>
    public const int LastCarried = 830;

    /// <summary>Skill Expansion and Demon Skill+: of these Apps the levels stay.</summary>
    public static bool Endures(int app) => app is >= 0x77 and <= 0x7E;

    /// <summary>The endings seen, in the order in which the save slot lights their stars (0x001A1954).</summary>
    public static readonly int[] Endings = { 0x67A, 0x67B, 0x679, 0x678 };

    /// <summary>The flags an ending does not lower: allowed fusions, endings seen, difficulty (0x001C35D8).</summary>
    public static bool Outlives(int flag) => flag switch
    {
        0x452 or 0x453 or 0x454 or 0x46F => false,
        >= 0x426 and < 0x45C or 0x464 or >= 0x467 and < 0x475 => true,
        Expert or Cleared or 0x557 => true,
        >= 0x674 and <= 0x67B => true,
        >= 0x800 and < 0xA20 => true,
        _ => false,
    };

    /// <summary>
    /// The game you start again from: without a place, because it starts from the prologue. Compendium, analysis, Play Log, time, allowed fusions and
    /// some Apps always carry over; when reincarnating also Flynn's level with what he knows and wears, Macca, App points, items and the demons' fondness (0x001C3B90 clears it, 0x001C3B74 does not). Not the demons, in neither case:
    /// the original brings back only the one entrusted to the online service, which is not here.
    /// </summary>
    public SavedGame Reborn(Rebirth how)
    {
        Gather();
        Hero?.Rest(); // 0x00334110
        var was = Record(null);
        bool same = how == Rebirth.Reincarnation;
        var flags = was.Flags.Where(Outlives).Concat(new[] { CreditsSeen, Expert, Cleared }).Concat(same ? Awake : Array.Empty<int>()).Distinct().ToArray();
        return was with
        {
            Flags = flags,
            Squad = same ? was.Squad.Where(f => f.Hero).ToArray() : Array.Empty<Burroughs.Battle.FighterRecord>(),
            Macca = same ? was.Macca : 0,
            AppPoints = same ? was.AppPoints : 0,
            Bag = same ? was.Bag.Where(b => b[0] <= LastCarried && b[1] > 0).ToArray() : Array.Empty<int[]>(),
            Apps = (was.Apps ?? Array.Empty<int>()).Where(Endures).ToArray(),
            Ambush = 0, Beside = Array.Empty<int>(), Fondness = same ? was.Fondness : Array.Empty<int[]>(), Skilled = Array.Empty<int>(), Quests = null, Leaning = 0, Debt = 0, Defeats = 0,
            Hoarded = null, Posts = null, Seen = null, Sales = null, Sorts = null, Terminals = null, Charted = null, Surveyed = Array.Empty<int>(), TerminalName = null,
            Spotted = null, Zoom = 0, Sprung = null, Resting = null, Patrols = null, Dens = null, Den = null, Combed = null, Named = null, Heard = null, Warned = null, Broken = null, Noticed = null, Chat = 0, Cleared = true,
        };
    }
}
