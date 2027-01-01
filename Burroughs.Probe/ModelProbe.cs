using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Models;
using SPICA.Formats.CtrH3D;

namespace Burroughs.Probe;

internal static class ModelProbe
{
    private sealed record Found(string Name, string Full, string Folder, int Bones, int Animations, int Triangles);

    public static void Run(Report report, (string Full, string Name)[] files, string to, string? only, int many)
    {
        var errors = new Dictionary<string, (int Count, string First)>();
        var notes = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var usable = new List<Found>();
        var heads = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var folders = new SortedDictionary<string, (int Files, int Animated)>(StringComparer.Ordinal);
        int read = 0, empty = 0, done = 0, joined = 0, converted = 0, models = 0, skinned = 0, animations = 0, animationsOnly = 0;
        var candidates = files.Where(f => f.Name.EndsWith(".bam", StringComparison.OrdinalIgnoreCase)
            || f.Name.EndsWith(".bcmdl", StringComparison.OrdinalIgnoreCase)).ToArray();
        foreach (var f in candidates)
        {
            // SPICA segnala i file che non capisce con eccezioni di ogni tipo: qui interessa contarle, non fermarsi.
            if (++done % 100 == 0) Console.WriteLine($"  ...{done} modelli su {candidates.Length}");
            H3D? scene;
            try
            {
                byte[] data = File.ReadAllBytes(f.Full);
                var parts = CgfxFile.Find(data);
                if (parts.Count > 1) joined++;
                if (parts.Count == 0)
                {
                    string head = $"\"{Report.Printable(data, 4)}\", {(data.Length < 256 ? "meno di 256 byte" : "più di 256 byte")}";
                    heads[head] = heads.GetValueOrDefault(head) + 1;
                }
                scene = CgfxFile.Open(data);
            }
            catch (Exception e) { Fail("lettura", e, f.Name); continue; }
            if (scene == null) { empty++; continue; }
            read++;
            animations += scene.SkeletalAnimations.Count;
            if (scene.Models.Count == 0) { if (scene.SkeletalAnimations.Count > 0) animationsOnly++; continue; }

            string folder = f.Name.Contains('/') ? f.Name[..f.Name.LastIndexOf('/')] : "(radice)";
            string top = string.Join('/', folder.Split('/').Take(2));
            var count = folders.GetValueOrDefault(top);
            bool moves = false;
            for (int m = 0; m < scene.Models.Count; m++)
            {
                models++;
                try
                {
                    var glb = GlbWriter.Write(scene, m, draft: true);
                    converted++;
                    if (glb.Bones > 1) skinned++;
                    foreach (string n in glb.Notes) notes[n] = notes.GetValueOrDefault(n) + 1;
                    if (m == 0 && glb.Triangles > 0) usable.Add(new Found(f.Name, f.Full, top, glb.Bones, glb.Animations, glb.Triangles));
                    if (m == 0 && glb.Animations > 0) moves = true;
                }
                catch (Exception e) { Fail("conversione", e, f.Name); }
            }
            folders[top] = (count.Files + 1, count.Animated + (moves ? 1 : 0));
        }

        report.Line($"File .bam e .bcmdl: {candidates.Length}. Letti: {read}, senza modello: {empty}, non letti: {candidates.Length - read - empty}");
        report.Line($"Modelli: {models}, convertiti in GLB: {converted}, con più di un osso: {skinned}");
        report.Line($"Animazioni scheletriche: {animations}; file con sole animazioni: {animationsOnly}; modelli che si muovono: {usable.Count(u => u.Animations > 0)}");
        if (joined > 0) report.Line($"File con più CGFX dentro: {joined}");
        foreach (var (head, n) in heads) report.Line($"  senza CGFX, {n} volte: comincia con {head}");
        foreach (var (what, e) in errors.OrderByDescending(e => e.Value.Count).Take(10))
            report.Line($"  errore, {e.Count} volte: {what} (primo: {e.First})");
        if (notes.Count > 0) report.Line("Differenze dal gioco, in quanti modelli:");
        foreach (var (note, n) in notes) report.Line($"  {n}: {note}");
        report.Line("Cartelle (file, di cui animati):");
        foreach (var (name, c) in folders) report.Line($"  {name}: {c.Files}, {c.Animated}");

        // Uno per cartella, cominciando da quelle della battaglia: servono esempi diversi, non sei volte lo stesso tipo.
        // Dentro ogni cartella prima chi si muove e ha più ossa.
        var byFolder = usable.Where(a => only == null || a.Name.Contains(only, StringComparison.OrdinalIgnoreCase))
            .GroupBy(a => a.Folder)
            .Select(g => g.OrderByDescending(a => a.Animations > 0).ThenByDescending(a => a.Bones)
                .ThenByDescending(a => a.Triangles).ThenBy(a => a.Name, StringComparer.Ordinal).ToList())
            .OrderByDescending(g => g[0].Folder.StartsWith("battle/")).ThenByDescending(g => g[0].Bones)
            .ThenBy(g => g[0].Folder, StringComparer.Ordinal).ToList();
        var chosen = new List<Found>();
        for (int turn = 0; byFolder.Any(g => g.Count > turn); turn++) chosen.AddRange(byFolder.Where(g => g.Count > turn).Select(g => g[turn]));
        if (chosen.Count == 0) { report.Line(only == null ? "Nessun modello da esportare." : $"Nessun modello con \"{only}\" nel percorso."); return; }
        string outDir = Path.Combine(to, "modelli");
        Directory.CreateDirectory(outDir);
        report.Line("Scritti in modelli/, da guardare con il visore:");
        foreach (var a in chosen.Take(many))
        {
            var glb = GlbWriter.Write(CgfxFile.Open(File.ReadAllBytes(a.Full))!);
            string name = Path.ChangeExtension(a.Name, null).Replace('/', '_') + ".glb";
            File.WriteAllBytes(Path.Combine(outDir, name), glb.Data);
            report.Line($"  {name}: {glb.Triangles} triangoli, {glb.Bones} ossa, {glb.Animations} animazioni");
        }

        void Fail(string when, Exception e, string file)
        {
            string key = $"{when}, {e.GetType().Name}: {e.Message.Split('\n')[0]}";
            errors[key] = errors.TryGetValue(key, out var old) ? (old.Count + 1, old.First) : (1, file);
        }
    }
}
