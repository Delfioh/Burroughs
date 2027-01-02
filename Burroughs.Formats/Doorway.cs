using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Burroughs.Formats;

/// <summary>What a point of the map does. The numbers are the game's.</summary>
public enum DoorwayKind
{
    /// <summary>Crossed by walking, on the same level: the zone next door (0x001B9878, the same code as Up and Down).</summary>
    Along = 0,
    /// <summary>Crossed by walking: to a higher level, or a lower one.</summary>
    Up = 1, Down = 2,
    Door = 3,
    /// <summary>A lift: A starts its procedure of mapsys_scr, which asks where to go (<see cref="Lift"/>, 0x001BD414).</summary>
    Lift = 4,
    /// <summary>A jump down from an edge.</summary>
    Drop = 5,
    /// <summary>
    /// An armorer: A starts the script that asks for the password and then opens the counter (e504_03, 0x001B9BC8). The counter's number takes the place of the
    /// map.
    /// </summary>
    Armoury = 6,
    /// <summary>A terminal: its number takes the place of the map (<see cref="TerminalSpot"/>).</summary>
    Goods = 7, Bar = 9,
    /// <summary>The way out of a place, to the overworld or to another place, just by walking into it (0x001BA044).</summary>
    Terminal = 8,
    /// <summary>Back to town. There is only one: the gate of Naraku.</summary>
    Outside = 0xA,
    /// <summary>Someone to talk to: A starts their script (0x001BA154).</summary>
    Exit = 0xB,
    /// <summary>Someone's room: its number takes the place of the map (0x001BA26C).</summary>
    Talk = 0xC,
    /// <summary>Something happens when passing: with a script it works like Event (0x001BA2EC).</summary>
    Room = 0xD,
    /// <summary>Like Passing, but it is crossed instead of stood on (0x001BA348).</summary>
    Passing = 0xE,
    /// <summary>The script starts only by pressing A (0x001BA39C).</summary>
    Threshold = 0xF,
    /// <summary>The script starts only by pressing A (0x001BA39C).</summary>
    Inspect = 0x10,
    Event = 0x11,
    /// <summary>
    /// A door that the story can make talk: with a row that holds, A starts that script, otherwise Flynn goes through. It is always there (0x0027BEBC). It is called sealed only if
    /// it is in the list of blocks, which is empty in the game (0x001BA4CC, 0x0030F6FC).
    /// </summary>
    Seal = 0x12,
    /// <summary>Something to read, with a script of the map itself (msNN_...): with A, or by passing (0x001BA6D8, 0x001BA720).</summary>
    Shut = 0x13, ShutToo = 0x14,
    /// <summary>The two gates of a Domain, PREV and NEXT (0x00284C14), and the barrier that leads into it. Burroughs asks before going through.</summary>
    Notice = 0x15, NoticeToo = 0x16, NoticeHere = 0x17,
    /// <summary>A sign to read: the point is not in this table, it comes from its own (<see cref="Formats.Board"/>).</summary>
    MazeBack = 0x1B, MazeOnward = 0x1C, Barrier = 0x1D,
    /// <summary>A manhole to climb down, and a tunnel to crawl through: both with down on the D-pad (0x001BAA44).</summary>
    Board = 0x1E,
    /// <summary>A manhole to climb down, and a tunnel to crawl through: both with down on the D-pad (0x001BAA44).</summary>
    CrawlToo = 0x1F, Crawl = 0x20,
    /// <summary>A gap to jump over with A (0x001BE7DC).</summary>
    Climb = 0x21,
    /// <summary>A gap to jump over with A (0x001BE7DC).</summary>
    Leap = 0x22,
    ClimbFar = 0x23, DropFar = 0x24,
    /// <summary>
    /// The point of a ramp where the minimap changes floor: whoever crosses it is on the floor written in place of the map (0x001B9800). They come in pairs, one
    /// per direction. It is not drawn and stops nobody.
    /// </summary>
    Portal = 0x25, Warp = 0x26,
    /// <summary>
    /// The point of a ramp where the minimap changes floor: whoever crosses it is on the floor written in place of the map (0x001B9800). They come in pairs, one per direction. It is
    /// not drawn and stops nobody.
    /// </summary>
    Storey = 0x27,
    /// <summary>A hole to jump into, with down on the D-pad: its script starts at the bottom (0x001BADE0).</summary>
    Recalled = 0x29,
    /// <summary>Like Outside (0x001BA104). There is only one, on map 13.</summary>
    Hole = 0x28,
    /// <summary>A door to another map: opened with A, like Door (0x001B9950).</summary>
    Away = 0x2A,
    /// <summary>On the overworld, a place entered by pressing A (0x001D50D0).</summary>
    DoorOut = 0x2C,
    /// <summary>
    /// On the overworld, the points where A starts a script (0x001D51B4, 0x001D52B8, 0x001D539C, 0x001D54FC): meetings, passages between zones, people who take
    /// Flynn elsewhere. Any difference among them is in what the script then does.
    /// </summary>
    Place = 0x2E,
    /// <summary>
    /// On the overworld, the points where A starts a script (0x001D51B4, 0x001D52B8, 0x001D539C, 0x001D54FC): meetings, passages between zones, people who take Flynn elsewhere. Any
    /// difference among them is in what the script then does.
    /// </summary>
    Scene = 0x2F, SceneOnce = 0x30, Crossing = 0x31, CrossingBack = 0x35,
    /// <summary>A challenge (0x001D56B0).</summary>
    SceneNow = 0x33,
    /// <summary>A spot to search for relics, in a place (0x001B9CD0) and on the overworld (0x001D55EC).</summary>
    Rummage = 0x18, Digging = 0x36,
    /// <summary>
    /// A point of the map to go through, or where something happens (map/all/MapHaichiTable.tbb, table 0, 32 bytes).
    /// </summary>
    /// <param name="Id">The first of the two names; the second is the opposite side's.</param>
    /// <param name="Facing">Which way it faces: whoever goes through faces the other way.</param>
    Challenge = 0x37,
}

