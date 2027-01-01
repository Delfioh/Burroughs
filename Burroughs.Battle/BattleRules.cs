using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>Com'è andata un'azione, con i numeri del gioco. Conta l'esito peggiore: più è alto, più costa.</summary>
public enum Outcome { Normal = 0, Weak = 2, Critical = 3, Nothing = 4, Missed = 5, Blocked = 6, Reflected = 7, Absorbed = 8, Passed = 11 }

/// <summary>Le icone Press Turn di chi sta agendo: quante in tutto e quante ancora intere. Le altre lampeggiano.</summary>
public readonly record struct TurnIcons(int Whole, int Total)
{
    /// <summary>Se rispetto a prima ce n'è una mezza in più: solo allora si sente il suono (0x00338294, 0x001E0CDC).</summary>
    public bool Halved(TurnIcons had) => Total - Whole > had.Total - had.Whole;

    /// <summary>
    /// Quanto costa un'azione (0x0026C120). Un'azione normale spende per prima un'icona che lampeggia; colpire un punto debole
    /// o fare un critico ne fa lampeggiare una intera invece di spenderla; mancare o farsi annullare ne costa due; farsi
    /// riflettere o assorbire le costa tutte.
    /// </summary>
    /// <param name="dearer">È passata la 126 (<see cref="Battlefield.Dearer"/>): mancare e farsi annullare ne costano tre.</param>
    public TurnIcons After(Outcome outcome, bool dearer = false)
    {
        bool blinking = Whole < Total;
        int lost = dearer ? 3 : 2;
        var (whole, total) = outcome switch
        {
            Outcome.Weak or Outcome.Critical => Whole > 0 ? (Whole - 1, Total) : (Whole, Total - 1),
            // chi passa usa prima quelle che lampeggiano, a differenza di chi colpisce un punto debole
            Outcome.Passed => blinking ? (Whole, Total - 1) : (Whole - 1, Total),
            Outcome.Missed or Outcome.Blocked => (blinking ? Math.Min(Whole, Total - lost) : Whole - lost, Total - lost),
            Outcome.Reflected or Outcome.Absorbed => (0, 0),
            _ => (blinking ? Whole : Whole - 1, Total - 1),
        };
        return new TurnIcons(Math.Max(0, whole), Math.Max(0, total));
    }

    /// <summary>Icone regalate: arrivano già accese a metà, e in tutto non passano le nove (0x0026C2F4, 0x0026C40C).</summary>
    public TurnIcons Plus(int more) => more <= 0 ? this : this with { Total = Math.Max(Total, Math.Min(Most, Total + more)) };
    public const int Most = 9;
}

/// <summary>Quello che un'abilità guarda oltre a chi la riceve: se da qui si può scappare, se in riserva c'è qualcuno da chiamare, quante icone restano.</summary>
/// <param name="Stock">Quanti demoni si hanno in tutto, caduti e riserva compresi.</param>
public readonly record struct Odds(bool CanFlee = true, bool Bench = true, int Icons = 0, int Stock = 3);

/// <summary>Un posto nella fila dei bersagli di un'azione (<see cref="BattleRules.Line"/>).</summary>
/// <param name="Spared">Rimanda o assorbe: su di lui l'effetto dell'azione non si apre, si apre la sfera.</param>
public readonly record struct Queued(Fighter On, bool Spared);

/// <summary>Un colpo, su uno.</summary>
/// <param name="On">Chi ne subisce gli effetti: se il colpo è riflesso, chi l'ha dato.</param>
/// <param name="Hp">Quanto cambiano i suoi PV: negativo se è un danno.</param>
public sealed record Hit(Fighter Target, Fighter On, Outcome Outcome, int Hp)
{
    /// <summary>Un demone della squadra che torna in riserva: lo toglie dal campo chi disegna.</summary>
    public bool Sent { get; init; }
    /// <summary>Quanto cambiano i suoi PM: negativo se glieli hanno tolti.</summary>
    public int Mp { get; init; }
    /// <summary>Chi colpisce ha perforato una difesa che c'era davvero (0x003BD4B4).</summary>
    public bool Pierced { get; init; }
    /// <summary>L'avviso del muro: respinto o rotto; 0 se non c'entra.</summary>
    public int Wall { get; init; }
    /// <summary>È ciò che torna a chi ha prosciugato, e si vede dopo i numeri del colpo (0x003CEBA8).</summary>
    public bool Back { get; init; }
    /// <summary>L'ha ucciso lo stato di morte, e non di un attacco di Luce o Buio: il gioco lo dice (0x003CE1B0). Se era già caduto per il danno, no.</summary>
    public bool Slain { get; init; }
    /// <summary>L'attacco gli avrebbe spostato le statistiche, ma erano già tutte in fondo (0x003CE9B0).</summary>
    public bool Full { get; init; }
}

/// <summary>Un contrattacco promesso: chi risponde, e con quale abilità.</summary>
public sealed record Reply(Fighter Who, Passive With);

public sealed record ActionResult(Outcome Outcome, IReadOnlyList<Hit> Hits, IReadOnlyList<Fighter> Smirks)
{
    /// <summary>Chi lo Smirk l'ha avuto come stato, dalla 139: lo dice già la frase dell'abilità, e l'avviso di sempre tace (0x003CB91C guarda +0x1C8).</summary>
    public IReadOnlyList<Fighter> Granted { get; init; } = Array.Empty<Fighter>();

    /// <summary>I PV che paga chi usa l'abilità (Blood Ritual, Recarmdra): non sono un colpo, e nessun numero li dice (misurato in Pocky).</summary>
    public Hit? Paid { get; init; }

    /// <summary>I contrattacchi, nell'ordine in cui arrivano: dopo le icone, il contagio e il veleno, prima del prossimo turno.</summary>
    public IReadOnlyList<Reply> Replies { get; init; } = Array.Empty<Reply>();
}

/// <summary>
/// Le regole di un'azione: colpire, quanto male, punti deboli, critici, Smirk. Lette nel codice della versione USA 1.0; accanto
/// a ognuna c'è l'indirizzo. Il giro dei turni sta in <see cref="Rounds"/>.
/// </summary>
public sealed partial class BattleRules
{
    private const int Strength = 0, Dexterity = 1, Magic = 2, Speed = 3, Luck = 4;

    private readonly GameRandom _random;
    /// <summary>Mentre si prova un'azione sulle copie (<see cref="Line"/>), di chi è ognuna.</summary>
    private Dictionary<Fighter, Fighter>? _real;
    private readonly BattleNumbers _numbers;
    private readonly Difficulty _level;
    /// <summary>0 Prentice, 1 Fellow, 2 Master (0x0018B660). La 1 e la 2 hanno regole loro per cominciare e per fuggire.</summary>
    private readonly int _difficulty;

    public BattleRules(GameRandom random, BattleNumbers numbers, int difficulty = 0)
    {
        (_random, _numbers, _difficulty) = (random, numbers, difficulty);
        _level = numbers.Difficulties[Math.Clamp(difficulty, 0, numbers.Difficulties.Length - 1)];
    }

    /// <summary>Le icone di una squadra a inizio turno (0x001FC644): una a testa, e i nemici quante ne dice la loro scheda.</summary>
    public static TurnIcons IconsOf(IEnumerable<Fighter> side)
    {
        int all = Math.Min(9, side.Where(f => f.Standing).Sum(f => f.Icons));
        return new TurnIcons(all, all);
    }

    /// <summary>
    /// Quanto è probabile che cominci la squadra (0x00338F30): 45, più un quinto della differenza fra la somma più alta di Agilità e
    /// Fortuna di qua e quella di là. A difficoltà 0 sta fra 30 e 70, a 1 è sempre 80. Misurata al punto esatto in sei condizioni.
    /// </summary>
    public int OpeningChance(Battlefield field)
    {
        int Best(bool enemies) => field.Team(enemies).Select(f => f.Stats[Speed] + f.Stats[Luck]).DefaultIfEmpty(0).Max();
        int chance = (int)(((int)((Best(false) - Best(true)) * 0.2f) + 45) * _level.Opening);
        return _difficulty switch { 0 => Math.Clamp(chance, 30, 70), 1 => 80, _ => chance };
    }

