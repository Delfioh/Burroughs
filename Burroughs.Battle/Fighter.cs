using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>
/// I bit degli stati alterati, con i numeri del gioco. Ricavati da quali magie gli script usano per darli o toglierli. <see cref="Lost"/> è il demone
/// spazzato via dal vento: non è morto, ma manca dalla squadra e a ogni battaglia vinta può tornare (0x003BF1B8). Qui si dà, e ancora non fa niente.
/// </summary>
public enum Ailment { Third = 3, Smirk = 4, Poison = 5, Panic = 6, Sleep = 7, Bind = 8, Sick = 9, Lost = 10 }

/// <summary>I potenziamenti che gli script chiamano 0, 1 e 2 (tarukaja, rakukaja, sukukaja).</summary>
public enum Boost { Attack, Defense, Agility }

/// <summary>Chi combatte: ciò che guardano l'IA e le regole.</summary>
public sealed class Fighter
{
    public string Name = "";
    public int Demon, Race, Level, Hp, MaxHp, Mp, MaxMp;
    public bool Enemy;
    /// <summary>Il protagonista: alcuni comandi lo contano a parte.</summary>
    public bool Hero;
    /// <summary>Quante volte su cento Death's Door lo lascia a un punto, se è malato (0x00228F44).</summary>
    public int Doomed;
    /// <summary>
    /// Un ospite: agisce da solo quando la squadra ha finito, senza icone. Un nemico può mirare a lui, ma chi colpisce tutti o a caso
    /// lo salta, e da solo non tiene in piedi la battaglia.
    /// </summary>
    public bool Guest;
    /// <summary>Le regole di chi va portato sano e salvo; null per i compagni e per tutti gli altri.</summary>
    public Escort? Ward;
    /// <summary>Non prende stati alterati: Flynn, finché porta qualcuno che lo protegge.</summary>
    public bool Sheltered;
    /// <summary>Forza, Destrezza, Magia, Agilità, Fortuna.</summary>
    public int[] Stats = { 5, 5, 5, 5, 5 };
    /// <summary>Il suo attacco normale.</summary>
    public Strike Strike = Strike.Plain;
    /// <summary>L'attacco con la pistola, se ne porta una; allora <see cref="Strike"/> è la spada.</summary>
    public Strike? Gun;
    /// <summary>Quante icone Press Turn porta alla sua squadra.</summary>
    public int Icons = 1;
    /// <summary>Un bit per ogni stato alterato.</summary>
    public int Ailments;
    /// <summary>Da −3 a 3, uno per <see cref="Boost"/>.</summary>
    public int[] Boosts { get; private set; } = new int[3];
    public Resistance[] Resistances = Enumerable.Repeat(new Resistance(0, 100), Resistance.Count).ToArray();
    public int[] Skills = Array.Empty<int>();
    /// <summary>Quelle che ha lasciato per un'altra: per il gioco restano abilità già viste (0x0029C084).</summary>
    public List<int> Forgotten { get; } = new();
    /// <summary>Le abilità passive che ha addosso.</summary>
    public Passive[] Passives = Array.Empty<Passive>();
    /// <summary>Da quanti turni ha ogni stato, per numero di stato: più passano, più è facile guarire (+0x9E e seguenti).</summary>
    public int[] Since { get; private set; } = new int[16];
    /// <summary>Una copia su cui provare un'azione senza farla: PV, PM, stati e potenziamenti suoi, il resto in comune.</summary>
    internal Fighter Shadow()
    {
        var f = (Fighter)MemberwiseClone();
        (f.Boosts, f.Since) = ((int[])Boosts.Clone(), (int[])Since.Clone());
        return f;
    }
    /// <summary>Chi ha già usato Endure in questa battaglia. Lo divide con gli altri: vedi <see cref="Battlefield.Join"/>.</summary>
    internal HashSet<(bool Hero, bool Enemy, int Demon, int Which)> Endured = new();
    /// <summary>Con che cosa si è appena salvato: 1 Endure, 2 Enduring Soul. Lo azzera chi lo racconta.</summary>
    public int Held;
    public bool Charged, Concentrated, Tetrakarn, Makarakarn, Tetraja;
    /// <summary>Turni che restano alla magia accresciuta: ne va via uno quando comincia il turno della sua parte (0x001FCEDC).</summary>
    public int Swollen;
    /// <summary>Il muro dei boss: l'elemento che lo rompe, più uno; 0 se non c'è (+0xC4).</summary>
    public int Wall;
    private int _slack;
    /// <summary>I PV massimi sono già quelli allargati per questa battaglia.</summary>
    public bool Stretched => _slack > 0;