/// <summary>
/// A point of the map to go through, or where something happens (map/all/MapHaichiTable.tbb, table 0, 32 bytes).
/// </summary>
/// <param name="Id">The first of the two names; the second is the opposite side's.</param>
/// <param name="Facing">Which way it faces: whoever goes through faces the other way.</param>
public sealed record Doorway(uint Id, uint Twin, int Map, int Part, DoorwayKind Kind, int ToMap, int ToPart, int ToPlace, Vector3 At, float Facing, int Size)
{
    /// a sign: the same
    private static readonly (float Width, float Height, float Depth)[] Sizes =
    {
        (300, 200, 120), (250, 200, 250), (600, 200, 120), (1200, 200, 120), (2200, 200, 120),
        (4000, 200, 120), (300, 300, 300), (500, 200, 500), (100, 200, 120), (900, 200, 120),
        (200, 200, 120), // <summary>Its row in the table, where the game notes the signs already seen. -1 if it does not come from there.</summary>
        (200, 200, 100), // a sign: the same
    };

    /// <summary>
    /// Whether pressing A makes it: doors, counters, bars, rooms, terminals, people and points to touch. They are those from which Flynn goes to state 26.
    /// </summary>
    public (int Floor, int Number)[] Charts { get; init; } = Array.Empty<(int, int)>();
    /// <summary>
    /// The voice that calls Flynn back from the edge of a dream, one per dream and two in the third (0x001BAE78): given by the byte that elsewhere is the sound.
    /// </summary>
    public int Row { get; init; } = -1;
    /// <summary>
    /// The sign: among those with the same number above zero only the nearest is shown; with -1 it is visible only if no wall is in between (0x001E602C).
    /// </summary>
    public int? Creak { get; init; }
    /// <summary>Whether pressing A makes it: doors, counters, bars, rooms, terminals, people and points to touch. They are those from which Flynn goes to state 26.</summary>
    public bool Creaks => Kind is DoorwayKind.Door or DoorwayKind.DoorOut or DoorwayKind.Goods or DoorwayKind.Bar or DoorwayKind.Room or DoorwayKind.Terminal or DoorwayKind.Exit or DoorwayKind.Talk or DoorwayKind.Inspect;
    /// <summary>The voice that calls Flynn back from the edge of a dream, one per dream and two in the third (0x001BAE78): given by the byte that elsewhere is the sound.</summary>
    public int? Recall => Kind != DoorwayKind.Recalled ? null : (Creak - 0xAF) switch { 0x1E => 2003, 0x1F => 3003, 0x20 => 401004, 0x21 => 401096, _ => null };
    /// <summary>The sign: among those with the same number above zero only the nearest is shown; with -1 it is visible only if no wall is in between (0x001E602C).</summary>
    public int Group { get; init; }
    private static (int, int)[] ChartsOf(ReadOnlySpan<byte> r)
    {
        var all = new[] { ((int)r[0xB], (int)r[0xC]), (r[0xD], r[0xE]), (r[0xF], r[0x10]) }.Where(c => c != (0, 0)).ToArray();
        return all.Length == 0 ? Array.Empty<(int, int)>() : all;
    }