    /// <summary>
    /// Si decide chi comincia (0x00338F30), e gli script dei nemici lo sapranno. Se è già deciso non si tira nessun numero. I Fiend
    /// non si fanno sorprendere dalla spada: con uno di loro nel gruppo si tira come al solito.
    /// </summary>
    /// <param name="wave">È l'ondata dopo un'altra: se l'incontro non lo dice, cominciano loro tre volte su dieci, e né le statistiche né la difficoltà contano (0x00338FA4).</param>
    public bool EnemiesBegin(Battlefield field, Opening first = Opening.Drawn, bool wave = false)
    {
        if (wave && first == Opening.Drawn) { field.Ambushed = false; return field.EnemiesFirst = _random.UpTo(99) >= 70; }
        if (first == Opening.Ambush && field.Team(true).Any(f => f.Race == Fiend)) first = Opening.Drawn;
        field.Ambushed = first == Opening.Ambush;
        return field.EnemiesFirst = first == Opening.Enemies || first == Opening.Drawn && _random.UpTo(100) > OpeningChance(field);
    }

    private const int Fiend = 39;

    /// <summary>
    /// Colpiti sulla mappa (0x001FCBD0): ogni nemico perde dal 5 al 15% dei suoi PV massimi, un tiro a testa. Verificata su 80 tiri
    /// con il generatore del gioco.
    /// </summary>
    public ActionResult Ambush(Battlefield field)
    {
        var hits = new List<Hit>();
        if (!field.Ambushed) return new ActionResult(Outcome.Normal, hits, Array.Empty<Fighter>());
        foreach (var f in field.Team(true).ToArray())
        {
            int lost = f.MaxHp * _random.Between(5, 15) / 100;
            f.Hp = Math.Max(0, f.Hp - lost);
            hits.Add(new Hit(f, f, Outcome.Normal, -lost));
        }
        return new ActionResult(Outcome.Normal, hits, Array.Empty<Fighter>());
    }

    /// <summary>
    /// Quanto è probabile fuggire (0x003BF40C), da 0 a 100: 50, più la differenza fra le Agilità medie, più metà di quella fra le
    /// Fortune medie, più 10 per ogni tentativo già fatto. Gli ospiti e chi è a terra non contano. A difficoltà 1 si fugge sempre, a 2 mai;
    /// negli incontri con la bandiera 24 dove si può scappare (260-269) sempre (0x003BF430).
    /// </summary>
    public int FleeChance(Battlefield field)
    {
        if (Rooted) return 100;
        Fighter[] ours = field.Team(false).ToArray(), theirs = field.Team(true).ToArray();
        if (_difficulty is 1 or 2) return _difficulty == 1 ? 100 : 0;
        int Mean(Fighter[] side, int stat) => side.Length == 0 ? 0 : side.Sum(f => f.Stats[stat]) / side.Length;
        int Gap(int stat) => Mean(ours, stat) - Mean(theirs, stat);
        return Math.Clamp(50 + Gap(Speed) + Gap(Luck) / 2 + 10 * field.Flights, 0, 100);
    }

    /// <summary>La squadra prova a fuggire (0x003CA6DC). Costa tutte le icone comunque vada: chi non ce la fa ha perso il turno.</summary>
    public bool Flee(Battlefield field)
    {
        bool away = _random.UpTo(99) < FleeChance(field);
        field.Flights = Math.Min(255, field.Flights + 1);
        return away;
    }

    /// <summary>Esegue l'azione e ne applica gli effetti.</summary>
    /// <param name="skill">null per l'attacco normale.</param>
    /// <param name="gun">L'attacco normale è quello della pistola.</param>
    /// <param name="field">Serve ai compagni di chi è colpito, per rispondere; senza, può rispondere solo lui.</param>
    public ActionResult Perform(Fighter who, Skill? skill, IReadOnlyList<Fighter> targets, Battlefield? field = null, bool gun = false)
    {
        var replies = new List<Reply>();
        var sword = who.Strike;
        if (gun && skill == null && who.Gun != null) who.Strike = who.Gun;
        ActionResult result;
        if (skill?.Dies == true) targets = targets.Where(t => t != who).ToArray(); // chi muore per gli altri non se ne giova (0x00218598)
        try { result = Act(who, skill, targets, null, target => Promise(target, field, replies)); }
        finally { who.Strike = sword; }
        // il gioco li mette in coda e la svuota dal fondo: chi si è prenotato per ultimo risponde per primo (misurato)
        replies.Reverse();
        foreach (var hurt in result.Hits.Where(h => h.Outcome == Outcome.Normal && h.Hp < 0 && h.On == h.Target).Select(h => h.On).Distinct()) hurt.Struck++;
        if (skill?.Gambles == true && field != null) field.Dearer = true;
        if (skill?.Peaks == true) Array.Fill(who.Boosts, 3); // comunque sia andata col bersaglio (0x003D5350, 3 da 0x0023DE58)
        // Il prezzo si paga alla fine, comunque sia andata: resta un punto, o niente (0x003D5410, 0x003D54AC).
        if (skill is { Exhausts: true } or { Dies: true } && who.Standing)
        {
            int left = skill.Dies ? 0 : 1, paid = who.Hp - left;
            who.Hp = left;
            if (paid > 0) result = result with { Paid = new Hit(who, who, Outcome.Normal, -paid) };
        }
        return result with { Replies = replies };
    }

    /// <summary>
    /// In che ordine un'azione prende i suoi bersagli (0x003CF724, 0x003D3F1C): effetto, suono, numero e PV di ognuno aspettano il suo posto nella fila. Una cura salta chi non ne
    /// ha bisogno, un potenziamento no nemmeno se è già al massimo (misurato in Pocky con Media e Tarukaja); quando i colpi cadono a caso ogni colpo fa un posto. L'esito è già deciso quando
    /// parte la scena: qui l'azione si prova sulle copie, coi dadi che poi serviranno davvero.
    /// </summary>
    public IReadOnlyList<Queued> Line(Fighter who, Item? item, Skill? skill, IReadOnlyList<Fighter> targets, Battlefield field, bool gun = false)
    {
        if (skill?.Dies == true) targets = targets.Where(t => t != who).ToArray();
        if (skill == null && item != null) return targets.Where(t => Helps(item, t)).Select(t => new Queued(t, false)).ToArray();
        if (skill?.Kind == 3) return targets.Where(t => Helps(skill, t)).Select(t => new Queued(t, false)).ToArray();
        if (!Scatters(who, skill, gun)) return targets.Select(t => new Queued(t, skill is not { Kind: > 2 } && Foresee(who, skill, gun, t).Fate is 3 or 4)).ToArray();
        uint dice = _random.State;
        var there = field.Shadow(out var of);
        try
        {
            _real = of.ToDictionary(p => p.Value, p => p.Key);
            var result = Perform(of[who], skill, targets.Select(t => of[t]).ToArray(), there, gun);
            return result.Hits.Where(h => !h.Back).Select(h => new Queued(_real[h.Target], h.Outcome is Outcome.Reflected or Outcome.Absorbed)).ToArray();
        }
        finally { (_random.State, _real) = (dice, null); }
    }

    /// <summary>Quanti posti e colpi ha davanti ogni colpo: il posto del bersaglio più quanti ne ha già presi (0x003CD9CC), o tutti in fila se cadono a caso. Chi sottrae PV o PM li riprende
    /// alla fine, e lì il conto non serve.</summary>
    public static int[] Places(IReadOnlyList<Queued> line, IReadOnlyList<Hit> hits, bool scatters)
    {
        var (places, taken) = (new int[hits.Count], new Dictionary<Fighter, int>());
        for (int i = 0, all = 0; i < places.Length; i++)
        {
            if (hits[i].Back) continue;
            int nth = taken[hits[i].Target] = taken.TryGetValue(hits[i].Target, out int before) ? before + 1 : 0;
            places[i] = scatters ? all++ : (line.TakeWhile(q => q.On != hits[i].Target).Count() is var at && at < line.Count ? at : 0) + nth;
        }
        return places;
    }

