using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>Che cosa si è già preso, e quali cristalli luccicano: resta anche uscendo dal sotterraneo, e va nel salvataggio.</summary>
public sealed class HoardMemory
{
    public HashSet<int> Opened { get; } = new();
    public HashSet<int> Lit { get; } = new();
    /// <summary>Quanti passi mancano, mappa per mappa, prima che i cristalli si possano ritirare a sorte.</summary>
    public Dictionary<int, int> Clocks { get; } = new();
    /// <summary>Passano tanti passi, per tutte le mappe in cui si è stati: non solo camminando, anche in città, in battaglia e nei menu (0x001053E4).</summary>
    public void Pass(int steps)
    {
        foreach (int map in Clocks.Keys.ToArray()) Clocks[map] = Math.Max(0, Clocks[map] - steps);
    }

    /// <summary>I lacci già scattati. Il gioco li salva con la partita (0x002D29AC).</summary>
    public HashSet<int> Sprung { get; } = new();
    /// <summary>I posti di reliquie già svuotati, per riga di SearchPointTable: tornano coi cristalli della loro mappa (0x002F36BC).</summary>
    public HashSet<int> Combed { get; } = new();
    /// <summary>I posti in cui si è cercato almeno una volta, per riga di ms_search_Table: il loro nome si sa (0x00316F2C).</summary>
    public HashSet<int> Named { get; } = new();
    private const int First = 10;

    /// <summary>In numeri: quanto manca a Naraku, quanti aperti, gli aperti, i cristalli; poi le altre mappe, col numero cambiato di segno e quanto manca.</summary>
    public int[] Record() => new[] { Clocks.GetValueOrDefault(First), Opened.Count }.Concat(Opened).Concat(Lit).Concat(Clocks.Where(c => c.Key != First).SelectMany(c => new[] { -c.Key, c.Value })).ToArray();

    public void Restore(int[]? from)
    {
        Opened.Clear();
        Lit.Clear();
        Clocks.Clear();
        if (from == null) return;
        Clocks[First] = from[0];
        Opened.UnionWith(from.Skip(2).Take(from[1]));
        for (int i = 2 + from[1]; i < from.Length; i++)
            if (from[i] < 0 && i + 1 < from.Length) Clocks[-from[i]] = from[++i]; else Lit.Add(from[i]);
    }
}

/// <summary>
/// Ciò che si raccoglie in giro, e ciò che si è già raccolto: vale per tutta la mappa, non per una zona. I forzieri si aprono una volta;
/// i cristalli si riformano, ma in ogni zona ne luccica uno solo, tirato a sorte entrando nella mappa, se dall'ultima volta è passato abbastanza tempo
/// (0x002F364C).
/// </summary>
public sealed class Hoard
{
    /// <summary>Venti minuti a Naraku (MapSystemTable 2, colonna 0x26, una riga per mappa), contati in passi: vedi <see cref="HoardMemory.Pass"/>.</summary>
    public const int Regrows = 20 * Minute;
    private const int Minute = 1800, Worlds = 100;
    private const float Reach = 100, High = 100, Before = 100;

    private readonly Treasure[] _all;
    private readonly TreasureLot[] _lots;
    private readonly Func<int, int> _upTo;
    private readonly HashSet<int> _opened, _lit;
    private readonly ISet<int> _flags;
    private readonly HoardMemory _memory;

    /// <summary>Che cosa si ha in borsa, e quanti.</summary>
    public Dictionary<int, int> Bag { get; init; } = new();
    /// <summary>Come entra in borsa: la partita guarda anche gli incarichi che lo aspettano (0x00295CBC). Senza, si aggiunge e basta.</summary>
    public Action<int, int>? Gives { get; init; }
    /// <summary>Quanti dello stesso si possono portare (0x0028FDE4).</summary>
    public const int Most = 99;
    /// <summary>L'ultima cosa trovata era di troppo: se ne avevano già novantanove, ed è rimasta lì (0x0021E888).</summary>
    public bool Spilled { get; private set; }

    private void Give(int item, int many)
    {
        if (Gives != null) Gives(item, many);
        else Bag[item] = Math.Min(Most, Bag.GetValueOrDefault(item) + many);
    }

    /// <summary>Cambia ogni volta che qualcosa compare o sparisce.</summary>
    public int Version { get; private set; }

