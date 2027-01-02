using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Burroughs.Formats;

namespace Burroughs.Probe;

internal static class TableProbe
{
    public static void Run(Report report, (string Full, string Name)[] files, string root, string to)
    {
        var tables = new Dictionary<string, TbcrFile>(StringComparer.OrdinalIgnoreCase);
        int bad = 0;
        foreach (var f in files.Where(f => f.Name.EndsWith(".tbb", StringComparison.OrdinalIgnoreCase)))
        {
            try { tables[f.Name] = TbcrFile.Parse(File.ReadAllBytes(f.Full)); }
            catch (InvalidDataException e) { if (++bad <= 5) report.Line($"  not read: {f.Name}: {e.Message}"); }
        }
        report.Line($".tbb files read: {tables.Count}, not read: {bad}");

        report.Line("Row sizes, read in the code and found in the file:");
        int same = 0;
        foreach (var k in GameTables.Known)
        {
            string found = !tables.TryGetValue(k.File, out var file) ? "file missing"
                : k.Table >= file.Tables.Count ? $"subtable missing (there are {file.Tables.Count})"
                : file.Tables[k.Table].RowSize == k.RowSize ? $"same, {file.Tables[k.Table].RowCount} rows"
                : $"DIFFERENT: {file.Tables[k.Table].RowSize}, {file.Tables[k.Table].RowCount} rows";
            if (found.StartsWith("uguale")) same++;
            report.Line($"  {k.File} [{k.Table}] {k.What}, {k.RowSize} bytes: {found}");
        }
        report.Line($"Same: {same} of {GameTables.Known.Count}");

        string folder = Path.Combine(to, "tabelle");
        Directory.CreateDirectory(folder);
        if (Find(tables, "battle/NKMBaseTable.tbb", 0, Demon.MinRow) is { } demons)
        {
            var names = Array.Empty<DemonName>();
            var races = Array.Empty<string>();
            if (tables.TryGetValue("battle/NKMSortIndex.tbb", out var index) && index.Tables.Count >= 4)
                (names, races) = (GameTables.Names(index), GameTables.Races(index));
            string Name(int id) => id < names.Length ? names[id].Name : "";
            var (good, used) = GameTables.Check(demons, (Demon d) => d.Plausible);
            report.Line($"Demons with plausible level, stats and resistances: {good} of {used}");
            Csv(Path.Combine(folder, "demoni.csv"),
                "id;nome;razza;livello;hp_base;mp_base;hp_per_livello;mp_per_livello;forza;destrezza;magia;agilita;fortuna;" +
                "fisico;pistola;fuoco;ghiaccio;elettricita;forza_el;luce;buio;abilita",
                Rows(demons).Select(i => Demon.Read(i, demons.Row(i))).Select(d =>
                    $"{d.Id};{Name(d.Id)};{(d.Race < races.Length ? races[d.Race] : d.Race)};{d.Level};{d.Hp};{d.Mp};{d.HpPerLevel};{d.MpPerLevel};{string.Join(';', d.Stats)};" +
                    $"{string.Join(';', d.Resistances)};{string.Join(' ', d.Skills.Where(s => s != 0))}"));
        }
        if (Find(tables, "battle/NKMBaseTable.tbb", 1, 0xA8) is { } enemies)
        {
            var sheets = Rows(enemies).Select(i => EnemySheet.Read(i, enemies.Row(i))).ToArray();
            report.Line($"Enemy records with plausible values: {sheets.Count(e => e.Plausible)} of {sheets.Length}");
            Csv(Path.Combine(folder, "nemici.csv"), "id;livello;pv;pm;forza;destrezza;magia;agilita;fortuna;attacco;percento;colpi;precisione;icone",
                sheets.Select(e => $"{e.Id};{e.Level};{e.Hp};{e.Mp};{string.Join(';', e.Stats)};{e.Strike.Power};{e.Strike.Percent};{e.Strike.MinHits}-{e.Strike.MaxHits};{e.Strike.Accuracy};{e.Icons}"));
        }
        FindNumbers(report, root, to);
        FindStaging(report, root, to);
        if (Find(tables, "battle/SkillData.tbb", 0, 0x31) is { } skills)
        {
            var (good, used) = GameTables.Check(skills, (Skill s) => s.Plausible);
            report.Line($"Active skills with plausible values: {good} of {used}");
            Csv(Path.Combine(folder, "abilita.csv"), "id;nome_interno;mp;tipo;bersaglio;elemento;potenza;precisione;stato;probabilita_stato",
                Rows(skills).Select(i => Skill.Read(i + 1, skills.Row(i))).Select(s =>
                    $"{s.Id};{s.Name};{s.MpCost};{s.Kind};{s.Reach};{s.Element};{s.Power};{s.Accuracy};{s.Ailment};{s.AilmentChance}"));
        }
        report.Line("Values in tabelle/demoni.csv and tabelle/abilita.csv: check them by eye against the compendium.");
    }

    /// <summary>When the hit of each action lands, with which effects and which sounds.</summary>
    private static void FindStaging(Report report, string root, string to)
    {
        string? data = new[] { root, Path.Combine(root, "romfs") }.Select(r => Path.Combine(r, "battle", "Skill2EffectData.bin")).FirstOrDefault(File.Exists);
        if (data == null || Executable(root) is not { } code || StagingBook.Read(File.ReadAllBytes(code), File.ReadAllBytes(data)) is not { } book) { report.Line("Staging of the actions: battle/Skill2EffectData.bin or the program is missing, all hits will have the same timing."); return; }
        using (var file = new StreamWriter(Path.Combine(to, "battaglia", "tabelle", "regia.txt"))) book.Save(file);
        report.Line($"Staging of the actions: {book.Count} between the party's and the enemies', {book.SoundCount} effects with their sounds");
    }

    /// <summary>Buffs and difficulty are in the program, not in the tables.</summary>
    private static void FindNumbers(Report report, string root, string to)
    {
        if (Executable(root) is not { } code) { report.Line("Battle numbers: exefs/code.bin is missing, the viewer will use estimates. Write it with smt4-extract <rom> <folder> --only code"); return; }
        if (BattleNumbers.Read(File.ReadAllBytes(code)) is not { } numbers) { report.Line("Battle numbers: not where the USA 1.0 code looks for them."); return; }
        string folder = Path.Combine(to, "battaglia", "tabelle");
        Directory.CreateDirectory(folder);
        using (var file = new StreamWriter(Path.Combine(folder, "numeri.txt"))) numbers.Save(file);
        report.Line("Battle numbers, read in the program:");
        using var text = new StringWriter();
        numbers.Save(text);
        foreach (string line in text.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)) report.Line("  " + line.TrimEnd());
    }

    /// <summary>The game's program, which smt4-extract writes next to the files. Null if it is not there.</summary>
    public static string? Executable(string root) =>
        new[] { Path.Combine(root, "exefs", "code.bin"), Path.Combine(root, "..", "exefs", "code.bin") }.FirstOrDefault(File.Exists);

    private static TblTable? Find(Dictionary<string, TbcrFile> tables, string file, int index, int minRow) =>
        tables.TryGetValue(file, out var t) && index < t.Tables.Count && t.Tables[index].RowSize >= minRow ? t.Tables[index] : null;

    private static IEnumerable<int> Rows(TblTable t) =>
        Enumerable.Range(0, t.RowCount).Where(i => t.Row(i).IndexOfAnyExcept((byte)0) >= 0);

    private static void Csv(string path, string head, IEnumerable<string> rows) =>
        File.WriteAllLines(path, rows.Prepend(head), new UTF8Encoding(true)); // with the BOM, Excel reads accented letters
}
