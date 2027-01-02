using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Field;
using Burroughs.Formats;

namespace Burroughs.Play;

/// <summary>The tables of the game needed to understand a save of its own. Only the first is indispensable: for what the others say, if they are missing, the report says so.</summary>
public sealed record ImportTables(Roster Roster)
{
    public Quest[] Quests { get; init; } = Array.Empty<Quest>();
    /// <summary>Which clock of the save is for which map (<see cref="PlaceNames.Clocks"/>).</summary>
    public (int Map, int Clock, int Minutes)[] Clocks { get; init; } = Array.Empty<(int, int, int)>();
    /// <summary>How many rows SearchPointTable has: of the relic spots the save says which are full, here it is kept which are empty.</summary>
    public int Yields { get; init; }
    /// <summary>The demons that Mido announces, by row (<see cref="Cathedral.Awaited"/>).</summary>
    public IReadOnlyList<int> Awaited { get; init; } = Array.Empty<int>();
    public StrayMaze[] Dens { get; init; } = Array.Empty<StrayMaze>();
    public Doorway[] Doors { get; init; } = Array.Empty<Doorway>();

    /// <param name="data">The folder with the converted data. Nothing if the party's tables are not there.</param>
    public static ImportTables? Open(string data)
    {
        string fight = Path.Combine(data, "battaglia", "tabelle"), places = Path.Combine(data, "luoghi");
        if (Roster.Open(fight) is not { } roster) return null;
        TbcrFile? Table(params string[] at) => Path.Combine(at.Prepend(data).ToArray()) is var file && GameFiles.Exists(file) ? TbcrFile.Parse(GameFiles.ReadAllBytes(file)) : null;
        var (system, dens, doors) = (Table(places, "MapSystemTable.tbb"), Table(places, "ms_kekai_Table.tbb"), Table(places, "MapHaichiTable.tbb"));
        return new(roster)
        {
            Quests = new[] { "QuestData.tbb", "SubQuestData.tbb" }.Select(t => Table("eventi", t)).OfType<TbcrFile>().SelectMany(Quest.ReadAll).ToArray(),
            Clocks = system == null ? Array.Empty<(int, int, int)>() : PlaceNames.Clocks(system),
            Yields = Table(places, "SearchPointTable.tbb")?.Tables[0].RowCount ?? 0,
            Awaited = Cathedral.Open(fight)?.Awaited ?? Array.Empty<int>(),
            Dens = dens == null ? Array.Empty<StrayMaze>() : StrayMaze.ReadAll(dens),
            Doors = doors == null ? Array.Empty<Doorway>() : Doorway.ReadAll(doors).ToArray(),
        };
    }
}

/// <summary>What came of an import, to show and to write in the log.</summary>
/// <param name="Brought">What is now in our save.</param>
/// <param name="Doubts">What does not add up in this file, or had to be changed.</param>
/// <param name="Missing">What is not imported, in any file.</param>
public sealed record ImportReport(string[] Brought, string[] Doubts, string[] Missing)
{
    public IEnumerable<string> Lines => Brought.Concat(Doubts.Select(d => $"check: {d}")).Concat(Missing.Select(m => $"not imported: {m}"));
}

/// <summary>
/// From a save of the original (<see cref="OriginalSave"/>) to one of ours. Whatever has no place here, or whose meaning is not established, goes in the report instead of being guessed.
/// </summary>
public static class SaveImport
{
    /// <summary>The same in every file: see docs/save-import.md for where each one is.</summary>
    public static readonly string[] Missing =
    {
        "StreetPass and Digital Devil Service data",
        "stat points not assigned yet: no field for them was found",
        "how many times you were defeated: no field for it was found",
        "the filters of Mido's fusion search",
        "the steps left of Estoma (the original drops them on loading too)",
        "the countdowns and bits of the save block whose meaning is not known",
    };

    private const int Least = 4, TownMaps = 200;

    /// <exception cref="SaveRefusedException">The file cannot be imported. The message is for the player.</exception>
    public static (SavedGame Game, ImportReport Report) Read(string file, ImportTables tables)
    {
        var info = new FileInfo(file);
        if (!info.Exists) throw new SaveRefusedException("The file is not there any more.");
        if (info.Length > 16 * OriginalSave.Size) throw new SaveRefusedException("The file is far too big to be a save.");
        byte[] all;
        using (var from = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) // never written to
        {
            all = new byte[from.Length];
            from.ReadExactly(all);
        }
        return Convert(OriginalSave.Read(all), tables);
    }

