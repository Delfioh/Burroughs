using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Models;

namespace Burroughs.Probe;

/// <summary>Prepara ciò che serve alla scena di battaglia del visore, e controlla nemici e collisioni di tutto il gioco.</summary>
internal static class BattleProbe
{
    public static void Run(Report report, string root, (string Full, string Name)[] files, string to)
    {
        var errors = new Dictionary<string, (int Count, string First)>();
        var textures = files.Where(f => f.Name.StartsWith("tex/stex/DevilGtix/", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(f => Path.GetFileNameWithoutExtension(f.Name), f => f.Full, StringComparer.OrdinalIgnoreCase);

        string enemies = Path.Combine(to, "battaglia", "nemici"), backdrops = Path.Combine(to, "battaglia", "fondali");
        Directory.CreateDirectory(enemies);
        Directory.CreateDirectory(backdrops);
        int read = 0, written = 0, poses = 0, several = 0, moved = 0;
        foreach (var f in Files("battle/devil/en", ".bin"))
            Try(f.Name, () =>
            {
                byte[] data = File.ReadAllBytes(f.Full);
                var enemy = NkdwFile.Parse(data);
                read++;
                poses += enemy.Poses.Count;
                if (enemy.Animations.Count != 1 || enemy.Textures.Count != 1) several++;
                if (enemy.Animations.Any(a => a.Any(k => k.X != 0 || k.Y != 0 || k.ScaleX != 100 || k.ScaleY != 100))) moved++;
                string name = Path.GetFileNameWithoutExtension(f.Name);
                if (enemy.Textures.Count == 0 || !textures.TryGetValue(enemy.Textures[0], out var texture))
                    throw new InvalidDataException("La sua texture non c'è.");
                File.WriteAllBytes(Path.Combine(enemies, name + ".png"), StexImage.Parse(File.ReadAllBytes(texture)).ToPng());
                File.WriteAllBytes(Path.Combine(enemies, name + ".bin"), data);
                written++;
            });
        report.Line($"Nemici letti: {read}, pronti con la loro texture: {written}, pose: {poses}");
        report.Line($"  con più texture o più animazioni: {several}; che si spostano o cambiano misura: {moved}");

        string tables = Path.Combine(to, "battaglia", "tabelle"), arranged = Path.Combine(to, "battaglia", "posizioni");
        Directory.CreateDirectory(tables);
        Directory.CreateDirectory(arranged);
        foreach (string name in new[] { "NKMSortIndex", "NKMBaseTable", "EncountData", "SkillData", "EventEncountData", "GuestParamData", "PlayerGrow", "GrowEventTable", "devilVoceTable", "btlGuestVoceTable", "Systematic" })
            foreach (var f in Files($"battle/{name}.tbb", "")) File.Copy(f.Full, Path.Combine(tables, name + ".tbb"), true);
        foreach (var f in Files("item/ItemTable.tbb", "")) File.Copy(f.Full, Path.Combine(tables, "ItemTable.tbb"), true);
        foreach (string name in new[] { "BTLSTAGEFOG.TBL", "MapAccessory.tbb" })
            foreach (var f in Files("battle/battle_map/" + name, "")) File.Copy(f.Full, Path.Combine(tables, name), true);
        foreach (string name in new[] { "UniteTable.tbb", "UniteTbl.bin", "InheritTable.tbb" })
            foreach (var f in Files("unite/" + name, "")) File.Copy(f.Full, Path.Combine(tables, name), true);
        foreach (var f in Files("bible/BibleCalcTable.tbb", "")) File.Copy(f.Full, Path.Combine(tables, "BibleCalcTable.tbb"), true);
        report.Line($"Tabelle copiate: {Directory.GetFiles(tables).Length}");
        // Gli script degli incontri della storia, e i demoni che si fanno avanti a parlare: il disegno grande e dove sta sullo schermo.
        string tales = Path.Combine(to, "battaglia", "storia"), speakers = Path.Combine(to, "battaglia", "parlanti");
        Directory.CreateDirectory(tales);
        Directory.CreateDirectory(speakers);
        foreach (string kind in new[] { ".bf", ".mbm", ".tbb" })
            foreach (var f in Files("battle/event/", kind)) File.Copy(f.Full, Path.Combine(tales, Path.GetFileName(f.Name)), true);
        if (Files("tex/devbu.ttd", "").FirstOrDefault().Full is { } sheet)
        {
            var parts = SpriteTable.Parse(File.ReadAllBytes(sheet));
            File.Copy(sheet, Path.Combine(speakers, "ritagli.ttd"), true);
            if (TableProbe.Executable(root) is { } program && MotionPack.Cut(File.ReadAllBytes(program), MotionPack.Talkers) is { } moves) File.WriteAllBytes(Path.Combine(speakers, "moti.bin"), moves);
            else report.Line("Demoni che parlano da vicino: moti non trovati, restano fermi. Serve exefs/code.bin della USA 1.0");
            var done = new HashSet<int>(); // tutti: negli eventi parla anche chi non sta in nessun incontro della storia
            using var list = new StreamWriter(Path.Combine(speakers, "posti.txt"));
            for (int i = 0; i < parts.Parts.Count; i++)
                if (parts.Parts[i] is { Plain: false } p && parts.Textures[p.Texture] is ['d', 'e', 'v', 'b', 'u', .. var n] && int.TryParse(n, out int number) && done.Add(number)
                    && Files($"tex/stex/devbu/devbu{number:000}.stex", "").FirstOrDefault().Full is { } picture)
                {
                    File.WriteAllBytes(Path.Combine(speakers, $"{number:000}.png"), StexImage.Parse(File.ReadAllBytes(picture)).ToPng());
                    list.WriteLine($"{number}\t{p.OffsetX}\t{p.OffsetY}");
                }
        }
        // La schermata dei risultati: il suo script coi testi, e che cosa fa ogni caratteristica.
        string results = Path.Combine(to, "battaglia", "risultati");
        Directory.CreateDirectory(results);
        foreach (var (from, name) in new[] { ("Result.bf", "Result.bf"), ("ResultMsg.mbm", "Result.mbm"), ("ResultMsgFileName.tbb", "aiuti.tbb"), ("DevilLvUp.bf", "DevilLvUp.bf"), ("gameover/gameover.bf", "gameover.bf"),
                     ("gameover/gameover.mbm", "gameover.mbm"), ("gameover/level_event.bf", "level_event.bf"), ("gameover/level_event.mbm", "level_event.mbm") })
            foreach (var f in Files("battle/" + from, "")) File.Copy(f.Full, Path.Combine(results, name), true);
        // Che cosa dice un demone che cresce: gli stessi testi in tanti modi di parlare.
        string voices = Path.Combine(results, "demoni");
        Directory.CreateDirectory(voices);
        foreach (var f in Files("battle/Common/btlfade", ".bf")) File.Copy(f.Full, Path.Combine(results, "btlfade.bf"), true); // come svaniscono certi boss
        foreach (var f in Files("battle/DevilMsg/", ".mbm")) File.Copy(f.Full, Path.Combine(voices, Path.GetFileName(f.Name)), true);
        report.Line($"Modi di parlare dei demoni che crescono: {Directory.GetFiles(voices).Length}");
        report.Line($"Script delle battaglie: {Directory.GetFiles(tales, "*.bf").Length}; demoni che parlano da vicino: {Directory.GetFiles(speakers, "*.png").Length}");
        Effects(Files("battle/effect/", ""), Path.Combine(to, "battaglia", "effetti"), report);
        Arrangements(Files("battle/pos_arrange/", ".earg"), arranged, tables, report);
        Hordes(Files("battle/arngmt/", ".earg"), Path.Combine(to, "battaglia", "schiere"), tables, report);
        foreach (var f in Files("battle/Legion/", "")) File.Copy(f.Full, Path.Combine(to, "battaglia", "schiere", Path.GetFileName(f.Name)), true);

        int places = 0, dark = 0;
        var lights = Files("battle/battle_map/e", ".bcenv").ToDictionary(f => Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant()[1..], f => f.Full);
        foreach (var f in Files("battle/battle_map/", ".bam"))
            Try(f.Name, () =>
            {
                if (CgfxFile.Open(File.ReadAllBytes(f.Full)) is not { } scene || scene.Models.Count == 0) return;
                // Ogni fondale ha le sue luci, eNNN_MM; i cieli prendono quelle del posto in cui stanno.
                string id = Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant()[1..];
                var light = lights.TryGetValue(id, out string? lit) && CgfxFile.Open(File.ReadAllBytes(lit)) is { } environment ? StageLight.Read(environment) : null;
                if (light == null && f.Name.Contains("/b0", StringComparison.OrdinalIgnoreCase)) dark++;
                File.WriteAllBytes(Path.Combine(backdrops, Path.GetFileNameWithoutExtension(f.Name) + ".glb"), GlbWriter.Write(scene, stages: true, light: light).Data);
                places++;
            });
        report.Line($"Fondali di battaglia: {places}, senza luci proprie {dark}");
        // Come cade un nemico: un modello per ogni modo, col segnaposto al posto del suo disegno.
        string falls = Path.Combine(to, "battaglia", "morti");
        Directory.CreateDirectory(falls);
        foreach (var f in Files("battle/dead_effect/", ".bam"))
            Try(f.Name, () => { if (CgfxFile.Open(File.ReadAllBytes(f.Full)) is { Models.Count: > 0 } scene) File.WriteAllBytes(Path.Combine(falls, Path.GetFileNameWithoutExtension(f.Name)[^2..] + ".glb"), GlbWriter.Write(scene, stages: true).Data); });
        // I boss hanno le loro: tre modelli per file, uno dopo l'altro.
        foreach (var f in Files("battle/dead_effect/", ".bcmdl"))
            Try(f.Name, () =>
            {
                if (CgfxFile.Open(File.ReadAllBytes(f.Full)) is not { } scene) return;
                for (int m = 0; m < scene.Models.Count; m++) File.WriteAllBytes(Path.Combine(falls, $"{Path.GetFileNameWithoutExtension(f.Name)[^2..]}_{m + 1}.glb"), GlbWriter.Write(scene, m, stages: true).Data);
            });
        foreach (var f in Files("battle/BossDeadTable.tbb", "")) File.Copy(f.Full, Path.Combine(falls, "boss.tbb"), true);
        foreach (var f in Files("battle/devil/DeadEffectOffset.tbb", "")) File.Copy(f.Full, Path.Combine(falls, "centri.tbb"), true);
        report.Line($"Modi di cadere: {Directory.GetFiles(falls, "*.glb").Length}");

        int maps = 0, floors = 0, walls = 0;
        var flags = new SortedDictionary<uint, int>();
        foreach (var f in Files("", ".col"))
            Try(f.Name, () =>
            {
                var map = Map4File.Parse(File.ReadAllBytes(f.Full));
                maps++;
                floors += map.Floors.Count;
                walls += map.Walls.Count;
                foreach (var face in map.Floors.Concat(map.Walls)) flags[face.Flags] = flags.GetValueOrDefault(face.Flags) + 1;
            });
        report.Line($"Collisioni: {maps} mappe, {floors} facce di pavimento, {walls} di parete");
        report.Line("  byte ignoti delle facce: " + string.Join(", ", flags.OrderByDescending(x => x.Value).Take(8).Select(x => $"{x.Key:X8} in {x.Value}")));
        foreach (var (what, e) in errors.OrderByDescending(e => e.Value.Count).Take(10))
            report.Line($"  errore, {e.Count} volte: {what} (primo: {e.First})");

        IEnumerable<(string Full, string Name)> Files(string start, string end) => files.Where(f =>
            f.Name.StartsWith(start, StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(end, StringComparison.OrdinalIgnoreCase));

        void Try(string file, Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                string key = $"{e.GetType().Name}: {e.Message.Split('\n')[0]}";
                errors[key] = errors.TryGetValue(key, out var old) ? (old.Count + 1, old.First) : (1, file);
            }
        }
    }

    /// <summary>Gli effetti delle azioni, con le loro immagini: si leggono tutti, e si dice quali immagini mancano.</summary>
    private static void Effects(IEnumerable<(string Full, string Name)> files, string to, Report report)
    {
        Directory.CreateDirectory(Path.Combine(to, "tex"));
        int read = 0, wrong = 0, pictures = 0;
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var there = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in files)
        {
            string name = Path.GetFileName(f.Name);
            if (name.EndsWith(".tga", StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(f.Full, Path.Combine(to, "tex", name), true);
                there.Add(Path.GetFileNameWithoutExtension(name));
                pictures++;
            }
            else if (name.EndsWith(".eft", StringComparison.OrdinalIgnoreCase))
                try
                {
                    byte[] data = File.ReadAllBytes(f.Full);
                    foreach (var p in EffectFile.Parse(data).Layers.SelectMany(l => l.Pictures)) wanted.Add(p.Name);
                    File.WriteAllBytes(Path.Combine(to, name), data);
                    read++;
                }
                catch (InvalidDataException) { wrong++; }
        }
        report.Line($"Effetti di battaglia: {read} letti, {wrong} no; {pictures} immagini, {wanted.Count(w => !there.Contains(w))} nominate e assenti");
    }

    /// <summary>I nemici fatti di tante figure: si copiano solo le disposizioni che qualche demone usa.</summary>
    private static void Hordes(IEnumerable<(string Full, string Name)> files, string to, string tables, Report report)
    {
        string demons = Path.Combine(tables, "NKMBaseTable.tbb");
        if (!File.Exists(demons)) return;
        var used = Horde.Files(TbcrFile.Parse(File.ReadAllBytes(demons)));
        var wanted = used.OfType<string>().ToHashSet();
        Directory.CreateDirectory(to);
        int read = 0, figures = 0, most = 0;
        foreach (var f in files.Where(f => wanted.Contains(Path.GetFileName(f.Name))))
        {
            byte[] bytes = File.ReadAllBytes(f.Full);
            try
            {
                int here = Horde.Parse(bytes).Length;
                (read, figures, most) = (read + 1, figures + here, Math.Max(most, here));
                File.WriteAllBytes(Path.Combine(to, Path.GetFileName(f.Name)), bytes);
            }
            catch (InvalidDataException e) { report.Line($"  {f.Name}: {e.Message}"); }
        }
        report.Line($"Schiere: {read} lette su {wanted.Count} usate da {used.OfType<string>().Count()} demoni, {figures} figure, la più grande ne ha {most}");
    }

    /// <summary>Le posizioni dei nemici, confrontate con i gruppi. Sono nello spazio 3D.</summary>
    private static void Arrangements(IEnumerable<(string Full, string Name)> files, string to, string tables, Report report)
    {
        string encounters = Path.Combine(tables, "EncountData.tbb");
        var groups = File.Exists(encounters) ? TbcrFile.Parse(File.ReadAllBytes(encounters)).Tables[2] : default;
        int all = 0, read = 0, compared = 0, same = 0, shifted = 0;
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        var shown = new List<string>();
        foreach (var f in files)
        {
            all++;
            string name = Path.GetFileName(f.Name);
            byte[] bytes = File.ReadAllBytes(f.Full);
            File.WriteAllBytes(Path.Combine(to, name), bytes);
            Arrangement one;
            try { one = Arrangement.Parse(bytes); }
            catch (InvalidDataException e) { report.Line($"  {f.Name}: {e.Message}"); continue; }
            read++;
            if (one.OpeningShift != Vector3.Zero || one.CameraShift != Vector3.Zero) shifted++;
            foreach (var p in one.Places) { low = Vector3.Min(low, p.Position); high = Vector3.Max(high, p.Position); }
            if (!name.StartsWith("00_") || !int.TryParse(name.AsSpan(3, 4), out int id) || groups is null || id >= groups.RowCount) continue;
            var demons = Formation.Read(id, groups.Row(id)).Demons;
            compared++;
            if (one.Places.Select(p => p.Demon).SequenceEqual(demons)) same++;
            if (id is >= 121 and <= 127 or 136 or 142)
                shown.Add($"    gruppo {id} ({string.Join(" ", demons)}), telecamera {one.OpeningShift} {one.CameraShift}: " +
                    string.Join("  ", one.Places.Select(p => $"[{p.Demon} en{p.Art:000}] {p.Position}")));
        }
        if (all == 0) { report.Line("Posizioni dei nemici: nessun file"); return; }
        report.Line($"Posizioni dei nemici: {read} su {all} lette; stessi nemici in {same} gruppi su {compared}; {shifted} spostano la telecamera");
        if (read > 0) report.Line($"  estremi: da {low} a {high}");
        foreach (string line in shown) report.Line(line);
    }
}