    /// <summary>The drawings of the grid of area_next.bam: width in meters, and "u" or "s" for stairs that go up or down.</summary>
    public static readonly string[] Warnings = { "03", "04s", "04u", "06", "06s", "06u", "12", "22", "40" };
    /// <summary>Which drawing announces this passage (0x0027C0EC, then 0x002C88A8). -1 if none: only those that change zone by walking are announced.</summary>
    public int Warning => Kind switch
    {
        DoorwayKind.Up => Size is 3 or 4 or 9 ? 5 : 2,
        DoorwayKind.Down => Size is 3 or 4 ? 4 : 1,
        DoorwayKind.Along or DoorwayKind.Outside or DoorwayKind.Away => Size switch { 2 => 3, 3 => 6, 4 => 7, 5 => 8, _ => 0 },
        _ => -1,
    };

    public (float Width, float Height, float Depth) Extent => (uint)Size < (uint)Sizes.Length ? Sizes[Size] : Sizes[0];

    public static IEnumerable<Doorway> ReadAll(TbcrFile table)
    {
        var rows = table.Tables[0];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i);
            if (r[8] == 0xFF) yield break;
            yield return new Doorway(BinaryPrimitives.ReadUInt32LittleEndian(r), BinaryPrimitives.ReadUInt32LittleEndian(r[4..]), r[8], r[9], (DoorwayKind)r[10],
                r[0x12], r[0x13], Short(r, 0x14), Vector(r, 0x16), Short(r, 0x1C), r[0x1E]) { Charts = ChartsOf(r), Row = i, Group = (sbyte)r[0x1F], Creak = r[0x11] < 0x63 ? 0xAF + r[0x11] : null };
        }
    }

    /// <summary>Whether another screen is behind it: a counter, a bar, a room.</summary>
    public bool Indoors => Kind is DoorwayKind.Goods or DoorwayKind.Bar or DoorwayKind.Room;

    /// <summary>Whether A starts this point's script. A door with a row that holds does the same: first something happens, and Flynn does not go through (0x0027BFBC).</summary>
    public bool Speaks => Kind is DoorwayKind.Armoury or DoorwayKind.Seal or DoorwayKind.Hole or DoorwayKind.Portal or DoorwayKind.Door or DoorwayKind.DoorOut or DoorwayKind.Talk or DoorwayKind.Inspect or DoorwayKind.Shut or DoorwayKind.ShutToo
        or DoorwayKind.Notice or DoorwayKind.NoticeToo or DoorwayKind.Board or DoorwayKind.Scene or DoorwayKind.SceneOnce or DoorwayKind.Crossing or DoorwayKind.CrossingBack;

    /// <summary>Whether the script starts by itself on arrival.</summary>
    public bool Calls => Kind is DoorwayKind.Event or DoorwayKind.Passing or DoorwayKind.Threshold or DoorwayKind.NoticeHere or DoorwayKind.SceneNow;

    /// <summary>
    /// Whether it gets dark before the script, in ten steps, and the scene starts in black (states 0x3C of 0x001B7E78, 0x5D and 0x5E of 0x001D3D40). Signs, closed doors, holes and
    /// those that start by themselves on the way talk on the spot instead (0x2F, 0x36, 0x42).
    /// </summary>
    public bool Darkens => Kind is DoorwayKind.Armoury or DoorwayKind.Talk or DoorwayKind.Room or DoorwayKind.Passing or DoorwayKind.Threshold or DoorwayKind.Inspect
        or DoorwayKind.Seal or DoorwayKind.Scene;

    internal static short Short(ReadOnlySpan<byte> r, int at) => BinaryPrimitives.ReadInt16LittleEndian(r[at..]);
    internal static Vector3 Vector(ReadOnlySpan<byte> r, int at) => new(Short(r, at), Short(r, at + 2), Short(r, at + 4));
}

