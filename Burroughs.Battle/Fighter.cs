using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>
/// The ailment bits, with the game's numbers. Derived from which spells the scripts use to give or remove them. <see cref="Lost"/> is the demon
/// blown away by the wind: it is not dead, but it is missing from the party and after each battle won it can come back (0x003BF1B8).
/// </summary>
public enum Ailment { Third = 3, Smirk = 4, Poison = 5, Panic = 6, Sleep = 7, Bind = 8, Sick = 9, Lost = 10 }

/// <summary>The buffs that the scripts call 0, 1 and 2 (tarukaja, rakukaja, sukukaja).</summary>
public enum Boost { Attack, Defense, Agility }

/// <summary>A combatant: what the AI and the rules look at.</summary>
public sealed class Fighter
{
    public string Name = "";
    public int Demon, Race, Level, Hp, MaxHp, Mp, MaxMp;
    public bool Enemy;
    /// <summary>The protagonist: some commands count them separately.</summary>
    public bool Hero;
    /// <summary>How many times in a hundred Death's Door leaves it at one point, if it is sick (0x00228F44).</summary>
    public int Doomed;
    /// <summary>
    /// A partner: acts on their own when the party has finished, without icons. An enemy can aim at them, but whoever hits all or at random
    /// skips them, and on their own they do not keep the battle going.
    /// </summary>
    public bool Guest;
    /// <summary>The rules for one who has to be escorted safely; null for companions and for everyone else.</summary>
    public Escort? Ward;
    /// <summary>Takes no ailments: Flynn, while he is escorting someone who protects him.</summary>
    public bool Sheltered;
    /// <summary>Strength, Dexterity, Magic, Agility, Luck.</summary>
    public int[] Stats = { 5, 5, 5, 5, 5 };
    /// <summary>Their normal attack.</summary>
    public Strike Strike = Strike.Plain;
    /// <summary>The gun attack, if they carry one; then <see cref="Strike"/> is the sword.</summary>
    public Strike? Gun;
    /// <summary>How many Press Turn icons they bring to their side.</summary>
    public int Icons = 1;
    /// <summary>One bit for each ailment.</summary>
    public int Ailments;
    /// <summary>From −3 to 3, one per <see cref="Boost"/>.</summary>
    public int[] Boosts { get; private set; } = new int[3];
    public Resistance[] Resistances = Enumerable.Repeat(new Resistance(0, 100), Resistance.Count).ToArray();
    public int[] Skills = Array.Empty<int>();
    /// <summary>Those dropped in favor of another: for the game they are still skills already seen (0x0029C084).</summary>
    public List<int> Forgotten { get; } = new();
    /// <summary>The passive skills in effect on them.</summary>
    public Passive[] Passives = Array.Empty<Passive>();
    /// <summary>How many turns each ailment has lasted, by ailment number: the more pass, the easier it is to recover (+0x9E onwards).</summary>
    public int[] Since { get; private set; } = new int[16];
    /// <summary>A copy to try an action on without doing it: its own HP, MP, ailments and buffs, the rest shared.</summary>
    internal Fighter Shadow()
    {
        var f = (Fighter)MemberwiseClone();
        (f.Boosts, f.Since) = ((int[])Boosts.Clone(), (int[])Since.Clone());
        return f;
    }
    /// <summary>Who has already used Endure in this battle. Shared with the others: see <see cref="Battlefield.Join"/>.</summary>
    internal HashSet<(bool Hero, bool Enemy, int Demon, int Which)> Endured = new();
    /// <summary>What they have just survived with: 1 Endure, 2 Enduring Soul. Cleared by whoever reports it.</summary>
    public int Held;
    public bool Charged, Concentrated, Tetrakarn, Makarakarn, Tetraja;
    /// <summary>Turns left of boosted magic: one goes when their side's turn begins (0x001FCEDC).</summary>
    public int Swollen;
    /// <summary>The bosses' wall: the element that breaks it, plus one; 0 if there is none (+0xC4).</summary>
    public int Wall;
    private int _slack;
    /// <summary>The maximum HP are already the ones enlarged for this battle.</summary>
    public bool Stretched => _slack > 0;

