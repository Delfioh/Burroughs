using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>Where the town leads when you leave it: an event, a dungeon, or the tavern.</summary>
public sealed record TownExit(NextEvent? Event = null, (int Map, int Part, int Place)? Travel = null, int? Hall = null, (int Number, bool Goods)? Market = null, int? Terminal = null);

/// <summary>
/// The town: you choose a place from the town model, or someone to talk to in a room. Here there is only the state, one step at a time, as in
/// <see cref="EventStage"/>. Timings read in 0x003B9078 (departure), 0x00234E70 (the camera glides in ten steps) and 0x0019416C (rooms).
/// </summary>
public sealed class Town
{
    public enum Phases { Rising, Choosing, Shutting, Asking, Departing, Darkening, Gone, Entering, Welcoming, Meeting, Answering, Talking, Closing }

    /// <summary>Steps: from black and toward black, from one view to another, the list leaving (measured), and getting closer before it gets dark.</summary>
    public const int Fades = 10, Slides = 10, Shuts = 10, Departs = 15;
    /// <summary>In how many steps the light of a room is full.</summary>
    public const int Lights = 2;
    /// <summary>The procedure of npc.bf that says there is nobody in the room.</summary>
    private const string Empty = "NpcRoomNoData";
    private readonly CityTable _city;
    private readonly CityRooms _rooms;
    private readonly ISet<int> _flags;
    private readonly Func<string, bool> _passes;
    private readonly Dictionary<int, int> _last = new();
    private int _steps;
    private CityPlace? _going;

    public Phases Phase { get; private set; } = Phases.Gone;
    public CityMap? Map { get; private set; }
    public IReadOnlyList<CityPlace> Places { get; private set; } = Array.Empty<CityPlace>();
    public int Chosen { get; private set; }
    public CityPlace? Place => Chosen < Places.Count ? Places[Chosen] : null;
    /// <summary>The name of the screen: it comes in on arriving, and again from the start when a question is answered no (0x003B9CA4); it stays until black (seen in the original).</summary>
    public TitleBar Title { get; } = new();
    /// <summary>For how many steps the camera has been looking at the chosen place.</summary>
    public int Looking { get; private set; } = Slides;
    /// <summary>For how many steps the departure has been going on; null if still choosing.</summary>
    public int? Leaving { get; private set; }
    /// <summary>The question at the bottom: it opens one step after you can choose, and three after choosing it starts to go down (measured in the original).</summary>
    public InfoStrip Strip { get; } = new();
    /// <summary>For how many steps you have been on the screen: the list comes in together with the light.</summary>
    public int Came { get; private set; }
    /// <summary>For how many steps this phase has lasted.</summary>
    public int Lasted => _steps;
    /// <summary>The list is visible. The entry script almost always has nothing to say, and meanwhile the list stays; once a choice is made it stays for the time the strip takes to go down (after that, here, it would cover the shot: in the game it is on the other screen).</summary>
    public bool Lists => Phase is Phases.Rising or Phases.Choosing or Phases.Shutting || Phase == Phases.Welcoming && Came <= Fades + 1;
    /// <summary>The chosen row lights up only when you can choose, and one step later you can read what place it is.</summary>
    public bool Points => Phase is Phases.Choosing or Phases.Shutting;
    public bool Explains => Phase == Phases.Shutting || Phase == Phases.Choosing && _steps > 0;

    // The list coming in, step by step from when the light returns (measured in the original, loading at Aquila).
    /// <summary>The rows light up one per step, in four steps.</summary>
    public static float Row(int row, int came) => Math.Clamp((came - row) / 4f, 0, 1);
    /// <summary>How far right of its place the photo still is: it starts at 40 points per step and brakes by five.</summary>
    public static float Aside(int came) => came <= 3 ? 170 : came >= 10 ? 0 : Math.Max(0, 170 - 40 * (came - 3) + 5 * (came - 3) * (came - 4) / 2);
    /// <summary>The text panel opens from the middle.</summary>
    public static float Tall(int came) => Math.Clamp(6 + 8 * came, 0, 30) / 30f;
    /// <summary>The black in front of everything, from zero to one.</summary>
    public float Dark { get; private set; }

