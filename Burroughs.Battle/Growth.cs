using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>
/// Esperienza e livelli (battle/PlayerGrow.tbb). Misurato in Pocky, protagonista e demoni, anche con più nemici insieme.
/// </summary>
/// <param name="Steps">Quanto costa ogni livello: la prima voce porta da 1 a 2.</param>
/// <param name="Raised">Per i demoni, il costo in percentuale secondo quanti livelli hanno preso con noi: dieci voci, l'ultima vale per tutti gli altri.</param>
/// <param name="Gaps">Il guadagno in percentuale secondo la differenza di livello con il nemico: la voce 10 è alla pari, prima il nemico è più forte.</param>
public sealed record Growth(uint[] Steps, ushort[] Raised, ushort[] Gaps)
{
    public const int Top = 99, PointsPerLevel = 5;

    /// <summary>PV, PM e crescita per livello del protagonista senza niente addosso.</summary>
    public (int Hp, int Mp, int HpPerLevel, int MpPerLevel) Own { get; init; }

    /// <summary>PV e PM a un livello (0x003C1CDC): base + crescita × livello, e dei PM il 45%.</summary>
    public static (int Hp, int Mp) Body(int level, int hp, int hpPerLevel, int mp, int mpPerLevel) =>
        (Math.Min(9999, hp + hpPerLevel * level), Math.Min(9999, (mp + mpPerLevel * level) * 45 / 100));

    public (int Hp, int Mp) Hero(int level) => Body(level, Own.Hp, Own.HpPerLevel, Own.Mp, Own.MpPerLevel);

    /// <summary>A quale statistica va un punto (0x003C23C4). Chi è già a 999 non ne prende; −1 se nessuna può.</summary>
    public static int Lean(int[] leanings, int[] stats, GameRandom dice)
    {
        var open = leanings.Select((w, i) => stats[i] >= 999 ? 0 : w).ToArray();
        int all = open.Sum();
        if (all == 0) return -1;
        int roll = dice.UpTo(all - 1), at = 0;
        while (roll >= open[at]) roll -= open[at++];
        return at;
    }

    public static Growth Read(TbcrFile file)
    {
        static T[] All<T>(TblTable t, Func<int, T> one) => Enumerable.Range(0, t.RowCount).Select(one).ToArray();
        var t = file.Tables;
        return new Growth(All(t[1], i => BitConverter.ToUInt32(t[1].Row(i))), All(t[2], i => BitConverter.ToUInt16(t[2].Row(i))),
            All(t[3], i => BitConverter.ToUInt16(t[3].Row(i)))) { Own = (t[0].Row(0)[10], t[0].Row(0)[11], t[0].Row(0)[12], t[0].Row(0)[13]) };
    }

    /// <summary>Quanto manca al protagonista da un livello al successivo (0x002961CC); 0 se è già in cima.</summary>
    public long Next(int level) => level >= Top ? 0 : Steps[level - 1];

    /// <summary>Quanta esperienza vuole il livello in cui è: il conto è diverso per il protagonista e per i demoni.</summary>
    public long Next(Fighter who) => who.Sheet is { } born ? Next(who.Level, born.Level) : Next(who.Level);

    /// <summary>La misura dell'esperienza di un incarico: chi è in cima usa la riga di chi sta sotto (0x00333F9C), e i suoi demoni imparano ancora.</summary>
    public long Measure(int level) => Next(Math.Min(level, Top - 1));

    /// <summary>Lo stesso per un demone, che costa di più quanto più è cresciuto da quando è con noi (0x00295F04).</summary>
    /// <param name="born">Il livello della sua scheda.</param>
    public long Next(int level, int born)
    {
        int grown = level - born + 1;
        return Next(level) * (grown <= 0 ? 100 : Raised[Math.Min(grown, 10) - 1]) / 100;
    }

