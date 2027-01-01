using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>Gli incarichi in un salvataggio: a che punto è ognuno, e le prede già battute (incarico, demone, quante).</summary>
/// <param name="Active">L'incarico secondario preso, 0 se nessuno.</param>
public sealed record QuestRecord(int[][] Marks, int[][] Beaten, int Active = 0, int[][]? Steps = null, int[]? Escorted = null, int Tested = 0);

/// <summary>Che cosa c'è scritto accanto a un incarico nel suo elenco (0x001AF748).</summary>
public enum QuestBadge { None, Active, Hold, Done, Taken, Delivery, Closed, Undeliverable }

/// <summary>Di che colore è la sua riga: come tutte, verde se è in corso, grigia se non c'è più niente da fare.</summary>
public enum QuestInk { Plain, Lively, Faded }

/// <summary>Le domande e gli avvisi della schermata degli incarichi: frasi di event/quest/QuestSys.mbm.</summary>
public enum QuestTalk { YesNo = 11, Accept = 34, Abandon = 35, Replace = 36, Taken = 37, Refused = 38, Delivered = 39, Dangerous = 40, Battles = 50, Completed = 51 }

/// <summary>Le pagine della scheda di un incarico: di che si tratta, i conti, e ciò che Burroughs o chi l'ha dato aggiungono strada facendo.</summary>
public enum QuestLeaf { Info, Brief, Note }

/// <summary>A che punto è ogni incarico: nel gioco sono quattro byte ciascuno (0x002ADF14 + 0x200), qui i cinque segni che gli script guardano.</summary>
public sealed class QuestLog
{
    [Flags]
    private enum Mark { Known = 1, Begun = 2, Met = 4, Done = 8, Ended = 16, New = 32, Minded = 64 }
    private readonly Dictionary<int, Mark> _marks = new();
    private readonly Dictionary<int, int> _steps = new();

    /// <summary>Da che parte pende Flynn: qualche incarico lo guarda.</summary>
    public Func<int> Leaning { get; init; } = () => 0;
    /// <summary>Le 32 bandiere da 0x500, che servono all'incarico preso: si azzerano quando se ne prende, se ne lascia o se ne finisce uno.</summary>
    public Action Wipe { get; init; } = () => { };

    /// <summary>L'incarico entra nell'elenco (061, 0x00348C20). Le consegne cominciano da sé; gli altri li fa cominciare 062, o chi gioca dal menu.</summary>
    public void Give(Quest quest)
    {
        Give(quest.Number, begins: false);
        if (quest.Kind == QuestKind.Delivery) Begin(quest);
    }

    public void Give(int quest, bool begins)
    {
        _marks[quest] = Of(quest) | Mark.Known | Mark.New | (begins ? Mark.Begun : 0);
        _steps.Remove(quest); // anche se lo si era già fatto (0x00348C3C)
    }

    /// <summary>A che punto è la sua storia, da uno (il secondo dei quattro byte).</summary>
    public int StepOf(int quest) => Math.Max(1, _steps.GetValueOrDefault(quest));

    /// <summary>Un incarico va avanti, e torna NEW: al punto dopo, o a quello che si dice; da due in giù ricomincia da capo (0x00349310, 0x00349348).</summary>
    public void Advance(int quest, int? to = null)
    {
        int now = to ?? StepOf(quest) + 1;
        if (now < 2) { _steps.Remove(quest); _marks[quest] = Of(quest) & ~Mark.New; return; }
        if (now == _steps.GetValueOrDefault(quest)) return;
        _steps[quest] = now;
        _marks[quest] = Of(quest) | Mark.New;
    }

    /// <summary>Ancora da guardare nel menu: c'è scritto NEW (bit 5, 0x00288930). Guardarlo lo spegne (0x002543D8).</summary>
    public bool Fresh(int quest) => Of(quest).HasFlag(Mark.New);
    public void Look(int quest) { if (Fresh(quest)) _marks[quest] = Of(quest) & ~Mark.New; }

    /// <summary>Aprendo il menu, NEW se ne va da quelli che hanno già le condizioni a posto, conclusi compresi (0x0026A184).</summary>
    public void Glance() { foreach (int q in _marks.Keys.Where(q => Is(q, 2)).ToArray()) Look(q); }