    /// <summary>Più PV massimi fino a fine battaglia, una volta sola; quelli che ha restano (0x003C0154, e 0x003C1224 li rimette).</summary>
    public bool Stretch(int percent)
    {
        if (Stretched || percent <= 0) return false;
        (_slack, MaxHp) = (MaxHp, MaxHp * percent / 100);
        return true;
    }
    /// <summary>L'esperienza presa dall'ultimo livello in poi.</summary>
    public long Experience;
    /// <summary>La scheda da cui viene un demone della squadra: dice come cresce.</summary>
    public Demon? Sheet { get; private init; }
    /// <summary>Punti che il protagonista ha guadagnato e deve ancora distribuire.</summary>
    public int Points;
    // PV, PM e statistiche senza vestiti né passive: ciò che cresce con i livelli
    private (int Hp, int Mp, int[] Stats)? _bare;
    private IReadOnlyCollection<Gear> _gear = Array.Empty<Gear>();
    /// <summary>Ciò che ha indosso.</summary>
    public IReadOnlyCollection<Gear> Worn => _gear;
    private IReadOnlyDictionary<int, Passive> _passives = new Dictionary<int, Passive>();
    // le resistenze di nascita di un demone, prima delle passive
    private Resistance[]? _born;
    /// <summary>Quante abilità può tenere. Il gioco comincia da quattro e ne sblocca fino a otto.</summary>
    public int Slots = 4;
    /// <summary>I PM in meno che le App Skill Smoother fanno pagare ai nostri demoni.</summary>
    public int Thrift;
    /// <summary>Le statistiche che a ogni livello crescono di uno in più, per le App Demon Enhancer: di solito nessuna.</summary>
    public IReadOnlyList<int> Pushed = Array.Empty<int>();
    /// <summary>Quanti turni perderà perché Flynn l'ha distratto parlando (0x003001E8).</summary>
    public int Distracted;
    /// <summary>Quanti erano quando l'hanno distratto: le frasi cambiano.</summary>
    public int Chatting;
    /// <summary>Non può cadere: gli resta sempre un PV (0x0030BB90).</summary>
    public bool Spared;
    /// <summary>Quante azioni l'hanno colpito e basta: né debolezze né critici, e una raffica vale uno (contatore 3, 0x003CDEC4).</summary>
    public int Struck;
    /// <summary>Che cosa gli si è dato parlandogli: al massimo sei cose, poi si ricomincia dalla prima (0x0031F4E8, 0x003235B4).</summary>
    public readonly int[] Presents = new int[6];
    public int Purse;
    private int _next;
    public void Accept(int item) { Presents[_next] = item; _next = (_next + 1) % Presents.Length; }

    /// <summary>Se può metter mano alla borsa (0x00292BB8): Flynn sempre, un demone solo con un'abilità apposta. Con un oggetto, se può usare quello (0x00394FAC).</summary>
    public bool Handles(Item? item = null) => Hero || Passives.Any(p => p.Handles != 0 && (item == null || p.Handles == item.Trade));

    /// <summary>Quanto gli costa un'abilità: con gli sconti, mai meno di uno (0x0029ABC0).</summary>
    /// <param name="more">Livelli che sta per guadagnare.</param>
    public int CostOf(Skill skill, int more = 0) => skill.MpCost == 0 || Thrift + (more == 0 ? Bonus(skill, Upgrade.Mp) : skill.Bonus(RankOf(skill.Id) + more, Upgrade.Mp)) is var less && less == 0 ? skill.MpCost : Math.Max(1, skill.MpCost - less);