    /// <param name="upTo">Un numero a caso da 0 a quello dato, compreso.</param>
    /// <param name="flags">Le bandiere della storia, che valgono anche per i forzieri.</param>
    public Hoard(IEnumerable<Treasure> all, TreasureLot[] lots, Func<int, int> upTo, ISet<int>? flags = null, HoardMemory? memory = null)
    {
        (_all, _lots, _upTo, _flags) = (all.ToArray(), lots, upTo, flags ?? new HashSet<int>());
        _memory = memory ?? new();
        (_opened, _lit) = (_memory.Opened, _memory.Lit);
    }

    /// <summary>Ciò che la storia ha messo in una zona e aspetta ancora di essere preso.</summary>
    public IEnumerable<Treasure> Told(int part) => In(part).Where(t => t.Script != "" && !(t.Once && Opened(t)));

    /// <summary>La mappa in cui si è.</summary>
    public int Map { get; private set; } = -1;

    /// <summary>I lacci di una mappa, da riarmare quando si riformano i cristalli.</summary>
    public Func<int, IEnumerable<int>> SnaresOf { get; init; } = _ => Array.Empty<int>();

    /// <summary>I posti di reliquie, che cosa danno, e i sacchetti fra cui si sceglie. Vuoti con una sonda di prima.</summary>
    public RummageSpot[] Spots { get; init; } = Array.Empty<RummageSpot>();
    public RummageYield[] Yields { get; init; } = Array.Empty<RummageYield>();
    public Sack[] Sacks { get; init; } = Array.Empty<Sack>();

    /// <summary>Il posto dietro quel punto, se c'è ancora qualcosa.</summary>
    public RummageSpot? Untouched(Doorway door) => Site(door) is { } spot && !_memory.Combed.Contains(spot.Yield) ? spot : null;

    /// <summary>Ci si è già cercato: il segno resta, e Burroughs dice che non rileva niente (0x0027BEA8, tipo 5).</summary>
    /// <summary>Un posto in cui si è già cercato almeno una volta.</summary>
    public bool Known(Doorway door) => Site(door) is { } spot && _memory.Named.Contains(spot.Row);
    public bool Emptied(Doorway door) => Site(door) is { } spot && _memory.Combed.Contains(spot.Yield);

    private RummageSpot? Site(Doorway door) => door.Kind is DoorwayKind.Rummage or DoorwayKind.Digging
        && Spots.FirstOrDefault(s => s.Door == door.Id) is { } spot && (uint)spot.Yield < (uint)Yields.Length ? spot : null;

    /// <summary>Ci si cerca: che cosa e quanti, gli uguali insieme.</summary>
    public (int Item, int Many)[] Rummage(RummageSpot spot)
    {
        _memory.Combed.Add(spot.Yield);
        _memory.Named.Add(spot.Row);
        Version++;
        var found = Yields[spot.Yield].Draw(Sacks, _upTo).GroupBy(i => i).Select(g => (g.Key, g.Count())).ToArray();
        foreach (var (item, many) in found) Give(item, many);
        return found;
    }

    /// <summary>Si entra in una mappa: se il suo tempo è passato, i cristalli si tirano a sorte di nuovo.</summary>
    /// <param name="minutes">Ogni quanto, qui.</param>
    public Hoard Enter(int map, int minutes = 20)
    {
        Map = map;
        if (_memory.Clocks.GetValueOrDefault(map) > 0) return this;
        _memory.Clocks[map] = minutes * Minute;
        _memory.Sprung.ExceptWith(SnaresOf(map));
        _memory.Combed.ExceptWith(Spots.Where(s => s.Map == map).Select(s => s.Yield));
        Regrow();
        return this;
    }

    public bool Flag(int flag) => _flags.Contains(flag);
    public bool Opened(Treasure t) => _opened.Contains(t.Row);

    private Treasure? _loose;

    /// <summary>Un forziere che non sta nelle tabelle, perché il posto è nato a caso; o nessuno.</summary>
    /// <param name="again">È lo stesso di prima: se era aperto, resta aperto.</param>
    public void Leave(Treasure? loose, bool again = false)
    {
        if (_loose != null) _opened.Remove(_loose.Row);
        if (loose != null && !again) _opened.Remove(loose.Row);
        _loose = loose;
        Version++;
    }