    /// <summary>More maximum HP until the end of the battle, only once; the HP they have stay (0x003C0154, and 0x003C1224 restores them).</summary>
    public bool Stretch(int percent)
    {
        if (Stretched || percent <= 0) return false;
        (_slack, MaxHp) = (MaxHp, MaxHp * percent / 100);
        return true;
    }
    /// <summary>The experience gained since the last level.</summary>
    public long Experience;
    /// <summary>The sheet a party demon comes from: it says how it grows.</summary>
    public Demon? Sheet { get; private init; }
    /// <summary>Points that the protagonist has earned and still has to allocate.</summary>
    public int Points;
    // HP, MP and stats without equipment or passives: what grows with levels
    private (int Hp, int Mp, int[] Stats)? _bare;
    private IReadOnlyCollection<Gear> _gear = Array.Empty<Gear>();
    /// <summary>What they are wearing.</summary>
    public IReadOnlyCollection<Gear> Worn => _gear;
    private IReadOnlyDictionary<int, Passive> _passives = new Dictionary<int, Passive>();
    // a demon's innate resistances, before the passives
    private Resistance[]? _born;
    /// <summary>How many skills they can hold. The game starts at four and unlocks up to eight.</summary>
    public int Slots = 4;
    /// <summary>The MP less that the Skill Smoother Apps make our demons pay.</summary>
    public int Thrift;
    /// <summary>The stats that grow by one more at each level, thanks to the Demon Enhancer Apps: usually none.</summary>
    public IReadOnlyList<int> Pushed = Array.Empty<int>();
    /// <summary>How many turns they will lose because Flynn distracted them by talking (0x003001E8).</summary>
    public int Distracted;
    /// <summary>How many there were when they were distracted: the sentences change.</summary>
    public int Chatting;
    /// <summary>Cannot fall: always keeps one HP (0x0030BB90).</summary>
    public bool Spared;
    /// <summary>How many actions have plainly hit them: neither weaknesses nor criticals, and a burst counts as one (counter 3, 0x003CDEC4).</summary>
    public int Struck;
    /// <summary>What has been given to them while talking: at most six things, then it starts again from the first (0x0031F4E8, 0x003235B4).</summary>
    public readonly int[] Presents = new int[6];
    public int Purse;
    private int _next;
    public void Accept(int item) { Presents[_next] = item; _next = (_next + 1) % Presents.Length; }

    /// <summary>Whether they can reach into the bag (0x00292BB8): Flynn always, a demon only with a dedicated skill. With an item, whether they can use that one (0x00394FAC).</summary>
    public bool Handles(Item? item = null) => Hero || Passives.Any(p => p.Handles != 0 && (item == null || p.Handles == item.Trade));

    /// <summary>How much a skill costs them: with discounts, never less than one (0x0029ABC0).</summary>
    /// <param name="more">Levels the skill is about to gain.</param>
    public int CostOf(Skill skill, int more = 0) => skill.MpCost == 0 || Thrift + (more == 0 ? Bonus(skill, Upgrade.Mp) : skill.Bonus(RankOf(skill.Id) + more, Upgrade.Mp)) is var less && less == 0 ? skill.MpCost : Math.Max(1, skill.MpCost - less);

    /// <summary>The level Flynn has brought his skills to (+0x44): from the second on, because the first is not written. Demons have none.</summary>
    public readonly Dictionary<int, int> Ranks = new();
    public int RankOf(int skill) => !Hero || !Skills.Contains(skill) ? 0 : Ranks.GetValueOrDefault(skill, 1);
    /// <summary>How much extra the skill's level gives.</summary>
    public int Bonus(Skill? skill, Upgrade kind) => skill == null || !Hero ? 0 : skill.Bonus(RankOf(skill.Id), kind);
    /// <summary>A demon that has already taught Flynn: it does not do it again, unless it transforms (+0x4B).</summary>
    public bool Whispered;