    /// <summary>A che livello Flynn ha portato le sue abilità (+0x44): dal secondo in poi, perché il primo non si scrive. I demoni non ne hanno.</summary>
    public readonly Dictionary<int, int> Ranks = new();
    public int RankOf(int skill) => !Hero || !Skills.Contains(skill) ? 0 : Ranks.GetValueOrDefault(skill, 1);
    /// <summary>Quanto il livello dell'abilità gli dà in più.</summary>
    public int Bonus(Skill? skill, Upgrade kind) => skill == null || !Hero ? 0 : skill.Bonus(RankOf(skill.Id), kind);
    /// <summary>Un demone che ha già insegnato a Flynn: non lo rifà, a meno che non si trasformi (+0x4B).</summary>
    public bool Whispered;

    /// <summary>
    /// Flynn ascolta un'abilità (0x0033428C): se la sa già sale di un livello, se no va nel primo posto libero, o al posto di un'altra.
    /// </summary>
    /// <param name="highest">Fin dove può salire.</param>
    /// <param name="instead">La casella da liberare, da 0.</param>
    public bool Hear(int skill, int highest, int instead = -1)
    {
        if (Skills.Contains(skill))
        {
            if (RankOf(skill) >= highest) return false;
            Ranks[skill] = RankOf(skill) + 1;
            return true;
        }
        if (instead >= 0 && instead < Skills.Length) Ranks.Remove(Skills[instead]);
        else if (Skills.Length >= Slots) return false;
        Put(skill, instead);
        return true;
    }

    /// <summary>Le abilità e i livelli che un sussurro gli lascia, casella per casella.</summary>
    public void Hear(IReadOnlyList<(int Skill, int Rank)> all)
    {
        if (all.Count == 0) return;
        Ranks.Clear();
        foreach (var (skill, rank) in all) if (rank > 1) Ranks[skill] = rank;
        Skills = all.Select(s => s.Skill).ToArray();
        Put(Skills[0], 0);
    }

    /// <summary>Un'abilità in una casella, o in fondo; PV e PM restano quelli, entro i massimi nuovi.</summary>
    internal void Put(int skill, int slot)
    {
        if (slot >= 0 && slot < Skills.Length) Forgotten.Add(Skills[slot]);
        Skills = slot >= 0 && slot < Skills.Length ? Skills.Select((s, i) => i == slot ? skill : s).ToArray() : Skills.Append(skill).ToArray();
        var (hp, mp) = (Hp, Mp);
        if (Hero) Dress(_gear, _passives); else Knowing(_passives);
        (Hp, Mp) = (Math.Min(hp, MaxHp), Math.Min(mp, MaxMp));
    }

    /// <summary>Le abilità che un demone vuole imparare ma non sa dove mettere: decide chi gioca, con <see cref="Learn"/>.</summary>
    public readonly List<int> Waiting = new();
    /// <summary>L'abilità usata nell'ultima azione, 0 se non ne ha usate.</summary>
    public int LastSkill;

    /// <summary>Se n'è andato, da amico o scappando: non è caduto, ma non c'è più.</summary>
    public bool Gone;
    /// <summary>Spazzato via dal vento: PV e PM restano suoi, ma non c'è finché non ritrova la strada (<see cref="Straying"/>).</summary>
    public bool Astray => Has((int)Ailment.Lost);
    /// <summary>Se prende esperienza: in piedi, e senza lo stato 2 (0x002CE0C0, 0x002CE2F8, 0x0021464C). Il 2 lo dà solo il colpo del demone 515, che nessuna fusione e nessun incontro danno.</summary>
    public bool Learns => Standing && !Guest && !Has(2);
    /// <summary>In quante battaglie è mancato (+0x600).</summary>
    public int Missed;
    /// <summary>
    /// Chi è finito nelle fusioni da cui viene, e quante volte (+0x8C, un byte per ogni demone): la pagina History. Il figlio somma i conti dei genitori e ci aggiunge i genitori
    /// stessi, fino a 255 (0x0029C7C8, 0x003C8BA8).
    /// </summary>
    public readonly SortedDictionary<int, int> Lineage = new();
    private const int Remembered = 255;

