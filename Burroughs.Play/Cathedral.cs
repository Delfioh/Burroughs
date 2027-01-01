using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;

namespace Burroughs.Play;

/// <summary>Perché due demoni non si possono fondere.</summary>
public enum Refusal { None, Barren, Unmet, TooStrong, Owned }

/// <summary>A che punto è chi gioca: tutto ciò che le fusioni guardano fuori dalle loro tabelle.</summary>
/// <param name="Raised">Se una bandiera è alzata.</param>
/// <param name="Met">Se un demone è stato battuto almeno una volta: averlo preso non basta (0x00223A34 conta i battuti, a fine battaglia).</param>
/// <param name="Had">Se un demone è già stato in squadra.</param>
/// <param name="Owns">Se è in squadra adesso.</param>
/// <param name="Bought">Se un'App di Burroughs è stata presa.</param>
public sealed record Progress(int HeroLevel, Func<int, bool> Raised, Func<int, bool> Met, Func<int, bool> Had, Func<int, bool> Owns, Func<int, bool> Bought);

/// <summary>Due demoni e quello che ne nasce.</summary>
public sealed record Union(Fighter First, Fighter Second, int Child);

/// <summary>Chi è nato, quanta esperienza la fusione lascia a tutti, e se è uscito da un incidente.</summary>
public sealed record Birth(Fighter Child, int Gift, bool Stray)
{
    /// <summary>Quanto ne ha preso ognuno, e com'erano tutti prima. A metà battaglia arriva coi premi, e qui non c'è niente.</summary>
    public IReadOnlyList<Gain> Gains { get; init; } = Array.Empty<Gain>();
    public IReadOnlyDictionary<Fighter, Before> Was { get; init; } = new Dictionary<Fighter, Before>();
}

/// <summary>Uno della squadra prima di prendere i punti.</summary>
public sealed record Before(int Level, long Experience, int MaxHp, int MaxMp, FighterRecord Sheet)
{
    public static Dictionary<Fighter, Before> Of(IEnumerable<Fighter> all) => all.ToDictionary(f => f, f => new Before(f.Level, f.Experience, f.MaxHp, f.MaxMp, f.Record()));
}

/// <summary>
/// La Cattedrale delle Ombre: che cosa nasce, che cosa si eredita, che cosa va storto. Le regole sono lette nel gioco, funzione per funzione; la schermata è un'altra
/// cosa.
/// </summary>
public sealed class Cathedral
{
    /// <summary>Le App di Burroughs che contano qui: quattro posti in più per le abilità, e l'esperienza in dono sempre più alta.</summary>
    private const int FirstOwnSlotApp = 119, FirstSlotApp = 123, SlotApps = 4, Least = 4, Most = 8;
    private static readonly (int App, int By)[] Boosters = { (37, 1), (38, 2), (39, 4), (40, 6), (1, 9), (2, 12), (3, 15) };
    private const int Unbound = 41, Highest = 99;
    private static readonly (int App, float Times)[] Gifts = { (33, 1.2f), (34, 1.5f), (35, 2), (36, 3) };
    /// <summary>La razza che dimezza le probabilità di non sbagliare, e quella che ha una strada sua negli incidenti; il demone che ne esce più spesso.</summary>
    private const int Unsteady = 0x23, Strays = 0x33, Usual = 0x218;

    private readonly FusionTable _pairs;
    private readonly FusionSheet[] _sheets;
    private readonly int[][] _born;
    private readonly Demon[] _demons;
    private readonly MidoOrder _order;
    private readonly IReadOnlyDictionary<int, Heirloom> _heirlooms;
    private readonly MishapSheet _mishaps;
    private readonly int _all;

    public IReadOnlyList<SpecialFusion> Specials { get; }
    /// <summary>I demoni che chiedono qualcosa e che Mido annuncia quando si possono fare (tabella 9, 0x00248790).</summary>
    public IReadOnlyList<int> Awaited { get; }

    /// <param name="skills">SkillData: serve all'ordine delle abilità, per sapere che cosa potenzia che cosa.</param>
    public Cathedral(FusionTable pairs, TbcrFile demons, TbcrFile unite, TbcrFile inherit, TbcrFile? skills = null)
    {
        (_pairs, _heirlooms, _mishaps, Specials) = (pairs, Heirloom.ReadAll(inherit), MishapSheet.Read(unite), SpecialFusion.ReadAll(unite));
        var (table, foes) = (demons.Tables[0], demons.Tables[1]);
        _sheets = Enumerable.Range(0, table.RowCount).Select(i => FusionSheet.Read(i, table.Row(i), i < foes.RowCount ? foes.Row(i) : default)).ToArray();
        _demons = Enumerable.Range(0, table.RowCount).Select(i => Demon.Read(i, table.Row(i))).ToArray();
        _born = _demons.Select(d => d.Skills.Where(s => s != 0).ToArray()).ToArray();
        _order = new MidoOrder(_heirlooms, skills);
        _all = _sheets.Count(s => s.Exists);
        Awaited = unite.Tables.Count > 9 ? Enumerable.Range(0, unite.Tables[9].RowCount).Select(i => (int)BitConverter.ToUInt16(unite.Tables[9].Row(i))).ToArray() : Array.Empty<int>();
    }

