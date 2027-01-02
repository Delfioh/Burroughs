using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;

namespace Burroughs.Play;

/// <summary>The tables needed to create and grow the party members: demons, growth, equipment and passive skills.</summary>
public sealed class Roster
{
    private readonly TblTable _demons;
    private readonly DemonName[] _names;
    private readonly int[] _looks;
    private readonly EnemySheet[] _foes;
    private readonly string[] _races;
    private readonly IReadOnlyDictionary<int, Gear> _gear;
    private readonly IReadOnlyDictionary<int, Passive> _passives;

    private readonly IReadOnlyDictionary<int, Skill> _skills;

    public Growth Growth { get; }
    /// <summary>Mutations, gifts, whispers and transformations; nothing if the probe did not copy their table.</summary>
    public Maturing? Maturing { get; init; }

    public Roster(TbcrFile demons, TbcrFile names, TbcrFile growth, TbcrFile things, TbcrFile skills)
    {
        (_demons, _names, _looks, _races) = (demons.Tables[0], GameTables.Names(names), GameTables.Pictures(demons), GameTables.Races(names));
        _foes = GameTables.Enemies(demons);
        (_figurines, _poses) = (GameTables.Figurines(demons), GameTables.Poses(demons));
        (Growth, _gear, _passives) = (Growth.Read(growth), Gear.ReadAll(things), Passive.ReadAll(skills));
        var active = skills.Tables[0];
        _skills = Enumerable.Range(0, active.RowCount).ToDictionary(i => i + 1, i => Skill.Read(i + 1, active.Row(i)));
    }

    /// <summary>The tables the probe put in a folder; nothing if one is missing.</summary>
    public static Roster? Open(string folder)
    {
        var read = new[] { "NKMBaseTable", "NKMSortIndex", "PlayerGrow", "ItemTable", "SkillData" }.Select(n => Path.Combine(folder, n + ".tbb")).ToArray();
        if (!read.All(GameFiles.Exists)) return null;
        var t = read.Select(f => TbcrFile.Parse(GameFiles.ReadAllBytes(f))).ToArray();
        string events = Path.Combine(folder, "GrowEventTable.tbb"), worth = Path.Combine(folder, "InheritTable.tbb");
        return new Roster(t[0], t[1], t[2], t[3], t[4])
        {
            Maturing = !GameFiles.Exists(events) || !GameFiles.Exists(worth) ? null : new(GrowEvents.Read(TbcrFile.Parse(GameFiles.ReadAllBytes(events))), Heirloom.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(worth)))),
        };
    }

    /// <summary>The number of a demon's picture.</summary>
    public int PictureOf(int demon) => demon >= 0 && demon < _looks.Length ? _looks[demon] : 0;

    /// <summary>How its big picture moves.</summary>
    public int PoseOf(int demon) => demon >= 0 && demon < _poses.Length ? _poses[demon] : 0;
    private readonly int[] _poses;

    private readonly Figurine[] _figurines;
    /// <summary>The figurine of its sheet; Flynn's is not among the demons.</summary>
    public Figurine FigurineOf(Fighter who) => !who.Hero && who.Demon > 0 && who.Demon < _figurines.Length ? _figurines[who.Demon] : default;

    public string NameOf(int demon) => demon >= 0 && demon < _names.Length ? _names[demon].Name : "";

    /// <summary>The number of the race, 0 if there is no such demon.</summary>
    public int KinOf(int demon) => demon > 0 && demon < _names.Length ? Demon.Read(demon, _demons.Row(demon)).Race : 0;

    public string RaceOf(int demon) => demon >= 0 && demon < _names.Length && Demon.Read(demon, _demons.Row(demon)).Race is var race && race >= 0 && race < _races.Length ? _races[race] : "";

    /// <summary>Whether a demon can teach that skill to Flynn (0x0026A9FC), and up to which level he holds it: a passive stays at the first.</summary>
    public bool Whispers(int skill) => _skills.GetValueOrDefault(skill)?.Whispers ?? _passives.GetValueOrDefault(skill)?.Whispers ?? false;
    public int Highest(int skill) => _skills.GetValueOrDefault(skill)?.Highest ?? 0;
    public Skill? SkillOf(int skill) => _skills.GetValueOrDefault(skill);
    public Gear? GearOf(int item) => _gear.GetValueOrDefault(item);

    /// <summary>Changes a piece: the previous one is taken off. HP and MP stay as they were, within the new maximums.</summary>
    /// <returns>The number of what was taken off, 0 if that slot was empty, -1 if it is not something to wear.</returns>
    public int Dress(Fighter hero, int item)
    {
        if (!_gear.TryGetValue(item, out var piece)) return -1;
        var (hp, mp, old) = (hero.Hp, hero.Mp, hero.Worn.FirstOrDefault(g => g.Kind == piece.Kind));
        hero.Dress(hero.Worn.Where(g => g != old).Append(piece).ToArray(), _passives);
        (hero.Hp, hero.Mp) = (Math.Min(hp, hero.MaxHp), Math.Min(mp, hero.MaxMp));
        return old?.Id ?? 0;
    }

    /// <summary>The sheets of the demons as enemies, by number.</summary>
    public IReadOnlyList<EnemySheet> Foes => _foes;
    /// <summary>A demon as it is when you fight against it.</summary>
    public Fighter Foe(int demon) => Fighter.From(_foes[demon], NameOf(demon));

    public Fighter Follower(int demon) => Fighter.From(Demon.Read(demon, _demons.Row(demon)), _names[demon].Name).Knowing(_passives);

    /// <summary>The story begins like this: Flynn alone, level 1, without skills. Read in the memory of the original at the first battle.</summary>
    /// <param name="clothes">What he is wearing, by item number.</param>
    public Fighter Hero(string name, IEnumerable<int> clothes)
    {
        var hero = Fighter.Novice(name, 1, Growth.Hero(1), new[] { 7, 7, 7, 7, 7 }, Array.Empty<int>());
        hero.Dress(clothes.Where(_gear.ContainsKey).Select(id => _gear[id]).ToArray(), _passives);
        return hero;
    }

    /// <summary>Flynn as a training battle wants him.</summary>
    public Fighter Hero(string name, DrillSheet sheet)
    {
        var hero = Fighter.Novice(name, sheet.Level, Growth.Hero(sheet.Level), sheet.Stats, sheet.Skills);
        hero.Dress(sheet.Gear.Where(_gear.ContainsKey).Select(id => _gear[id]).ToArray(), _passives);
        if (sheet.Hp > 0) hero.Hp = hero.MaxHp = sheet.Hp;
        if (sheet.Mp > 0) hero.Mp = hero.MaxMp = sheet.Mp;
        return hero;
    }

    public Fighter Again(FighterRecord was) => Fighter.From(was, was.Hero ? null : Demon.Read(was.Demon, _demons.Row(was.Demon)), id => _gear.GetValueOrDefault(id), _passives);
}