    public void Descend(IEnumerable<Fighter> parents)
    {
        foreach (var parent in parents)
        {
            foreach (var (demon, times) in parent.Lineage) Lineage[demon] = Math.Min(Remembered, Lineage.GetValueOrDefault(demon) + times);
            Lineage[parent.Demon] = Math.Min(Remembered, Lineage.GetValueOrDefault(parent.Demon) + 1);
        }
    }
    public bool Standing => Hp > 0 && !Gone && !Astray;
    /// <summary>Caduto, e quindi da rialzare: chi si è smarrito no.</summary>
    public bool Fallen => !Standing && !Astray;
    public int HpPercent => MaxHp > 0 ? Hp * 100 / MaxHp : 0;
    /// <summary>Se con questi PV numero e barra prendono il colore del pericolo: un quinto del massimo, troncato due volte, e mai meno di uno (0x00289010).</summary>
    public bool Low(int hp) => Math.Max((MaxHp << 12) / 100 * 20, 1 << 12) >= hp << 12;
    public bool Has(int ailment) => (Ailments & 1 << ailment) != 0;

    /// <summary>Lo Smirk per il gioco è uno stato come gli altri, il bit 4.</summary>
    public bool Smirking
    {
        get => Has((int)Ailment.Smirk);
        set => Ailments = value ? Ailments | 1 << (int)Ailment.Smirk : Ailments & ~(1 << (int)Ailment.Smirk);
    }

    public Resistance Against(int element) => element >= 0 && element < Resistances.Length ? Resistances[element] : new Resistance(0, 100);

    /// <summary>Chi cade perde stati e potenziamenti.</summary>
    public void Fall()
    {
        Ailments = 0;
        Array.Clear(Since);
        Array.Clear(Boosts);
        Charged = Concentrated = Tetrakarn = Makarakarn = Tetraja = false;
        Swollen = Wall = 0;
    }

    /// <summary>
    /// Un demone della squadra, al suo livello di partenza (0x003C1CDC). PV: base + crescita × livello. PM: lo stesso conto,
    /// poi il 45%.
    /// </summary>
    public static Fighter From(Demon d, string name)
    {
        var (hp, mp) = Growth.Body(d.Level, d.Hp, d.HpPerLevel, d.Mp, d.MpPerLevel);
        return new Fighter
        {
            Sheet = d, Name = name, Demon = d.Id, Race = d.Race, Level = d.Level, Hp = hp, MaxHp = hp, Mp = mp, MaxMp = mp, Stats = d.Stats, Strike = d.Strike, Doomed = d.Doomed,
            Resistances = d.Resistances, Skills = d.Skills.Where(s => s != 0).ToArray(),
        };
    }

    /// <summary>
    /// Riconosce le passive fra le sue abilità. Per i nostri il gioco le scrive nelle resistenze entrando in battaglia (0x0022E4E8,
    /// 0x00337980): chi è debole a un elemento e impara a resistergli non è più debole. A un nemico la debolezza resta.
    /// </summary>
    public Fighter Knowing(IReadOnlyDictionary<int, Passive> passives)
    {
        _passives = passives;
        Passives = Skills.Where(passives.ContainsKey).Select(s => passives[s]).ToArray();
        if (!Enemy) Resistances = Settled(_born ??= Resistances, Passives);
        if (Sheet != null) { Swell(); (Hp, Mp) = (MaxHp, MaxMp); } // le passive di crescita valgono anche per i demoni (0x0029C950)
        return this;
    }