    /// <summary>I colpi cadono a caso fra i bersagli, ognuno per conto suo.</summary>
    public static bool Scatters(Fighter who, Skill? skill, bool gun) =>
        (skill?.Reach ?? (gun && who.Gun != null ? who.Gun : who.Strike).Reach) == Reach.RandomFoes && (skill?.Kind ?? 0) is 0 or 1 or 2;

    /// <summary>
    /// Usa un oggetto. O lancia un'abilità, con tutte le sue regole ma senza spendere PM, o cura per quanto c'è scritto: nessun dado,
    /// e né la Magia né le passive di chi lo usa contano (0x003BDCD8, 0x003BE55C, 0x003BCE98). Costa un'icona come un'azione normale.
    /// </summary>
    /// <param name="cast">L'abilità che lancia, se ne lancia una.</param>
    public ActionResult Use(Fighter who, Item item, Skill? cast, IReadOnlyList<Fighter> targets, Battlefield? field = null)
    {
        if (cast != null) return Perform(who, cast with { MpCost = 0 }, targets, field);
        var hits = targets.Select(t => Mend(t, Amount(t.MaxHp, item.Hp, item.HpPercent), Amount(t.MaxMp, item.Mp, item.MpPercent), item.Cures)).ToArray();
        who.Smirking = false;
        return new ActionResult(Outcome.Normal, hits, Array.Empty<Fighter>());
    }

    /// <summary>Un'abilità lanciata nel panico che così non fa niente (<see cref="Skill.Vain"/>): costa come sempre.</summary>
    public static ActionResult Waste(Fighter who, Skill skill, IReadOnlyList<Fighter> targets)
    {
        who.Mp = Math.Max(0, who.Mp - who.CostOf(skill));
        who.Smirking = false;
        return new ActionResult(Outcome.Nothing, targets.Select(t => new Hit(t, t, Outcome.Nothing, 0)).ToArray(), Array.Empty<Fighter>());
    }

    /// <summary>
    /// I quattro in campo hanno tutti lo Smirk (0x003CBDA4): ognuno riprende metà dei PV e dei PM massimi (0x003CA558), un punto solo con lo stato 3. Vale una
    /// volta sola finché restano in quattro; appena uno lo perde si può rifare.
    /// </summary>
    /// <param name="done">Se è già successo: chi chiama se lo tiene fino all'azione dopo.</param>
    /// <returns>Niente se non è il momento.</returns>
    public static IReadOnlyList<Hit> Compose(IReadOnlyList<Fighter?> party, ref bool done)
    {
        bool all = BattleNotices.AllOf(party), now = all && !done;
        done = all;
        return now ? party.Select(f =>
        {
            var (hp, mp) = (Math.Max(1, f!.MaxHp / 2), Math.Max(1, f.MaxMp / 2));
            if (f.Has((int)Ailment.Third)) (hp, mp) = (1, 1);
            return Mend(f, hp, mp, 0) with { Hp = hp, Mp = mp }; // il numero esce anche a chi è già pieno (0x0027E1A0)
        }).ToArray() : Array.Empty<Hit>();
    }

    internal static int Amount(int most, int plain, int percent) => plain != 0 ? plain : percent != 0 ? Math.Max(1, most * percent / 100) : 0;

    /// <summary>Se a qualcuno serve (0x0028D27C, 0x003400A4): il gioco non lo lascia usare se non cambia niente.</summary>
    public static bool Helps(Item item, Fighter target)
    {
        if (item.Revives) return target.Fallen;
        if (!target.Standing) return false;
        return item.Hp + item.HpPercent > 0 && target.Hp < target.MaxHp || item.Mp + item.MpPercent > 0 && target.Mp < target.MaxMp || (item.Cures & target.Ailments) != 0;
    }

    /// <summary>
    /// Quanti PV e PM tornerebbero a uno, per farlo vedere sulle barre prima di confermare (0x00259018 e 0x00232CFC, chiamate a vuoto): mai più di quelli che mancano. A un caduto solo ciò che
    /// rialza, e solo PV; a chi è in piedi niente da ciò che rialza. Un oggetto che lancia un'abilità non fa vedere niente (0x00232D0C).
    /// </summary>
    public static (int Hp, int Mp) Gain(Fighter who, Skill? skill, Item? item, Fighter target)
    {
        int cures = item?.Cures ?? skill?.Cures ?? 0;
        bool raises = (cures & Cure.Death) != 0 && (item != null || cures != Cure.Mask(17));
        if (item is { Skill: > 0 } || target.Astray || raises != target.Fallen) return (0, 0);
        int hp = item != null ? Amount(target.MaxHp, item.Hp, item.HpPercent) : skill != null ? Worth(who, skill, target) : 0;
        int mp = item != null && !raises ? Amount(target.MaxMp, item.Mp, item.MpPercent) : 0;
        if (target.Has((int)Ailment.Third)) (hp, mp) = (Math.Min(hp, 1), Math.Min(mp, 1));
        return (Math.Min(hp, target.MaxHp - target.Hp), Math.Min(mp, target.MaxMp - target.Mp));
    }

    /// <summary>
    /// PV, PM e stati che tornano a posto. Chi ha lo stato 3 recupera un punto solo per volta, qualunque sia la cura. Un caduto si
    /// rialza solo con ciò che toglie la morte.
    /// </summary>
    /// <remarks>Il numero è quanto vale la cura, non quanto mancava: Dia su chi ha perso 3 PV scrive 70. A chi non serve niente non ne esce nessuno; a chi serve anche solo una delle cose escono tutti:
    /// Soma scrive i PV pure a chi li ha pieni, e così una cura che toglie uno stato (0x0027E1A0, misurato in Pocky con Dia, Recarmdra, Healing Water, Chakra Drop e Soma).</remarks>
    internal static Hit Mend(Fighter target, int hp, int mp, int cures)
    {
        if (target.Astray || !target.Standing && (cures & Cure.Death) == 0) return new Hit(target, target, Outcome.Nothing, 0);
        if (target.Has((int)Ailment.Third)) (hp, mp) = (Math.Min(hp, 1), Math.Min(mp, 1));
        int healed = Math.Min(hp, target.MaxHp - target.Hp), restored = Math.Min(mp, target.MaxMp - target.Mp), gone = target.Ailments & cures;
        target.Hp += healed;
        target.Mp += restored;
        target.Ailments &= ~cures;
        return healed > 0 || restored > 0 || gone != 0 ? new Hit(target, target, Outcome.Normal, hp) { Mp = mp } : new Hit(target, target, Outcome.Nothing, 0);
    }

    /// <summary>
    /// Il contrattacco: un attacco normale che non costa icone, non ne provoca un altro, e se è riflesso o assorbito è solo
    /// annullato (0x003D3FC4). Chi nel frattempo dorme, è bloccato o nel panico non risponde (0x0027E108).
    /// </summary>
    /// <returns>null se non può più rispondere, o se non c'è più nessuno a cui farlo.</returns>
    public ActionResult? Answer(Reply reply, Fighter against) =>
        !reply.Who.Standing || !against.Standing || Helpless(reply.Who) ? null : Act(reply.Who, null, new[] { against }, reply.With, null);