    /// <exception cref="SaveRefusedException">It agrees with itself, but not with the game's tables.</exception>
    public static (SavedGame Game, ImportReport Report) Convert(OriginalSave from, ImportTables tables)
    {
        var (roster, doubts) = (tables.Roster, new List<string>());
        var hero = from.Hero;
        var gear = hero.Gear.Where(g => g != 0).ToArray();
        foreach (int odd in gear.Where(g => roster.GearOf(g) == null)) doubts.Add($"Flynn wears item {odd}, which is not something to wear: left out");
        gear = gear.Where(g => roster.GearOf(g) != null).ToArray();

        // Worn things are counted in the original's bag (0x00282E54), in ours they are not.
        var bag = from.Things.ToDictionary(t => t.Key, t => t.Value);
        foreach (int worn in gear) bag[worn] = Math.Max(0, bag.GetValueOrDefault(worn) - 1);

        var squad = new List<FighterRecord> { Flynn(from, roster, gear) };
        var slots = new List<int> { -1 };
        var order = from.Order.Distinct().ToArray();
        foreach (var demon in from.Party.OrderBy(d => Array.IndexOf(order, d.Slot) is >= 0 and var at ? at : int.MaxValue))
        {
            if (roster.NameOf(demon.Demon) == "") { doubts.Add($"there is no demon {demon.Demon}: left out of the party"); continue; }
            squad.Add(Companion(demon, roster));
            slots.Add(demon.Slot);
            if (demon.Blessed != 0 || demon.Bonus[0] != 0 || demon.Bonus[1] != 0) doubts.Add($"{roster.NameOf(demon.Demon)} has extra HP or MP: they last until its next level");
        }
        Compare(roster, squad[0], hero.Totals, doubts);
        for (int i = 1; i < squad.Count; i++) Compare(roster, squad[i], from.Party.First(d => d.Slot == slots[i]).Totals, doubts);

        var pages = from.Compendium.Where(p => roster.NameOf(p.Demon) != "").ToArray();
        var ledger = pages.Where(p => p.Written && p.Level is > 0 and <= Growth.Top).Select(p => Leaf(p, roster)).ToArray();
        var quests = Quests(from, tables, doubts);
        var place = from.Kind == 2 ? null : Where(from, doubts);
        if (from.Kind == 2) doubts.Add("the game is finished: it starts over with what it carried");

        int[] Paired(IEnumerable<(int Key, int Value)> of) => of.SelectMany(p => new[] { p.Key, p.Value }).ToArray();
        var clocks = tables.Clocks.Where(c => c.Clock >= 0 && c.Clock < 0x30 && c.Map > 0).Select(c => (c.Map, Left: Math.Min(from.Clocks[c.Clock], c.Minutes * 1800))).Where(c => c.Left > 0).DistinctBy(c => c.Map).ToArray();
        if (tables.Clocks.Length == 0) doubts.Add("the table of the maps is missing: crystals can come back earlier than they should");
        var opened = from.Opened;
        var hoarded = new[] { clocks.FirstOrDefault(c => c.Map == 10).Left, opened.Length }.Concat(opened).Concat(from.Lit).Concat(Paired(clocks.Where(c => c.Map != 10).Select(c => (-c.Map, c.Left)))).ToArray();
        var laden = from.Laden.ToHashSet();
        if (tables.Yields == 0) doubts.Add("the table of the relic spots is missing: those already emptied are full again");
        var knocked = from.Knocked.Select(row => tables.Dens.FirstOrDefault(d => d.Row == row)).OfType<StrayMaze>().Select(d => tables.Doors.FirstOrDefault(p => p.Id == d.Door)).OfType<Doorway>().Select(d => Mapper.KnockOf(d.Row));
        var rounds = from.Rounds;

        var game = new SavedGame(hero.Name, from.Flags, squad.ToArray(), from.Macca, bag.Select(b => new[] { b.Key, b.Value }).ToArray(), from.AppPoints, Math.Max(0, from.Ambush), from.Beside,
            pages.Where(p => p.Fondness > 0).Select(p => new[] { p.Demon, p.Fondness }).ToArray(), pages.Where(p => p.Joined).Select(p => p.Demon).ToArray(), quests, hero.Leaning, Math.Max(0, from.Debt), 0, from.Seconds,
            from.Difficulty, place, hoarded)
        {
            Posts = from.Active.Select(a => a < 0 ? -1 : slots.IndexOf(a)).ToArray(),
            Beaten = pages.Where(p => p.Beaten > 0).Select(p => p.Demon).ToArray(),
            Apps = from.Apps, Ledger = ledger, Seen = from.Seen, Skilled = from.Skilled, Noticed = from.Noticed, Heard = from.Heard,
            Sales = from.Offers.SelectMany(o => new[] { o.Shop, o.Goods ? 1 : 0, o.Shelf, o.Percent, o.Done, o.Left }).Prepend(from.Seconds / Sales.PhaseSeconds).ToArray(),
            Sorts = Paired(from.Sorts.Select((s, i) => (i, s))),
            Terminals = from.Terminals, TerminalName = from.TerminalName is { Length: > 0 } named ? named : null,
            Charted = from.Squares.Concat(from.Marks.Select(m => Mapper.MarkOf(m.Floor, m.Number))).Concat(from.WorldTiles.Select(t => Mapper.TileOf(t.Map, t.Tile))).Concat(knocked).ToArray(),
            Spotted = from.Spotted, Zoom = Math.Clamp(from.Zoom, 0, 2), Deeds = from.Deeds,
            Told = from.Announced.Where(r => r < tables.Awaited.Count).Select(r => tables.Awaited[r]).Concat(from.AnnouncedRecipes.Select(n => -1 - n)).Distinct().ToArray(),
            Sprung = from.Sprung, Resting = Paired(from.Resting.Select(r => (r.Who, from.Seconds + r.Minutes * 60))),
            Cleared = from.Kind == 2, Cycle = from.Cycle, Combed = Enumerable.Range(0, Math.Min(tables.Yields, 512)).Where(y => !laden.Contains(y)).ToArray(), Named = from.Named,
            Patrols = rounds.Length == 0 || from.ActiveQuest == 0 ? null : rounds.SelectMany(r => new[] { r.Slot, r.Stop, from.Seconds + r.Steps / 30 }).Prepend(from.ActiveQuest).ToArray(),
            Dens = Paired(from.Dens.Select(d => (d.Row, d.Minutes == 255 ? Playthrough.Never : from.Seconds + d.Minutes * 60))),
            Surveyed = from.Surveyed, Warned = from.Warned, Broken = from.Broken, Chat = from.Chat, Volumes = from.Volumes,
        };
        return (game, new(Told(game, from), doubts.ToArray(), Missing));
    }