/// <summary>
/// A point beyond which someone strong waits: after A, Burroughs warns and asks whether to go on (scr_boss_indoor; same table, number 6, 12 bytes; 0x00328D50, checked by Inspect and
/// Seal: 0x001BA43C, 0x001BA588). Forty-two rows: almost all the story's bosses, and six quests.
/// </summary>
/// <param name="Quest">It holds only with this quest taken (0x00299064); 0 if it does not matter.</param>
public sealed record Peril(uint Id, int After, int Until, int Quest)
{
    public static IEnumerable<Peril> ReadAll(TbcrFile table)
    {
        var rows = table.Tables[6];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i).ToArray();
            yield return new Peril(BinaryPrimitives.ReadUInt32LittleEndian(r), Doorway.Short(r, 4), Doorway.Short(r, 6), BinaryPrimitives.ReadInt32LittleEndian(r.AsSpan(8)));
        }
    }

    public bool Holds(Func<int, bool> flag, Func<int, bool> taken) => (After == 0 || flag(After)) && (Until == 0 || !flag(Until)) && (Quest == 0 || taken(Quest));
}

/// <summary>Which procedure of mapsys_scr moves a lift (same table, number 3, 20 bytes; 0x002FB2F4).</summary>
public static class Lift
{
    public static Dictionary<uint, string> ReadAll(TbcrFile table)
    {
        var all = new Dictionary<uint, string>();
        var rows = table.Tables[3];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i).ToArray();
            uint id = BinaryPrimitives.ReadUInt32LittleEndian(r);
            if (id == uint.MaxValue) break;
            all[id] = Encoding.ASCII.GetString(r, 4, r.Length - 4).Split('\0')[0];
        }
        return all;
    }
}

/// <summary>Where Flynn appears when entering a zone, and facing where (same table, number 1, 12 bytes).</summary>
public sealed record Landing(int Map, int Part, int Number, Vector3 At, float Facing)
{
    /// <summary>On which minimap floor (<see cref="NaviFloor.Id"/>), from byte 3 (0x001B9854, 0x001BDA20, 0x001BF004). Null if it does not say.</summary>
    public int? Floor { get; init; }

    public static IEnumerable<Landing> ReadAll(TbcrFile table)
    {
        var rows = table.Tables[1];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i).ToArray();
            if (r[0] == 0xFF) yield break;
            yield return new Landing(r[0], r[1], r[2], Doorway.Vector(r, 4), Doorway.Short(r, 10)) { Floor = r[3] == 0xFF ? null : r[3] };
        }
    }
}

/// <summary>
/// Where Burroughs warns that something big is there (same table, number 7, 12 bytes; 0x00276840): a zone, or a whole Domain. She says it once, and again only after going somewhere
/// where she had nothing to say.
/// </summary>
/// <param name="Domain">The Domain's number, 0 if the row is about a zone.</param>
/// <param name="Guarded">Whether it holds only with at least one guard around in the zone.</param>
public sealed record Omen(int Row, int Domain, int Map, int Part, int After, int Until, int Quest, bool Guarded)
{
    public static IEnumerable<Omen> ReadAll(TbcrFile table)
    {
        if (table.Tables.Count <= 7) yield break;
        var rows = table.Tables[7];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i).ToArray();
            if (r[0] == 0xFF) yield break;
            yield return new Omen(i, r[0] == 2 ? r[3] : 0, r[1], r[2], Doorway.Short(r, 4), Doorway.Short(r, 6), Doorway.Short(r, 8), Doorway.Short(r, 10) == 1);
        }
    }

    /// <summary>A row with neither flag never holds, not even with its quest (0x00276ADC): the two of quest 211.</summary>
    public bool Holds(Func<int, bool> flag, Func<int, bool> taken, bool guards) => (After != 0 || Until != 0) && (After == 0 || flag(After)) && (Until == 0 || !flag(Until))
        && (Quest == 0 || taken(Quest)) && (!Guarded || guards);
}

/// <summary>
/// A scene that starts by itself on entering a zone, without touching anything (0x0027D884): eleven rows, with the flag that turns it off. Also checked after a battle or coming back
/// from town, after Burroughs' calls (0x001B92E4).
/// </summary>
public sealed record ArrivalScene(int Map, int Part, int After, int Until, string Script)
{
    public static IEnumerable<ArrivalScene> ReadAll(TbcrFile table)
    {
        if (table.Tables.Count <= 8) yield break;
        var rows = table.Tables[8];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i).ToArray();
            if (r[0] == 0xFF) yield break;
            int end = Array.IndexOf(r, (byte)0, 8);
            yield return new ArrivalScene(r[0], r[1], Doorway.Short(r, 2), Doorway.Short(r, 4), Encoding.ASCII.GetString(r, 8, (end < 0 ? r.Length : end) - 8));
        }
    }

    public bool Holds(Func<int, bool> flag) => (After == 0 || flag(After)) && (Until == 0 || !flag(Until));
}