    /// <summary>
    /// Chi risponde a un colpo fisico andato a segno (0x003CEDA8): prima chi l'ha preso (0x003BD34C), poi ognuno dei suoi
    /// compagni (0x003D0CF4). Un tiro per ogni abilità, finché una riesce.
    /// </summary>
    private void Promise(Fighter target, Battlefield? field, List<Reply> replies)
    {
        void Try(Fighter f, Func<Passive, int> chance)
        {
            if (Helpless(f)) return;
            foreach (var p in f.Passives)
                if (chance(p) is > 0 and var c && (_random.UpTo(99) < c || Rooted)) { replies.Add(new Reply(f, p)); return; }
        }
        Try(target, p => p.Counter);
        foreach (var f in field?.Side(target.Enemy).Where(f => f != target).ToArray() ?? Array.Empty<Fighter>()) Try(f, p => p.AllyCounter);
    }

    private static bool Helpless(Fighter f) => f.Has((int)Ailment.Panic) || f.Has((int)Ailment.Sleep) || f.Has((int)Ailment.Bind);

    /// <param name="reply">L'abilità del contrattacco, se lo è.</param>
    /// <param name="struck">Chiamato per ogni bersaglio che un colpo fisico ha raggiunto e che è ancora in piedi.</param>
    private ActionResult Act(Fighter who, Skill? skill, IReadOnlyList<Fighter> targets, Passive? reply, Action<Fighter>? struck)
    {
        // a un nemico i PM non mancano mai: se non bastano lancia lo stesso e resta a zero (misurato; 0x003D55E8)
        if (skill != null) who.Mp = Math.Max(0, who.Mp - who.CostOf(skill));
        var hits = new List<Hit>();
        List<Fighter> smirks = new(), granted = new();
        var blights = new List<(Fighter On, int Ailments)>();
        var moved = new List<Fighter>();
        bool wasSmirking = who.Smirking;
        int kind = skill?.Kind ?? 0;
        int least = skill?.MinHits ?? who.Strike.MinHits, most = skill?.MaxHits ?? who.Strike.MaxHits;
        // quanti colpi: un tiro solo per tutta l'azione, tutti i numeri ugualmente probabili (0x003CF884)
        int count = kind is 0 or 1 or 2 && least < most ? Rooted ? most : least + _random.UpTo(most - least) : Math.Max(1, least);
        // Anche un attacco può spostare le statistiche (0x003CE8BC): di chi lo prende, o di chi l'ha dato se torna indietro. Non se è schivato,
        // annullato o assorbito, e solo a colpi finiti: il danno di quest'azione non ne risente.
        void Strike(Fighter target, int blows)
        {
            // niente danno e niente tiro: un demone esce, con chiunque altro è andata a vuoto (0x003D4214)
            if (skill?.Banishes == true) { bool goes = !target.Hero && !target.Guest && !target.Enemy; hits.Add(new Hit(target, target, goes ? Outcome.Normal : Outcome.Missed, 0) { Sent = goes }); return; }
            int first = hits.Count;
            Strikes(who, skill, target, blows, hits, smirks, blights, reply, struck);
            if (skill?.Drains == true && Returned(who, skill, target, hits.Skip(first)) is { } back) hits.Add(back);
            if (skill?.Shifts != true || hits.Count == 0 || hits[^1] is not { Outcome: not (Outcome.Missed or Outcome.Blocked or Outcome.Absorbed) } last) return;
            moved.Add(last.On);
            if (Enumerable.Range(0, 3).All(i => skill.Boosts[i] == 0 || last.On.Boosts[i] == (skill.Boosts[i] > 0 ? 3 : -3))) hits[^1] = last with { Full = true };
        }
        if ((skill?.Reach ?? (reply == null ? who.Strike.Reach : Reach.OneFoe)) == Reach.RandomFoes && kind is 0 or 1 or 2)
        {
            // ogni colpo sceglie il suo bersaglio e fa storia a sé, precisione e critico compresi
            for (; count > 0 && who.Standing && targets.Where(t => t.Standing).ToArray() is { Length: > 0 } left; count--)
                Strike(left[_random.UpTo(left.Length - 1)], 1);
        }
        else foreach (var target in targets)
        {
            if (kind is 0 or 1 or 2 || skill?.Dooms > 0) Strike(target, count);
            else if (kind == 3) { hits.Add(Heal(who, skill!, target)); if (skill!.Shifts) moved.Add(target); }
            else if (skill?.Summons == true)
            {
                if (skill.Heal > 0 && target.Fallen) Mend(target, Worth(who, skill, target), 0, Cure.Death); // nessun numero (visto in Pocky)
                hits.Add(new Hit(target, target, Outcome.Normal, 0));
            }
            else
            {
                // gli stati si tirano per qualunque abilità (0x003CCD84): la 117 dà il panico a chi la usa, la 139 lo Smirk
                int given = Inflicts(who, skill, target), smirk = 1 << (int)Ailment.Smirk;
                if ((given & smirk) != 0) { smirks.Add(target); granted.Add(target); }
                if ((given & ~smirk) != 0) blights.Add((target, given & ~smirk));
                hits.Add(new Hit(target, target, Shift(skill!, target) || given != 0 ? Outcome.Normal : Outcome.Nothing, 0));
            }
        }
        // Gli stati arrivano ad azione finita: chi è addormentato dal primo colpo può ancora schivare il secondo (misurato). Chi ne
        // riceve uno perde lo Smirk (0x003BD0A8)
        foreach (var (on, given) in blights)
            if (on.Standing)
            {
                // Il vento smarrisce solo i demoni della squadra: ai nemici e a Flynn il gioco lo toglie subito (0x003BD164).
                int ailments = on.Enemy || on.Hero ? given & ~(1 << (int)Ailment.Lost) : given;
                if (ailments != 0) (on.Ailments, on.Smirking) = (on.Ailments | ailments, Rooted && on.Smirking);
            }
        foreach (var on in moved) if (on.Standing) Shift(skill!, on);
        // Lo Smirk vale per una sola azione, qualunque sia (0x003CADC8), ma quella stessa azione può darne uno nuovo.
        if (wasSmirking && !Rooted) who.Smirking = false;
        foreach (var f in smirks) if (f.Standing) f.Smirking = true;
        if (kind is 0) who.Charged = false;
        if (kind is 1) who.Concentrated = false;
        return new ActionResult(hits.Count == 0 ? Outcome.Normal : hits.Max(h => h.Outcome), hits, smirks.Where(f => f.Smirking).Distinct().ToArray()) { Granted = granted };
    }