    public CityRoom? Room { get; private set; }
    public IReadOnlyList<CityPerson[]> People { get; private set; } = Array.Empty<CityPerson[]>();
    public int Facing { get; private set; }

    /// <summary>Runs a procedure of the town; as long as <see cref="Talks"/> says yes, it waits.</summary>
    public Action<string, string>? Play { get; set; }
    public Func<bool>? Talks { get; set; }
    /// <summary>With a quest under way the story does not go on: it says so, and answers true.</summary>
    public Func<bool>? Halts { get; init; }
    /// <summary>Whether the town has that procedure: mNNN_MapIn starts on entering a screen.</summary>
    public Func<string, string, bool>? Knows { get; set; }
    /// <summary>The answer to the last question (command 0FA): zero means yes.</summary>
    public Func<int>? Reply { get; set; }
    /// <summary>Changes who is in the room and who is lit, nobody if the place is past the last; null when the room closes.</summary>
    public Action<CityRoom?, IReadOnlyList<CityPerson[]>, int>? Show { get; set; }
    /// <summary>Opens the list of who is there; null once answered and the list has left: the band closes.</summary>
    public Action<StageChoice?>? Ask { get; set; }
    private StageChoice? _whom;
    private Action? _then;
    private bool _lit;

    public Town(CityTable city, CityRooms rooms, ISet<int> flags, Func<string, bool> passes) => (_city, _rooms, _flags, _passes) = (city, rooms, flags, passes);

    public string? Point => Map is { } m && Place is { } p ? _city.Point(m, p.Point) : null;
    /// <summary>The town model: the square of Aquila has a ruined one.</summary>
    public string Model => Map is not { } m ? "" : m.ChangedBy.Any(_flags.Contains) && m.Changed != "" ? m.Changed : m.Model;

    /// <summary>You arrive at a screen (command 0F9), or go back to the previous one (0F8) on the last chosen place.</summary>
    public void Enter(int? map = null, int? list = null)
    {
        if (map is { } number) Map = _city.Maps.FirstOrDefault(m => m.Number == number) ?? throw new ArgumentOutOfRangeException(nameof(map), $"The town has no screen {number}.");
        if (Map is not { } here) throw new InvalidOperationException("There is no screen to go back to.");
        Places = _city.Open(list ?? here.List, _flags.Contains, _passes);
        Chosen = Math.Clamp(_last.GetValueOrDefault(here.Number), 0, Math.Max(0, Places.Count - 1));
        (Looking, Leaving, Came, Dark) = (Slides, null, 0, 1);
        Strip.Drown();
        Title.Enter();
        Turn(Phases.Rising);
    }

    private void Turn(Phases to) => (Phase, _steps) = (to, 0);

    public bool Move(int by)
    {
        if (Phase == Phases.Choosing && Places.Count > 1)
        {
            int to = Rolling.Turn(Chosen, by, Places.Count);
            if (to == Chosen) return false;
            (Chosen, Looking) = (to, 0);
        }
        else if (Phase == Phases.Meeting && _whom!.Move(by)) Show?.Invoke(Room, People, Facing = _whom.Chosen);
        else return false;
        return true;
    }

    private static int Wrap(int n, int many) => (n % many + many) % many;

    public bool Press()
    {
        if (Phase == Phases.Choosing && Place is { } place)
        {
            if (place.Tells && Halts?.Invoke() == true) { Turn(Phases.Welcoming); return true; }
            _going = place;
            _last[Map!.Number] = Chosen;
            Turn(Phases.Shutting);
            return true;
        }
        return Phase == Phases.Meeting && _whom!.Take() && Answer(Speak);
    }

    /// <summary>Back: from a room you return to the town.</summary>
    public bool Back()
    {
        return Phase == Phases.Meeting && _whom!.Quit() && Answer(null);
    }

