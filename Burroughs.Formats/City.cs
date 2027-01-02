using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>What happens when a place is chosen (0x003B8624).</summary>
public enum PlaceKind
{
    Nothing = 0,
    /// <summary>Another screen of the town.</summary>
    Map = 1,
    /// <summary>Un sotterraneo: mappa, zona e punto d'arrivo.</summary>
    Dungeon = 2,
    Blacksmith = 3, Apothecary = 4, Tavern = 5, Terminal = 6,
    Event = 7,
    /// <summary>Un altro elenco sulla stessa schermata.</summary>
    List = 8,
    /// <summary>A room with people in it.</summary>
    Room = 9,
    Rest = 10,
}

/// <summary>
/// A screen of the town: 136-byte row of table 0 of mikado/MikadoTable.tbb.
/// </summary>
/// <param name="List">Which list of places.</param>
/// <param name="Points">The table with the names of the lit marks on the places; null if the arrow is used.</param>
/// <param name="Changed">The model to use when one of the two flags is raised.</param>
/// <param name="Rooted">From here the back key leads nowhere.</param>
public sealed record CityMap(int Number, int List, string Name, string Entry, string Model, int? Points, int[] ChangedBy, string Changed, bool Rooted);

/// <summary>
/// A place to go to: 208-byte row.
/// </summary>
/// <param name="Id">Several rows can share one: the first that can be shown wins. Zero excludes nobody.</param>
/// <param name="Shot">Where it is seen from, counting the model's cameras.</param>
/// <param name="Point">The lit mark; negative if it has none.</param>
/// <param name="Check">A procedure of check.bf that must answer zero.</param>
/// <param name="Picture">tex/stex/mikadomenu/mikadoplace_NN.</param>
/// <param name="Talk">A procedure of talk.bf instead of the usual question.</param>
/// <param name="Asks">A procedure of the map to run before leaving: if it does not answer zero, Flynn stays.</param>
public sealed record CityPlace(string Name, int Id, PlaceKind Kind, int Shot, int Point, string? Check, int Needs, int Unless, int Event, string EventName,
    int To, int Part, int Spot, int Picture, string? Talk, string? Asks, string About)
{
    /// <summary>
    /// A room with people in it: npc_room/NpcRoomTable.tbb, 108-byte rows.
    /// </summary>
    /// <param name="Scenes">The events that replace it, from one flag to another.</param>
    public bool Tells { get; init; }
}

/// <summary>A room with people in it: npc_room/NpcRoomTable.tbb, 108-byte rows.</summary> <param name="Scenes">The events that replace it, from one flag to another.</param>
public sealed record CityRoom(int Number, int Backdrop, CityRoomScene[] Scenes);
public sealed record CityRoomScene(int From, int Until, int Event, string Name);

/// <summary>
/// Someone in a room: 212-byte rows.
/// </summary>
/// <param name="Group">Those with the same number, other than zero, share one entry of the list.</param>
/// <param name="Depth">Who stands in front of whom.</param>
public sealed record CityPerson(int Room, int Figure, bool Bust, int Side, int Group, int Depth, int[] Needs, int[] Unless, string Procedure, string Name);

/// <summary>The town (mikado/MikadoTable.tbb): screens, lists of places and names of the marks.</summary>
public sealed class CityTable
{
    private const int MapSize = 136, PlaceSize = 208, NameSize = 32, Lists = 8;
    private readonly CityPlace[][] _lists;
    private readonly Dictionary<int, string[]> _points = new();

    public IReadOnlyList<CityMap> Maps { get; }

    public CityTable(ReadOnlyMemory<byte> file)
    {
        var tables = TbcrFile.Parse(file).Tables;
        Maps = Rows(tables[0], MapSize).Select(Map).ToArray();
        _lists = tables.Skip(1).Take(Lists).Select(t => Rows(t, PlaceSize).Select(Place).ToArray()).ToArray();
        for (int t = 1 + Lists; t < tables.Count; t++) _points[t] = Rows(tables[t], NameSize).Select(r => GameTables.TextOf(r)).ToArray();
    }

    public IReadOnlyList<CityPlace> List(int number) => _lists[number];
    public string? Point(CityMap map, int number) => map.Points is { } t && _points.TryGetValue(t, out var names) && number >= 0 && number < names.Length ? names[number] : null;