/// <summary>
/// When a point exists (table 2, 28 bytes): after one flag of the story and until another is raised, 0 if it does not matter. With several rows, one that holds is enough. Real
/// passages (name with the first bit set) are always there, and the row only says whether something happens; the others do not exist without a row that holds (0x0027BF28). Before
/// these the game checks those of the side quests (table 4, 28 bytes; 0x0027B980): a point that exists only while the quest is taken, or that starts its own scene meanwhile.
/// </summary>
/// <param name="Quest">The quest that must be in progress, 0 if it does not matter.</param>
/// <param name="Room">The room that opens instead of the script (+8, 0x0027C378), 0 if none: two doors of map 20, closed until then.</param>
public sealed record DoorwayRule(uint Id, int After, int Until, string Script, int Quest = 0, int Room = 0)
{
    /// <summary>The scene's number (+0xA): up to 600 it belongs to the story, beyond that to a quest or to whoever is there.</summary>
    public int Number { get; init; }
    /// <summary>
    /// What becomes of this scene while a side quest is in progress, which puts the story on hold (+0x1C, 0x0027BB48). Up to 1 the point does not exist; 2, as always; from 3 up it
    /// exists, but instead of the scene Burroughs says to finish or drop the quest first (scr_sq_mq_hajiki). With 4 Flynn ends up in <see cref="Exile"/>, with 5 three steps back.
    /// </summary>
    public int Stance { get; init; }
    /// <summary>+0x1D: mappa, zona e arrivo.</summary>
    public (int Map, int Part, int Place) Exile { get; init; }

    /// <summary>The three that the quest does not stop, written in the code (0x0027BB2C).</summary>
    private static readonly uint[] Always = { 0x02802001, 0x03303001, 0x03402001 };
    /// <summary>The passages that lead into the story, and the flag after which they no longer do (0x002817D4).</summary>
    private static readonly (uint Id, int Until)[] Gates = { (0x90101412, 98), (0x90101402, 168), (0x10105021, 1687), (0x10105020, 1687), (0x10105013, 1687), (0x90201407, 337), (0x90301405, 352) };

    /// <param name="active">L'incarico secondario in corso, 0 se nessuno.</param>
    public bool Halted(int active) => active > 0 && Quest == 0 && Number is > 0 and <= 600 && Stance != 2 && !Always.Contains(Id);

    /// <summary>Whether, with a quest in progress, this way is still closed.</summary>
    public static bool Bars(Doorway door, int active, Func<int, bool> flag) =>
        active > 0 && (Gates.Any(g => g.Id == door.Id && !flag(g.Until)) || door.Id == 0x90301405 && flag(350) && !flag(351));
    /// <summary>All of them, in the order in which the game tries them: the first that holds is the right one.</summary>
    public static IEnumerable<DoorwayRule> ReadAll(TbcrFile table) => OfQuests(table).Concat(OfStory(table));

