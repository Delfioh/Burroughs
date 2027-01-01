using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Burroughs.Formats;

/// <summary>Che cosa fa un punto della mappa. I numeri sono quelli del gioco; gli altri (eventi, negozi, terminali) restano numeri.</summary>
public enum DoorwayKind
{
    /// <summary>Si attraversa camminando, sullo stesso piano: la zona accanto (0x001B9878, lo stesso codice di Up e Down).</summary>
    Along = 0,
    /// <summary>Si attraversa camminando: verso un livello più alto, o più basso.</summary>
    Up = 1, Down = 2,
    Door = 3,
    /// <summary>Un ascensore: A fa partire la sua procedura di mapsys_scr, che chiede dove andare (<see cref="Lift"/>, 0x001BD414).</summary>
    Lift = 4,
    /// <summary>Un salto giù, da un bordo.</summary>
    Drop = 5,
    /// <summary>Un armaiolo: A fa partire lo script che chiede la parola d'ordine e poi apre il banco (e504_03, 0x001B9BC8). Il numero del banco sta al posto della mappa.</summary>
    Armoury = 6,
    /// <summary>Un negozio di oggetti e un locale dove si beve: il loro numero sta al posto della mappa (0x001B9C2C, 0x001B9FC4). Si torna davanti alla porta.</summary>
    Goods = 7, Bar = 9,
    /// <summary>Un terminale: il suo numero sta al posto della mappa (<see cref="TerminalSpot"/>).</summary>
    Terminal = 8,
    /// <summary>Si esce da un luogo: sulla mappa del mondo, o in un altro. Basta camminarci dentro (0x001BA044).</summary>
    Outside = 0xA,
    /// <summary>Si torna in città. Ce n'è una sola: il portone di Naraku.</summary>
    Exit = 0xB,
    /// <summary>Qualcuno con cui parlare: A fa partire il suo script (0x001BA154).</summary>
    Talk = 0xC,
    /// <summary>La stanza di qualcuno: il suo numero sta al posto della mappa (0x001BA26C).</summary>
    Room = 0xD,
    /// <summary>Qualcosa succede passandoci: con uno script fa come Event (0x001BA2EC).</summary>
    Passing = 0xE,
    /// <summary>Come Passing, ma si attraversa invece di starci sopra (0x001BA348).</summary>
    Threshold = 0xF,
    /// <summary>Lo script parte solo premendo A (0x001BA39C).</summary>
    Inspect = 0x10,
    Event = 0x11,
    /// <summary>
    /// Una porta che la storia può far parlare: con una riga che vale A fa partire quello script, se no si passa. C'è sempre (0x0027BEBC). "Sealed off" lo dice solo se
    /// è nell'elenco dei blocchi, che nel gioco è vuoto (0x001BA4CC, 0x0030F6FC).
    /// </summary>
    Seal = 0x12,
    /// <summary>Una porta che per ora non si apre: A dice perché (0x001BA64C).</summary>
    Shut = 0x13, ShutToo = 0x14,
    /// <summary>Qualcosa da leggere, con uno script della mappa stessa (msNN_...): con A, o passandoci (0x001BA6D8, 0x001BA720).</summary>
    Notice = 0x15, NoticeToo = 0x16, NoticeHere = 0x17,
    /// <summary>I due varchi di un Dominio, PREV e NEXT (0x00284C14), e la barriera da cui ci si entra. Prima di passare Burroughs chiede.</summary>
    MazeBack = 0x1B, MazeOnward = 0x1C, Barrier = 0x1D,
    /// <summary>Un cartello da leggere: il punto non è in questa tabella, viene dalla sua (<see cref="Formats.Board"/>).</summary>
    Board = 0x1E,
    /// <summary>Un tombino in cui calarsi, e un cunicolo da passare accucciati: tutti e due con la croce giù (0x001BAA44).</summary>
    CrawlToo = 0x1F, Crawl = 0x20,
    /// <summary>Un bordo su cui arrampicarsi.</summary>
    Climb = 0x21,
    /// <summary>Un vuoto da saltare: A, e si è di là (0x001BE7DC).</summary>
    Leap = 0x22,
    ClimbFar = 0x23, DropFar = 0x24,
    /// <summary>Una porta come Door, su una mappa sola, e un varco che porta altrove appena lo si tocca (0x001BAD70, 0x001BADBC).</summary>
    Portal = 0x25, Warp = 0x26,
    /// <summary>
    /// Il punto di una rampa in cui la mappina cambia piano: chi lo attraversa è al piano scritto al posto della mappa (0x001B9800). Sono a coppie, uno per verso.
    /// Non è sullo schermo e non ferma nessuno.
    /// </summary>
    Storey = 0x27,
    /// <summary>Il bordo di un sogno (mappa 36): chi lo passa si sente richiamare (0x001BAE78, <see cref="Doorway.Recall"/>).</summary>
    Recalled = 0x29,
    /// <summary>Un buco in cui buttarsi, con la croce giù: in fondo parte il suo script (0x001BADE0).</summary>
    Hole = 0x28,
    /// <summary>Come Outside (0x001BA104). Ce n'è uno solo, sulla mappa 13.</summary>
    Away = 0x2A,
    /// <summary>Una porta che dà su un'altra mappa: si apre con A, come Door (0x001B9950).</summary>
    DoorOut = 0x2C,
    /// <summary>Sulla mappa del mondo, un luogo in cui si entra premendo A (0x001D50D0).</summary>
    Place = 0x2E,
    /// <summary>Sulla mappa del mondo, i punti in cui A fa partire uno script (0x001D51B4, 0x001D52B8, 0x001D539C, 0x001D54FC): incontri, passaggi fra due zone,
    /// chi porta altrove. Se cambiano fra loro è in ciò che succede dopo, e quello lo dice lo script.</summary>
    Scene = 0x2F, SceneOnce = 0x30, Crossing = 0x31, CrossingBack = 0x35,
    /// <summary>Lo script parte da solo (0x001D54A0).</summary>
    SceneNow = 0x33,
    /// <summary>Un punto dove cercare reliquie, dentro un luogo (0x001B9CD0) e sulla mappa del mondo (0x001D55EC).</summary>
    Rummage = 0x18, Digging = 0x36,
    /// <summary>Una sfida (0x001D56B0).</summary>
    Challenge = 0x37,
}