    /// <summary>
    /// Quanto prende uno da un nemico battuto (0x0021446C): un quarto di ciò che vale, corretto per la differenza di livello,
    /// mai meno di 1. Chi è morto non prende niente: lo decide chi chiama.
    /// </summary>
    /// <param name="worth">L'esperienza scritta nella scheda del nemico; di più nemici, la somma.</param>
    /// <param name="enemyLevel">Di più nemici, il livello più alto.</param>
    /// <param name="bonuses">Per i demoni, le percentuali delle abilità passive che la cambiano.</param>
    /// <param name="bench">Un demone che non è in campo prende tre decimi.</param>
    /// <param name="whole">L'esperienza presa parlando non si divide per quattro (0x00223268, uguale in tutto il resto).</param>
    public int Share(int worth, int enemyLevel, int level, IEnumerable<int>? bonuses = null, bool bench = false, bool whole = false)
    {
        if (worth <= 0) return 0;
        int quarter = whole ? worth : Math.Max(worth / 4, 1);
        int own = Eased(quarter, bonuses);
        int share = own * Gap(level, enemyLevel) / 100;
        if (share == 0 && own != 0) share = 1;
        if (bench) share = (int)(share * 0.3f);
        return Math.Max(share, 1);
    }

    /// <summary>
    /// Aggiunge l'esperienza e sale finché basta; il resto si conserva. Per un demone il rincaro è quello del livello da cui parte,
    /// anche se ne sale quattro in un colpo (0x003C1E6C).
    /// </summary>
    public (int Level, long Left) Rise(int level, long had, long gained, int? born = null)
    {
        long left = had + gained;
        var price = Price(level, born);
        while (level < Top)
        {
            long cost = price(level);
            if (left < cost) break;
            left -= cost;
            level++;
        }
        return (level, left);
    }

    /// <summary>Quanto costa ogni livello a chi parte da questo.</summary>
    public Func<int, long> Price(int from, int? born)
    {
        int grown = born is { } b ? from - b + 1 : 0, percent = grown <= 0 ? 100 : Raised[Math.Min(grown, 10) - 1];
        return level => Next(level) * percent / 100;
    }

    /// <summary>
    /// Dopo una vittoria, ognuno prende il suo e sale. Prima si contano i caduti, che non prendono niente, poi tutti escono dalla battaglia:
    /// chi sale di livello guarisce anche dal veleno.
    /// </summary>
    /// <param name="field">Chi era in campo, il protagonista compreso.</param>
    /// <param name="bench">I demoni rimasti fuori.</param>
    /// <param name="gifts">Le fusioni fatte lì in mezzo: quanto lasciano e a che livello è nato il figlio (0x001F81EC).</param>
    public IReadOnlyList<Gain> Reward(Spoils spoils, IEnumerable<Fighter> field, IEnumerable<Fighter> bench, GameRandom dice, params (int Worth, int Level)[] gifts)
    {
        var all = new List<Gain>();
        foreach (var (who, resting) in field.Select(f => (f, false)).Concat(bench.Select(f => (f, true))).Where(x => !x.f.Guest))
        {
            bool fell = !who.Learns;
            who.Leave();
            int share = Share(spoils.Experience, spoils.Level, who.Level, Learnings(who), resting) + Share(spoils.Talk, spoils.TalkLevel, who.Level, Learnings(who), resting, whole: true) + gifts.Sum(g => Present(who, g.Worth, g.Level));
            if (fell || share <= 0) continue;
            all.Add(Take(who, share, dice));
        }
        return all;
    }

    /// <summary>
    /// Un incarico concluso (0x002CDE7C): la stessa cifra a tutti, qualunque livello abbiano; a chi è rimasto fuori tre decimi, ma almeno uno. I
    /// caduti non prendono niente.
    /// </summary>
    public IReadOnlyList<Gain> Study(int worth, IEnumerable<Fighter> field, IEnumerable<Fighter> bench, GameRandom dice)
    {
        if (worth <= 0) return Array.Empty<Gain>();
        int fewer = Math.Max((int)(worth * 0.3f), 1);
        return field.Select(f => (f, worth)).Concat(bench.Select(f => (f, fewer))).Where(x => x.f.Learns)
            .Select(x => Take(x.f, Eased(x.Item2, Learnings(x.f)), dice)).ToArray();
    }

    /// <summary>
    /// L'esperienza che lascia una fusione (0x002CE234): la prendono tutti, chi è in riserva e il nuovo nato compresi, corretta per quanto ognuno è più forte del
    /// nuovo nato. Non si divide per quattro come in battaglia, e fuori dal campo non vale meno.
    /// </summary>
    /// <param name="level">Il livello a cui è nato.</param>
    public IReadOnlyList<Gain> Bestow(int worth, int level, IEnumerable<Fighter> all, GameRandom dice) => worth <= 0 ? Array.Empty<Gain>()
        : all.Where(f => f.Learns).Select(f => Take(f, Present(f, worth, level), dice)).ToArray();