    private static IEnumerable<DoorwayRule> OfQuests(TbcrFile table)
    {
        if (table.Tables.Count <= 4) yield break;
        var rows = table.Tables[4];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i).ToArray();
            uint id = BinaryPrimitives.ReadUInt32LittleEndian(r);
            if (id == uint.MaxValue) yield break;
            int quest = Doorway.Short(r, 4), end = Array.IndexOf(r, (byte)0, 12);
            // One row belongs to quest 0, which is never taken: it does not hold in the game (0x00299064).
            if (quest != 0) yield return new DoorwayRule(id, Doorway.Short(r, 6), Doorway.Short(r, 8), Encoding.ASCII.GetString(r, 12, (end < 0 ? r.Length : end) - 12), quest);
        }
    }

    private static IEnumerable<DoorwayRule> OfStory(TbcrFile table)
    {
        var rows = table.Tables[2];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i).ToArray();
            uint id = BinaryPrimitives.ReadUInt32LittleEndian(r);
            if (id is 0 or uint.MaxValue) continue;
            int end = Array.IndexOf(r, (byte)0, 12);
            yield return new DoorwayRule(id, Doorway.Short(r, 4), Doorway.Short(r, 6), Encoding.ASCII.GetString(r, 12, (end < 0 ? r.Length : end) - 12), Room: Doorway.Short(r, 8))
                { Number = Doorway.Short(r, 0xA), Stance = r.Length > 0x1F ? r[0x1C] : 2, Exile = r.Length > 0x1F ? (r[0x1D], r[0x1E], r[0x1F]) : default };
        }
    }

    /// <summary>The door as it is now: if the row that holds names a room, that room is behind it (0x001BA488).</summary>
    public static Doorway Now(Doorway door, IEnumerable<DoorwayRule> rules, Func<int, bool> flag, Func<int, bool>? taken = null) =>
        door.Kind == DoorwayKind.Inspect && rules.FirstOrDefault(r => r.Id == door.Id && r.Holds(flag, taken)) is { Room: > 0 } rule ? door with { Kind = DoorwayKind.Room, ToMap = rule.Room } : door;

    /// <param name="taken">Whether a quest is in progress; without one, quest rows do not hold.</param>
    public bool Holds(Func<int, bool> flag, Func<int, bool>? taken = null) =>
        (Quest == 0 || taken?.Invoke(Quest) == true) && (After <= 0 || flag(After)) && (Until <= 0 || !flag(Until));

    /// <param name="active">L'incarico secondario in corso, 0 se nessuno.</param>
    public static bool Present(Doorway door, IEnumerable<DoorwayRule> rules, Func<int, bool> flag, Func<int, bool>? taken = null, int active = 0)
    {
        if (active > 0 && door.Id > 0xFF && rules.FirstOrDefault(r => r.Id == door.Id && r.Holds(flag, taken)) is { Stance: < 2 } still && still.Halted(active)) return false;
        if (door.Id <= 0xFF || door.Id >= 0x80000000 || door.Kind == DoorwayKind.Seal) return true;
        foreach (var rule in rules)
            if (rule.Id == door.Id && rule.Holds(flag, taken)) return true;
        return false;
    }
}

/// <summary>
/// A zone's name and music (0x00448E18, 92 bytes: map, zone, music, between which flags there is another one and which, two numbers, the name). It is in the
/// program, not in the files: the converter copies it out.
/// </summary>
public sealed record ZoneName(int Map, int Part, uint Music, string Name)
{
    /// <summary>The music that replaces the first after one flag and until another is raised, 0 if it does not matter.</summary>
    public uint Other { get; init; }
    public int After { get; init; }
    public int Until { get; init; }
    /// <summary>The music of a place never surveyed (+0x14, see <see cref="Survey"/>), 0 if it has none of its own.</summary>
    public uint Veiled { get; init; }

    /// <summary>
    /// What is playing now (0x0027D35C). The palace of map 19 and the Domains (map 24, always the row of zone 1) have rules written by hand. With a side quest in
    /// progress the music is the quest's, one for hunts and one for the others (0x0027D5B8).
    /// </summary>
    /// <param name="domain">On map 24, the Domain's number.</param>
    /// <param name="quest">The quest in progress, 0 if none.</param>
    /// <param name="hunt">Whether it is a hunt.</param>
    /// <param name="unknown">Whether the place has not been surveyed yet.</param>
    public uint Plays(Func<int, bool> flag, int domain = 0, int quest = 0, bool hunt = false, bool unknown = false)
    {
        if (unknown && Veiled != 0) return Veiled;
        if (Map == Domains && domain == 1 && !flag(44)) return 0x1000086;
        if ((Map == 19 || Map == Domains && domain == 5) && flag(1580) && !flag(1608)) return 0x100007A;
        bool own = Map is 41 or 42 or 43 || Map == 19 && Part <= 4 && !flag(184) || quest is 0 or >= 0x15F and <= 0x161 or >= 0x164 and <= 0x168;
        if (!own) return hunt ? 0x1000037u : 0x1000038u;
        return Other != 0 && (After == 0 || flag(After)) && (Until == 0 || !flag(Until)) ? Other : Music;
    }

    public const int Domains = 24;
    private const int At = 0x448E18 - 0x100000, Size = 92, Text = 28;