/// <summary>Un punto della mappa da cui si passa, o in cui succede qualcosa (map/all/MapHaichiTable.tbb, tabella 0, 32 byte).</summary>
/// <param name="Id">Il primo dei due nomi; il secondo è quello del lato opposto.</param>
/// <param name="Facing">Da che parte guarda: chi ci passa guarda dall'altra.</param>
public sealed record Doorway(uint Id, uint Twin, int Map, int Part, DoorwayKind Kind, int ToMap, int ToPart, int ToPlace, Vector3 At, float Facing, int Size)
{
    /// <summary>0x002EAE80: larghezza, altezza e profondità delle dieci misure.</summary>
    private static readonly (float Width, float Height, float Depth)[] Sizes =
    {
        (300, 200, 120), (250, 200, 250), (600, 200, 120), (1200, 200, 120), (2200, 200, 120),
        (4000, 200, 120), (300, 300, 300), (500, 200, 500), (100, 200, 120), (900, 200, 120),
        (200, 200, 120), // il varco PREV: non è nella tabella, lo passa chi lo crea
        (200, 200, 100), // un cartello: anche questo
    };

    /// <summary>I segni della mappina che si scoprono passando di qui: zona e numero, fino a tre (0x0028550C). Vuoto se nessuno.</summary>
    public (int Floor, int Number)[] Charts { get; init; } = Array.Empty<(int, int)>();
    /// <summary>La sua riga nella tabella: il gioco ci si segna i segni già visti. -1 se non viene di lì.</summary>
    public int Row { get; init; } = -1;
    /// <summary>Che suono fa aprendosi (STRM_DOORnn, 0x00273530); null se non ne fa.</summary>
    public int? Creak { get; init; }
    /// <summary>Se lo fa chi preme A: porte, banchi, locali, stanze, terminali, persone e punti da toccare. Sono quelli da cui Flynn passa nello stato 26.</summary>
    public bool Creaks => Kind is DoorwayKind.Door or DoorwayKind.DoorOut or DoorwayKind.Goods or DoorwayKind.Bar or DoorwayKind.Room or DoorwayKind.Terminal or DoorwayKind.Exit or DoorwayKind.Talk or DoorwayKind.Inspect;
    /// <summary>La voce che richiama Flynn dal bordo di un sogno, una per sogno e due nel terzo (0x001BAE78): dice quale il byte che altrove è il rumore.</summary>
    public int? Recall => Kind != DoorwayKind.Recalled ? null : (Creak - 0xAF) switch { 0x1E => 2003, 0x1F => 3003, 0x20 => 401004, 0x21 => 401096, _ => null };
    /// <summary>Il segno: di quelli con lo stesso numero sopra lo zero si mostra solo il più vicino; con -1 si vede solo se in mezzo non c'è un muro (0x001E602C).</summary>
    public int Group { get; init; }
    private static (int, int)[] ChartsOf(ReadOnlySpan<byte> r)
    {
        var all = new[] { ((int)r[0xB], (int)r[0xC]), (r[0xD], r[0xE]), (r[0xF], r[0x10]) }.Where(c => c != (0, 0)).ToArray();
        return all.Length == 0 ? Array.Empty<(int, int)>() : all;
    }

