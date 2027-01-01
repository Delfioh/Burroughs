using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;

namespace Burroughs.Probe;

/// <summary>Fa decidere ogni nemico degli incontri in tante situazioni diverse, e controlla che ciò che sceglie abbia senso.</summary>
internal static class MindProbe
{
    private const int Situations = 300;

    public static void Run(Report report, (string Full, string Name)[] files, string to)
    {
        TbcrFile? Table(string name) => files.FirstOrDefault(f => f.Name == $"battle/{name}.tbb").Full is { } path ? TbcrFile.Parse(File.ReadAllBytes(path)) : null;
        if (Table("NKMBaseTable") is not { } demons || Table("NKMSortIndex") is not { } index || Table("SkillData") is not { } skillData || Table("EncountData") is not { } encounters)
        {
            report.Line("Mancano le tabelle della battaglia.");
            return;
        }
        var names = GameTables.Names(index);
        var scripts = GameTables.Scripts(demons);
        var skills = GameTables.Skills(skillData);
        Skill? Find(int id) => id > 0 && id < skills.Length ? skills[id] : null;

        string folder = Path.Combine(to, "battaglia", "ia");
        Directory.CreateDirectory(folder);
        var byName = new Dictionary<string, Flw0File>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in files.Where(f => f.Name.StartsWith("battle/AI/", StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(".bf", StringComparison.OrdinalIgnoreCase)))
        {
            byte[] bytes = File.ReadAllBytes(f.Full);
            string name = Path.GetFileNameWithoutExtension(f.Name);
            File.WriteAllBytes(Path.Combine(folder, name.ToUpperInvariant() + ".bf"), bytes);
            byName[name] = Flw0File.Parse(bytes);
        }
        if (byName.Count == 0) { report.Line("Nessuno script."); return; }

        var known = new EnemyMind(new Battlefield(1), new Fighter(), Find).Commands;
        var missing = byName.Values.SelectMany(s => new ScriptRunner(s, known).Missing).Distinct().ToArray();
        report.Line($"Script: {byName.Count}. Comandi che non sappiamo eseguire: {(missing.Length == 0 ? "nessuno" : string.Join(" ", missing.Select(m => m.ToString("X3"))))}");

        var met = Enumerable.Range(0, encounters.Tables[2].RowCount).SelectMany(i => Formation.Read(i, encounters.Tables[2].Row(i)).Demons).Distinct()
            .Where(d => d < names.Length && d < scripts.Length).OrderBy(d => d).ToArray();
        int own = 0, used = 0, attacks = 0, others = 0, strange = 0, untargeted = 0, noScript = 0;
        var errors = new Dictionary<string, (int Count, string First)>();
        var lines = new List<string> { "id;nome;script;attacco;abilita" };
        foreach (int id in met)
        {
            if (!byName.TryGetValue(scripts[id], out var script))
            {
                noScript++;
                if (!byName.TryGetValue("tmp", out script)) continue;
            }
            var row = demons.Tables[0].Row(id).ToArray();
            var mine = GameTables.EverySkill(row);
            var chosen = new SortedDictionary<int, int>();
            int hits = 0;
            for (int i = 0; i < Situations; i++)
            {
                var (field, self) = Situation((uint)(id * 1000 + i), EnemySheet.Read(id, demons.Tables[1].Row(id)), mine, names[id].Name);
                Decision d;
                try { d = new EnemyMind(field, self, Find).Decide(script); }
                catch (Exception e) when (e is InvalidDataException or NotSupportedException)
                {
                    errors[e.Message] = errors.TryGetValue(e.Message, out var had) ? (had.Count + 1, had.First) : (1, names[id].Name);
                    continue;
                }
                if (d.Targets.Count == 0) untargeted++;
                if (d.Kind == ActionKind.Skill)
                {
                    used++;
                    chosen[d.Value] = chosen.GetValueOrDefault(d.Value) + 1;
                    if (Find(d.Value) == null) strange++;
                    if (mine.Contains(d.Value)) own++;
                }
                else if (d.Kind == ActionKind.Attack) { attacks++; hits++; }
                else others++;
            }
            lines.Add($"{id};{names[id].Name};{scripts[id]};{hits * 100 / Situations}%;" +
                string.Join(" ", chosen.OrderByDescending(c => c.Value).Select(c => $"{Find(c.Key)?.Name ?? "?"}({c.Key}) {c.Value * 100 / Situations}%")));
        }
        File.WriteAllLines(Path.Combine(to, "tabelle", "ia.csv"), lines, new System.Text.UTF8Encoding(true));
        report.Line($"Demoni degli incontri: {met.Length}, senza uno script loro: {noScript}. Ognuno ha deciso in {Situations} situazioni inventate:");
        report.Line($"  abilità {used} (di cui tra quelle del demone nelle tabelle {own}, inesistenti {strange}), attacchi {attacks}, altro {others}; senza bersaglio {untargeted}");
        foreach (var (what, e) in errors.OrderByDescending(e => e.Value.Count).Take(10)) report.Line($"  {what} {e.Count} volte, per esempio {e.First}");
        report.Line("Che cosa sceglie ognuno: tabelle/ia.csv");
    }

    /// <summary>Quattro contro alcuni, con PV, stati, potenziamenti e turno a caso.</summary>
    private static (Battlefield, Fighter) Situation(uint seed, EnemySheet demon, int[] skills, string name)
    {
        var field = new Battlefield(seed);
        var any = new Random((int)seed);
        field.Turn = any.Next(1, 8);
        (field.Icons, field.OtherIcons) = (any.Next(1, 5), any.Next(0, 3));
        Fighter Shake(Fighter f)
        {
            f.Hp = Math.Max(1, f.MaxHp * any.Next(1, 101) / 100);
            if (any.Next(5) == 0) f.Ailments = 1 << any.Next(5, 10);
            for (int i = 0; i < 3; i++) if (any.Next(3) == 0) f.Boosts[i] = any.Next(-3, 4);
            return f;
        }
        var self = Shake(Fighter.From(demon, name, skills));
        field.Fighters.Add(self);
        for (int i = any.Next(3); i > 0; i--) field.Fighters.Add(Shake(Fighter.From(demon, name, skills)));
        for (int i = 0; i < 4; i++)
            field.Fighters.Add(Shake(new Fighter { Name = $"P{i}", Hero = i == 0, Icons = 1, Level = Math.Max(1, demon.Level + any.Next(-3, 4)), MaxHp = any.Next(60, 200), Mp = any.Next(50) }));
        return (field, self);
    }
}