    /// <summary>
    /// Il protagonista si veste (0x0029960C, 0x00253FA0). Prima ha i suoi PV, PM e statistiche nudi e le sue abilità; ogni pezzo aggiunge
    /// i suoi, poi le passive di crescita, quella dell'accessorio compresa, fanno il resto. Finisce con PV e PM pieni.
    /// </summary>
    public Fighter Dress(IReadOnlyCollection<Gear> gear, IReadOnlyDictionary<int, Passive> passives)
    {
        Gear? One(GearKind kind) => gear.FirstOrDefault(g => g.Kind == kind);
        _passives = passives;
        var own = Skills.Where(passives.ContainsKey).Select(s => passives[s]).ToArray();
        Passives = own.Concat(gear.Where(g => g.Kind == GearKind.Accessory && passives.ContainsKey(g.Skill)).Select(g => passives[g.Skill])).ToArray();
        _gear = gear;
        Swell();
        (Hp, Mp) = (MaxHp, MaxMp);
        if (One(GearKind.Sword) is { } sword) Strike = sword.Strike;
        Gun = One(GearKind.Gun)?.With(One(GearKind.Bullets));

        // solo busto e accessorio hanno resistenze: vale la più forte, e la percentuale è 100 più lo scarto di quella
        var worn = new Resistance[Resistance.Count];
        for (int i = 0; i < worn.Length; i++)
        {
            worn[i] = new Resistance(0, 100);
            foreach (var g in new[] { One(GearKind.Body), One(GearKind.Accessory) })
                if (g != null && Prevails(worn[i].Kind, g.Resistances[i].Kind)) worn[i] = new Resistance(g.Resistances[i].Kind, 100 + g.Resistances[i].Percent);
        }
        const int light = 6;
        if (worn[light].Kind is not (2 or 3)) worn[light] = worn[light] with { Kind = 1 }; // al protagonista la Luce non fa niente
        // quella dell'accessorio non cambia la tabella: agisce durante la battaglia, come le altre
        Resistances = Settled(worn, own);
        return this;
    }

    /// <summary>Rifà massimi e statistiche: prima quelli nudi, poi i vestiti, poi le passive.</summary>
    private void Swell()
    {
        var bare = _bare ??= (MaxHp, MaxMp, Stats);
        MaxHp = Grown(bare.Hp + _gear.Sum(g => g.Hp), Passives.Sum(p => p.HpPercent));
        MaxMp = Grown(bare.Mp + _gear.Sum(g => g.Mp), Passives.Sum(p => p.MpPercent));
        Stats = bare.Stats.Select((s, i) => Math.Clamp(Math.Clamp(s + _gear.Sum(g => g.Stats[i]), 1, 999) + Passives.Sum(p => p.Stats[i]), 1, 999)).ToArray();
    }

    /// <summary>
    /// Sale fino a un livello: massimi nuovi, PV e PM pieni, nessuno stato. A ogni livello un demone mette cinque punti a caso secondo
    /// le sue inclinazioni; il protagonista li tiene da parte, perché li distribuisce chi gioca. Misurato in Pocky.
    /// </summary>
    public void Rise(int level, Growth rules, GameRandom dice)
    {
        if (level <= Level) return;
        var bare = _bare ?? (MaxHp, MaxMp, Stats);
        var stats = bare.Stats.ToArray();
        int before = Level, points = (level - Level) * Growth.PointsPerLevel;
        Level = level;
        if (Sheet is { } d)
        {
            for (; points > 0; points--)
            {
                if (Growth.Lean(d.Leanings, stats, dice) is >= 0 and var which) stats[which]++;
                if (points % Growth.PointsPerLevel == 1) foreach (int more in Pushed) if (stats[more] < 999) stats[more]++; // finito il livello (0x003C26D0)
            }
            var (hp, mp) = Growth.Body(level, d.Hp, d.HpPerLevel, d.Mp, d.MpPerLevel);
            _bare = (hp, mp, stats);
            Waiting.AddRange(d.Learned(before, level, Skills).Except(Waiting));
            while (Waiting.Count > 0 && Skills.Length < Slots) Learn(Waiting[0]);
        }
        else
        {
            Points += points;
            var (hp, mp) = rules.Hero(level);
            _bare = (hp, mp, stats);
        }
        Swell();
        (Hp, Mp, Ailments) = (MaxHp, MaxMp, 0);
    }

    /// <summary>Impara una delle abilità in attesa, nella prima casella libera o al posto di un'altra. Senza posto ci rinuncia.</summary>
    /// <param name="instead">La casella da liberare, da 0.</param>
    public void Learn(int skill, int instead = -1)
    {
        if (!Waiting.Remove(skill)) return;
        if (instead >= 0 && instead < Skills.Length || Skills.Length < Slots) Put(skill, instead);
    }

    /// <summary>Tutte le statistiche salgono di tanto, per sempre: è il dono di chi si unisce con l'App Stats Plugin.</summary>
    public void Strengthen(int points)
    {
        var bare = _bare ??= (MaxHp, MaxMp, Stats);
        _bare = (bare.Hp, bare.Mp, bare.Stats.Select(s => Math.Clamp(s + points, 1, 999)).ToArray());
        Swell();
    }