    /// <summary>
    /// Flynn hears a skill (0x0033428C): if he already knows it, it goes up a level, otherwise it goes in the first free slot, or in place of another.
    /// </summary>
    /// <param name="highest">How far it can go up.</param>
    /// <param name="instead">The slot to free, from 0.</param>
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

    /// <summary>The skills and levels that a whisper leaves him, slot by slot.</summary>
    public void Hear(IReadOnlyList<(int Skill, int Rank)> all)
    {
        if (all.Count == 0) return;
        Ranks.Clear();
        foreach (var (skill, rank) in all) if (rank > 1) Ranks[skill] = rank;
        Skills = all.Select(s => s.Skill).ToArray();
        Put(Skills[0], 0);
    }

    /// <summary>A skill into a slot, or at the end; HP and MP stay the same, within the new maximums.</summary>
    internal void Put(int skill, int slot)
    {
        if (slot >= 0 && slot < Skills.Length) Forgotten.Add(Skills[slot]);
        Skills = slot >= 0 && slot < Skills.Length ? Skills.Select((s, i) => i == slot ? skill : s).ToArray() : Skills.Append(skill).ToArray();
        var (hp, mp) = (Hp, Mp);
        if (Hero) Dress(_gear, _passives); else Knowing(_passives);
        (Hp, Mp) = (Math.Min(hp, MaxHp), Math.Min(mp, MaxMp));
    }

    /// <summary>The skills a demon wants to learn but has no room for: the player decides, with <see cref="Learn"/>.</summary>
    public readonly List<int> Waiting = new();
    /// <summary>The skill used in the last action, 0 if none was used.</summary>
    public int LastSkill;

    /// <summary>They have left, as a friend or by fleeing: not fallen, but no longer there.</summary>
    public bool Gone;
    /// <summary>Blown away by the wind: HP and MP stay theirs, but they are not there until they find their way back (<see cref="Straying"/>).</summary>
    public bool Astray => Has((int)Ailment.Lost);
    /// <summary>Whether they gain experience: standing, and without ailment 2 (0x002CE0C0, 0x002CE2F8, 0x0021464C). Ailment 2 is given only by the hit of demon 515, which no fusion and no encounter produce.</summary>
    public bool Learns => Standing && !Guest && !Has(2);
    /// <summary>How many battles they have been missing from (+0x600).</summary>
    public int Missed;
    /// <summary>
    /// Who went into the fusions they come from, and how many times (+0x8C, one byte per demon): the History page. The child adds up the parents' counts and adds the parents
    /// themselves, up to 255 (0x0029C7C8, 0x003C8BA8).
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
    /// <summary>Fallen, and therefore to be revived: one who has strayed is not.</summary>
    public bool Fallen => !Standing && !Astray;
    public int HpPercent => MaxHp > 0 ? Hp * 100 / MaxHp : 0;
    /// <summary>Whether with these HP the number and the bar take the danger color: a fifth of the maximum, truncated twice, and never less than one (0x00289010).</summary>
    public bool Low(int hp) => Math.Max((MaxHp << 12) / 100 * 20, 1 << 12) >= hp << 12;
    public bool Has(int ailment) => (Ailments & 1 << ailment) != 0;

    /// <summary>For the game Smirk is an ailment like the others, bit 4.</summary>
    public bool Smirking
    {
        get => Has((int)Ailment.Smirk);
        set => Ailments = value ? Ailments | 1 << (int)Ailment.Smirk : Ailments & ~(1 << (int)Ailment.Smirk);
    }

    public Resistance Against(int element) => element >= 0 && element < Resistances.Length ? Resistances[element] : new Resistance(0, 100);

    /// <summary>One who falls loses ailments and buffs.</summary>
    public void Fall()
    {
        Ailments = 0;
        Array.Clear(Since);
        Array.Clear(Boosts);
        Charged = Concentrated = Tetrakarn = Makarakarn = Tetraja = false;
        Swollen = Wall = 0;
    }