    /// <summary>Le tabelle che la sonda ha messo in una cartella; niente se ne manca una.</summary>
    public static Cathedral? Open(string folder)
    {
        var read = new[] { "UniteTbl.bin", "NKMBaseTable.tbb", "UniteTable.tbb", "InheritTable.tbb", "SkillData.tbb" }.Select(n => Path.Combine(folder, n)).ToArray();
        if (!read.All(File.Exists)) return null;
        var t = read.Skip(1).Select(f => TbcrFile.Parse(File.ReadAllBytes(f))).ToArray();
        return new Cathedral(FusionTable.Parse(File.ReadAllBytes(read[0])), t[0], t[1], t[2], t[3]);
    }

    public FusionSheet? Sheet(int demon) => demon >= 0 && demon < _sheets.Length ? _sheets[demon] : null;

    /// <summary>Il demone che nasce da due; 0 se insieme non fanno niente.</summary>
    public int Child(int a, int b) => a == b ? 0 : _pairs.Of(a, b);

    /// <summary>Il livello più alto che si può fondere: quello di Flynn, più quanto aggiunge l'ultimo Booster (0x0029E080).</summary>
    public static int Ceiling(int heroLevel, Func<int, bool> bought)
    {
        if (bought(Unbound)) return Highest;
        int more = 0;
        foreach (var (app, by) in Boosters) if (bought(app)) more = by;
        return Math.Min(heroLevel + more, Highest);
    }

    /// <summary>Se si può fare adesso (0x0029ED44, 0x003C8FDC). La Cattedrale guarda anche il livello di Flynn, e un demone che si ha già non si rifà.</summary>
    /// <param name="special">Una fusione speciale: i suoi demoni sono proprio quelli che dalle coppie non nascono.</param>
    public Refusal Judge(int child, Progress now, bool special = false)
    {
        if (child == 0 || Sheet(child) is not { Exists: true } sheet || sheet.Barred && !special) return Refusal.Barren;
        if (!Ready(sheet, now)) return Refusal.Unmet;
        return sheet.Level > Ceiling(now.HeroLevel, now.Bought) ? Refusal.TooStrong : now.Owns(child) ? Refusal.Owned : Refusal.None;
    }

    private static bool Ready(FusionSheet s, Progress now) => (s.Flag == 0 || now.Raised(s.Flag)) && (s.Known == 0 || now.Met(s.Known));

    /// <summary>Le abilità di nascita. Stanno in testa a quelle da scegliere (0x0018307C, 0x00185B70): il figlio tiene solo quelle scelte, e queste si possono lasciare.</summary>
    public IReadOnlyList<int> Native(int child) => _born[child];

    /// <summary>
    /// Le abilità che si possono aggiungere (0x001E034C): quelle dei genitori che si ereditano e che il figlio non ha già di suo, nell'ordine di Mido (<see cref="MidoOrder"/>).
    /// </summary>
    /// <param name="around">Le abilità di Flynn e dei demoni che restano.</param>
    public int[] Choices(IEnumerable<int> parents, int child, IEnumerable<int> around) => _order.Sort(parents.Distinct().Where(Passes).Except(_born[child]), _demons[child], around);

    /// <summary>
    /// Che cosa passa da sola in una fusione a metà battaglia (0x001D1728): tutte le abilità dei genitori, anche quelle che non si ereditano, nell'ordine di Mido fatto senza dirgli
    /// chi nasce; si guardano solo le prime otto, e riempiono i posti che le abilità di nascita lasciano.
    /// </summary>
    public int[] Hurried(IEnumerable<int> parents, int child, IEnumerable<int> around, int slots) =>
        _born[child].Concat(_order.Sort(parents, null, around).Take(8).Distinct().Except(_born[child]).Take(Math.Max(0, slots - _born[child].Length))).ToArray();

    /// <summary>Tutto l'elenco da cui si sceglie: prima quelle di nascita, poi quelle dei genitori.</summary>
    public int[] Offered(IEnumerable<int> parents, int child, IEnumerable<int> around) => _born[child].Concat(Choices(parents, child, around)).ToArray();