    /// <summary>Quanto alza un incenso (0x0031C494): tre punti alla volta, fino a 999.</summary>
    private const int Whiff = 3;
    public bool Scents(int stat) => stat >= 0 && Standing && (_bare?.Stats ?? Stats)[stat] < 999;
    public void Scent(int stat)
    {
        var bare = _bare ??= (MaxHp, MaxMp, Stats);
        var stats = bare.Stats.ToArray();
        stats[stat] = Math.Min(999, stats[stat] + Whiff);
        _bare = (bare.Hp, bare.Mp, stats);
        Swell();
    }

    /// <summary>Il protagonista mette un punto in una statistica. Nessun limite per livello: anche tutti nella stessa (misurato).</summary>
    public bool Spend(int stat)
    {
        if (Points == 0 || _bare is not { } bare || bare.Stats[stat] >= 999) return false;
        bare.Stats[stat]++;
        Points--;
        Swell();
        return true;
    }

    /// <summary>
    /// Esce dalla battaglia. PV e PM restano come sono; degli stati restano solo veleno e malattia. Il protagonista caduto si rialza
    /// con 1 PV, un demone caduto resta a terra. Misurato in Pocky, uno stato alla volta.
    /// </summary>
    public void Leave()
    {
        int kept = Astray ? 1 << (int)Ailment.Lost : Standing ? Ailments & (1 << (int)Ailment.Poison | 1 << (int)Ailment.Sick) : 0;
        Fall();
        Ailments = kept;
        LastSkill = Struck = 0;
        if (Stretched) (MaxHp, Hp, _slack) = (_slack, Math.Min(Hp, _slack), 0);
        if (Hero && Hp <= 0) Hp = 1;
    }

    private static int Grown(int value, int percent)
    {
        if (value == 0) return 0;
        int now = value * (100 + percent) / 100;
        return Math.Clamp(percent > 0 && now == value ? now + 1 : now, 1, 9999);
    }

    /// <summary>Se una resistenza nuova prende il posto di quella che c'è (0x002992D8). Una debolezza cede a tutto, assorbire a niente.</summary>
    public static bool Prevails(int old, int now) => old switch
    {
        0 => true, _ when now == 0 => false, 2 => true, 1 => now is 3 or 4, 3 => now == 4, 5 => now != 2, _ => false,
    };

    private static Resistance[] Settled(Resistance[] table, IEnumerable<Passive> passives)
    {
        var to = table.ToArray();
        void Put(int slot, int kind) { if (slot < to.Length && Prevails(to[slot].Kind, kind)) to[slot] = to[slot] with { Kind = kind }; }
        foreach (var p in passives)
        {
            if (p.Effect is >= 1 and <= 4) Put(p.Element, p.Effect switch { 1 => 5, 2 => 1, var same => same });
            for (int i = 11; i < 17; i++) if ((p.Protects & 1 << i) != 0) Put(i, 1); // la casella 9 resta com'è, e se ne accorge solo la regola
        }
        return to;
    }

    /// <summary>Ciò che va scritto in un salvataggio: il resto si rifà dalle tabelle del gioco.</summary>
    public FighterRecord Record()
    {
        var bare = _bare ?? (MaxHp, MaxMp, Stats);
        return new(Demon, Name, Hero, Level, Experience, Hp, Mp, Ailments, Points, Slots, Skills.ToArray(), Waiting.ToArray(), bare.Hp, bare.Mp, bare.Stats.ToArray(), _gear.Select(g => g.Id).ToArray())
            { Ranks = Ranks.Select(p => new[] { p.Key, p.Value }).ToArray(), Whispered = Whispered, Missed = Missed, Lineage = Lineage.Count > 0 ? Lineage.Select(p => new[] { p.Key, p.Value }).ToArray() : null };
    }