    private static string[] Told(SavedGame g, OriginalSave from) => new[]
    {
        $"{g.Hero}, level {g.Squad[0].Level}, {g.Squad.Length - 1} demons, {g.Macca} macca, {g.Seconds / 3600}:{g.Seconds / 60 % 60:00}:{g.Seconds % 60:00}",
        $"{g.Bag.Count(b => b[1] > 0)} kinds of items, {g.Apps!.Length} Apps and {g.AppPoints} App points, {g.Ledger!.Length} compendium pages",
        $"{g.Flags.Length} flags, {from.QuestMarks.Count(q => (q.Marks & 1) != 0)} quests, {g.Terminals!.Length} terminals, minimap, shops, opened chests, play log, settings",
    };

    private static FighterRecord Flynn(OriginalSave from, Roster roster, int[] gear)
    {
        var hero = from.Hero;
        var (hp, mp) = roster.Growth.Hero(hero.Level); // like the demons': those in the file are from level 1, and 0x0029960C counts them again
        var skills = hero.Skills.Select((s, i) => (Skill: s, Rank: hero.Ranks[i])).Where(s => s.Skill != 0).ToArray();
        return new(0, hero.Name, true, hero.Level, hero.Experience, hero.Hp, hero.Mp, hero.Ailments, 0, Math.Max(Cathedral.OwnSlots(from.Apps.Contains), skills.Length), skills.Select(s => s.Skill).ToArray(), Array.Empty<int>(),
            hp, mp, hero.Bare[2..], gear) { Ranks = skills.Where(s => s.Rank > 1).Select(s => new[] { s.Skill, s.Rank }).ToArray() };
    }

    private static FighterRecord Companion(SavedDemon d, Roster roster)
    {
        var (hp, mp) = Body(roster, d.Demon, d.Level, d.Blessed, d.Bonus[0], d.Bonus[1]);
        var stats = d.Bare.Select((b, i) => Math.Clamp(b + d.Bonus[2 + i], 1, 999)).ToArray();
        return new(d.Demon, roster.NameOf(d.Demon), false, d.Level, d.Experience, d.Hp, d.Mp, d.Ailments, 0, Math.Max(Least, d.Skills.Count(s => s != 0)), d.Skills.Where(s => s != 0).ToArray(), Array.Empty<int>(), hp, mp, stats, Array.Empty<int>())
            { Whispered = d.Whispered, Missed = d.Missed, Lineage = d.Lineage.Length == 0 ? null : d.Lineage.Select(l => new[] { l.Demon, l.Many }).ToArray() };
    }