    /// <summary>
    /// Una raffica su un bersaglio (0x003CCCD8). Tutti i tiri di dado sono nell'ordine del gioco, misurato confrontando il
    /// registro di Pocky: un solo tiro per colpire, gli stati alterati, uno solo per il critico, poi il danno di ogni colpo.
    /// </summary>
    private void Strikes(Fighter who, Skill? skill, Fighter target, int count, List<Hit> hits, List<Fighter> smirks, List<(Fighter, int)> blights, Passive? reply, Action<Fighter>? struck)
    {
        int element = skill?.Element ?? who.Strike.Element;
        bool only = skill?.Kind == 2; // dà solo stati alterati, senza danno e senza tiro per colpire
        var meets = Face(target, element, who, skill?.Kind ?? 0);
        // chi dà solo stati è annullato anche da chi è immune a uno qualunque di quelli (0x002283B4)
        int fate = meets.Fate != 0 ? meets.Fate : only && Immune(Curse.Of(who, skill), target) ? 1 : 0;
        if (reply != null && fate != 0) fate = 1;
        bool turned = fate != 0;
        if (!turned && !only && !Lands(who, skill, target)) { hits.Add(new Hit(target, target, Outcome.Missed, 0)); return; }
        int ailments = Inflicts(who, skill, target);
        // il critico si tira anche contro chi annulla, riflette o assorbe
        bool weak = meets.Weak || only && KindsOf(skill!.Ailment).Any(k => Meets(element, target, k).Weak);
        var quality = Quality(who, skill, target, element, weak);
        bool critical = quality == Outcome.Critical;
        // Il suo elemento lo rompe, ma non se il colpo è critico: il gioco esce prima di segnarlo (0x002291B0, 0x002291FC, 0x003CDE74)
        int wall = turned ? fate == 3 && Walled(target, element) ? BattleNotices.Repelled : 0 : target.Wall > 0 && element == target.Wall - 1 && !critical ? BattleNotices.Broken : 0;
        if (wall == BattleNotices.Broken) target.Wall = 0;
        float whole = (turned ? Whole(meets.Percent) : meets.Percent * 0.01f) * Pleroma(who, element);
        if (quality == Outcome.Weak) whole *= 1.25f;
        if (reply != null) whole *= reply.CounterPower * 0.01f;
        // annullato, riflesso o assorbito, della raffica conta un colpo solo
        if (turned) { TrySmirk(target, critical, smirks); count = 1; }
        if (fate == 1 && element is 6 or 7) target.Tetraja = false; // ha fatto il suo lavoro (0x003D469C)

        var on = target;
        var outcome = fate switch { 1 => Outcome.Blocked, 3 => Outcome.Reflected, 4 => Outcome.Absorbed, _ => quality };
        bool off = fate == 1;
        if (fate == 3)
        {
            // Il colpo torna indietro. Il gioco rifà la domanda "colpisce?" contro chi l'ha tirato, dado compreso, ma della
            // risposta si serve solo per Luce e Buio, che si spengono se anche lui annulla, riflette o assorbe (0x003CD00C).
            // Tutto il resto arriva sempre, e la resistenza di chi l'ha tirato non lo riduce. Il critico va perso.
            on = who;
            bool safe = Face(who, element, who, skill?.Kind ?? 0).Fate != 0;
            if (!safe && !only) Lands(who, skill, who);
            ailments = Inflicts(who, skill, who);
            off = safe && (element is 6 or 7) && skill != null;
            critical = false;
        }
        if (only) hits.Add(new Hit(target, on, outcome is Outcome.Normal or Outcome.Weak && ailments == 0 ? Outcome.Nothing : outcome, 0));
        else for (int i = 0; i < count && on.Standing; i++)
        {
            // solo il primo colpo di una raffica è critico (0x003CD320)
            float scale = !critical ? whole : i == 0 ? whole * 1.5f : whole * 1.5f * (2 / 3f); // poi torna indietro moltiplicando, e un filo si perde (0x00228B14)
            int damage = Damage(who, skill, on, scale), drained = DamageMp(who, skill, on, scale), way = off ? 0 : outcome == Outcome.Absorbed ? 1 : -1;
            int had = on.Mp;
            on.Mp = Math.Clamp(on.Mp + way * drained, 0, on.MaxMp);
            hits.Add(Apply(target, on, outcome, way * damage) with { Pierced = meets.Pierced && fate == 0, Wall = wall, Mp = outcome == Outcome.Absorbed ? on.Mp - had : way * drained });
        }
        if (on.Standing && !on.Spared && (ailments & Kills) != 0)
        {
            on.Hp = 0;
            on.Fall();
            if (Curse.Of(who, skill).Element is not (6 or 7)) hits[^1] = hits[^1] with { Slain = true };
        }
        if (on.Standing && ailments != 0) blights.Add((on, ailments));
        // anche un critico annullato o assorbito vale per lo Smirk di chi l'ha fatto (0x003CE6A4)
        if (quality != Outcome.Normal && fate != 3 && !(only && !turned && ailments == 0)) TrySmirk(who, quality == Outcome.Critical, smirks);
        // risponde anche chi è rimasto in piedi solo grazie a Endure (misurato)
        if (fate == 0 && (skill?.Kind ?? 0) == 0 && target.Standing) struck?.Invoke(target);
    }

    /// <summary>
    /// Quello che torna a chi prosciuga (0x003CDB9C, 0x003CEBA8): la percentuale di ogni danno, anche oltre i PV che il bersaglio aveva. Niente se il
    /// colpo è annullato, assorbito o riflesso. Chi ha lo stato 3 riprende un punto solo.
    /// </summary>
    private static Hit? Returned(Fighter who, Skill skill, Fighter target, IEnumerable<Hit> given)
    {
        var landed = given.Where(h => h.On == target && h.Outcome is not (Outcome.Blocked or Outcome.Absorbed or Outcome.Reflected)).ToArray();
        int hp = landed.Sum(h => Math.Max(0, -h.Hp) * skill.DrainHp / 100), mp = landed.Sum(h => Math.Max(0, -h.Mp) * skill.DrainMp / 100);
        if (!who.Standing || hp + mp == 0) return null;
        if (who.Has((int)Ailment.Third)) (hp, mp) = (Math.Min(hp, 1), Math.Min(mp, 1));
        (who.Hp, who.Mp) = (Math.Min(who.MaxHp, who.Hp + hp), Math.Min(who.MaxMp, who.Mp + mp));
        return new Hit(who, who, Outcome.Normal, hp) { Mp = mp, Back = true };
    }

    private const int Kills = 1 << 1;

    /// <summary>Lo stato alterato che un'azione può dare: dell'abilità, o dell'arma se è un attacco normale (0x002475E4).</summary>
    private readonly record struct Curse(int Ailment, int Chance, bool Sure, int Element)
    {
        public static Curse Of(Fighter who, Skill? skill) => skill == null
            ? new Curse(who.Strike.Ailment, who.Strike.AilmentChance, false, who.Strike.Element)
            : new Curse(skill.Ailment, skill.AilmentChance, skill.SureAilment, skill.Element);
    }

    internal static int[] KindsOf(int ailment) => ailment switch
    {
        0 => Array.Empty<int>(), 19 or 20 => new[] { 5, 6, 7, 8, 9 }, 22 => new[] { 5, 6, 7, 8, 9, 3 }, _ => new[] { ailment },
    };

    /// <summary>In quale casella delle resistenze guarda ogni stato (0x00246554).</summary>
    private static Guard Meets(int element, Fighter target, int kind)
    {
        int slot = kind == 1 ? element : kind == 3 ? 9 : kind is >= 5 and <= 10 ? kind + 6 : 0;
        var face = Face(target, slot, null, 2);
        return target.Passives.Any(p => (p.Protects & 1 << slot) != 0) ? face with { Fate = 1 } : face;
    }

    /// <summary>Come finirebbe un colpo, senza tirare dadi: se si ferma (0x002283B4) e se trova un punto debole, che chi ha lo Smirk non ha (0x00228CAC).</summary>
    internal static (bool Stopped, bool Weak) Foresees(Fighter who, Skill? skill, Strike strike, Fighter target)
    {
        int element = skill?.Element ?? strike.Element;
        var meets = Face(target, element, who, skill?.Kind ?? 0);
        var kinds = skill?.Kind == 2 ? KindsOf(skill.Ailment).Select(k => Meets(element, target, k)).Prepend(meets).ToArray() : new[] { meets };
        return (kinds.Any(m => m.Fate != 0), !target.Smirking && kinds.Any(m => m.Weak));
    }

    private static bool Immune(Curse curse, Fighter target) => KindsOf(curse.Ailment).Any(k => Meets(curse.Element, target, k).Fate != 0);

    /// <summary>Quello stato non gli fa niente (0x002462A0).</summary>
    public static bool Shrugs(Fighter target, int ailment) => KindsOf(ailment).Any(k => Meets(6, target, k).Fate != 0);

    /// <param name="Fate">1 annulla, 3 riflette, 4 assorbe, 0 il colpo passa.</param>
    /// <param name="Pierced">Chi attacca perfora, e senza avrebbe fatto meno. Chi assorbe con zero in tabella non conta (0x003BD470).</param>
    private readonly record struct Guard(int Fate, bool Weak, int Percent, bool Pierced = false);