    /// <summary>L'elenco del menu (0x00189B24): quelli che si conoscono; i principali nell'ordine scritto nella loro riga (0x001E15EC), gli altri per numero.</summary>
    public Quest[] Listed(IEnumerable<Quest> quests, bool main) =>
        quests.Where(q => q.Main == main && Is(q.Number, 0)).OrderBy(q => main ? q.Order : 0).ThenBy(q => q.Number).ToArray();

    /// <summary>L'incarico comincia (0x0028F15C). Dei secondari che non sono consegne se ne tiene uno solo: se ce n'è già uno preso, non succede niente.</summary>
    public bool Begin(Quest quest)
    {
        bool taken = !quest.Main && quest.Kind != QuestKind.Delivery;
        if (taken && Active != 0) return false;
        Begin(quest.Number);
        if (!taken) return true;
        Active = quest.Number;
        Forget(quest.Number);
        Wipe();
        return true;
    }

    /// <summary>Chi si sta portando, e quanti PV gli restano: finito o lasciato l'incarico se ne va.</summary>
    public (int Demon, int Hp)? Escorted
    {
        get => _escorted;
        set { if ((_escorted, _escorted = value).Item1?.Demon != value?.Demon) Accompany(value?.Demon ?? 0); }
    }
    private (int Demon, int Hp)? _escorted;
    /// <summary>Chi si accompagna è cambiato: 0 se adesso non c'è nessuno.</summary>
    public Action<int> Accompany { get; init; } = _ => { };

    /// <summary>Lasciare l'incarico preso (0x00290410): torna com'era prima di prenderlo, e le prede battute si dimenticano.</summary>
    public void Abandon()
    {
        if (Active == 0) return;
        _marks[Active] = Of(Active) & ~(Mark.Begun | Mark.Met);
        Forget(Active);
        (Active, Escorted) = (0, null); // 0x00290374
        Wipe();
    }

    /// <summary>L'incarico sfuma e sparisce dall'elenco (069, 0x00348C74): chi segue una strada perde quelli dell'altra. Quelli già a posto restano.</summary>
    /// <returns>Se c'era.</returns>
    public bool Discard(int quest)
    {
        if (!Is(quest, 0) || Of(quest).HasFlag(Mark.Met)) return false;
        if (Active == quest) Abandon();
        _marks[quest] = Of(quest) & ~(Mark.Known | Mark.Begun | Mark.New | Mark.Minded);
        _steps.Remove(quest); // 0x00348D3C
        return true;
    }

    /// <summary>Se lasciandolo parte il suo script (018, 0x003492D8): due incarichi, 210 e 211, lo fanno solo da un certo punto in poi.</summary>
    public void Minds(int quest, bool on) => _marks[quest] = on ? Of(quest) | Mark.Minded : Of(quest) & ~Mark.Minded;

    /// <summary>Lo script di chi lascia questo incarico adesso; niente se non parte (0x002904EC).</summary>
    public string? Quitting(Quest q) => !q.Waits || Of(q.Number).HasFlag(Mark.Minded) ? q.Quits : null;

    private void Forget(int quest) { foreach (var key in _beaten.Keys.Where(k => k.Quest == quest).ToArray()) _beaten.Remove(key); }

    public void Begin(int quest) => _marks[quest] = (Of(quest) | Mark.Known | Mark.Begun) & ~Mark.Met;

    /// <summary>Un incarico concluso (0x00348AE4). Una consegna che si può rifare ricomincia subito.</summary>
    public void End(Quest quest)
    {
        if (!Is(quest.Number, 1)) return;
        End(quest.Number);
        if (Active == quest.Number) { (Active, Escorted) = (0, null); Wipe(); }
        else if (!quest.Main && quest.Kind == QuestKind.Delivery && quest.Repeats) Begin(quest);
    }

    /// <summary>Non è più in corso, ed è fatto e concluso.</summary>
    public void End(int quest)
    {
        if (Of(quest).HasFlag(Mark.Begun)) _marks[quest] = Of(quest) & ~Mark.Begun | Mark.Met | Mark.Done | Mark.Ended;
    }

    /// <summary>Ciò che risponde 064 (0x0029923C): 0 se si conosce, 1 se è in corso, 2 se le condizioni ci sono, 3 se è fatto, 4 se è concluso.</summary>
    public bool Is(int quest, int what) => what is >= 0 and < 5 && Of(quest).HasFlag((Mark)(1 << what));