    /// <summary>
    /// A party demon, at its starting level (0x003C1CDC). HP: base + growth × level. MP: the same calculation,
    /// then 45% of it.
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
    /// Picks out the passives among its skills. For ours the game writes them into the resistances on entering battle (0x0022E4E8,
    /// 0x00337980): one who is weak to an element and learns to resist it is no longer weak. An enemy keeps the weakness.
    /// </summary>
    public Fighter Knowing(IReadOnlyDictionary<int, Passive> passives)
    {
        _passives = passives;
        Passives = Skills.Where(passives.ContainsKey).Select(s => passives[s]).ToArray();
        if (!Enemy) Resistances = Settled(_born ??= Resistances, Passives);
        if (Sheet != null) { Swell(); (Hp, Mp) = (MaxHp, MaxMp); } // growth passives apply to demons too (0x0029C950)
        return this;
    }

    /// <summary>
    /// The protagonist gets dressed (0x0029960C, 0x00253FA0). First he has his bare HP, MP and stats and his skills; each piece adds
    /// its own, then the growth passives, the accessory's included, do the rest. He ends up with full HP and MP.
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

        // only body armor and accessory have resistances: the stronger one wins, and the percentage is 100 plus the difference of that one
        var worn = new Resistance[Resistance.Count];
        for (int i = 0; i < worn.Length; i++)
        {
            worn[i] = new Resistance(0, 100);
            foreach (var g in new[] { One(GearKind.Body), One(GearKind.Accessory) })
                if (g != null && Prevails(worn[i].Kind, g.Resistances[i].Kind)) worn[i] = new Resistance(g.Resistances[i].Kind, 100 + g.Resistances[i].Percent);
        }
        const int light = 6;
        if (worn[light].Kind is not (2 or 3)) worn[light] = worn[light] with { Kind = 1 }; // Light does nothing to the protagonist
        // the accessory's one does not change the table: it acts during the battle, like the others
        Resistances = Settled(worn, own);
        return this;
    }

    /// <summary>Recomputes maximums and stats: first the bare ones, then the equipment, then the passives.</summary>
    private void Swell()
    {
        var bare = _bare ??= (MaxHp, MaxMp, Stats);
        MaxHp = Grown(bare.Hp + _gear.Sum(g => g.Hp), Passives.Sum(p => p.HpPercent));
        MaxMp = Grown(bare.Mp + _gear.Sum(g => g.Mp), Passives.Sum(p => p.MpPercent));
        Stats = bare.Stats.Select((s, i) => Math.Clamp(Math.Clamp(s + _gear.Sum(g => g.Stats[i]), 1, 999) + Passives.Sum(p => p.Stats[i]), 1, 999)).ToArray();
    }

    /// <summary>
    /// Rises to a level: new maximums, full HP and MP, no ailment. At each level a demon places five points at random according to
    /// its leanings; the protagonist keeps them aside, because the player allocates them. Measured in the original.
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
                if (points % Growth.PointsPerLevel == 1) foreach (int more in Pushed) if (stats[more] < 999) stats[more]++; // level finished (0x003C26D0)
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

    /// <summary>Learns one of the waiting skills, into the first free slot or in place of another. With no room it gives it up.</summary>
    /// <param name="instead">The slot to free, from 0.</param>
    public void Learn(int skill, int instead = -1)
    {
        if (!Waiting.Remove(skill)) return;
        if (instead >= 0 && instead < Skills.Length || Skills.Length < Slots) Put(skill, instead);
    }

    /// <summary>All stats go up by a given amount, for good: it is the gift of one who joins with the Stats Plugin App.</summary>
    public void Strengthen(int points)
    {
        var bare = _bare ??= (MaxHp, MaxMp, Stats);
        _bare = (bare.Hp, bare.Mp, bare.Stats.Select(s => Math.Clamp(s + points, 1, 999)).ToArray());
        Swell();
    }

    /// <summary>How much an incense raises (0x0031C494): three points at a time, up to 999.</summary>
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

    /// <summary>The protagonist puts a point into a stat. No per-level limit: even all into the same one (measured).</summary>
    public bool Spend(int stat)
    {
        if (Points == 0 || _bare is not { } bare || bare.Stats[stat] >= 999) return false;
        bare.Stats[stat]++;
        Points--;
        Swell();
        return true;
    }

    /// <summary>
    /// Leaves the battle. HP and MP stay as they are; of the ailments only poison and sickness remain. A fallen protagonist gets back up
    /// with 1 HP, a fallen demon stays down. Measured in the original, one ailment at a time.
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

    /// <summary>Whether a new resistance takes the place of the existing one (0x002992D8). A weakness yields to anything, draining to nothing.</summary>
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
            for (int i = 11; i < 17; i++) if ((p.Protects & 1 << i) != 0) Put(i, 1); // slot 9 stays as it is, and only the rule takes notice of it
        }
        return to;
    }

    /// <summary>What has to be written into a save: the rest is rebuilt from the game tables.</summary>
    public FighterRecord Record()
    {
        var bare = _bare ?? (MaxHp, MaxMp, Stats);
        return new(Demon, Name, Hero, Level, Experience, Hp, Mp, Ailments, Points, Slots, Skills.ToArray(), Waiting.ToArray(), bare.Hp, bare.Mp, bare.Stats.ToArray(), _gear.Select(g => g.Id).ToArray())
            { Ranks = Ranks.Select(p => new[] { p.Key, p.Value }).ToArray(), Whispered = Whispered, Missed = Missed, Lineage = Lineage.Count > 0 ? Lineage.Select(p => new[] { p.Key, p.Value }).ToArray() : null };
    }

    /// <summary>The reverse of <see cref="Record"/>.</summary>
    /// <param name="sheet">The demon's sheet; nothing for the protagonist.</param>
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

    /// <summary>The protagonist, bare: he gets dressed afterwards.</summary>
    public static Fighter Novice(string name, int level, (int Hp, int Mp) body, int[] stats, int[] skills) => new()
    {
        Name = name, Hero = true, Level = level, Hp = body.Hp, MaxHp = body.Hp, Mp = body.Mp, MaxMp = body.Mp, Skills = skills, Stats = stats, Strike = new Strike(0, 1, 1, 100, 100, 60),
        Doomed = 100, // 0x00337B00
    };

    /// <summary>Rested: full HP and MP, no ailment, and whoever had fallen is on their feet again. One who has strayed stays as they are (0x00249D6C).</summary>
    public void Rest() { if (!Astray) (Hp, Mp, Ailments) = (MaxHp, MaxMp, 0); }

    /// <summary>A partner, written out in full in their row like an enemy (0x00337F30). For the game it is demon 1201.</summary>
    public static Fighter From(GuestSheet g, string name) => new()
    {
        Name = name, Demon = 1201, Level = g.Level, Guest = true, Hp = g.Hp, MaxHp = g.Hp, Mp = g.Mp, MaxMp = g.Mp, Stats = g.Stats, Strike = g.Strike,
        Icons = 0, Resistances = g.Resistances, Doomed = g.Doomed,
    };

    /// <summary>An enemy: HP, stats, resistances and skills are written on its sheet, with no calculations (0x0023ED24).</summary>
    public static Fighter From(EnemySheet e, string name) => From(e, name, e.Skills);

    public static Fighter From(EnemySheet e, string name, int[] skills) => new()
    {
        Name = name, Demon = e.Id, Race = e.Race, Level = e.Level, Enemy = true, Hp = e.Hp, MaxHp = e.Hp, Mp = e.Mp, MaxMp = e.Mp, Stats = e.Stats, Strike = e.Strike,
        Icons = e.Icons, Resistances = e.Resistances, Doomed = e.Doomed, Skills = skills.Where(s => s != 0).ToArray(),
    };
}