    /// <summary>
    /// Come si prende un elemento, tabella e abilità passive insieme (0x002462A0, 0x002283B4). Assorbire viene prima di
    /// riflettere, riflettere prima di annullare. Chi resiste, comunque lo faccia, dimezza una volta la percentuale della
    /// tabella, in interi: 50 diventa 25, 25 diventa 12. Chi perfora un elemento si ferma solo davanti a chi riflette.
    /// Tetrakarn riflette i colpi fisici e Makarakarn le magie, qualunque sia l'elemento, tranne quelle senza (17); Makarakarn riflette
    /// sempre Luce e Buio, e Tetraja li annulla.
    /// </summary>
    private static Guard Face(Fighter target, int element, Fighter? from, int kind)
    {
        var table = target.Against(element);
        bool Is(int kind, int effect) => table.Kind == kind || target.Passives.Any(p => p.Element == element && p.Effect == effect);
        bool pierces = from != null && from.Passives.Any(p => p.Pierces == element);
        bool soul = element is 6 or 7;
        bool mirror = element != 17 && (kind == 0 && target.Tetrakarn || kind == 1 && target.Makarakarn) || soul && target.Makarakarn || Walled(target, element);
        int fate = Is(4, 4) && !pierces ? 4 : Is(3, 3) || mirror ? 3 : (Is(1, 2) || soul && target.Tetraja) && !pierces ? 1 : 0;
        int percent = Is(5, 1) ? table.Percent * 50 / 100 : table.Percent;
        return new Guard(fate, table.Kind == 2, pierces ? Math.Max(100, percent) : percent, pierces && percent < 100 && !(percent == 0 && Is(4, 4)));
    }

    /// <summary>Il muro dei boss riflette ogni elemento che non sia il suo (0x002464F0).</summary>
    private static bool Walled(Fighter target, int element) => target.Wall > 0 && element != 17 && element != target.Wall - 1;

    /// <summary>
    /// Come il menu annuncia un colpo (0x002462A0, 0x002292AC), coi numeri di <see cref="Resistance"/>: chi riflette viene prima di chi assorbe, poi
    /// chi annulla, chi è debole e chi resiste. Che chi attacca perfori è detto a parte.
    /// </summary>
    public static (int Kind, bool Pierced) Facing(Fighter target, int element, int kind, Fighter? from)
    {
        if (element is < 0 or >= Resistance.Count) return (0, false);
        int table = target.Against(element).Kind;
        bool Is(int kind, int effect) => table == kind || target.Passives.Any(p => p.Element == element && p.Effect == effect);
        bool soul = element is 6 or 7;
        bool mirror = kind == 0 && target.Tetrakarn || kind == 1 && target.Makarakarn || soul && target.Makarakarn || Walled(target, element);
        int all = Is(3, 3) || mirror ? 3 : Is(4, 4) ? 4 : Is(1, 2) || soul && target.Tetraja ? 1 : table == 2 ? 2 : Is(5, 1) ? 5 : 0;
        return (all, from != null && from.Passives.Any(p => p.Pierces == element));
    }

    /// <summary>Le abilità che potenziano un elemento si moltiplicano fra loro (0x003BDC10).</summary>
    private static float Pleroma(Fighter who, int element)
    {
        float all = 1;
        foreach (var p in who.Passives) if (p.Element == element) all *= p.Effect switch { 5 => 1.25f, 6 => 1.5f, _ => 1 };
        return all;
    }

    /// <summary>
    /// Gli stati alterati (0x003BD508): la probabilità dell'abilità, più un quarto della differenza di Agilità e metà di quella di
    /// Fortuna, con un'oscillazione del 5%, mai sotto la metà né oltre il doppio, per la resistenza del bersaglio a quello stato.
    /// Per quelli dati da un attacco normale vale lo stesso conto.
    /// </summary>
    private int Inflicts(Fighter who, Skill? skill, Fighter target)
    {
        var curse = Curse.Of(who, skill);
        if (curse.Ailment == 0 || target.Sheltered) return 0;
        int[] kinds = KindsOf(curse.Ailment);
        if (curse.Chance != 255 && Immune(curse, target)) return 0;
        int all = kinds.Sum(k => 1 << k);
        if (curse.Chance == 255) return all;
        if (Rooted) all &= ~(1 << (int)Ailment.Lost); // il vento non porta via nessuno, ma il suo dado si tira (0x003BD894)
        if (curse.Sure) return all;
        float chance = curse.Chance, most = chance * 2, least = chance / 2;
        chance += (who.Stats[Speed] - target.Stats[Speed]) * 0.25f + (who.Stats[Luck] - target.Stats[Luck]) * 0.5f + who.Bonus(skill, Upgrade.Ailment);
        foreach (int kind in kinds)
        {
            float shift = _random.Between(-5, 5); // con la bandiera 24 tira lo stesso e non ne tiene conto (0x003BD9F0)
            float now = chance + (Rooted ? 0 : shift) * 0.01f * chance;
            if (kind is not (1 or 2 or 4 or 10)) now *= 1 - target.Passives.Sum(p => p.Shelter) * 0.01f; // prima del limite: riparare non scende sotto la metà (0x003BDABC)
            var meets = Meets(curse.Element, target, kind);
            now = Math.Min(most, Math.Max(least, now)) * (meets.Percent * 0.01f);
            if (!target.Enemy) now *= _level.AilmentsToAllies;
            int tilt = kind == Tilt.Ailment && (kind == 5 || target.Enemy && kind == 1 || !target.Enemy && kind == 3) ? Tilt.By : 0;
            // la morte sul colpo che non viene da Luce o Buio ha un tiro in più, sulla stessa percentuale di Death's Door: 100 Flynn, 0 i boss (+0x216, 0x003BDB68)
            if (kind == 1 && curse.Element is not (6 or 7) && target.Doomed <= _random.UpTo(99)) (now, tilt) = (-1, -1);
            if (!Rooted && (int)now + tilt < _random.UpTo(99)) all &= ~(1 << kind);
        }
        return all;
    }

    private static float Whole(int percent) => percent == 0 ? 1 : percent * 0.01f;

    private static Hit Apply(Fighter target, Fighter on, Outcome outcome, int change)
    {
        int before = on.Hp;
        on.Hp = Math.Clamp(on.Hp + change, 0, on.MaxHp);
        if (before > 0 && !on.Standing) Endure(on);
        if (!on.Standing) on.Fall();
        return new Hit(target, on, outcome, change); // anche a PV pieni si vede quanto assorbe (visto in Pocky: 37 sul Minotaur intero)
    }

    /// <summary>
    /// Chi non cade (0x00228140): Endure lascia 1 PV, Enduring Soul li ridà tutti. Ognuna una volta per battaglia e per specie, e chi le
    /// ha entrambe usa prima la seconda.
    /// </summary>
    internal static void Endure(Fighter f)
    {
        if (f.Spared) { f.Hp = 1; return; }
        int which = f.Passives.Select(p => p.Endure).Where(e => e != 0 && !f.Endured.Contains((f.Hero, f.Enemy, f.Demon, e))).DefaultIfEmpty(0).Max();
        if (which == 0) return;
        f.Endured.Add((f.Hero, f.Enemy, f.Demon, which));
        f.Hp = which == 2 && !f.Has((int)Ailment.Third) ? f.MaxHp : 1;
        f.Held = which;
    }

    /// <summary>L'indole di uno: 0 Legge, 1 neutrale, 2 Caos. Senza, sono tutti neutrali.</summary>
    public Func<Fighter, int> Side { get; init; } = _ => 1;

    /// <summary>L'indole dai valori del gioco (0x00337500): 4, 1 e 5 del byte +5 della scheda, o di quella di Flynn (<see cref="SideOf"/>).</summary>
    public static int SideFrom(int value) => value switch { 1 => 1, 5 => 2, _ => 0 };
    /// <summary>L'indole di Flynn da quanto pende (0x00247344): da 9 in su la Legge, da -9 in giù il Caos.</summary>
    public static int SideOf(int leaning) => leaning <= -9 ? 2 : leaning >= 9 ? 0 : 1;