    private int Present(Fighter who, int worth, int level) => worth <= 0 ? 0 : Math.Max(1, Eased(worth, Learnings(who)) * Gap(who.Level, level) / 100);

    /// <summary>Quanti centesimi prende chi ha quel livello da qualcosa che ne ha un altro (0x00250F58).</summary>
    private int Gap(int level, int other) => Gaps[Math.Clamp(level - other + 10, 0, Gaps.Length - 1)];

    private static IEnumerable<int>? Learnings(Fighter who) => who.Hero ? null : who.Passives.Select(p => p.Learning);

    private static int Eased(int worth, IEnumerable<int>? bonuses)
    {
        // In float come nel gioco: 0,3 e le percentuali non sono esatti, e il taglio li sente.
        float product = 1;
        foreach (int percent in bonuses ?? Array.Empty<int>()) if (percent != 0) product = percent * 0.01f * product;
        return worth * (int)(product * 100f) / 100;
    }

    public Gain Take(Fighter who, int share, GameRandom dice)
    {
        int[] knew = who.Skills;
        int before = who.Level;
        (int level, who.Experience) = Rise(who.Level, who.Experience, share, who.Sheet?.Level);
        who.Rise(level, this, dice);
        return new Gain(who, share, before) { Learned = who.Skills.Except(knew).ToArray(), Knew = knew };
    }
}

/// <summary>Che cosa ha preso uno dopo la vittoria.</summary>
public sealed record Gain(Fighter Who, int Experience, int From)
{
    public int Levels => Who.Level - From;
    /// <summary>Le abilità imparate da sé, perché c'era posto.</summary>
    public IReadOnlyList<int> Learned { get; init; } = Array.Empty<int>();
    /// <summary>Che cosa sapeva prima.</summary>
    public IReadOnlyCollection<int> Knew { get; init; } = Array.Empty<int>();
}

/// <summary>Ciò che i nemici battuti lasciano (0x003BE9F8): esperienza e soldi sommati, il livello del più forte, gli oggetti tirati a sorte.</summary>
public sealed record Spoils(int Experience, int Macca, int Level, IReadOnlyDictionary<int, int> Items)
{
    /// <summary>Il gioco tira gli oggetti alla caduta di ogni nemico, non alla fine: qui conta solo l'ordine. Più di sei tipi non ci stanno.</summary>
    /// <param name="first">Quanti, in testa all'elenco, sono della prima ondata: a tutti gli altri gli oggetti cadono con 50 punti in più (gestore +0x44B7).</param>
    public static Spoils Of(IEnumerable<EnemySheet> beaten, GameRandom dice, int first = int.MaxValue)
    {
        int at = 0;
        var items = new Dictionary<int, int>();
        int experience = 0, macca = 0, level = 0;
        foreach (var e in beaten)
        {
            (experience, macca, level) = (experience + e.Experience, macca + e.Macca, Math.Max(level, e.Level));
            int more = at++ < first ? 0 : 50;
            foreach (var (item, percent) in e.Drops)
                if (percent + more > dice.UpTo(99) && (items.ContainsKey(item) || items.Count < 6)) items[item] = items.GetValueOrDefault(item) + 1;
        }
        return new Spoils(experience, macca, level, items);
    }

    /// <summary>Più quello che gli si era dato parlando (0x003C10F8): chi cade restituisce tutto.</summary>
    public Spoils Returning(IEnumerable<Fighter> fallen)
    {
        var items = new Dictionary<int, int>(Items);
        int macca = Macca;
        foreach (var f in fallen)
        {
            macca += f.Purse;
            foreach (int item in f.Presents.Where(i => i > 0))
                if (items.ContainsKey(item) || items.Count < 6) items[item] = items.GetValueOrDefault(item) + 1;
        }
        return this with { Macca = macca, Items = items };
    }

    /// <summary>Quello che si è preso parlando: un conto a parte (gestore +0x1B4), col livello più alto fra quelli con cui si è parlato (0x003CFB78).</summary>
    public int Talk { get; init; }
    public int TalkLevel { get; init; }
}
