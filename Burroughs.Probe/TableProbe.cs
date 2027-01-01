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
            catch (InvalidDataException e) { if (++bad <= 5) report.Line($"  non letta: {f.Name}: {e.Message}"); }
        }
        report.Line($"File .tbb letti: {tables.Count}, non letti: {bad}");

        report.Line("Misure delle righe, lette nel codice e trovate nel file:");
        int same = 0;
        foreach (var k in GameTables.Known)
        {
            string found = !tables.TryGetValue(k.File, out var file) ? "file assente"
                : k.Table >= file.Tables.Count ? $"sottotabella assente (ce ne sono {file.Tables.Count})"
                : file.Tables[k.Table].RowSize == k.RowSize ? $"uguale, {file.Tables[k.Table].RowCount} righe"
                : $"DIVERSA: {file.Tables[k.Table].RowSize}, {file.Tables[k.Table].RowCount} righe";
            if (found.StartsWith("uguale")) same++;
            report.Line($"  {k.File} [{k.Table}] {k.What}, {k.RowSize} byte: {found}");
        }
        report.Line($"Uguali: {same} su {GameTables.Known.Count}");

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
            report.Line($"Demoni con livello, statistiche e resistenze possibili: {good} su {used}");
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
            report.Line($"Schede dei nemici con valori possibili: {sheets.Count(e => e.Plausible)} su {sheets.Length}");
            Csv(Path.Combine(folder, "nemici.csv"), "id;livello;pv;pm;forza;destrezza;magia;agilita;fortuna;attacco;percento;colpi;precisione;icone",
                sheets.Select(e => $"{e.Id};{e.Level};{e.Hp};{e.Mp};{string.Join(';', e.Stats)};{e.Strike.Power};{e.Strike.Percent};{e.Strike.MinHits}-{e.Strike.MaxHits};{e.Strike.Accuracy};{e.Icons}"));
        }
        FindNumbers(report, root, to);
        FindStaging(report, root, to);
        if (Find(tables, "battle/SkillData.tbb", 0, 0x31) is { } skills)
        {
            var (good, used) = GameTables.Check(skills, (Skill s) => s.Plausible);
            report.Line($"Abilità attive con valori possibili: {good} su {used}");
            Csv(Path.Combine(folder, "abilita.csv"), "id;nome_interno;mp;tipo;bersaglio;elemento;potenza;precisione;stato;probabilita_stato",
                Rows(skills).Select(i => Skill.Read(i + 1, skills.Row(i))).Select(s =>
                    $"{s.Id};{s.Name};{s.MpCost};{s.Kind};{s.Reach};{s.Element};{s.Power};{s.Accuracy};{s.Ailment};{s.AilmentChance}"));
        }
        report.Line("Valori in tabelle/demoni.csv e tabelle/abilita.csv: si controllano a occhio con il compendio.");
    }

    /// <summary>Quando arriva il colpo di ogni azione, con quali effetti e quali suoni.</summary>
    private static void FindStaging(Report report, string root, string to)
    {
        string? data = new[] { root, Path.Combine(root, "romfs") }.Select(r => Path.Combine(r, "battle", "Skill2EffectData.bin")).FirstOrDefault(File.Exists);
        if (data == null || Executable(root) is not { } code || StagingBook.Read(File.ReadAllBytes(code), File.ReadAllBytes(data)) is not { } book) { report.Line("Regia delle azioni: manca battle/Skill2EffectData.bin o il programma, i colpi avranno tutti lo stesso tempo."); return; }
        using (var file = new StreamWriter(Path.Combine(to, "battaglia", "tabelle", "regia.txt"))) book.Save(file);
        report.Line($"Regia delle azioni: {book.Count} fra nostre e loro, {book.SoundCount} effetti con i loro suoni");
    }

    /// <summary>Potenziamenti e difficoltà stanno nel programma, non nelle tabelle.</summary>
    private static void FindNumbers(Report report, string root, string to)
    {
        if (Executable(root) is not { } code) { report.Line("Numeri della battaglia: manca exefs/code.bin, il visore userà delle stime. Lo scrive smt4-extract <rom> <cartella> --only code"); return; }
        if (BattleNumbers.Read(File.ReadAllBytes(code)) is not { } numbers) { report.Line("Numeri della battaglia: non dove li cerca il codice USA 1.0."); return; }
        string folder = Path.Combine(to, "battaglia", "tabelle");
        Directory.CreateDirectory(folder);
        using (var file = new StreamWriter(Path.Combine(folder, "numeri.txt"))) numbers.Save(file);
        report.Line("Numeri della battaglia, letti nel programma:");
        using var text = new StringWriter();
        numbers.Save(text);
        foreach (string line in text.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)) report.Line("  " + line.TrimEnd());
    }

    /// <summary>Il programma del gioco, che smt4-extract scrive accanto ai file. Null se non c'è.</summary>
    public static string? Executable(string root) =>
        new[] { Path.Combine(root, "exefs", "code.bin"), Path.Combine(root, "..", "exefs", "code.bin") }.FirstOrDefault(File.Exists);

    private static TblTable? Find(Dictionary<string, TbcrFile> tables, string file, int index, int minRow) =>
        tables.TryGetValue(file, out var t) && index < t.Tables.Count && t.Tables[index].RowSize >= minRow ? t.Tables[index] : null;

    private static IEnumerable<int> Rows(TblTable t) =>
        Enumerable.Range(0, t.RowCount).Where(i => t.Row(i).IndexOfAnyExcept((byte)0) >= 0);

    private static void Csv(string path, string head, IEnumerable<string> rows) =>
        File.WriteAllLines(path, rows.Prepend(head), new UTF8Encoding(true)); // col BOM Excel legge gli accenti
}
