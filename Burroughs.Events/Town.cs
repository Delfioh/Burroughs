using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>Dove porta la città quando se ne esce: un evento, un sotterraneo, o la taverna.</summary>
public sealed record TownExit(NextEvent? Event = null, (int Map, int Part, int Place)? Travel = null, int? Hall = null, (int Number, bool Goods)? Market = null, int? Terminal = null);

/// <summary>
/// La città: si sceglie un posto dal plastico, o qualcuno con cui parlare in una stanza. Qui c'è solo lo stato, un passo per volta, come in
/// <see cref="EventStage"/>. Tempi letti in 0x003B9078 (partenza), 0x00234E70 (la telecamera scivola in dieci passi) e 0x0019416C (stanze).
/// </summary>
public sealed class Town
{
    public enum Phases { Rising, Choosing, Shutting, Asking, Departing, Darkening, Gone, Entering, Welcoming, Meeting, Answering, Talking, Closing }

    /// <summary>Passi: dal nero e verso il nero, da una vista all'altra, l'elenco che se ne va (misurato), e l'avvicinarsi prima che faccia buio.</summary>
    public const int Fades = 10, Slides = 10, Shuts = 10, Departs = 15;
    /// <summary>In quanti passi è piena la luce di una stanza.</summary>
    public const int Lights = 2;
    /// <summary>La procedura di npc.bf che dice che nella stanza non c'è nessuno.</summary>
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
    /// <summary>Il nome della schermata: entra arrivando, e da capo quando si risponde di no a una domanda (0x003B9CA4); resta fino al nero (visto in Pocky).</summary>
    public TitleBar Title { get; } = new();
    /// <summary>Da quanti passi la telecamera guarda il posto scelto.</summary>
    public int Looking { get; private set; } = Slides;
    /// <summary>Da quanti passi si sta partendo; null se si sta ancora scegliendo.</summary>
    public int? Leaving { get; private set; }
    /// <summary>La domanda in fondo: si apre un passo dopo che si può scegliere, e tre dopo aver scelto comincia a scendere (misurato in Pocky).</summary>
    public InfoStrip Strip { get; } = new();
    /// <summary>Da quanti passi si è arrivati nella schermata: l'elenco entra insieme alla luce.</summary>
    public int Came { get; private set; }
    /// <summary>Da quanti passi dura questa fase.</summary>
    public int Lasted => _steps;
    /// <summary>Si vede l'elenco. Lo script d'ingresso quasi sempre non ha niente da dire, e intanto l'elenco resta; quando si è scelto resta il tempo che la striscia scende (dopo, da noi, coprirebbe la ripresa: nel gioco sta sull'altro schermo).</summary>
    public bool Lists => Phase is Phases.Rising or Phases.Choosing or Phases.Shutting || Phase == Phases.Welcoming && Came <= Fades + 1;
    /// <summary>La riga scelta si accende solo quando si può scegliere, e un passo dopo si legge che posto è.</summary>
    public bool Points => Phase is Phases.Choosing or Phases.Shutting;
    public bool Explains => Phase == Phases.Shutting || Phase == Phases.Choosing && _steps > 0;

    // L'elenco che entra, passo per passo da quando torna la luce (misurato in Pocky, caricando ad Aquila).
    /// <summary>Le righe si accendono una per passo, in quattro passi.</summary>
    public static float Row(int row, int came) => Math.Clamp((came - row) / 4f, 0, 1);
    /// <summary>Quanto la foto è ancora a destra del suo posto: parte a 40 punti per passo e frena di cinque.</summary>
    public static float Aside(int came) => came <= 3 ? 170 : came >= 10 ? 0 : Math.Max(0, 170 - 40 * (came - 3) + 5 * (came - 3) * (came - 4) / 2);
    /// <summary>Il riquadro delle parole si apre dal mezzo.</summary>
    public static float Tall(int came) => Math.Clamp(6 + 8 * came, 0, 30) / 30f;
    /// <summary>Il nero davanti a tutto, da zero a uno.</summary>
    public float Dark { get; private set; }

    public CityRoom? Room { get; private set; }
    public IReadOnlyList<CityPerson[]> People { get; private set; } = Array.Empty<CityPerson[]>();
    public int Facing { get; private set; }

