using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// Come si porta a termine un incarico: il settimo byte della riga (0x00251100). Una consegna vuole le cose, una caccia le prede; un trasporto e una scorta che
/// chi si accompagna sia vivo; le sfide si vincono; gli altri finiscono quando lo dice lo script.
/// </summary>
public enum QuestKind { Delivery = 0, Hunt = 1, Errand = 2, Meeting = 3, Transport = 4, Escort = 5, Challenge = 6, Added = 9 }

/// <summary>Quando un incarico si può prendere e quando non più (0x00240B9C, 0x0028F460): dopo le bandiere e gli incarichi che lo precedono.</summary>
/// <param name="Side">Verso chi deve pendere Flynn: 1 il caos, 2 la legge, 3 nessuno, 4 e 5 del tutto da una parte (`+0x1A6`; chi risponde è 0x00247344 e 0x0024DE30).</param>
/// <param name="Rivals">Se uno di questi è già fatto, questo non c'è più (`+0x1AA`, `+0x1AC`).</param>
/// <param name="Road">0 finché la storia non si divide, 1 e 2 solo su una delle due strade (`+0x1AE`).</param>
/// <param name="Shut">La bandiera che lo chiude, e quella che lo riapre (`+0x1B0`, `+0x1B2`).</param>
/// <param name="Shared">Vuole una delle bandiere da 0x674 a 0x67B (bit 2 del byte 7). Che cosa le alzi non si sa.</param>
public sealed record QuestTerms(int Side, int[] Rivals, int Road, int Shut, int Reopens, bool Shared)
{
    private const int Split = 0x223, Other = 0x224, Joined = 0x295, Numbered = 350;
    public static readonly QuestTerms None = new(0, Array.Empty<int>(), 0, 0, 0, false);

    public bool Leans(int leaning) => Side switch { 1 => leaning <= -9, 2 => leaning >= 9, 3 => leaning is > -9 and < 9, 4 => leaning <= -800, 5 => leaning >= 800, _ => true };
    public bool Offered(Func<int, bool> flag) => !Shared || Enumerable.Range(0x674, 8).Any(flag);
    /// <summary>Se la strada presa dalla storia lo tiene ancora aperto. Quelli dal 350 in su non guardano.</summary>
    public bool Open(int number, Func<int, bool> flag) =>
        (number >= Numbered || Road switch { 0 => !flag(Split) && !flag(Other) && !flag(Joined), 1 => flag(Split), 2 => flag(Other), _ => true })
        && (Shut == 0 || !flag(Shut) || Reopens != 0 && flag(Reopens));
}

/// <summary>Che cosa chiede una delle sei condizioni (0x00251100): un oggetto da portare, o un demone; in una caccia da battere, e quanti, altrimenti da avere con noi.</summary>
public enum QuestNeed { Nothing = 0, Item = 1, Foe = 2 }

/// <summary>In che cosa consiste un premio (0x00333DF8).</summary>
public enum PayKind { Nothing = 0, Item = 1, Money = 3, Lot = 4 }

/// <summary>Un premio, 12 byte (0x00333DA8).</summary>
/// <param name="What">L'oggetto, o la riga del sorteggio.</param>
/// <param name="Many">Quanti oggetti, o quanto denaro. Di un sorteggio non dice niente: le estrazioni le decide il gioco.</param>
/// <param name="Percent">L'esperienza, in centesimi di quella che serve per salire dal livello a cui è Flynn.</param>
/// <param name="Flat">L'esperienza se la percentuale è 0 (0x00333F8C).</param>
public readonly record struct QuestPay(PayKind Kind, int What, int Many, int Percent, int Flat = 0)
{
    public int Macca => Kind == PayKind.Money ? Many : 0;

    /// <summary>Quanta esperienza vale, sapendo quanta ne serve al prossimo livello.</summary>
    public int Worth(long step) => Percent == 0 ? Flat : (int)(step * Percent / 100);

    /// <summary>Gli oggetti che ne escono. Un sorteggio ne può dare di uguali, ognuno per conto suo.</summary>
    /// <param name="upTo">Un numero a caso da 0 a quello dato, compreso.</param>
    public (int Item, int Many)[] Goods(IReadOnlyList<QuestLot> lots, Func<int, int> upTo) => Kind switch
    {
        PayKind.Item when What > 0 => new[] { (What, Many) },
        PayKind.Lot when What < lots.Count => lots[What].Draw(upTo).Select(i => (i, 1)).ToArray(),
        _ => Array.Empty<(int, int)>(),
    };
}

/// <summary>Un sorteggio di oggetti: riga da 80 byte della seconda parte di SubQuestData.tbb, col nome che si legge sulla scheda.</summary>
public sealed record QuestLot(string Name, (int Item, int Weight)[] Entries)
{
    private const int Places = 8, Most = 6;