    /// <summary>The places to show, in the table's order.</summary> <param name="passes">Whether a procedure of check.bf lets it through.</param>
    public CityPlace[] Open(int list, Func<int, bool> flag, Func<string, bool> passes)
    {
        var shown = new List<CityPlace>();
        foreach (var p in _lists[list])
        {
            if (p.Kind == PlaceKind.Nothing || p.Id != 0 && shown.Any(s => s.Id == p.Id)) continue;
            if (p.Needs != 0 && !flag(p.Needs) || p.Unless != 0 && flag(p.Unless)) continue;
            if (p.Check is { } check && !passes(check)) continue;
            shown.Add(p);
        }
        return shown.ToArray();
    }

    internal static IEnumerable<byte[]> Rows(TblTable table, int size)
    {
        var rows = table.Cut(size);
        for (int i = 0; i < rows.RowCount; i++) yield return rows.Row(i).ToArray();
    }

    internal static int U16(byte[] row, int at) => BitConverter.ToUInt16(row, at);
    internal static string Text(byte[] row, int at, int size) => GameTables.TextOf(row.AsSpan(at, Math.Min(size, row.Length - at)));
    /// <summary>For "no procedure" the table writes zero as a letter.</summary>
    private static string? Named(byte[] row, int at, int size) => row[at] is 0 or (byte)'0' ? null : Text(row, at, size);

    private static CityMap Map(byte[] r)
    {
        int points = BitConverter.ToInt32(r, 0x60);
        return new(r[0], r[1], Text(r, 2, 30), Text(r, 0x20, 16), Text(r, 0x40, 32), points < 0 ? null : points,
            new[] { U16(r, 0x64), U16(r, 0x66) }.Where(f => f is not (0 or 0xFFFF)).ToArray(), Text(r, 0x68, 30), U16(r, 0x86) != 0);
    }

    private static CityPlace Place(byte[] r) => new(Text(r, 0, 32), r[0x20], (PlaceKind)r[0x21], BitConverter.ToInt16(r, 0x28), (sbyte)r[0x2B], Named(r, 0x2C, 16),
        U16(r, 0x3C), U16(r, 0x3E), BitConverter.ToInt32(r, 0x40), Text(r, 0x44, 16), U16(r, 0x54), U16(r, 0x56), U16(r, 0x58), U16(r, 0x5A), Named(r, 0x5C, 16), Named(r, 0x6C, 16), Text(r, 0x80, 80)) { Tells = r.Length > 0x7C && r[0x7C] != 0 };
}

/// <summary>The rooms (npc_room/NpcRoomTable.tbb) and who is in them.</summary>
public sealed class CityRooms
{
    private const int RoomSize = 108, PersonSize = 212, SceneSize = 24, Scenes = 3, Crowd = 8;
    private readonly CityRoom[] _rooms;
    private readonly CityPerson[] _people;

    public CityRooms(ReadOnlyMemory<byte> file)
    {
        var tables = TbcrFile.Parse(file).Tables;
        _rooms = CityTable.Rows(tables[0], RoomSize).Select(r => new CityRoom(CityTable.U16(r, 0), CityTable.U16(r, 0x22), Enumerable.Range(0, Scenes).Select(i => 0x24 + i * SceneSize)
            .Select(at => new CityRoomScene(CityTable.U16(r, at), CityTable.U16(r, at + 2), CityTable.U16(r, at + 4), CityTable.Text(r, at + 6, 18))).Where(s => s.From != 0).ToArray())).ToArray();
        _people = CityTable.Rows(tables[1], PersonSize).Select(r => new CityPerson(CityTable.U16(r, 0), CityTable.U16(r, 2), CityTable.U16(r, 4) != 0, BitConverter.ToInt16(r, 6) + BitConverter.ToInt16(r, 8),
            CityTable.U16(r, 0xA), r[0xD], new[] { CityTable.U16(r, 0xE), CityTable.U16(r, 0x10) }, new[] { CityTable.U16(r, 0x12), CityTable.U16(r, 0x14) }, CityTable.Text(r, 0x16, 16), CityTable.Text(r, 0x26, 46))).ToArray();
    }

    public CityRoom? Room(int number) => _rooms.FirstOrDefault(r => r.Number == number);

    /// <summary>The entries of the list: one person, or everyone in the same group.</summary>
    public CityPerson[] In(int room, Func<int, bool> flag) =>
        _people.Where(p => p.Room == room && p.Needs.All(f => f == 0 || flag(f)) && !p.Unless.Any(f => f != 0 && flag(f))).Take(Crowd).ToArray();

    /// <summary>The entries of the list: one person, or everyone in the same group.</summary>
    public static CityPerson[][] Entries(IReadOnlyList<CityPerson> people) =>
        people.Select((p, i) => (p, i)).GroupBy(x => x.p.Group == 0 ? (0, x.i) : (x.p.Group, 0)).Select(g => g.Select(x => x.p).ToArray()).ToArray();
}