    /// <summary>Esegue una procedura della città; finché <see cref="Talks"/> dice di sì, si aspetta.</summary>
    public Action<string, string>? Play { get; set; }
    public Func<bool>? Talks { get; set; }
    /// <summary>Con un incarico in corso la storia non va avanti: lo dice, e risponde vero.</summary>
    public Func<bool>? Halts { get; init; }
    /// <summary>Se la città ha quella procedura: mNNN_MapIn parte entrando in una schermata.</summary>
    public Func<string, string, bool>? Knows { get; set; }
    /// <summary>La risposta dell'ultima domanda (comando 0FA): zero vuol dire sì.</summary>
    public Func<int>? Reply { get; set; }
    /// <summary>Cambia chi c'è nella stanza e chi è in luce, nessuno se il posto è oltre l'ultimo; null quando la stanza si chiude.</summary>
    public Action<CityRoom?, IReadOnlyList<CityPerson[]>, int>? Show { get; set; }
    /// <summary>Apre l'elenco di chi c'è; null quando si è risposto e l'elenco è uscito: si chiude la fascia.</summary>
    public Action<StageChoice?>? Ask { get; set; }
    private StageChoice? _whom;
    private Action? _then;
    private bool _lit;

    public Town(CityTable city, CityRooms rooms, ISet<int> flags, Func<string, bool> passes) => (_city, _rooms, _flags, _passes) = (city, rooms, flags, passes);

    public string? Point => Map is { } m && Place is { } p ? _city.Point(m, p.Point) : null;
    /// <summary>Il plastico: la piazza di Aquila ne ha uno in rovina.</summary>
    public string Model => Map is not { } m ? "" : m.ChangedBy.Any(_flags.Contains) && m.Changed != "" ? m.Changed : m.Model;

    /// <summary>Si arriva in una schermata (comando 0F9), o si torna a quella di prima (0F8) sull'ultimo posto scelto.</summary>
    public void Enter(int? map = null, int? list = null)
    {
        if (map is { } number) Map = _city.Maps.FirstOrDefault(m => m.Number == number) ?? throw new ArgumentOutOfRangeException(nameof(map), $"La città non ha la schermata {number}.");
        if (Map is not { } here) throw new InvalidOperationException("Non c'è una schermata a cui tornare.");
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

    /// <summary>Indietro: da una stanza si torna alla città.</summary>
    public bool Back()
    {
        return Phase == Phases.Meeting && _whom!.Quit() && Answer(null);
    }

    /// <summary>Esce l'elenco, si spegne la fascia, e solo allora succede qualcosa (visto in Pocky).</summary>
    /// <param name="then">Null se si esce: allora fascia e luce si spengono insieme (misurato al castello di Mikado).</param>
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

    /// <summary>Si entra in una stanza da fuori della città: uscendone è finita (<see cref="Phases.Gone"/>).</summary>
    /// <returns>L'evento che ci aspetta dentro, se ce n'è uno.</returns>
    public TownExit? Call(int number)
    {
        if (_rooms.Room(number) is not { } room) { Turn(Phases.Gone); return null; }
        return Come(room);
    }

    private TownExit? Come(CityRoom room)
    {
        if (room.Scenes.FirstOrDefault(s => _flags.Contains(s.From) && !_flags.Contains(s.Until)) is { } scene) { Turn(Phases.Gone); return new(new NextEvent(scene.Event, Name: scene.Name)); }
        (Room, People, Facing) = (room, CityRooms.Entries(_rooms.In(room.Number, _flags.Contains)), 0);
        Show?.Invoke(room, Array.Empty<CityPerson[]>(), 0); // chi c'è compare solo a stanza illuminata (visto in Pocky)
        Turn(Phases.Entering);
        return null;
    }

    /// <returns>Dove si va, il passo in cui si parte.</returns>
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
            case Phases.Entering: // appena la stanza è caricata il gioco chiede una dissolvenza di un passo (0x001941D4), che scavalca quella di dieci già partita: in Pocky 0,18 e poi piena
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

    /// <summary>Con una persona sola le si parla subito, e poi si esce.</summary>
    private void Meet(bool first)
    {
        _lit = !first || People.Count < 2; // entrando sono tutti in ombra finché l'elenco non è aperto; tornando resta in luce chi ha parlato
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

    /// <summary>Se scegliendo quel posto parte un evento della storia: subito, o entrando nella stanza.</summary>
    public bool Tells(CityPlace place) => place.Kind == PlaceKind.Event
        || place.Kind == PlaceKind.Room && _rooms.Room(place.To) is { } room && room.Scenes.Any(s => _flags.Contains(s.From) && !_flags.Contains(s.Until));

    /// <summary>Il posto da scegliere adesso per arrivare a uno di quelli voluti, anche passando per altre schermate; null se non ce n'è.</summary>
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
            case PlaceKind.Rest: // ones_room: lo script chiede, cura e rimanda alla città (0F8)
                Turn(Phases.Gone);
                Play?.Invoke("onesRoom", "onesRoom_00");
                return null;
            case PlaceKind.Blacksmith or PlaceKind.Apothecary: Turn(Phases.Gone); return new(Market: (to.To, to.Kind == PlaceKind.Apothecary));
            case PlaceKind.Terminal: Turn(Phases.Gone); return new(Terminal: 0); // 0x001F5E18: da qui è sempre quello di Mikado
            default: Enter(); return null;
        }
    }
}