    private readonly Dictionary<(int Quest, int Foe), int> _beaten = new();

    /// <summary>L'incarico secondario preso, uno solo; ne parla lo script con 060 (0x00290694). 0 se nessuno.</summary>
    public int Active { get; set; }

    /// <summary>Le partite salvate prima del 30/12/2026 avevano in corso tutte le cacce insieme: si tiene la prima.</summary>
    public void Settle(IEnumerable<Quest> quests)
    {
        foreach (var q in quests.Where(q => !q.Main && q.Kind != QuestKind.Delivery && Is(q.Number, 1)).OrderBy(q => q.Number))
            if (Active == 0) Active = q.Number;
            else if (Active != q.Number) _marks[q.Number] = Of(q.Number) & ~Mark.Begun;
    }

    /// <summary>Un demone battuto conta per ogni caccia in corso che lo chiede.</summary>
    public void Slay(int foe, IEnumerable<Quest> quests)
    {
        foreach (var q in quests)
        {
            if (q.Kind != QuestKind.Hunt || !Is(q.Number, 1) || Array.FindIndex(q.Needs, n => n.What == QuestNeed.Foe && n.Number == foe) is not (>= 0 and var need)) continue;
            int now = _beaten[(q.Number, foe)] = Beaten(q.Number, foe) + 1;
            if (now > q.Needs[need].Many) continue;
            if (now == q.Needs[need].Many) _foeDone = foe; else _foePart = foe;
            _told.Add(q.Number);
        }
    }

    /// <summary>Tutti gli incarichi che ci sono, per sapere se qualcuno vuole la cosa appena avuta.</summary>
    public Func<IEnumerable<Quest>> Book { get; set; } = () => Array.Empty<Quest>();
    private readonly HashSet<int> _told = new();
    private int _foeDone, _foePart, _itemDone, _itemPart;

    /// <summary>Si è avuta una cosa: se manca a una consegna, tornando sulla mappa Burroughs lo dice (0x003490E0).</summary>
    /// <param name="had">Quante ce n'erano prima.</param>
    public void Found(int item, int had, int many)
    {
        foreach (var q in Book())
        {
            if (q.Kind != QuestKind.Delivery || !Is(q.Number, 1)) continue;
            foreach (var n in q.Needs)
            {
                if (n.What != QuestNeed.Item || n.Number != item || had >= n.Many) continue;
                _told.Add(q.Number);
                if (had + many >= n.Many) _itemDone = item; else _itemPart = item;
            }
        }
    }

    /// <summary>
    /// Che cosa c'è da dire appena si torna sulla mappa (0x001A8FFC); poi si dimentica. Guarda gli incarichi in fila e dice l'ultimo. Una caccia finita zittisce anche chi veniva prima (0x002E8668): parla il suo script,
    /// e delle consegne che vengono dopo si tace.
    /// </summary>
    public Tally? Count(Func<int, int> owned, Func<int, bool> flag, Func<int, bool>? follows = null)
    {
        Tally? says = null;
        bool caught = false;
        if (_told.Count == 0) return null;
        foreach (var q in Book().Where(q => _told.Contains(q.Number) && Is(q.Number, 1)).OrderBy(q => q.Number))
        {
            bool hunt = q.Kind == QuestKind.Hunt;
            if (!hunt && (caught || !Open(q, flag))) continue;
            var (done, part) = hunt ? (_foeDone, _foePart) : (_itemDone, _itemPart);
            var left = q.Needs.Select((n, i) => (n.Number, Left: Math.Max(0, n.Many - q.Has(i, owned, Foes(q, follows))))).ToArray();
            var missing = left.Where(n => n.Left > 0).ToArray();
            if (!left.Any(n => n.Number == (n.Left > 0 ? part : done))) continue;
            if (missing.Length == 0) { if (hunt) (caught, says) = (true, null); else says = new(q.Needs.Length > 1 ? TallyKind.AllItems : TallyKind.Obtained, done, 0); continue; }
            if (done != 0 && missing.Length > 1) { says = new(hunt ? TallyKind.DemonTypes : TallyKind.ItemTypes, done, missing.Length); continue; }
            var about = done != 0 && q.Needs.Length > 1 ? missing[0] : missing.First(n => n.Number == part);
            says = new(hunt ? TallyKind.Demon : TallyKind.Item, about.Number, about.Left);
        }
        _told.Clear();
        (_foeDone, _foePart, _itemDone, _itemPart) = (0, 0, 0, 0);
        return says;
    }