    /// <summary>I disegni della griglia di area_next.bam: larghezza in metri, e "u" o "s" per una scala che sale o scende.</summary>
    public static readonly string[] Warnings = { "03", "04s", "04u", "06", "06s", "06u", "12", "22", "40" };
    /// <summary>Quale disegno avvisa di questo passaggio (0x0027C0EC, poi 0x002C88A8). -1 se nessuno: avvisano solo quelli da cui si cambia zona camminando.</summary>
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

    /// <summary>Se dietro c'è un'altra schermata: un banco, un locale, una stanza.</summary>
    public bool Indoors => Kind is DoorwayKind.Goods or DoorwayKind.Bar or DoorwayKind.Room;

    /// <summary>Se A fa partire lo script di questo punto. Una porta con una riga che vale fa così anche lei: prima succede qualcosa, e non si passa (0x0027BFBC).</summary>
    public bool Speaks => Kind is DoorwayKind.Armoury or DoorwayKind.Seal or DoorwayKind.Hole or DoorwayKind.Portal or DoorwayKind.Door or DoorwayKind.DoorOut or DoorwayKind.Talk or DoorwayKind.Inspect or DoorwayKind.Shut or DoorwayKind.ShutToo
        or DoorwayKind.Notice or DoorwayKind.NoticeToo or DoorwayKind.Board or DoorwayKind.Scene or DoorwayKind.SceneOnce or DoorwayKind.Crossing or DoorwayKind.CrossingBack;

    /// <summary>Se lo script parte da solo, arrivandoci.</summary>
    public bool Calls => Kind is DoorwayKind.Event or DoorwayKind.Passing or DoorwayKind.Threshold or DoorwayKind.NoticeHere or DoorwayKind.SceneNow;

    /// <summary>
    /// Se prima dello script si fa buio, in dieci passi, e la scena comincia nel nero (stati 0x3C di 0x001B7E78, 0x5D e 0x5E di 0x001D3D40). Cartelli, porte chiuse,
    /// buche e chi parte da solo per strada parlano invece sul posto (0x2F, 0x36, 0x42).
    /// </summary>
    public bool Darkens => Kind is DoorwayKind.Armoury or DoorwayKind.Talk or DoorwayKind.Room or DoorwayKind.Passing or DoorwayKind.Threshold or DoorwayKind.Inspect
        or DoorwayKind.Seal or DoorwayKind.Scene;

    internal static short Short(ReadOnlySpan<byte> r, int at) => BinaryPrimitives.ReadInt16LittleEndian(r[at..]);
    internal static Vector3 Vector(ReadOnlySpan<byte> r, int at) => new(Short(r, at), Short(r, at + 2), Short(r, at + 4));
}

/// <summary>
/// Un punto oltre il quale aspetta qualcuno di forte: premuta A, Burroughs avverte e chiede se si vuole andare avanti (scr_boss_indoor; stessa tabella, la numero 6,
/// 12 byte; 0x00328D50, guardata da Inspect e Seal: 0x001BA43C, 0x001BA588). Quarantadue righe: quasi tutti i boss della storia, e sei incarichi.
/// </summary>
/// <param name="Quest">Vale solo con questo incarico preso (0x00299064); 0 se non importa.</param>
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