/// <summary>A party member as written in a save. HP, MP and stats without equipment or passives.</summary>
public sealed record FighterRecord(int Demon, string Name, bool Hero, int Level, long Experience, int Hp, int Mp, int Ailments, int Points, int Slots,
    int[] Skills, int[] Waiting, int BareHp, int BareMp, int[] BareStats, int[] Gear)
{
    /// <summary>The levels of Flynn's skills, in pairs; nothing in older saves.</summary>
    public int[][]? Ranks { get; init; }
    public bool Whispered { get; init; }
    public int Missed { get; init; }
    /// <summary>Who went into their fusions and how many times, in pairs; nothing if not born from a fusion, and in older saves.</summary>
    public int[][]? Lineage { get; init; }
}

/// <summary>The battle as seen by whoever has to decide.</summary>
public sealed class Battlefield
{
    public readonly List<Fighter> Fighters = new();
    public readonly GameRandom Random;
    /// <summary>The turn, from 1: it goes up when the enemies have finished theirs (+0x44B4), even if they moved first.</summary>
    public int Turn = 1;
    /// <summary>The Press Turn icons of the side acting: the full ones (+0x4968) and how many in all (+0x496A).</summary>
    public int Icons, OtherIcons;
    /// <summary>The enemies moved first (+0x44A0, bit 1). The scripts look at it on the first turn.</summary>
    public bool EnemiesFirst;
    /// <summary>Someone has used 126 (+0x44A0, bit 0x400, 0x003C014C): it applies to everyone and until the end of the battle (verified in the original over four turns).</summary>
    public bool Dearer;
    /// <summary>The party caught them by surprise with the sword, on the map.</summary>
    public bool Ambushed;
    /// <summary>How many times the party has tried to escape (+0x44B6).</summary>
    public int Flights;
    /// <summary>The bookmarks the scripts leave themselves from one turn to another (+0x49BC).</summary>
    public int ScriptFlags;