    /// <summary>The list leaves, the band goes off, and only then does something happen (seen in the original).</summary>
    /// <param name="then">Null if leaving: then band and light go off together (measured at the castle of Mikado).</param>
    private bool Answer(Action? then)
    {
        _then = then;
        Turn(Phases.Answering);
        return true;
    }

    private void Depart() { Leaving = 0; Turn(Phases.Departing); }

    private void Speak()
    {
        Play?.Invoke($"n{Room!.Number:D3}", People[Facing][0].Procedure);
        Turn(Phases.Talking);
    }

    /// <summary>You enter a room from outside the town: on leaving it, it is over (<see cref="Phases.Gone"/>).</summary>
    /// <returns>The event waiting for us inside, if there is one.</returns>
    public TownExit? Call(int number)
    {
        if (_rooms.Room(number) is not { } room) { Turn(Phases.Gone); return null; }
        return Come(room);
    }

    private TownExit? Come(CityRoom room)
    {
        if (room.Scenes.FirstOrDefault(s => _flags.Contains(s.From) && !_flags.Contains(s.Until)) is { } scene) { Turn(Phases.Gone); return new(new NextEvent(scene.Event, Name: scene.Name)); }
        (Room, People, Facing) = (room, CityRooms.Entries(_rooms.In(room.Number, _flags.Contains)), 0);
        Show?.Invoke(room, Array.Empty<CityPerson[]>(), 0); // who is there appears only once the room is lit (seen in the original)
        Turn(Phases.Entering);
        return null;
    }

    /// <returns>Where to go, at the step in which you leave.</returns>
    public TownExit? Step()
    {
        _steps++;
        Title.Step();
        Came++;
        Strip.Step();
        if (Phase == Phases.Choosing && _steps == 1) Strip.Ask();
        if (Phase == Phases.Shutting && _steps == 3) Strip.Close();
        if (Looking < Slides) Looking++;
        if (Leaving != null) Leaving++;
        switch (Phase)
        {
            case Phases.Rising:
                Dark = Math.Max(0, 1 - _steps / (float)Fades);
                if (_steps < Fades) break;
                Turn(Phases.Choosing);
                if (Map is { Entry: var entry } && $"m{Map.Number:D3}" is var file && Knows?.Invoke(file, entry) == true) { Play?.Invoke(file, entry); Turn(Phases.Welcoming); }
                break;
            case Phases.Welcoming when Talks?.Invoke() != true:
                Turn(Phases.Choosing);
                break;
            case Phases.Shutting when _steps >= Shuts:
                if (_going!.Asks is not { } asks) { Depart(); break; }
                Play?.Invoke($"m{Map!.Number:D3}", asks);
                Turn(Phases.Asking);
                break;
            case Phases.Asking when Talks?.Invoke() != true:
                if (Reply?.Invoke() is null or 0) Depart();
                else { Title.Enter(); Turn(Phases.Choosing); }
                break;
            case Phases.Departing:
                if (_steps >= Departs) Turn(Phases.Darkening);
                break;
            case Phases.Darkening:
                Dark = Math.Min(1, _steps / (float)Fades);
                if (_steps > Fades) return Arrive();
                break;
            case Phases.Entering: // as soon as the room is loaded the game asks for a fade of one step (0x001941D4), which overrides the ten-step one already started: in the original 0.18 and then full
                Dark = _steps < Lights ? 0.8f : 0;
                if (_steps >= Lights) Meet(first: true);
                break;
            case Phases.Meeting when _whom!.Lettered && !_lit:
                _lit = true;
                Show?.Invoke(Room, People, Facing);
                break;
            case Phases.Answering when !_whom!.Shut:
                _steps = 0;
                break;
            case Phases.Answering:
                if (_steps == 1) Ask?.Invoke(null);
                if (_then == null) Turn(Phases.Closing);
                else if (_steps > StageMessage.Closes) _then();
                break;
            case Phases.Talking when Talks?.Invoke() != true:
                People = CityRooms.Entries(_rooms.In(Room!.Number, _flags.Contains));
                Facing = Math.Min(Facing, Math.Max(0, People.Count - 1));
                Meet(first: false);
                break;
            case Phases.Closing:
                Dark = Math.Min(1, _steps / (float)Fades);
                if (_steps <= Fades) break;
                Room = null;
                Show?.Invoke(null, Array.Empty<CityPerson[]>(), 0);
                if (Map == null) Turn(Phases.Gone); else Enter();
                break;
        }
        return null;
    }