/// <summary>Quale procedura di mapsys_scr muove un ascensore (stessa tabella, la numero 3, 20 byte; 0x002FB2F4).</summary>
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

/// <summary>Dove ci si ritrova entrando in una zona, e girati dove (stessa tabella, la numero 1, 12 byte).</summary>
public sealed record Landing(int Map, int Part, int Number, Vector3 At, float Facing)
{
    /// <summary>A che piano della mappina si arriva (<see cref="NaviFloor.Id"/>), dal byte 3 (0x001B9854, 0x001BDA20, 0x001BF004). Nullo se non lo dice.</summary>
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
/// Dove Burroughs avverte che c'è qualcosa di grosso (stessa tabella, la numero 7, 12 byte; 0x00276840): una zona, o un Dominio intero. Lo dice una volta,
/// e di nuovo solo se intanto si è arrivati da qualche parte dove non aveva niente da dire.
/// </summary>
/// <param name="Domain">Il numero del Dominio, 0 se la riga parla di una zona.</param>
/// <param name="Guarded">Se vale solo con almeno una guardia in giro nella zona.</param>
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

    /// <summary>Una riga senza nessuna delle due bandiere non vale mai, neanche con il suo incarico (0x00276ADC): le due dell'incarico 211.</summary>
    public bool Holds(Func<int, bool> flag, Func<int, bool> taken, bool guards) => (After != 0 || Until != 0) && (After == 0 || flag(After)) && (Until == 0 || !flag(Until))
        && (Quest == 0 || taken(Quest)) && (!Guarded || guards);
}

/// <summary>
/// Una scena che parte da sola appena si arriva in una zona, senza toccare niente (0x0027D884): undici righe, con la bandiera che la spegne. La guarda anche chi
/// torna da una battaglia o dalla città, dopo le chiamate di Burroughs (0x001B92E4).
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
/// Quando un punto c'è (la tabella 2, 28 byte): dopo una bandiera della storia e finché non se ne accende un'altra, 0 se non importa.
/// Chi ne ha più d'una, se ne vale almeno una. I passaggi veri (nome col primo bit acceso) ci sono comunque, e la riga dice solo se intanto
/// succede qualcosa; gli altri senza una riga che valga non ci sono (0x0027BF28).
/// Prima di queste il gioco guarda quelle degli incarichi secondari (la tabella 4, 28 byte; 0x0027B980): un punto che esiste solo finché
/// l'incarico è preso, o che intanto fa partire una scena sua.
/// </summary>
/// <param name="Quest">L'incarico che deve essere in corso, 0 se non importa.</param>
/// <param name="Room">La stanza che si apre al posto dello script (+8, 0x0027C378), 0 se nessuna: due porte della mappa 20, che prima erano chiuse.</param>
public sealed record DoorwayRule(uint Id, int After, int Until, string Script, int Quest = 0, int Room = 0)
{
    /// <summary>Il numero della scena (+0xA): fino a 600 è della storia, oltre è di un incarico o di chi sta lì.</summary>
    public int Number { get; init; }
    /// <summary>
    /// Che cosa ne è di questa scena mentre si ha un incarico secondario in corso, che ferma la storia (+0x1C, 0x0027BB48). Fino a 1 il punto non c'è; 2, tutto come sempre; da 3
    /// in su c'è, ma al posto della scena Burroughs dice che prima si finisce o si lascia l'incarico (scr_sq_mq_hajiki). Con 4 ci si ritrova in <see cref="Exile"/>, con 5 tre passi più in qua.
    /// </summary>
    public int Stance { get; init; }
    /// <summary>+0x1D: mappa, zona e arrivo.</summary>
    public (int Map, int Part, int Place) Exile { get; init; }

    /// <summary>Le tre che l'incarico non ferma, scritte nel codice (0x0027BB2C).</summary>
    private static readonly uint[] Always = { 0x02802001, 0x03303001, 0x03402001 };
    /// <summary>I passaggi che portano nella storia, e la bandiera da cui non ci portano più (0x002817D4).</summary>
    private static readonly (uint Id, int Until)[] Gates = { (0x90101412, 98), (0x90101402, 168), (0x10105021, 1687), (0x10105020, 1687), (0x10105013, 1687), (0x90201407, 337), (0x90301405, 352) };