    public int Beaten(int quest, int foe) => _beaten.GetValueOrDefault((quest, foe));

    /// <summary>Una caccia appena finita: la chiude lo script della mappa (scr_sbq_hunt_clear), non chi l'ha data.</summary>
    public Quest? Hunted(IEnumerable<Quest> quests) => quests.FirstOrDefault(Caught);

    /// <summary>Se la preda è già caduta: sulla mappa non c'è più, anche se lo script non ha ancora chiuso la caccia.</summary>
    public bool Caught(Quest q) => q.Kind == QuestKind.Hunt && q.Needs.Length > 0 && Is(q.Number, 1) && q.Met(_ => 0, foe => Beaten(q.Number, foe));

    /// <summary>Di un demone chiesto, quanti ne contano: in una caccia quelli battuti, altrimenti se è con noi (0x002990DC).</summary>
    public Func<int, int> Foes(Quest q, Func<int, bool>? follows) => foe => q.Kind == QuestKind.Hunt ? Beaten(q.Number, foe) : follows?.Invoke(foe) == true ? 1 : 0;

    /// <summary>
    /// Se le condizioni ci sono tutte (0x00251100): lo chiedono 064 con la domanda 5 e 063 prima di chiudere. Chi si accompagna deve essere vivo; in una scorta deve anche
    /// esserci, e basta quello. Di una sfida conta solo com'è finita la battaglia.
    /// </summary>
    public bool Fulfills(Quest q, Func<int, int> owned, Func<int, bool>? follows) => q.Kind is QuestKind.Transport or QuestKind.Escort
        ? Escorted is { Hp: > 0 } : q.Kind == QuestKind.Challenge ? Passed : Escorted is not { Hp: <= 0 } && q.Met(owned, Foes(q, follows));

    /// <summary>L'ultima sfida è stata vinta: persa o abbandonata non vale (esito 4, 0x0025116C).</summary>
    public bool Passed { get; set; }
    /// <summary>A che punto del gioco, in secondi, si è guardato l'ultima volta se c'erano sfide nuove, e ogni quanto si guarda (0x003492A4).</summary>
    private int _tested;
    private const int TestedEvery = 900;

    /// <summary>
    /// Le sfide non le offre nessuno: al banco arrivano da sole tutte quelle che la storia permette, un controllo ogni quarto d'ora di gioco (0x003491C8).
    /// </summary>
    /// <returns>Se ne è arrivata qualcuna.</returns>
    public bool Challenged(IEnumerable<Quest> quests, Func<int, bool> flag, int seconds)
    {
        if (seconds - _tested < TestedEvery) return false;
        _tested = seconds;
        var found = quests.Where(q => q.Kind == QuestKind.Challenge && !q.Main && !Is(q.Number, 0) && Due(q, flag)).ToArray();
        foreach (var q in found) Give(q);
        return found.Length > 0;
    }

    /// <summary>La sfida presa, se ce n'è una: da adesso non si fa altro (0x003837CC, 0x001D8E5C).</summary>
    public Quest? Tried(IReadOnlyDictionary<int, Quest> quests) => quests.GetValueOrDefault(Active) is { Kind: QuestKind.Challenge, Trial: > 0 } q ? q : null;

    /// <summary>Se può comparire sulla lavagna: non lo si conosce ancora, e la storia è al punto giusto (0x00240B9C).</summary>
    public bool Offers(Quest q, int hall, Func<int, bool> flag) =>
        q.Hall == hall && !Is(q.Number, 0) && Due(q, flag);

    private bool Due(Quest q, Func<int, bool> flag) => (q.After == 0 || flag(q.After)) && (q.Unless == 0 || !flag(q.Unless)) && q.Follows.All(f => Is(f, 3))
        && q.Terms.Leans(Leaning()) && !q.Terms.Rivals.Any(r => Is(r, 3)) && q.Terms.Offered(flag);

    /// <summary>Se una consegna si accetta ancora (0x0028F460).</summary>
    public bool Open(Quest q, Func<int, bool> flag) => Due(q, flag) && q.Terms.Open(q.Number, flag);