    public static IReadOnlyList<QuestLot> ReadAll(TbcrFile file) => file.Tables.Count < 2 ? Array.Empty<QuestLot>() : CityTable.Rows(file.Tables[1], 80)
        .Select(r => new QuestLot(CityTable.Text(r, 0, 46), Enumerable.Range(0, Places).Select(i => (CityTable.U16(r, 0x30 + i * 4), CityTable.U16(r, 0x32 + i * 4))).ToArray())).ToArray();

    /// <summary>
    /// Da tre a otto estrazioni, tutte sull'elenco intero (0x00333EAC). Il posto scelto è il primo che porta il numero sotto lo zero; se è vuoto, o se
    /// se ne hanno già sei, quell'estrazione va persa.
    /// </summary>
    public int[] Draw(Func<int, int> upTo)
    {
        var drawn = new List<int>();
        int all = Entries.Sum(e => e.Weight);
        for (int left = 3 + upTo(5); left > 0; left--)
        {
            int at = upTo(all - 1);
            foreach (var (item, weight) in Entries.Where(e => e.Weight != 0))
            {
                if ((at -= weight) >= 0) continue;
                if (item != 0 && drawn.Count < Most) drawn.Add(item);
                break;
            }
        }
        return drawn.ToArray();
    }
}

/// <summary>Un incarico pagato: quale, con che premio, e gli oggetti che ne sono usciti.</summary>
public sealed record QuestPaid(Quest Quest, QuestPay Pay, (int Item, int Many)[] Goods);

/// <summary>Un incarico: riga da 436 byte di event/quest/QuestData.tbb (la storia) o SubQuestData.tbb (tutti gli altri).</summary>
/// <param name="Halves">Quanto è difficile, in mezze stelle: da 2 a 16 (`+0x150`, disegnate da 0x00197FD8).</param>
/// <param name="First">Il premio.</param>
/// <param name="Again">Quello di chi l'aveva già fatto; se il suo tipo è 0 vale ancora il primo.</param>
public sealed record Quest(int Number, string Name, string Client, string Task, int Halves, bool Main, QuestPay First, QuestPay Again = default)
{
    private const int Size = 436, Most = 6;

    public QuestKind Kind { get; init; }
    /// <summary>Concluderlo dà speranza alla gente di Tokyo: è uno di quelli che riempiono la coppa sulla via neutrale (0x002C60EC).</summary>
    public bool Hopes { get; init; }
    /// <summary>Il posto nell'elenco del menu.</summary>
    public int Order { get; init; }
    /// <summary>Fatto una volta, si può rifare (bit 1 del byte 7, 0x0029909C).</summary>
    public bool Repeats { get; init; }
    /// <summary>La scheda ha anche "Brief", con quanto manca (bit 6 del byte 7, 0x0029025C).</summary>
    public bool Counts { get; init; }
    public QuestTerms Terms { get; init; } = QuestTerms.None;
    /// <summary>Il livello sotto cui Burroughs avverte che è pericoloso: cinque per ogni mezza stella dopo la prima intera (0x001AFFF0); 0 se non avverte mai.</summary>
    public int Fit => Halves > 2 ? (Halves - 2) * 5 : 0;
    /// <summary>Il compito è scritto nella riga (bit 4 del byte 7); se no lo si compone da ciò che chiede.</summary>
    public bool Written { get; init; } = true;

    /// <summary>
    /// Quale frase di QuestSys.mbm dice il compito, secondo il tipo e quante sono le richieste (0x00333910); null se è scritto nella riga. Il gioco ne ha
    /// altre, per i tipi 3 e 7 e per le richieste 5 e 6: nessuna riga le usa.
    /// </summary>
    public int? Phrase => Written || Needs.Length is 0 or > 4 ? null : (Kind, (int)Needs[0].What) switch
    {
        (QuestKind.Delivery, 1 or 7) => 17 + Needs.Length, (QuestKind.Delivery, 2) => 45 + Needs.Length, (QuestKind.Hunt, _) => 21 + Needs.Length, _ => null,
    };

    /// <summary>Che cosa mettere nei testi dell'incarico al posto di un codice (0x0028EFE0): 72 l'oggetto, 73 il demone, 78 quanti; la prima richiesta è la numero 1.</summary>
    public string Word(int code, int at, Func<int, string> item, Func<int, string> foe) => at < 1 || at > Needs.Length ? "" : (code, Needs[at - 1]) switch
    {
        (0x72, { What: QuestNeed.Item } n) => item(n.Number), (0x73, { What: QuestNeed.Foe } n) => foe(n.Number), (0x78, var n) => $"{n.Many}", _ => "",
    };