    /// <param name="active">L'incarico secondario in corso, 0 se nessuno.</param>
    public bool Halted(int active) => active > 0 && Quest == 0 && Number is > 0 and <= 600 && Stance != 2 && !Always.Contains(Id);

    /// <summary>Se con un incarico in corso da qui non si passa ancora.</summary>
    public static bool Bars(Doorway door, int active, Func<int, bool> flag) =>
        active > 0 && (Gates.Any(g => g.Id == door.Id && !flag(g.Until)) || door.Id == 0x90301405 && flag(350) && !flag(351));
    /// <summary>Tutte, nell'ordine in cui il gioco le prova: la prima che vale è quella buona.</summary>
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
            // Una riga è dell'incarico 0, che non si prende mai: nel gioco non vale (0x00299064).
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

    /// <summary>La porta come sta adesso: se la riga che vale nomina una stanza, dietro c'è quella (0x001BA488).</summary>
    public static Doorway Now(Doorway door, IEnumerable<DoorwayRule> rules, Func<int, bool> flag, Func<int, bool>? taken = null) =>
        door.Kind == DoorwayKind.Inspect && rules.FirstOrDefault(r => r.Id == door.Id && r.Holds(flag, taken)) is { Room: > 0 } rule ? door with { Kind = DoorwayKind.Room, ToMap = rule.Room } : door;

    /// <param name="taken">Se un incarico è in corso; senza, le righe degli incarichi non valgono.</param>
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
/// Come si chiama una zona e quale musica ha (0x00448E18, 92 byte: mappa, zona, musica, da quale bandiera a quale ce n'è un'altra e qual è, due numeri, il nome).
/// Sta nel programma, non nei file: la sonda lo copia fuori.
/// </summary>
public sealed record ZoneName(int Map, int Part, uint Music, string Name)
{
    /// <summary>La musica che prende il posto della prima dopo una bandiera e finché non se ne accende un'altra, 0 se non importa.</summary>
    public uint Other { get; init; }
    public int After { get; init; }
    public int Until { get; init; }
    /// <summary>Il brano di un luogo mai esaminato (+0x14, vedi <see cref="Survey"/>), 0 se non ne ha uno suo.</summary>
    public uint Veiled { get; init; }

    /// <summary>
    /// Che cosa si sente adesso (0x0027D35C). Il palazzo della mappa 19 e i Dominii (mappa 24, sempre la riga della zona 1) hanno regole scritte a mano. Con un incarico
    /// secondario in corso la musica è la sua, una per le cacce e una per gli altri (0x0027D5B8).
    /// </summary>
    /// <param name="domain">Nella mappa 24, il numero del Dominio.</param>
    /// <param name="quest">L'incarico in corso, 0 se nessuno.</param>
    /// <param name="hunt">Se è una caccia.</param>
    /// <param name="unknown">Se il luogo non è ancora stato esaminato.</param>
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

/// <summary>Il nome di un luogo intero, "Naraku" (map/all/MapSystemTable.tbb, tabella 2, 44 byte, una riga per mappa).</summary>
public static class PlaceNames
{
    public static string? Of(TbcrFile table, int map)
    {
        var row = Row(table, map);
        int end = row.IndexOf((byte)0);
        return end <= 0 ? null : Encoding.ASCII.GetString(row[..end]);
    }

    /// <summary>Ogni quanti minuti, camminando, lì i cristalli si riformano.</summary>
    public static int Minutes(TbcrFile table, int map) => Row(table, map) is { Length: >= 0x28 } row ? Doorway.Short(row, 0x26) : 20;

    /// <summary>La bandiera che dice che ci si è stati (`+22`); 0 se quel luogo non ne ha.</summary>
    public static int Seen(TbcrFile table, int map) => Row(table, map) is { Length: >= 0x24 } row ? Doorway.Short(row, 0x22) : 0;

    /// <summary>La riga di una mappa: ognuna dice il suo numero, e i numeri saltano.</summary>
    private static ReadOnlySpan<byte> Row(TbcrFile table, int map)
    {
        for (int i = 0; table.Tables.Count > 2 && i < table.Tables[2].RowCount; i++)
            if (table.Tables[2].Row(i) is { Length: >= 0x22 } row && Doorway.Short(row, 0x20) == map) return row;
        return default;
    }
}