    /// <summary>Il contrario di <see cref="Record"/>.</summary>
    /// <param name="sheet">La scheda del demone; niente per il protagonista.</param>
    public static Fighter From(FighterRecord r, Demon? sheet, Func<int, Gear?> gear, IReadOnlyDictionary<int, Passive> passives)
    {
        var f = sheet != null ? From(sheet, r.Name) : Novice(r.Name, r.Level, (r.BareHp, r.BareMp), r.BareStats.ToArray(), r.Skills);
        (f.Level, f.Experience, f.Points, f.Slots, f.Skills, f._bare) = (r.Level, r.Experience, r.Points, r.Slots, r.Skills.ToArray(), (r.BareHp, r.BareMp, r.BareStats.ToArray()));
        f.Waiting.AddRange(r.Waiting);
        (f.Whispered, f.Missed) = (r.Whispered, r.Missed);
        foreach (var p in r.Ranks ?? Array.Empty<int[]>()) f.Ranks[p[0]] = p[1];
        foreach (var p in r.Lineage ?? Array.Empty<int[]>()) f.Lineage[p[0]] = p[1];
        if (sheet != null) f.Knowing(passives); else f.Dress(r.Gear.Select(gear).OfType<Gear>().ToArray(), passives);
        (f.Hp, f.Mp, f.Ailments) = (Math.Min(r.Hp, f.MaxHp), Math.Min(r.Mp, f.MaxMp), r.Ailments);
        return f;
    }

    /// <summary>Il protagonista, nudo: poi si veste.</summary>
    public static Fighter Novice(string name, int level, (int Hp, int Mp) body, int[] stats, int[] skills) => new()
    {
        Name = name, Hero = true, Level = level, Hp = body.Hp, MaxHp = body.Hp, Mp = body.Mp, MaxMp = body.Mp, Skills = skills, Stats = stats, Strike = new Strike(0, 1, 1, 100, 100, 60),
        Doomed = 100, // 0x00337B00
    };

    /// <summary>Riposato: PV e PM pieni, nessuno stato, e chi era caduto è di nuovo in piedi. Chi si è smarrito resta com'è (0x00249D6C).</summary>
    public void Rest() { if (!Astray) (Hp, Mp, Ailments) = (MaxHp, MaxMp, 0); }

    /// <summary>Un ospite, scritto per intero nella sua riga come un nemico (0x00337F30). Per il gioco è il demone 1201.</summary>
    public static Fighter From(GuestSheet g, string name) => new()
    {
        Name = name, Demon = 1201, Level = g.Level, Guest = true, Hp = g.Hp, MaxHp = g.Hp, Mp = g.Mp, MaxMp = g.Mp, Stats = g.Stats, Strike = g.Strike,
        Icons = 0, Resistances = g.Resistances, Doomed = g.Doomed,
    };

    /// <summary>Un nemico: PV, statistiche, resistenze e abilità sono scritti nella sua scheda, senza conti (0x0023ED24).</summary>
    public static Fighter From(EnemySheet e, string name) => From(e, name, e.Skills);

    public static Fighter From(EnemySheet e, string name, int[] skills) => new()
    {
        Name = name, Demon = e.Id, Race = e.Race, Level = e.Level, Enemy = true, Hp = e.Hp, MaxHp = e.Hp, Mp = e.Mp, MaxMp = e.Mp, Stats = e.Stats, Strike = e.Strike,
        Icons = e.Icons, Resistances = e.Resistances, Doomed = e.Doomed, Skills = skills.Where(s => s != 0).ToArray(),
    };
}

/// <summary>Uno della squadra come sta scritto in un salvataggio. PV, PM e statistiche senza vestiti né passive.</summary>
public sealed record FighterRecord(int Demon, string Name, bool Hero, int Level, long Experience, int Hp, int Mp, int Ailments, int Points, int Slots,
    int[] Skills, int[] Waiting, int BareHp, int BareMp, int[] BareStats, int[] Gear)
{
    /// <summary>I livelli delle abilità di Flynn, a coppie; niente nei salvataggi di prima.</summary>
    public int[][]? Ranks { get; init; }
    public bool Whispered { get; init; }
    public int Missed { get; init; }
    /// <summary>Chi è finito nelle sue fusioni e quante volte, a coppie; niente se non è nato da una fusione, e nei salvataggi di prima.</summary>
    public int[][]? Lineage { get; init; }
}