    private const int Barred = 0x560;
    /// <summary>Se si può prendere (0x0028F5A8). Quello già preso si può "prendere" anche lui: è chi chiede a guardare.</summary>
    /// <param name="deep">In un Dominio: là quelli arrivati coi contenuti scaricati non si prendono (0x0028F660, 0x00333CE0).</param>
    public bool Takes(Quest q, Func<int, bool> flag, bool deep = false) => !Kept(q, deep) && Open(q, flag) && (q.Repeats || !Is(q.Number, 3)) && !flag(Barred);

    private static bool Kept(Quest q, bool deep) => deep && q.Kind == QuestKind.Added && q.Number >= 350;

    /// <summary>Lo stato scritto accanto a un incarico, e il colore della sua riga (0x001AF748).</summary>
    public (QuestBadge Badge, QuestInk Ink) BadgeOf(Quest q, Func<int, bool> flag, Func<int, int> owned, Func<int, bool>? follows = null, bool deep = false)
    {
        bool done = Is(q.Number, 3);
        if (q.Main) return Is(q.Number, 1) ? Active != 0 ? (QuestBadge.Hold, QuestInk.Faded) : (QuestBadge.Active, QuestInk.Lively)
            : done ? (QuestBadge.Done, QuestInk.Faded) : (QuestBadge.None, QuestInk.Plain);
        if (q.Kind == QuestKind.Delivery)
        {
            if (!Open(q, flag)) return (!q.Repeats && done ? QuestBadge.Done : QuestBadge.Undeliverable, QuestInk.Plain);
            bool ready = (!done || q.Repeats) && Enumerable.Range(0, q.Needs.Length).All(i => q.Has(i, owned, Foes(q, follows)) >= q.Needs[i].Many);
            return ready ? (QuestBadge.Delivery, QuestInk.Plain) : done ? (QuestBadge.Done, q.Repeats ? QuestInk.Plain : QuestInk.Faded) : (QuestBadge.None, QuestInk.Plain);
        }
        if (!Takes(q, flag, deep)) return (done && !Kept(q, deep) ? QuestBadge.Done : QuestBadge.Closed, QuestInk.Faded);
        return Active == q.Number ? (QuestBadge.Taken, QuestInk.Lively) : (done ? QuestBadge.Done : QuestBadge.None, QuestInk.Plain);
    }

    /// <summary>La riga di event/quest/QuestUITable.tbb da scrivere sotto (0x002906A8).</summary>
    public int HelpOf(Quest q, Func<int, bool> flag, bool deep = false)
    {
        const int Going = 0, Free = 1, FreeAgain = 2, Completed = 3, DeliveredAgain = 4, NotNow = 5, Held = 6;
        bool done = Is(q.Number, 3);
        if (q.Main) return Is(q.Number, 1) ? Active != 0 ? Held : Going : Completed;
        if (q.Kind == QuestKind.Delivery) return !done ? Going : q.Repeats ? DeliveredAgain : Completed;
        return !Takes(q, flag, deep) ? done ? Completed : NotNow : Active == q.Number ? Going : done ? FreeAgain : Free;
    }

    /// <summary>Che cosa risponde A su un incarico secondario (0x001AFEE0): la domanda da fare, dopo quella sul livello quando serve.</summary>
    public (bool Warns, QuestTalk Talk) Talks(Quest q, Func<int, bool> flag, int level, bool deep = false)
    {
        bool done = Is(q.Number, 3);
        if (Active == q.Number) return (false, QuestTalk.Abandon);
        if (q.Kind == QuestKind.Delivery) return (false, done && !q.Repeats ? QuestTalk.Completed : QuestTalk.Delivered);
        if (!Takes(q, flag, deep)) return (false, done && !Kept(q, deep) ? QuestTalk.Completed : QuestTalk.Refused);
        return (q.Fit > level, Active != 0 ? QuestTalk.Replace : QuestTalk.Accept);
    }

    /// <summary>I criteri di X sui secondari (0x001AFE68), e l'elenco che si ricorda la scelta.</summary>
    public static readonly SortKey[] Sorts = { SortKey.Time, SortKey.Sort, SortKey.Difficulty, SortKey.Incomplete, SortKey.Repeatable };
    public const int SortSlot = 14;