    /// <summary>Dalla più alta, poi per categoria e per numero (0x002DCA40).</summary>
    private IEnumerable<int> Best(IEnumerable<int> skills) => skills.Select(s => (Skill: s, Heirloom: _heirlooms.GetValueOrDefault(s)))
        .OrderByDescending(s => s.Heirloom?.Rank).ThenBy(s => s.Heirloom?.Kind).ThenBy(s => s.Skill).Select(s => s.Skill);

    /// <summary>Tutte le coppie che danno qualcosa di fattibile, anche se il demone è troppo forte o c'è già: lo si dice quando lo si sceglie.</summary>
    public IEnumerable<Union> Unions(IReadOnlyList<Fighter> demons, Progress now)
    {
        for (int i = 0; i < demons.Count; i++)
            for (int j = i + 1; j < demons.Count; j++)
                if (Child(demons[i].Demon, demons[j].Demon) is not 0 and var child && Judge(child, now) is not (Refusal.Barren or Refusal.Unmet)) yield return new(demons[i], demons[j], child);
    }

    /// <summary>Le ricette speciali che si vedono (0x0029FCAC): il demone si può fare, e almeno un ingrediente lo si ha o lo si è avuto.</summary>
    public SpecialFusion[] Visible(Progress now) => Specials.Where(s => Sheet(s.Child) is { Exists: true } sheet && Ready(sheet, now) && s.From.Any(d => now.Owns(d) || now.Had(d))).ToArray();

    /// <summary>Che cosa è diventato possibile (0x0031172C): i demoni con una condizione che adesso è soddisfatta, e le ricette di cui si sono avuti tutti gli ingredienti (0x0029BA58).</summary>
    public (int[] Demons, SpecialFusion[] Recipes) Open(Progress now) => (Awaited.Where(d => Sheet(d) is { } sheet && Ready(sheet, now)).Distinct().ToArray(),
        Visible(now).Where(s => s.From.All(d => now.Owns(d) || now.Had(d))).ToArray());

    /// <summary>I consigli di Mido (0x001DE238): i primi tre demoni diversi per punteggio, fra quelli che si possono fare subito.</summary>
    public Union[] Recommended(IReadOnlyList<Fighter> demons, Progress now) => Unions(demons, now).Where(u => Judge(u.Child, now) == Refusal.None)
        .OrderByDescending(Score).ThenBy(u => u.Child).DistinctBy(u => u.Child).Take(3).ToArray();

    /// <summary>Venti per livello, le statistiche, e cinque volte il valore di ogni abilità che il figlio può avere (0x002626FC).</summary>
    public int Score(Union u) => _sheets[u.Child].Level * 20 + _sheets[u.Child].Stats + 5 * u.First.Skills.Concat(u.Second.Skills).Concat(_born[u.Child]).Distinct().Where(Passes).Sum(s => _heirlooms[s].Rank);

    /// <summary>Quanto vale un'abilità, da 0 a 31; niente se la tabella non la conosce.</summary>
    public int? RankOf(int skill) => _heirlooms.GetValueOrDefault(skill)?.Rank;

    /// <summary>Le abilità che il figlio può avere: quelle di nascita e quelle dei genitori, se si ereditano.</summary>
    public HashSet<int> Pool(Union u) => u.First.Skills.Concat(u.Second.Skills).Concat(_born[u.Child]).Where(Passes).ToHashSet();
    public int? KindOf(int skill) => _heirlooms.GetValueOrDefault(skill)?.Kind;
    /// <summary>Quelle che si possono cercare: si ereditano, e sono del gruppo chiesto (0x002A0560).</summary>
    public IEnumerable<int> Inheritable(int? kind) => _heirlooms.Values.Where(h => h.Passes && (kind == null || h.Kind == kind)).Select(h => h.Skill);
    /// <summary>I demoni che si possono fare adesso, da scegliere uno per uno.</summary>
    public IEnumerable<int> Makeable(Progress now) => _sheets.Where(s => s.Exists && Judge(s.Id, now) is not (Refusal.Barren or Refusal.Unmet)).Select(s => s.Id);

    private bool Passes(int skill) => _heirlooms.GetValueOrDefault(skill) is { Passes: true };

    /// <summary>Lo stesso per Flynn, con App sue (0x0029AD98).</summary>
    public static int OwnSlots(Func<int, bool> bought) => Math.Min(Least + Enumerable.Range(FirstOwnSlotApp, SlotApps).Count(bought), Most);

    /// <summary>Quante abilità può tenere un demone: quattro, e una in più per ogni App dei posti (0x0029CB94).</summary>
    public static int Slots(Func<int, bool> bought) => Math.Min(Least + Enumerable.Range(FirstSlotApp, SlotApps).Count(bought), Most);