/// <summary>La battaglia vista da chi deve decidere.</summary>
public sealed class Battlefield
{
    public readonly List<Fighter> Fighters = new();
    public readonly GameRandom Random;
    /// <summary>Il turno, da 1: cresce quando i nemici hanno finito il loro (+0x44B4), anche se hanno cominciato loro.</summary>
    public int Turn = 1;
    /// <summary>Le icone Press Turn di chi agisce: quelle intere (+0x4968) e quante in tutto (+0x496A).</summary>
    public int Icons, OtherIcons;
    /// <summary>Hanno cominciato i nemici (+0x44A0, bit 1). Gli script lo guardano al primo turno.</summary>
    public bool EnemiesFirst;
    /// <summary>Qualcuno ha usato la 126 (+0x44A0, bit 0x400, 0x003C014C): vale per tutti e fino alla fine della battaglia (provato in Pocky per quattro turni).</summary>
    public bool Dearer;
    /// <summary>La squadra li ha colti di sorpresa con la spada, sulla mappa.</summary>
    public bool Ambushed;
    /// <summary>Quante volte la squadra ha provato a fuggire (+0x44B6).</summary>
    public int Flights;
    /// <summary>I segnalibri che gli script si lasciano da un turno all'altro (+0x49BC).</summary>
    public int ScriptFlags;

    private readonly HashSet<(bool, bool, int, int)> _endured = new();

    public Battlefield(uint seed) => Random = new GameRandom(seed);

    /// <summary>
    /// Entrano in battaglia. Il gioco segna chi ha usato Endure per specie, non per combattente (0x00337B34): di due nemici
    /// uguali solo il primo che cade si rialza.
    /// </summary>
    public void Join(IEnumerable<Fighter> some)
    {
        foreach (var f in some) { f.Endured = _endured; Fighters.Add(f); }
    }

    /// <summary>La stessa battaglia con le copie di tutti: <paramref name="of"/> dice di chi è ognuna.</summary>
    internal Battlefield Shadow(out Dictionary<Fighter, Fighter> of)
    {
        var field = new Battlefield(0) { Turn = Turn, Icons = Icons, OtherIcons = OtherIcons, EnemiesFirst = EnemiesFirst, Dearer = Dearer, Ambushed = Ambushed, Flights = Flights, ScriptFlags = ScriptFlags };
        field._endured.UnionWith(_endured);
        of = Fighters.ToDictionary(f => f, f => f.Shadow());
        field.Join(Fighters.Select(of.GetValueOrDefault)!);
        return field;
    }

    /// <summary>Uno della squadra al posto di un altro, o in un posto vuoto: il comando Swap. Senza nessuno di nuovo, se ne va e basta (Fusion).</summary>
    public void Relieve(Fighter? old, Fighter? fresh)
    {
        int at = old == null ? -1 : Fighters.IndexOf(old);
        if (fresh != null) fresh.Endured = _endured;
        if (fresh == null) { if (at >= 0) Fighters.RemoveAt(at); }
        else if (at >= 0) Fighters[at] = fresh;
        else Fighters.Add(fresh);
        old?.Leave();
    }

    /// <summary>I posti cambiano tutti insieme: chi esce lascia ciò che aveva addosso, anche se rientra subito in un altro posto (0x003D0F48).</summary>
    public void Relieve(IReadOnlyList<Fighter?> old, IReadOnlyList<Fighter?> fresh)
    {
        int[] at = old.Select(f => f == null ? -1 : Fighters.IndexOf(f)).ToArray();
        foreach (var f in old) f?.Leave();
        for (int i = 0; i < at.Length; i++)
        {
            if (fresh[i] is { } one) one.Endured = _endured;
            if (at[i] >= 0) Fighters[at[i]] = fresh[i]!;
            else if (fresh[i] is { } more) Fighters.Add(more);
        }
        Fighters.RemoveAll(f => f == null);
    }

    /// <summary>Chi è in piedi da una parte, ospite compreso.</summary>
    public IEnumerable<Fighter> Side(bool enemies) => Fighters.Where(f => f.Enemy == enemies && f.Standing);

    /// <summary>La squadra vera, senza l'ospite: chi ha icone e turni, e chi prendono i colpi di gruppo (0x003D11F8). Se è vuota ha perso.</summary>
    public IEnumerable<Fighter> Team(bool enemies) => Side(enemies).Where(f => !f.Guest);
}