    /// <summary>Ciò che si vede in una zona, forzieri già aperti compresi.</summary>
    public IEnumerable<Treasure> In(int part) => (_loose == null ? _all : _all.Append(_loose)).Where(t => t.Part == part && t.Map == Map && t.Holds(Flag) && (!t.IsCrystal || _lit.Contains(t.Row)) && !(t.Kind == TreasureKind.Body && Opened(t)));

    private void Regrow()
    {
        _lit.ExceptWith(_all.Where(t => t.Map == Map).Select(t => t.Row));
        foreach (var zone in _all.Where(t => t.IsCrystal && t.Map == Map).GroupBy(t => t.Part).OrderBy(z => z.Key))
        {
            var here = zone.OrderBy(t => t.Row).ToArray();
            _lit.Add(here[here.Length == 1 ? 0 : _upTo(here.Length - 1)].Row);
        }
        Version++;
    }

    /// <summary>
    /// Che cosa si raccoglierebbe premendo A (0x0027079C). A meno di un metro, e in quota pure; davanti a un forziere ci si deve mettere
    /// entro 30 gradi, e guardarlo. Un cristallo si prende da qualunque parte, anche di schiena.
    /// </summary>
    public Treasure? At(int part, Vector3 shown, float facing)
    {
        foreach (var t in In(part))
        {
            if (t.Once && Opened(t) || MathF.Abs(shown.Y - t.At.Y) > High) continue;
            var (x, z) = (shown.X - t.At.X, shown.Z - t.At.Z);
            if (x * x + z * z > Reach * Reach) continue;
            if (t.IsChest && Map < Worlds) // sulla mappa del mondo da qualunque parte (0x00270914)
            {
                float side = MathF.Atan2(x, z) * Turn.Degrees;
                if (MathF.Abs(Turn.Between(t.Facing, side)) >= 30 || MathF.Abs(Turn.Between(t.Facing, facing)) <= 150) continue;
            }
            return t;
        }
        return null;
    }

    /// <summary>Lo prende.</summary>
    /// <returns>Il numero dell'oggetto; 0 se era vuoto.</returns>
    public int Take(Treasure t)
    {
        if (t.Raises != 0) _flags.Add(t.Raises);
        int item = t.Fixed != 0 ? t.Fixed : (uint)t.Lot < (uint)_lots.Length ? _lots[t.Lot].Draw(_upTo, Flag) : 0;
        Spilled = item != 0 && t.Fixed == 0 && Bag.GetValueOrDefault(item) >= Most;
        if (item != 0 && !Spilled) Give(item, 1);
        if (t.Once) _opened.Add(t.Row); else _lit.Remove(t.Row);
        Version++;
        return item;
    }

    /// <summary>Dove si mette chi apre un forziere: un metro davanti.</summary>
    public static Vector3 Stand(Treasure t, Vector3 now) => t.IsChest && t.Map < Worlds ? t.At + Turn.Forward(t.Facing) * Before : now;
}

/// <summary>
/// Il gesto di chi raccoglie, passo per passo, misurato in Pocky: due passi e ci si china, la telecamera ci mette due secondi a scendere
/// da dietro la spalla, al venticinquesimo si apre il forziere ed entra il pannello, poi si aspetta A.
/// </summary>
public sealed class Finding
{
    /// <summary>
    /// Il tappeto a caselle sotto chi raccoglie (0x0020DC34): quattro quadri uguali, uno sull'altro. Si allargano in quattro passi, poi salgono, ognuno più svelto di quello sotto; dopo quindici
    /// passi sbiadiscono, e ogni trentuno ricominciano.
    /// </summary>
    /// <param name="age">I passi da quando è acceso, dal primo.</param>
    /// <param name="wide">Sulla mappa del mondo: più grande, e più pallido.</param>
    /// <returns>Metà del lato, quanto è alto il primo, quanto ogni altro sta più su, e quanto si vede.</returns>
    public static (float Half, float Low, float Apart, float Light) Carpet(int age, bool wide)
    {
        int risen = age < Spreads ? 0 : (age - Spreads) % Round;
        float full = wide ? 64 : 160, light = risen <= Whole ? full : Math.Max(0, (int)((1 - MathF.Sin((risen - Whole) / 15f * 1.57f)) * full));
        float half = (age, wide) switch { (1, false) => 10, (2, false) => 20, (3, false) => 90, (_, false) => 100, (1, _) => 150, (2, _) => 160, (3, _) => 170, _ => 180 };
        return (half, wide ? 50 : 20, risen * (wide ? 4 : 1.5f), light / 255);
    }
    private const int Spreads = 6, Whole = 15, Round = 31;
    public const int Layers = 4;