    private static FighterRecord Leaf(SavedPage p, Roster roster)
    {
        var (hp, mp) = Body(roster, p.Demon, p.Level, p.Blessed, 0, 0);
        return new(p.Demon, roster.NameOf(p.Demon), false, p.Level, p.Experience, hp, mp, 0, 0, Math.Max(Least, p.Skills.Count(s => s != 0)), p.Skills.Where(s => s != 0).ToArray(), Array.Empty<int>(), hp, mp, p.Stats, Array.Empty<int>());
    }

    /// <summary>HP and MP of a demon before its passives: those of its level, what it has on top, and one of three percentages (0x0029C950).</summary>
    private static (int Hp, int Mp) Body(Roster roster, int demon, int level, int blessed, int moreHp, int moreMp)
    {
        if (roster.Follower(demon).Sheet is not { } d) return (1, 0);
        var (hp, mp) = Growth.Body(level, d.Hp, d.HpPerLevel, d.Mp, d.MpPerLevel);
        int percent = blessed switch { 1 => 5, 2 => 8, 3 => 10, _ => 0 };
        int Gift(int of) => percent == 0 ? 0 : Math.Max(1, of * percent / 100);
        return (Math.Clamp(hp + moreHp + Gift(hp), 1, 9999), Math.Clamp(mp + moreMp + Gift(mp), 0, 9999));
    }

    /// <summary>The file says how much each one totals: if here it comes out different, one of the two is wrong, and it is said.</summary>
    private static void Compare(Roster roster, FighterRecord who, int[] totals, List<string> doubts)
    {
        var made = roster.Again(who);
        var ours = new[] { made.MaxHp, made.MaxMp }.Concat(made.Stats).ToArray();
        string[] names = { "HP", "MP", "St", "Dx", "Ma", "Ag", "Lu" };
        var off = ours.Zip(totals, names).Where(t => t.First != t.Second).Select(t => $"{t.Third} {t.Second} in the file, {t.First} here").ToArray();
        if (off.Length > 0) doubts.Add($"{who.Name}: {string.Join("; ", off)}");
    }

    private static QuestRecord Quests(OriginalSave from, ImportTables tables, List<string> doubts)
    {
        var prey = new List<int[]>();
        foreach (var hunt in from.Hunts.Where(h => h.Counts.Any(c => c > 0)))
        {
            if (tables.Quests.FirstOrDefault(q => q.Number == hunt.Quest) is not { } quest) { doubts.Add($"what quest {hunt.Quest} asks for is not known: its prey is counted again from zero"); continue; }
            for (int i = 0; i < quest.Needs.Length && i < hunt.Counts.Length; i++)
                if (quest.Needs[i].What == QuestNeed.Foe && hunt.Counts[i] > 0) prey.Add(new[] { quest.Number, quest.Needs[i].Number, hunt.Counts[i] });
        }
        var marks = from.QuestMarks;
        return new(marks.Select(q => new[] { q.Number, QuestLog.Translated(q.Marks, q.More) }).Where(q => q[1] != 0).ToArray(), prey.ToArray(), from.ActiveQuest, marks.Where(q => q.Step > 1).Select(q => new[] { q.Number, q.Step }).ToArray(),
            from.Escorted is { } ward ? new[] { ward.Demon, ward.Hp } : null, from.Tested);
    }

    private static SavedPlace Where(OriginalSave from, List<string> doubts)
    {
        var at = from.Place;
        if (at.Ground == SavedGround.Town)
        {
            if (at.Map <= TownMaps) throw new SaveRefusedException("The save is damaged: the town it was made in does not exist.");
            doubts.Add("it was saved in a room of a town: you start from the list of the town's places"); // our saves do not keep the room
            return new(at.Map - TownMaps);
        }
        if (at.Map == ZoneName.Domains && at.Domain == 0)
        {
            // Its plan is in the file, but which chest was at the bottom is not known: better outside than in another labyrinth.
            doubts.Add("it was saved inside a random Domain: you start in front of its entrance");
            at = from.Mouth;
            return On(at with { Facing = at.Facing + 180, Eye = at.Facing + 180 });
        }
        return On(at.Map == ZoneName.Domains ? at with { Part = at.Domain } : at);
    }

    private static SavedPlace On(SavedSpot at) => new(null, at.Map, at.Part, new[] { at.X, at.Y, at.Z }, at.Facing, at.Ground == SavedGround.World ? 0 : at.Eye, at.Floor < 0 ? null : at.Floor);
}