    /// <summary>In ordine (0x0032ACB8): a parità decide il posto scritto nella riga, e per la difficoltà prima il tipo. All'indietro si gira tutto.</summary>
    public Quest[] Sorted(IEnumerable<Quest> quests, SortKey by, bool rising)
    {
        var all = quests.OrderBy(q => by switch
        {
            SortKey.Sort => RankOf(q), SortKey.Difficulty => q.Halves, SortKey.Repeatable => q.Repeats ? 0 : 1,
            SortKey.Incomplete => Is(q.Number, 3) ? 2 : (int)q.Kind == Called ? 1 : 0, _ => 0,
        }).ThenBy(q => by == SortKey.Difficulty ? RankOf(q) : 0).ThenBy(q => q.Order).ToArray();
        return rising ? all : all.Reverse().ToArray();
    }

    /// <summary>
    /// Le linguette della scheda (0x0029025C): "Info" sempre; "Brief" se la riga la vuole; "Note" se l'incarico è andato avanti almeno una volta (0x00241D70).
    /// Le ultime due, per i secondari, solo se è in corso (0x00299064), o se è una consegna dal 350 in su (0x00299084): finito, resta "Info".
    /// </summary>
    public QuestLeaf[] Leaves(Quest q)
    {
        bool more = q.Main || Is(q.Number, 1) || q.Kind == QuestKind.Delivery && q.Number >= LateDeliveries;
        return new[] { (QuestLeaf.Info, true), (QuestLeaf.Brief, more && q.Counts), (QuestLeaf.Note, more && StepOf(q.Number) > 1) }.Where(l => l.Item2).Select(l => l.Item1).ToArray();
    }

    private const int Called = 6, LateDeliveries = 350;
    /// <summary>L'ordine dei tipi (0x001F6204): prima le cacce, poi il 6, poi le consegne.</summary>
    private static int RankOf(Quest q) => (int)q.Kind is >= 0 and < 10 and var kind ? new[] { 2, 0, 5, 6, 3, 4, 1, 7, 8, 9 }[kind] : 0;

    /// <summary>Da scrivere in un salvataggio, e da rimettere a posto.</summary>
    public QuestRecord Record() => new(_marks.Select(m => new[] { m.Key, (int)m.Value }).ToArray(), _beaten.Select(b => new[] { b.Key.Quest, b.Key.Foe, b.Value }).ToArray(), Active,
        _steps.Select(s => new[] { s.Key, s.Value }).ToArray(), Escorted is { } e ? new[] { e.Demon, e.Hp } : null, _tested);

    public void Restore(QuestRecord? from)
    {
        _marks.Clear();
        _beaten.Clear();
        _steps.Clear();
        foreach (var s in from?.Steps ?? Array.Empty<int[]>()) _steps[s[0]] = s[1];
        Active = from?.Active ?? 0;
        (_tested, Passed) = (from?.Tested ?? 0, false);
        Escorted = from?.Escorted is [var demon, var hp] ? (demon, hp) : null;
        foreach (var m in from?.Marks ?? Array.Empty<int[]>()) _marks[m[0]] = (Mark)m[1];
        foreach (var b in from?.Beaten ?? Array.Empty<int[]>()) _beaten[(b[0], b[1])] = b[2];
    }

    private Mark Of(int quest) => _marks.GetValueOrDefault(quest);
}

/// <summary>
/// La scheda di un incarico: quando arriva (065), e ogni volta che va avanti (06A e 276), già aperta sulla nota nuova di Burroughs (0x00215BD8). Entra da destra come i mezzi busti, aspetta il
/// tasto ed esce a sinistra; intanto L e R voltano le linguette (stato 0x1D di 0x001955BC, 0x00196B08).
/// </summary>
public sealed class QuestSheet
{
    private const int Exits = 6;
    private int? _left;
    public Quest Quest { get; }
    public DialoguePage About { get; }
    public string Task { get; }
    /// <summary>Il premio scritto sulla scheda: chi l'ha già fatto vede il secondo (0x0019811C).</summary>
    public QuestPay Pay { get; }
    /// <summary>Quanto è spostata, in pixel.</summary>
    public float Slide { get; private set; } = 400;
    public bool Over => _left > Exits;

