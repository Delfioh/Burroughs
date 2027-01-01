using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>Che cosa succede scegliendo un posto (0x003B8624).</summary>
public enum PlaceKind
{
    Nothing = 0,
    /// <summary>Un'altra schermata della città.</summary>
    Map = 1,
    /// <summary>Un sotterraneo: mappa, zona e punto d'arrivo.</summary>
    Dungeon = 2,
    Blacksmith = 3, Apothecary = 4, Tavern = 5, Terminal = 6,
    Event = 7,
    /// <summary>Un altro elenco sulla stessa schermata.</summary>
    List = 8,
    /// <summary>Una stanza con gente dentro.</summary>
    Room = 9,
    Rest = 10,
}

/// <summary>Una schermata della città: riga da 136 byte della tabella 0 di mikado/MikadoTable.tbb.</summary>
/// <param name="List">Quale elenco di posti.</param>
/// <param name="Points">La tabella coi nomi dei segni luminosi sui posti; null se si usa la freccia.</param>
/// <param name="Changed">Il plastico da usare quando una delle due bandiere c'è.</param>
/// <param name="Rooted">Da qui il tasto indietro non porta da nessuna parte.</param>
public sealed record CityMap(int Number, int List, string Name, string Entry, string Model, int? Points, int[] ChangedBy, string Changed, bool Rooted);

/// <summary>Un posto dove andare: riga da 208 byte.</summary>
/// <param name="Id">Più righe possono avere lo stesso: vince la prima che si può mostrare. Zero non esclude nessuno.</param>
/// <param name="Shot">Da dove lo si guarda, contando le telecamere del plastico.</param>
/// <param name="Point">Il segno luminoso; negativo se non ne ha.</param>
/// <param name="Check">Una procedura di check.bf che deve rispondere zero.</param>
/// <param name="Picture">tex/stex/mikadomenu/mikadoplace_NN.</param>
/// <param name="Talk">Una procedura di talk.bf al posto della solita domanda.</param>
/// <param name="Asks">Una procedura della mappa da eseguire prima di partire: se risponde altro da zero si resta.</param>
public sealed record CityPlace(string Name, int Id, PlaceKind Kind, int Shot, int Point, string? Check, int Needs, int Unless, int Event, string EventName,
    int To, int Part, int Spot, int Picture, string? Talk, string? Asks, string About)
{
    /// <summary>Ci aspetta la storia, che con un incarico secondario in corso è ferma: Burroughs lo dice e si resta dove si è (+0x7C, 0x003B9200). Ventiquattro righe.</summary>
    public bool Tells { get; init; }
}

/// <summary>Una stanza con gente dentro: npc_room/NpcRoomTable.tbb, righe da 108.</summary>
/// <param name="Scenes">Gli eventi che la sostituiscono, da una bandiera a un'altra.</param>
public sealed record CityRoom(int Number, int Backdrop, CityRoomScene[] Scenes);
public sealed record CityRoomScene(int From, int Until, int Event, string Name);

/// <summary>Qualcuno in una stanza: righe da 212.</summary>
/// <param name="Group">Chi ha lo stesso numero, diverso da zero, sta in una voce sola dell'elenco.</param>
/// <param name="Depth">Chi sta davanti a chi.</param>
public sealed record CityPerson(int Room, int Figure, bool Bust, int Side, int Group, int Depth, int[] Needs, int[] Unless, string Procedure, string Name);

/// <summary>La città (mikado/MikadoTable.tbb): schermate, elenchi di posti e nomi dei segni.</summary>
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

    /// <summary>I posti da mostrare, nell'ordine della tabella.</summary>
    /// <param name="passes">Se una procedura di check.bf lascia passare.</param>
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
    /// <summary>Per dire "nessuna procedura" la tabella scrive lo zero come lettera.</summary>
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

/// <summary>Le stanze (npc_room/NpcRoomTable.tbb) e chi ci si trova.</summary>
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

    /// <summary>Chi c'è adesso: al massimo otto (0x0026DF40).</summary>
    public CityPerson[] In(int room, Func<int, bool> flag) =>
        _people.Where(p => p.Room == room && p.Needs.All(f => f == 0 || flag(f)) && !p.Unless.Any(f => f != 0 && flag(f))).Take(Crowd).ToArray();

    /// <summary>Le voci dell'elenco: da soli, oppure tutti quelli dello stesso gruppo.</summary>
    public static CityPerson[][] Entries(IReadOnlyList<CityPerson> people) =>
        people.Select((p, i) => (p, i)).GroupBy(x => x.p.Group == 0 ? (0, x.i) : (x.p.Group, 0)).Select(g => g.Select(x => x.p).ToArray()).ToArray();
}