    private readonly HashSet<(bool, bool, int, int)> _endured = new();

    public Battlefield(uint seed) => Random = new GameRandom(seed);

    /// <summary>
    /// They enter the battle. The game records who has used Endure by species, not by combatant (0x00337B34): of two identical
    /// enemies only the first that falls gets back up.
    /// </summary>
    public void Join(IEnumerable<Fighter> some)
    {
        foreach (var f in some) { f.Endured = _endured; Fighters.Add(f); }
    }

    /// <summary>The same battle with copies of everyone: <paramref name="of"/> says whose each one is.</summary>
    internal Battlefield Shadow(out Dictionary<Fighter, Fighter> of)
    {
        var field = new Battlefield(0) { Turn = Turn, Icons = Icons, OtherIcons = OtherIcons, EnemiesFirst = EnemiesFirst, Dearer = Dearer, Ambushed = Ambushed, Flights = Flights, ScriptFlags = ScriptFlags };
        field._endured.UnionWith(_endured);
        of = Fighters.ToDictionary(f => f, f => f.Shadow());
        field.Join(Fighters.Select(of.GetValueOrDefault)!);
        return field;
    }

    /// <summary>One party member in place of another, or into an empty place: the Swap command. With nobody new, they just leave (Fusion).</summary>
    public void Relieve(Fighter? old, Fighter? fresh)
    {
        int at = old == null ? -1 : Fighters.IndexOf(old);
        if (fresh != null) fresh.Endured = _endured;
        if (fresh == null) { if (at >= 0) Fighters.RemoveAt(at); }
        else if (at >= 0) Fighters[at] = fresh;
        else Fighters.Add(fresh);
        old?.Leave();
    }

    /// <summary>The places change all together: one leaving sheds what they had on them, even if they come straight back into another place (0x003D0F48).</summary>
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

    /// <summary>Who is standing on one side, partner included.</summary>
    public IEnumerable<Fighter> Side(bool enemies) => Fighters.Where(f => f.Enemy == enemies && f.Standing);

    /// <summary>The real party, without the partner: those who have icons and turns, and whom group hits take (0x003D11F8). If it is empty it has lost.</summary>
    public IEnumerable<Fighter> Team(bool enemies) => Side(enemies).Where(f => !f.Guest);
}