    private readonly Func<QuestLeaf, DialoguePage?> _text;
    /// <summary>Le linguette che ha, e quale è aperta.</summary>
    public QuestLeaf[] Leaves { get; }
    public int Tab { get; private set; }
    /// <summary>Da che parte si sta voltando, 0 se è ferma.</summary>
    public int Side { get; private set; }
    private int _turned;
    /// <summary>Di quanto è spostato il foglio mentre si volta: esce a sinistra in cinque passi, quello nuovo entra come le finestre, come nel menu.</summary>
    public int Fold => Side == 0 ? 0 : _turned < Goes ? -80 * _turned : StageChoice.Comes[Math.Min(_turned - Goes, StageChoice.Opens)];
    public const int Goes = 5;
    /// <summary>Ciò che c'è scritto nella linguetta aperta.</summary>
    public DialoguePage Page => (Leaves[Tab] == QuestLeaf.Info ? About : _text(Leaves[Tab])) ?? new DialoguePage("", "", 0);

    /// <param name="open">Quale linguetta si apre per prima; se non c'è, la prima.</param>
    internal QuestSheet(Quest quest, DialoguePage about, string task, QuestPay pay, QuestLeaf[]? leaves = null, QuestLeaf open = QuestLeaf.Info, Func<QuestLeaf, DialoguePage?>? text = null)
    {
        (Quest, About, Task, Pay, Leaves, _text) = (quest, about, task, pay, leaves is { Length: > 0 } ? leaves : new[] { QuestLeaf.Info }, text ?? (_ => null));
        Tab = Math.Max(0, Array.IndexOf(Leaves, open));
    }

    internal void Press() { if (Slide == 0 && Side == 0) _left ??= 0; }

    /// <returns>Falso se non c'è niente da voltare, o non è il momento.</returns>
    internal bool Turn(int by)
    {
        if (Slide != 0 || _left != null || Side != 0 || Leaves.Length < 2) return false;
        (Side, _turned) = (Math.Sign(by), 0);
        return true;
    }

    internal void Tick()
    {
        if (Side != 0)
        {
            if (++_turned == Goes) Tab = (Tab + Side + Leaves.Length) % Leaves.Length;
            if (_turned >= Goes + StageChoice.Opens) Side = 0;
        }
        if (_left is { } left) { _left = ++left; Slide = -420 * (left / (float)Exits) * (left / (float)Exits); return; }
        if ((Slide *= 0.7f) < 1) Slide = 0;
    }
}

/// <summary>
/// Un incarico concluso (063, 0x00213B24): la fascia col nome e COMPLETE, che aspetta A. Poi viene il conto. La crea 0x0026A02C, la muovono gli stati 0x11, 0x12 e 0x13 di
/// 0x001955BC, la disegna 0x00186948; i moti sono la tabella a 0x00402E54.
/// </summary>
public sealed class QuestEnd
{
    /// <summary>La musica della vittoria e il suono della scritta (0x002CDE7C).</summary>
    internal const int Fanfare = 0x3C, Cheers = 0x25D, CheersAt = 1;
    /// <summary>Quanto è alta la fascia (ritaglio 78), e fra dove e dove rimbalzano le righe (segnaposto 86).</summary>
    public const int Tall = 54, Top = 30, Bottom = 210, Lines = 7;
    /// <summary>Il passo da cui si apre, quanti ne prende, e quanti la scritta (0,8 e poi 1) e il lampo che la segue.</summary>
    public const int Starts = 1, Opens = 6, Writes = 12, Flashes = 21;
    /// <summary>Da qui, passato il lampo, A la manda via (stato 0x12); prima non conta. E in quanti passi se ne va (0x13).</summary>
    public const int Listens = Starts + Opens + Writes + Flashes + 1, Shuts = 6;

    public Quest Quest { get; }
    /// <summary>I passi da quando è cominciato.</summary>
    public int Age { get; private set; }
    private int _left;
    private readonly Random _dice;
    private readonly (int At, int Way, int Pace)[] _lines = new (int, int, int)[Lines];

    internal QuestEnd(Quest quest) => (Quest, _dice) = (quest, new Random(quest.Number));

    private int Count => Age - Starts;
    private int Word => Count - Opens;
    private int Flash => Word - Writes;
    /// <summary>I passi da quando se ne va: 0 finché sta.</summary>
    private int Leaves => _left > 0 ? Age - _left : 0;