    /// <summary>La battaglia guidata non tira a sorte (gestore +0xE0, bit 0x20000000): né per colpire, né per i critici, né sul danno.</summary>
    public bool Steady { get; init; }
    /// <summary>Il vento non porta via nessuno (+0x44A0, bit 0x40000, 0x003BD88C), e lo Smirk né si prende coi colpi né si perde (0x0022AA5C).</summary>
    public bool Rooted { get; init; }

    /// <summary>
    /// Né il colpo né il danno si tirano: la battaglia guidata (0x00228814, 0x00228F98, 0x003BE508) e quelle con la bandiera 24 (0x00228834, 0x00228FDC, 0x003BDF18).
    /// Con la 24, in più, il numero di colpi è il massimo (0x003CF830), le passive a probabilità scattano sempre (0x003BD3CC, 0x003BF10C) e la difficoltà non tocca il danno (0x003BECA8, 0x003BEFDC).
    /// </summary>
    private bool Diceless => Steady || Rooted;

    /// <summary>Colpire o mancare (0x002283B4). Tra 50 e 98 su 100, quasi solo per differenza di Agilità.</summary>
    public bool Lands(Fighter who, Skill? skill, Fighter target)
    {
        // chi dorme, è bloccato o malato non schiva
        if (target.Has((int)Ailment.Sleep) || target.Has((int)Ailment.Bind) || target.Has((int)Ailment.Sick) || Diceless) return true;
        return _random.UpTo(99) <= (int)Chance(who, skill, target);
    }

    public float Chance(Fighter who, Skill? skill, Fighter target)
    {
        if (who.Smirking && !target.Smirking) return 100;
        if (!who.Smirking && target.Smirking) return 15;
        float chance = (95 + (who.Stats[Speed] - target.Stats[Speed]) * 0.35f + (who.Stats[Luck] - target.Stats[Luck]) * 0.1f)
            * Step(_numbers.Agility, who.Boosts[(int)Boost.Agility]) * Step(_numbers.Agility, -target.Boosts[(int)Boost.Agility])
            * Step(_numbers.Agility, who.Passives.Sum(p => p.Reaction)) * Step(_numbers.Agility, -target.Passives.Sum(p => p.Reaction))
            * (skill?.Accuracy ?? who.Strike.Accuracy) / 100f;
        chance = Math.Clamp(chance, 50, 98);
        return who.Enemy ? chance : chance * _level.AllyAccuracy;
    }

    /// <summary>
    /// Punto debole, critico o colpo qualunque (0x00228B30). Il punto debole viene prima: chi lo colpisce non fa un critico.
    /// Possono fare un critico solo i colpi fisici e di pistola, e chi ha lo Smirk ne è al riparo da entrambi.
    /// </summary>
    private Outcome Quality(Fighter who, Skill? skill, Fighter target, int element, bool weak)
    {
        if (target.Smirking) { if (!Diceless && (element is 0 or 1 || skill?.Kind == 0)) _random.UpTo(99); return Outcome.Normal; }
        if (weak) return Outcome.Weak;
        if (element is not (0 or 1) && skill?.Kind != 0 || Diceless) return Outcome.Normal;
        return _random.UpTo(99) <= CriticalChance(who, skill, target, element) ? Outcome.Critical : Outcome.Normal;
    }

    private static int CriticalChance(Fighter who, Skill? skill, Fighter target, int element)
    {
        int chance = Math.Clamp((skill?.Critical ?? who.Strike.Critical) + (int)((who.Stats[Luck] - target.Stats[Luck]) * 0.25f) + 1, 1, 99);
        chance = chance * (int)((1 + who.Passives.Sum(p => p.Critical) * 0.01f) * 100) / 100;
        // con lo Smirk un attacco normale fa quasi sempre un critico, meno con la pistola
        if (who.Smirking && skill == null) chance = Math.Clamp(chance, element == 1 ? 70 : 95, 99);
        return chance;
    }

    /// <summary>
    /// Il danno (0x003BDCD8, che chiama 0x003BEDD0 per i colpi fisici e 0x003BEB40 per le magie). Nessuna statistica del
    /// bersaglio lo riduce: contano resistenze, potenziamenti e stati.
    /// </summary>
    private int Damage(Fighter who, Skill? skill, Fighter target, float scale) => Dulled(target, Whole(who, skill, target, scale));

    /// <summary>Lo stato che in questo incontro prende di più o di meno: vedi <see cref="Burroughs.Formats.Formation.Tilt"/>.</summary>
    public (int Ailment, int By) Tilt { get; set; }

    /// <summary>I nemici sono dietro una barriera: qualunque colpo toglie loro uno, di PV e di PM (0x003CD430). La alza e la toglie uno script, contro Xi Wangmu.</summary>
    public bool Warded { get; set; }
    private int Dulled(Fighter target, int damage) => Warded && target.Enemy ? Math.Min(1, damage) : damage;

    private int Whole(Fighter who, Skill? skill, Fighter target, float scale)
    {
        if (skill != null)
        {
            if (skill.Dooms > 0) return Math.Min(target.Hp - 1, target.Has(skill.Dooms) && target.Doomed > _random.UpTo(99) ? target.Hp - 1 : 1);
            if (skill.LeavesOne) return Math.Max(0, target.Hp - 1);
            if (skill.HpPercent == 50) return target.Hp - target.Hp / 2;
            if (skill.HpPercent > 0) return target.Hp * skill.HpPercent / 100;
            // al massimo 999, e niente se non ne ferma nessuno (0x003BDF58, 0x003BE124)
            if (skill.FixedDamage > 0) return !skill.CountsGuards ? skill.FixedDamage : Math.Min(999, skill.FixedDamage * Enumerable.Range(0, 8).Count(e => target.Against(e).Kind is not (0 or 2 or 5)));
            if (skill.HalvesMp || skill.Robs != 0 || skill.DrainMp != 0 && skill.DrainHp == 0) return 0; // e non tira
        }
        int damage = Rolled(Raw(who, skill, target, scale));
        return skill?.DrainHp > 0 ? Math.Min(damage, target.MaxHp) : damage; // il massimo, non quelli che restano (0x003BE538)
    }

    /// <summary>
    /// Il danno ai PM (0x003BE55C), che fanno solo le magie: lo stesso conto dei PV, con un tiro suo, e mai più di quanti ne restano. Oppure la metà di
    /// quelli che restano, senza tiro.
    /// </summary>
    private int DamageMp(Fighter who, Skill? skill, Fighter target, float scale)
    {
        if (skill is not { Kind: 1, Robs: 0 }) return 0;
        if (skill.HalvesMp) return Dulled(target, target.Mp / 2);
        return skill.DrainMp == 0 ? 0 : Dulled(target, Math.Min(Rolled(Raw(who, skill, target, scale)), target.Mp));
    }

    /// <summary>Quanta macca porta via (0x003BCE40): sempre dalla borsa di Flynn, chiunque la usi.</summary>
    public static int Robbed(int macca, int left) => left == 0 ? 0 : macca * (100 - left) / 100;

    /// <summary>L'oscillazione del danno.</summary>
    private int Rolled(int damage)
    {
        if (damage <= 0 || Diceless) return damage;
        damage += _random.UpTo(15);
        // Il gioco chiama 0x003BDCD8 una seconda volta per le cure (0x003CD3CC): anche lei tira, e il numero va perso. Coi PM fa lo stesso.
        _random.UpTo(15);
        return damage;
    }