    /// <summary>In questo passo si china, o si apre il coperchio.</summary>
    public bool Bends => Time == Stoops;
    public bool Unlocks => Time == Opens && (Treasure.IsChest || Treasure.Kind == TreasureKind.Locker);

    private const int Stoops = 2, Descends = 60, Drifts = 450, Reaches = 20, Closes = 3, Frees = 5;
    /// <summary>Sulla mappa 22 i tesori stanno a mezz'aria: non ci si china, dopo venti passi ci si allunga, e si guarda da più in alto (0x00271930, 0x002719CC).</summary>
    private bool Aloft => Treasure.Map == 22;
    public const int Opens = 25, Glows = 21;
    /// <summary>Le righe del pannello (0x001E5448): la prima dopo venti passi, poi una ogni tredici; tredici passi dopo l'ultima si può premere A.</summary>
    private const int Waits = 21, Every = 13;
    /// <summary>Quante righe si vedono, e se ci sono tutte.</summary>
    public int Listed => Time - Opens < Waits ? 0 : Math.Min(Items.Length, (Time - Opens - Waits) / Every + 1);
    public bool Ready => Time - Opens >= Waits + Every * Items.Length;
    /// <summary>Il nome del posto in cui si è cercato, null per ciò che si raccoglie.</summary>
    public string? Name { get; init; }

    public Treasure Treasure { get; }
    public int Item => Items.Length > 0 ? Items[0].Item : 0;
    public (int Item, int Many)[] Items { get; }
    public int Time { get; private set; }
    public Vector3 At { get; private set; }
    public float Facing { get; }
    public Gesture Gesture { get; private set; } = Gesture.Stand;
    public Vector3 Eye { get; private set; }
    public Vector3 Look { get; private set; }
    /// <summary>Ha premuto A: il tappeto si spegne subito.</summary>
    public bool Quits => _closing >= 0;
    /// <summary>Il pannello sta uscendo di scena: chi raccoglie ha premuto A.</summary>
    public bool Closed => _closing >= Closes;
    public bool Over => _closing >= Frees;

    /// <summary>Sulla mappa del mondo c'è una pedina: non si china, e la telecamera resta dov'è.</summary>
    public bool Still { get; init; }

    private readonly Vector3 _goal, _eyeFrom, _lookFrom;
    private int _closing = -1;

    public Finding(Treasure treasure, int item, Walker walker, FieldCamera camera) : this(treasure, item == 0 ? Array.Empty<(int, int)>() : new[] { (item, 1) }, walker, camera) { }

    public Finding(Treasure treasure, (int Item, int Many)[] items, Walker walker, FieldCamera camera)
    {
        (Treasure, Items, At, Facing) = (treasure, items, walker.Shown, walker.Facing);
        (Eye, Look, _eyeFrom, _lookFrom) = (camera.Eye, camera.Look, camera.Eye, camera.Look);
        _goal = Hoard.Stand(treasure, walker.Shown);
    }

    public void Step(Press press)
    {
        Time++;
        if (_closing >= 0) _closing++;
        else if (Ready && press.HasFlag(Press.Act)) _closing = 0;
        if (Time < Stoops || Still) return;
        Gesture = !Aloft ? Gesture.Crawl : Time < Stoops + Reaches ? Gesture.Stand : Gesture.Reach;
        At += (_goal - At) * 0.1f;
        // L'inquadratura d'arrivo: da dietro, un po' a sinistra e dall'alto, verso i piedi.
        var way = Turn.Forward(Facing);
        Vector3 From(float round, float up) => At + Turn.Forward(Facing - round) * 180 + new Vector3(0, up + (Aloft ? 80 : 0), 0);
        var (eye, look) = (From(160, 220), At + way * 40 + new Vector3(0, Aloft ? 40 : 20, 0));
        float share = MathF.Min(1, (Time - Stoops) / (float)Descends), drift = Math.Clamp((Time - Stoops - Descends) / (float)Drifts, 0, 1);
        (Eye, Look) = (Vector3.Lerp(Vector3.Lerp(_eyeFrom, eye, share), From(170, 221), drift), Vector3.Lerp(_lookFrom, look, share)); // 0x003082EC: arrivata, gira ancora appena
    }
}