    /// <summary>With only one person you talk to them at once, and then leave.</summary>
    private void Meet(bool first)
    {
        _lit = !first || People.Count < 2; // on entering they are all in shadow until the list is open; on coming back whoever has spoken stays lit
        Show?.Invoke(Room, People, _lit ? Facing : People.Count);
        if (People.Count > 1)
        {
            Ask?.Invoke(_whom = new StageChoice(People.Select(p => p[0].Name).ToArray(), chosen: Facing));
            Turn(Phases.Meeting);
        }
        else if (!first) Turn(Phases.Closing);
        else if (People.Count == 1) Speak();
        else { Play?.Invoke("npc", Empty); Turn(Phases.Talking); }
    }

    /// <summary>Whether choosing that place starts a story event: at once, or on entering the room.</summary>
    public bool Tells(CityPlace place) => place.Kind == PlaceKind.Event
        || place.Kind == PlaceKind.Room && _rooms.Room(place.To) is { } room && room.Scenes.Any(s => _flags.Contains(s.From) && !_flags.Contains(s.Until));

    /// <summary>The place to choose now to get to one of the wanted ones, passing through other screens too; null if there is none.</summary>
    public CityPlace? Toward(Func<CityPlace, bool> wanted)
    {
        var known = new HashSet<(int?, int?)>();
        var open = new Queue<(IReadOnlyList<CityPlace> Places, CityPlace? First)>();
        open.Enqueue((Places, null));
        while (open.TryDequeue(out var here))
        {
            if (here.Places.FirstOrDefault(wanted) is { } found) return here.First ?? found;
            foreach (var p in here.Places)
                if (p.Kind == PlaceKind.Map && known.Add((p.To, null)) && _city.Maps.FirstOrDefault(m => m.Number == p.To) is { } map) open.Enqueue((_city.Open(map.List, _flags.Contains, _passes), here.First ?? p));
                else if (p.Kind == PlaceKind.List && known.Add((null, p.To))) open.Enqueue((_city.Open(p.To, _flags.Contains, _passes), here.First ?? p));
        }
        return null;
    }

    private TownExit? Arrive()
    {
        var to = _going!;
        switch (to.Kind)
        {
            case PlaceKind.Map: Enter(to.To); return null;
            case PlaceKind.List: Enter(list: to.To); return null;
            case PlaceKind.Dungeon: Turn(Phases.Gone); return new(Travel: (to.To, to.Part, to.Spot));
            case PlaceKind.Event: Turn(Phases.Gone); return new(new NextEvent(to.Event, Name: to.EventName));
            case PlaceKind.Room when _rooms.Room(to.To) is { } room: return Come(room);
            case PlaceKind.Tavern: Turn(Phases.Gone); return new(Hall: Math.Max(1, to.To));
            case PlaceKind.Rest: // ones_room: the script asks, heals and sends back to town (0F8)
                Turn(Phases.Gone);
                Play?.Invoke("onesRoom", "onesRoom_00");
                return null;
            case PlaceKind.Blacksmith or PlaceKind.Apothecary: Turn(Phases.Gone); return new(Market: (to.To, to.Kind == PlaceKind.Apothecary));
            case PlaceKind.Terminal: Turn(Phases.Gone); return new(Terminal: 0); // 0x001F5E18: from here it is always Mikado's
            default: Enter(); return null;
        }
    }
}