    /// <summary>Il premio che tocca: il secondo se l'incarico era già stato fatto, bit 3 del suo stato (0x00333DD0).</summary>
    public QuestPay Pay(bool done) => done && Again.Kind != PayKind.Nothing ? Again : First;
    public (QuestNeed What, int Number, int Many)[] Needs { get; init; } = Array.Empty<(QuestNeed, int, int)>();
    /// <summary>Lo script che parte quando muore chi si portava, e quello di quando si lascia l'incarico a metà (0x002904EC); null se non ce n'è.</summary>
    public string? Mourns { get; init; }
    public string? Quits { get; init; }
    /// <summary>Quello di chi lascia parte solo dopo che uno script l'ha permesso (`+0x147`): vedi <c>QuestLog.Quitting</c>.</summary>
    public bool Waits { get; init; }
    /// <summary>Di una sfida, l'incontro della storia che la mette alla prova (`+0x148`, 0x003837CC): parte appena si chiude il menu.</summary>
    public int Trial { get; init; }
    /// <summary>Chi lo offre: 1 è la taverna di K.</summary>
    public int Hall { get; init; }
    /// <summary>La bandiera che deve essere accesa perché compaia sulla lavagna, e quella che deve essere spenta (0x00240B9C); 0 se non importa.</summary>
    public int After { get; init; }
    public int Unless { get; init; }
    /// <summary>Gli incarichi da aver già fatto.</summary>
    public int[] Follows { get; init; } = Array.Empty<int>();

    public static IEnumerable<Quest> ReadAll(TbcrFile file) => CityTable.Rows(file.Tables[0], Size).Select(Read).Where(q => q.Number != 0 && q.Name is not ("" or "0"));

    private static Quest Read(byte[] r)
    {
        QuestPay Pays(int at) => new((PayKind)CityTable.U16(r, at), CityTable.U16(r, at + 2), CityTable.U16(r, at + 4), CityTable.U16(r, at + 6), BitConverter.ToInt32(r, at + 8));
        string? Script(int at) => CityTable.Text(r, at, 16) is { Length: > 1 } name ? name : null;
        return new(CityTable.U16(r, 0), CityTable.Text(r, 8, 48), CityTable.Text(r, 0xB8, 48), CityTable.Text(r, 0xE8, 72).TrimEnd(),
            BitConverter.ToInt32(r, 0x150), (r[7] & 1) != 0, Pays(0x154), Pays(0x160))
        {
            Kind = (QuestKind)r[6], Order = CityTable.U16(r, 4), Written = (r[7] & 0x10) != 0, Repeats = (r[7] & 2) != 0, Counts = (r[7] & 0x40) != 0, Hopes = (r[7] & 0x80) != 0,
            Terms = new(CityTable.U16(r, 0x1A6), new[] { 0x1AA, 0x1AC }.Select(at => CityTable.U16(r, at)).Where(q => q != 0).ToArray(), CityTable.U16(r, 0x1AE),
                CityTable.U16(r, 0x1B0), CityTable.U16(r, 0x1B2), (r[7] & 4) != 0),
            Needs = Enumerable.Range(0, Most).Select(i => 0x16C + i * 8).Select(at => ((QuestNeed)CityTable.U16(r, at), CityTable.U16(r, at + 2), BitConverter.ToInt32(r, at + 4)))
                .Where(n => n.Item1 != QuestNeed.Nothing).ToArray(),
            Mourns = Script(0x128), Quits = Script(0x138), Waits = r[0x147] != 0, Trial = CityTable.U16(r, 0x148),
            Hall = CityTable.U16(r, 0x19C), After = CityTable.U16(r, 0x19E), Unless = CityTable.U16(r, 0x1A8),
            Follows = new[] { 0x1A0, 0x1A2, 0x1A4 }.Select(at => CityTable.U16(r, at)).Where(q => q != 0).ToArray(),
        };
    }

    /// <summary>Quanto si ha di ciò che chiede, richiesta per richiesta (0x002990DC).</summary>
    /// <param name="foes">Dei demoni, quanti: battuti o con noi secondo il tipo, e lo sa il registro.</param>
    public int Has(int need, Func<int, int> owned, Func<int, int> foes) => Needs[need].What switch { QuestNeed.Item => owned(Needs[need].Number), QuestNeed.Foe => foes(Needs[need].Number), _ => 0 };

    /// <summary>Se c'è tutto ciò che chiede: chi non chiede niente è sempre a posto. Una condizione che ancora non capiamo non lo è mai.</summary>
    public bool Met(Func<int, int> owned, Func<int, int> foes) =>
        Needs.All(n => n.What switch { QuestNeed.Item => owned(n.Number) >= n.Many, QuestNeed.Foe => foes(n.Number) >= n.Many, _ => false });
}
