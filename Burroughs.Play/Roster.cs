using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;

namespace Burroughs.Play;

/// <summary>Le tabelle che servono a far nascere e crescere chi sta in squadra: demoni, crescita, equipaggiamento e abilità passive.</summary>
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
    /// <summary>Mutazioni, doni, sussurri e trasformazioni; niente se la sonda non ha copiato la loro tabella.</summary>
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

    /// <summary>Le tabelle che la sonda ha messo in una cartella; niente se ne manca una.</summary>
    public static Roster? Open(string folder)
    {
        var read = new[] { "NKMBaseTable", "NKMSortIndex", "PlayerGrow", "ItemTable", "SkillData" }.Select(n => Path.Combine(folder, n + ".tbb")).ToArray();
        if (!read.All(File.Exists)) return null;
        var t = read.Select(f => TbcrFile.Parse(File.ReadAllBytes(f))).ToArray();
        string events = Path.Combine(folder, "GrowEventTable.tbb"), worth = Path.Combine(folder, "InheritTable.tbb");
        return new Roster(t[0], t[1], t[2], t[3], t[4])
        {
            Maturing = !File.Exists(events) || !File.Exists(worth) ? null : new(GrowEvents.Read(TbcrFile.Parse(File.ReadAllBytes(events))), Heirloom.ReadAll(TbcrFile.Parse(File.ReadAllBytes(worth)))),
        };
    }

    /// <summary>Il numero del disegno di un demone.</summary>
    public int PictureOf(int demon) => demon >= 0 && demon < _looks.Length ? _looks[demon] : 0;

    /// <summary>Come si muove il suo disegno grande.</summary>
    public int PoseOf(int demon) => demon >= 0 && demon < _poses.Length ? _poses[demon] : 0;
    private readonly int[] _poses;

    private readonly Figurine[] _figurines;
    /// <summary>La figurina della sua scheda; quella di Flynn non è fra i demoni.</summary>
    public Figurine FigurineOf(Fighter who) => !who.Hero && who.Demon > 0 && who.Demon < _figurines.Length ? _figurines[who.Demon] : default;

    public string NameOf(int demon) => demon >= 0 && demon < _names.Length ? _names[demon].Name : "";

    /// <summary>Il numero della razza, 0 se il demone non c'è.</summary>
    public int KinOf(int demon) => demon > 0 && demon < _names.Length ? Demon.Read(demon, _demons.Row(demon)).Race : 0;

    public string RaceOf(int demon) => demon >= 0 && demon < _names.Length && Demon.Read(demon, _demons.Row(demon)).Race is var race && race >= 0 && race < _races.Length ? _races[race] : "";

    /// <summary>Se un demone può insegnare quell'abilità a Flynn (0x0026A9FC), e fino a che livello lui la porta: una passiva resta al primo.</summary>
    public bool Whispers(int skill) => _skills.GetValueOrDefault(skill)?.Whispers ?? _passives.GetValueOrDefault(skill)?.Whispers ?? false;
    public int Highest(int skill) => _skills.GetValueOrDefault(skill)?.Highest ?? 0;
    public Skill? SkillOf(int skill) => _skills.GetValueOrDefault(skill);
    public Gear? GearOf(int item) => _gear.GetValueOrDefault(item);

    /// <summary>Cambia un pezzo: quello di prima si toglie. PV e PM restano quelli che erano, entro i massimi nuovi.</summary>
    /// <returns>Il numero di ciò che si è tolto, 0 se quel posto era vuoto, -1 se non è roba da mettersi.</returns>
    public int Dress(Fighter hero, int item)
    {
        if (!_gear.TryGetValue(item, out var piece)) return -1;
        var (hp, mp, old) = (hero.Hp, hero.Mp, hero.Worn.FirstOrDefault(g => g.Kind == piece.Kind));
        hero.Dress(hero.Worn.Where(g => g != old).Append(piece).ToArray(), _passives);
        (hero.Hp, hero.Mp) = (Math.Min(hp, hero.MaxHp), Math.Min(mp, hero.MaxMp));
        return old?.Id ?? 0;
    }

    /// <summary>Le schede dei demoni da nemici, per numero.</summary>
    public IReadOnlyList<EnemySheet> Foes => _foes;
    /// <summary>Un demone com'è quando ci si batte contro.</summary>
    public Fighter Foe(int demon) => Fighter.From(_foes[demon], NameOf(demon));

    public Fighter Follower(int demon) => Fighter.From(Demon.Read(demon, _demons.Row(demon)), _names[demon].Name).Knowing(_passives);

    /// <summary>La storia comincia così: Flynn da solo, di livello 1, senza abilità. Letto nella memoria di Pocky alla prima battaglia.</summary>
    /// <param name="clothes">Che cosa ha addosso, per numero d'oggetto.</param>
    public Fighter Hero(string name, IEnumerable<int> clothes)
    {
        var hero = Fighter.Novice(name, 1, Growth.Hero(1), new[] { 7, 7, 7, 7, 7 }, Array.Empty<int>());
        hero.Dress(clothes.Where(_gear.ContainsKey).Select(id => _gear[id]).ToArray(), _passives);
        return hero;
    }

    /// <summary>Flynn come lo vuole una battaglia d'allenamento.</summary>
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