    public bool Shown => Count > 0 && !Gone;
    /// <summary>Quanto è alta la fascia, e di quanto sono spostati il suo bordo di sopra e quello di sotto. Chiudendosi quello di sotto riparte da fuori, 31 più giù: è così nel gioco.</summary>
    public (int High, int Upper, int Lower) Strip => Leaves > 0 ? (Tall - 10 * Leaves, 5 * Leaves, 31 - 5 * Leaves) : Count < Opens ? (10 * Count - 8, 31 - 5 * Count, 5 * Count - 31) : (Tall, 0, 0);
    /// <summary>Di quanto si accostano i due aloni.</summary>
    public int Halo => 5 * Leaves;
    /// <summary>Di quanto è a sinistra tutto quanto, andandosene.</summary>
    public int Slide => Leaves > 0 ? -80 * (Leaves - 1) : 0;
    /// <summary>Di quanto è fuori il nome, che entra come le finestre (0x002B9220).</summary>
    public int Name { get { int at = -320; for (int n = 0; n < Word; n++) at += Math.Max(0, 55 - 5 * n); return Math.Min(0, at); } }

    /// <summary>La scritta e gli aloni ci sono.</summary>
    public bool Written => Word > 0;
    /// <summary>Quanto si vedono la scritta e gli aloni, e quanto è grande la scritta: arriva tripla e si stringe fin sotto la sua misura.</summary>
    public float Light => Beats.Once(Word, (0, 1, 10));
    public float Size => Leaves > 0 ? 1 - 0.2f * (Leaves - 1) : Beats.Once(Word, (3, 0.8f, 5), (0.8f, 1, 5));
    /// <summary>Di quanto si staccano la scritta e la sua ombra, una volta ferme; niente quando si muove.</summary>
    public int? Depth => Leaves > 0 || Word < Writes ? null : Math.Min(2, Word - Writes + 1);
    /// <summary>Il lampo: quanto si vede e quanto è alto. Si somma a tutto.</summary>
    public (float Light, float Tall)? Glare => Flash is > 0 and <= Flashes ? (Beats.Once(Flash, (0, 1, 6), (1, 0, 14)), Beats.Once(Flash, (0, 2, 6), (2, 0, 14))) : null;

    /// <summary>Le righe che vanno su e giù mentre aspetta, e quanto si vedono.</summary>
    public IEnumerable<int> Rows => Age >= Listens ? _lines.Select(l => l.At) : Array.Empty<int>();
    public float RowLight => Math.Max(0, 1 - 0.25f * Leaves);

    internal void Press() { if (Age >= Listens && _left == 0) _left = Age; }
    /// <summary>La fascia è passata: tocca al conto.</summary>
    public bool Gone => _left > 0 && Leaves >= Shuts;
    internal int Sound => Age == CheersAt ? Cheers : 0;

    internal void Tick()
    {
        Age++;
        if (Leaves > 0) return;
        int Pace() => (20 + _dice.Next(20)) / 10;
        if (Age == Listens) for (int i = 0; i < Lines; i++) _lines[i] = (120, _dice.Next(2) == 0 ? -1 : 1, Pace());
        else if (Age > Listens)
            foreach (ref var line in _lines.AsSpan())
            {
                line.At += line.Way * line.Pace;
                if (line.Way < 0 ? line.At <= Top : line.At >= Bottom) line = (line.Way < 0 ? Top : Bottom, -line.Way, Pace());
            }
    }
}

/// <summary>Una cosa da consegnare: un oggetto, quanti e quanti se ne hanno; o un demone della squadra, che può essersi smarrito.</summary>
public readonly record struct Handed(string Name, int Many, int Number, int Held, bool Demon = false, bool Lost = false)
{
    public static implicit operator Handed((string Name, int Many, int Number, int Held) item) => new(item.Name, item.Many, item.Number, item.Held);
}

/// <summary>Una consegna in corso: le cose, e com'è finita.</summary>
public sealed class Handover
{
    public Handed[] Items { get; }
    /// <summary>Vero se è stato dato tutto, falso se ci si è ripensato, null finché se ne parla.</summary>
    public bool? Given { get; internal set; }
    internal int At { get; set; }
    internal int Turn { get; set; }

    public Handover(params Handed[] items) => Items = items;
}