    /// <summary>
    /// L'esperienza in dono (0x0029C360): quella della scheda per il moltiplicatore dell'App più alta. Il gioco aggiunge una parte per ogni antenato diverso (0x0029C7C8),
    /// ma il segno che li distingue (+0x38) è zero in tutte le schede: conta sempre un antenato solo, su quanti sono i demoni.
    /// </summary>
    public int Gift(int child, Func<int, bool> bought)
    {
        float times = 1;
        foreach (var (app, more) in Gifts) if (bought(app)) times = more;
        float worth = _sheets[child].Gift * (1f / _all + 1f);
        return (int)(worth * times + 0.9f);
    }

    // ---- gli incidenti

    /// <summary>
    /// Se la fusione va storta (0x003C8B18): una volta su sessantaquattro, il doppio con un genitore della razza instabile. Con un genitore a terra è due volte
    /// più facile, con tutti e due tre volte (stato 1 in +0x44, messo da chi arriva a zero PV: 0x0027F66C).
    /// </summary>
    /// <param name="fallen">Quanti dei due genitori sono a terra.</param>
    public bool Slips(int a, int b, GameRandom dice, int fallen = 0)
    {
        int odds = _sheets[a].Race == Unsteady || _sheets[b].Race == Unsteady ? _mishaps.Odds >> 1 : _mishaps.Odds;
        return dice.UpTo(odds / (fallen + 1) - 1) == 1;
    }

    /// <summary>Chi nasce al posto di quello voluto (0x003C94E0); 0 se non si trova nessuno, e allora la fusione riesce.</summary>
    public int Stray(int a, int b, int wanted, Progress now, GameRandom dice)
    {
        var aim = _sheets[wanted];
        int level = Math.Min(Lift(dice) + aim.Level, 255);
        if (dice.UpTo(99) < 5)
        {
            if (Sheet(Usual) is { Exists: true } && !now.Owns(Usual)) return Usual;
            for (int low = 1; low < level; low++) if (At(low) is not 0 and var small) return small;
        }
        // Chi ha già avuto uno di quella razza ne vede meno.
        int chance = _sheets.Any(s => s.Race == Strays && now.Had(s.Id)) ? 10 : 25;
        if (dice.UpTo(99) < chance && _sheets.Where(s => s.Race == Strays && s.Level <= level && Fits(s)).OrderByDescending(s => s.Level).ThenBy(s => s.Id).FirstOrDefault() is { } stray) return stray.Id;
        if (At(level) is not 0 and var same) return same;
        for (int up = 1; up <= 5; up++) if (level + up <= _mishaps.Highest && At(level + up) is not 0 and var above) return above;
        return level > aim.Level ? At(level - 1) : 0;

        bool Fits(FusionSheet s) => s.Exists && !s.Shy && Ready(s, now) && s.Id != wanted && s.Id != a && s.Id != b && !now.Owns(s.Id);
        int At(int wantedLevel)
        {
            var all = _sheets.Where(s => s.Level == wantedLevel && Fits(s)).ToArray();
            return all.Length switch { 0 => 0, 1 => all[0].Id, _ => all[dice.UpTo(all.Length - 1)].Id };
        }
    }

    private int Lift(GameRandom dice)
    {
        int at = dice.UpTo(_mishaps.Lifts.Sum(l => l.Weight) - 1), sum = 0;
        foreach (var (by, weight) in _mishaps.Lifts) if (at < (sum += weight)) return by;
        return 0;
    }

    /// <summary>
    /// Le abilità di chi nasce da un incidente non si scelgono (0x001893FC). Le sue che non si ereditano restano; le altre finiscono nel mucchio con quelle che si potevano
    /// scegliere: i primi quattro posti prendono le più alte, gli altri a caso. La razza degli incidenti tiene tutte le sue e riempie i posti rimasti.
    /// </summary>
    public int[] StraySkills(int child, int[] choices, int slots, GameRandom dice)
    {
        var own = _born[child];
        bool keeps = _sheets[child].Race == Strays;
        var kept = own.Where(s => keeps || !Passes(s)).Take(slots).ToList();
        var pile = choices.Concat(keeps ? Array.Empty<int>() : own.Where(Passes)).Distinct().Except(kept).ToList();
        pile = Best(pile).ToList();
        while (kept.Count < slots && pile.Count > 0)
        {
            int at = keeps || kept.Count < Least ? 0 : dice.UpTo(pile.Count - 1);
            kept.Add(pile[at]);
            pile.RemoveAt(at);
        }
        return kept.ToArray();
    }
}