    public static IReadOnlyList<ZoneName> Read(ReadOnlySpan<byte> code)
    {
        var all = new List<ZoneName>();
        for (int at = At; at + Size <= code.Length && all.Count < 1000; at += Size)
        {
            var r = code.Slice(at, Size);
            int map = BinaryPrimitives.ReadInt32LittleEndian(r), part = BinaryPrimitives.ReadInt32LittleEndian(r[4..]);
            var name = r[Text..];
            int end = name.IndexOf((byte)0);
            if (map is <= 0 or > 999 || part is <= 0 or > 99 || end < 0 || name[..end].IndexOfAnyExceptInRange((byte)32, (byte)126) >= 0) break;
            all.Add(new ZoneName(map, part, BinaryPrimitives.ReadUInt32LittleEndian(r[8..]), Encoding.ASCII.GetString(name[..end]))
                { Other = BinaryPrimitives.ReadUInt32LittleEndian(r[16..]), After = BinaryPrimitives.ReadInt16LittleEndian(r[12..]), Until = BinaryPrimitives.ReadInt16LittleEndian(r[14..]), Veiled = BinaryPrimitives.ReadUInt32LittleEndian(r[20..]) });
        }
        return all;
    }

    public static void Save(IEnumerable<ZoneName> names, TextWriter to)
    {
        foreach (var n in names) to.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{n.Map}\t{n.Part}\t{n.Music:x}\t{n.Name}\t{n.Other:x}\t{n.After}\t{n.Until}\t{n.Veiled:x}"));
    }

    public static IReadOnlyList<ZoneName> Load(TextReader from)
    {
        var all = new List<ZoneName>();
        while (from.ReadLine() is { } line)
            if (line.Split('\t') is { Length: 4 or 7 or 8 } w)
                all.Add(new ZoneName(int.Parse(w[0], CultureInfo.InvariantCulture), int.Parse(w[1], CultureInfo.InvariantCulture), uint.Parse(w[2], NumberStyles.HexNumber), w[3])
                { Other = w.Length > 4 ? uint.Parse(w[4], NumberStyles.HexNumber) : 0, After = w.Length > 4 ? int.Parse(w[5], CultureInfo.InvariantCulture) : 0, Until = w.Length > 4 ? int.Parse(w[6], CultureInfo.InvariantCulture) : 0, Veiled = w.Length > 7 ? uint.Parse(w[7], NumberStyles.HexNumber) : 0 });
        return all;
    }
}

/// <summary>The name of a whole place, "Naraku" (map/all/MapSystemTable.tbb, table 2, 44 bytes, one row per map).</summary>
public static class PlaceNames
{
    public static string? Of(TbcrFile table, int map)
    {
        var row = Row(table, map);
        int end = row.IndexOf((byte)0);
        return end <= 0 ? null : Encoding.ASCII.GetString(row[..end]);
    }

    /// <summary>Every how many minutes of walking the crystals form again there.</summary>
    public static int Minutes(TbcrFile table, int map) => Row(table, map) is { Length: >= 0x28 } row ? Doorway.Short(row, 0x26) : 20;

    /// <summary>The flag that says it has been visited (`+22`); 0 if that place has none.</summary>
    public static int Seen(TbcrFile table, int map) => Row(table, map) is { Length: >= 0x24 } row ? Doorway.Short(row, 0x22) : 0;

    /// <summary>For each map, which of the clocks in the save counts the time before its crystals form again (`+28`), and from how many minutes it starts (`+26`, 0x002F364C).</summary>
    public static (int Map, int Clock, int Minutes)[] Clocks(TbcrFile table) => table.Tables.Count < 3 ? Array.Empty<(int, int, int)>() : Enumerable.Range(0, table.Tables[2].RowCount).Select(i => table.Tables[2].Row(i).ToArray())
        .Where(r => r.Length >= 0x2A && Doorway.Short(r, 0x20) >= 0).Select(r => ((int)Doorway.Short(r, 0x20), (int)Doorway.Short(r, 0x28), (int)Doorway.Short(r, 0x26))).ToArray();

    /// <summary>A map's row: each one states its number, and the numbers skip.</summary>
    private static ReadOnlySpan<byte> Row(TbcrFile table, int map)
    {
        for (int i = 0; table.Tables.Count > 2 && i < table.Tables[2].RowCount; i++)
            if (table.Tables[2].Row(i) is { Length: >= 0x22 } row && Doorway.Short(row, 0x20) == map) return row;
        return default;
    }
}