    /// <summary>Il danno prima dell'oscillazione.</summary>
    private int Raw(Fighter who, Skill? skill, Fighter target, float scale)
    {
        // L'ordine conta: i risultati interi esatti cadono di qua o di là secondo come si arrotonda a ogni passo, e il gioco tronca alla fine.
        bool magic = skill?.Kind == 1;
        float result = skill == null ? who.Stats[who.Strike.Gun ? Dexterity : Strength] + who.Strike.Power
            : skill.Power + (magic ? who.Stats[Magic] : who.Stats[Dexterity] + who.Stats[Strength] * 0.5f) * 4.5f;
        // chi attacca: lo Smirk vale quanto il potenziamento massimo, al posto di quello che c'è (0x0022A824)
        float strength = who.Smirking ? _numbers.Power[^1] : Step(_numbers.Power, who.Boosts[(int)Boost.Attack]);
        if (magic ? who.Concentrated : who.Charged) strength *= 2.5f;
        if (magic && who.Swollen > 0) strength *= 1.25f; // 0x0022A9BC
        strength *= Step(_numbers.Power, -target.Boosts[(int)Boost.Defense]); // le due forze insieme, prima di toccare il danno (0x003BEE88)
        result *= 1 / 3f; // moltiplica per un terzo, non divide per tre (0x003BEFA8)
        result *= scale;
        result *= strength;
        result *= who.Enemy ? 0.8f : 1;
        result *= who.Strike.Percent * 0.01f;
        if (skill != null) result = result / ((skill.MinHits + skill.MaxHits) * 0.5f) + who.Bonus(skill, Upgrade.Power); // l'attacco normale non divide per il numero dei colpi
        if (!Rooted) result *= target.Enemy ? _level.ToEnemies : _level.ToAllies;
        // Judgement, Holy Wrath, Sea of Chaos e simili pesano di più su una sola indole; e due spade, Sophia's Sword e Longinus (0x003BED18, 0x003BF020)
        if ((skill?.Tilts ?? who.Strike.Tilts)[Math.Clamp(Side(_real?.GetValueOrDefault(target) ?? target), 0, 2)] is > 0 and var tilt) result *= tilt * 0.01f;
        int damage = (int)result;
        if (magic && skill!.Drains) damage = Math.Min(100, damage / 3); // 0x003BE214
        if (who.Has((int)Ailment.Sick)) damage -= damage * 25 / 100;
        if (target.Has((int)Ailment.Sleep)) damage += damage * 25 / 100;
        return damage;
    }

    private static float Step(float[] ladder, int boost) => ladder[Math.Clamp(boost, -3, 3) + 3];

    /// <summary>
    /// Lo Smirk (0x0022899C). Lo tenta chi colpisce un punto debole o fa un critico, e chi annulla, riflette o assorbe.
    /// </summary>
    private void TrySmirk(Fighter f, bool critical, List<Fighter> to)
    {
        int chance = critical ? 85 : f.Enemy ? 40 : 30;
        if (f.Enemy && f.HpPercent <= 40) chance = Math.Max(chance, 70); // un nemico messo male sorride più volentieri
        chance = (int)((f.Enemy ? _level.EnemySmirk : _level.AllySmirk) * chance);
        if (_random.UpTo(99) < chance && !Rooted) to.Add(f); // il dado si tira lo stesso (0x0022AA5C)
    }

    /// <summary>
    /// Se a uno serve (0x0023D5E4): PV che mancano o uno stato che toglie, un potenziamento che si muove, uno scudo o una carica che non ha già.
    /// Di quelle che rialzano solo la 17, Recarmdra, serve anche a chi è in piedi.
    /// </summary>
    public static bool Helps(Skill skill, Fighter target)
    {
        if (skill.Opaque || skill.Escapes || skill.Recalls || skill.Icons > 0) return true; // non dipende da chi la riceve
        if (skill.Beams) return target.Standing && target.Ailments == 0;
        bool heals = skill.Heal > 0 || skill.HealPercent > 0, moves = skill.Inverts || skill.Boosts.Any(b => b != 0);
        if (!heals && !moves && skill.Cures == 0 && skill.Grants == 0 && !skill.Swells && skill.Stretches == 0) return true; // niente da controllare: il gioco la lascia
        if ((skill.Cures & Cure.Death) != 0 && target.Fallen) return true;
        if (!target.Standing) return false;
        if (heals && target.Hp < target.MaxHp && ((skill.Cures & Cure.Death) == 0 || skill.Cures == Cure.Mask(17))) return true;
        if ((skill.Cures & target.Ailments) != 0) return true;
        if (moves && Enumerable.Range(0, 3).Any(i => skill.Inverts ? target.Boosts[i] != 0 : Skill.Shifted(target.Boosts[i], skill.Boosts[i]) != target.Boosts[i])) return true;
        if (skill.Swells && target.Swollen <= 0 || skill.Stretches > 0 && !target.Stretched) return true;
        bool Lacks(Ward one, bool has) => (skill.Grants & one) != 0 && !has;
        return Lacks(Ward.Tetrakarn, target.Tetrakarn) || Lacks(Ward.Makarakarn, target.Makarakarn) || Lacks(Ward.Tetraja, target.Tetraja)
            || Lacks(Ward.Charge, target.Charged) || Lacks(Ward.Concentrate, target.Concentrated);
    }

    /// <summary>Grigia nell'elenco: una cura o un potenziamento (tipi 3, 4, 7, 8 e 9) che adesso non serve a nessuno di quelli a cui va (0x0028D5C4).</summary>
    public static bool Idle(Skill skill, Fighter who, IEnumerable<Fighter> friends, IEnumerable<Fighter> foes, Odds? odds = null)
    {
        if (skill.Kind is not (3 or 4 or 7 or 8 or 9)) return false;
        var (flee, bench, icons, stock) = odds ?? new Odds(true, true, 0);
        if (skill.Escapes) return !flee;            // 0x0023D99C
        if (skill.Recalls) return !bench;           // 0x0033FE88
        if (skill.Summons) return stock < (who.Hero ? 1 : 2); // basta avere un demone, ovunque sia; a un demone ne serve un altro (0x0033FD64)
        if (skill.Icons > 0) return icons >= 8;     // 0x0023DA08
        if (skill.Peaks && who.Boosts.All(b => b < 3)) return false; // 0x0023DA8C
        var asked = skill.Aim switch { 0 or 1 => foes, 4 => new[] { who }, 5 or 6 => friends.Concat(foes), _ => friends };
        return !asked.Any(t => Helps(skill, t));
    }

    /// <summary>Chi entra con la 127, nell'ordine dei posti: in piedi e non smarrito, dal livello più alto; a parità la razza più bassa (0x0032B580).</summary>
    public static Fighter[] Strongest(IEnumerable<Fighter> squad, int seats) =>
        squad.Where(f => !f.Hero && !f.Guest && f.Standing && !f.Astray).OrderByDescending(f => f.Level).ThenBy(f => f.Race).Take(seats).ToArray();

    /// <summary>Le cure valgono sempre lo stesso: la Magia di chi cura non conta (0x003BDCD8, tipo 3).</summary>
    internal static Hit Heal(Fighter who, Skill skill, Fighter target)
    {
        return Mend(target, Worth(who, skill, target), 0, skill.Cures);
    }

    internal static int Worth(Fighter who, Skill skill, Fighter target) =>
        skill.Heal == 4000 ? target.MaxHp : skill.HealPercent > 0 ? target.MaxHp * skill.HealPercent / 100 : (int)(skill.Heal * Pleroma(who, Passive.Healing) + who.Bonus(skill, Upgrade.Heal));

    private static bool Shift(Skill skill, Fighter target)
    {
        bool any = false;
        for (int i = 0; i < 3; i++)
        {
            int now = Skill.Shifted(target.Boosts[i], skill.Boosts[i]);
            if (skill.Inverts) now = -now;
            any |= now != target.Boosts[i];
            target.Boosts[i] = now;
        }
        void Give(Ward one, ref bool has) { if ((skill.Grants & one) != 0) { any |= !has; has = true; } }
        Give(Ward.Tetrakarn, ref target.Tetrakarn);
        Give(Ward.Makarakarn, ref target.Makarakarn);
        Give(Ward.Tetraja, ref target.Tetraja);
        Give(Ward.Charge, ref target.Charged);
        Give(Ward.Concentrate, ref target.Concentrated);
        if (skill.Swells) (target.Swollen, any) = (3, true);
        any |= target.Stretch(skill.Stretches);
        if (skill.Walls > 0) (target.Wall, any) = (skill.Walls, true);
        return any;
    }
}
