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
            // SPICA reports the files that it does not understand with exceptions of every kind: here they only need counting, not stopping.
            if (++done % 100 == 0) Console.WriteLine($"  ...{done} models of {candidates.Length}");
            H3D? scene;
            try
            {
                byte[] data = File.ReadAllBytes(f.Full);
                var parts = CgfxFile.Find(data);
                if (parts.Count > 1) joined++;
                if (parts.Count == 0)
                {
                    string head = $"\"{Report.Printable(data, 4)}\", {(data.Length < 256 ? "less than 256 bytes" : "more than 256 bytes")}";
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

        report.Line($".bam and .bcmdl files: {candidates.Length}. Read: {read}, without a model: {empty}, not read: {candidates.Length - read - empty}");
        report.Line($"Models: {models}, converted to GLB: {converted}, with more than one bone: {skinned}");
        report.Line($"Skeletal animations: {animations}; files with animations only: {animationsOnly}; models that move: {usable.Count(u => u.Animations > 0)}");
        if (joined > 0) report.Line($"Files with several CGFX inside: {joined}");
        foreach (var (head, n) in heads) report.Line($"  without CGFX, {n} times: starts with {head}");
        foreach (var (what, e) in errors.OrderByDescending(e => e.Value.Count).Take(10))
            report.Line($"  error, {e.Count} times: {what} (first: {e.First})");
        if (notes.Count > 0) report.Line("Differences from the game, in how many models:");
        foreach (var (note, n) in notes) report.Line($"  {n}: {note}");
        report.Line("Folders (files, of which animated):");
        foreach (var (name, c) in folders) report.Line($"  {name}: {c.Files}, {c.Animated}");

        // One per folder, starting from the battle ones: different examples are needed, not six times the same kind. Inside each folder, first those that move and
        // have more bones.
        var byFolder = usable.Where(a => only == null || a.Name.Contains(only, StringComparison.OrdinalIgnoreCase))
            .GroupBy(a => a.Folder)
            .Select(g => g.OrderByDescending(a => a.Animations > 0).ThenByDescending(a => a.Bones)
                .ThenByDescending(a => a.Triangles).ThenBy(a => a.Name, StringComparer.Ordinal).ToList())
            .OrderByDescending(g => g[0].Folder.StartsWith("battle/")).ThenByDescending(g => g[0].Bones)
            .ThenBy(g => g[0].Folder, StringComparer.Ordinal).ToList();
        var chosen = new List<Found>();
        for (int turn = 0; byFolder.Any(g => g.Count > turn); turn++) chosen.AddRange(byFolder.Where(g => g.Count > turn).Select(g => g[turn]));
        if (chosen.Count == 0) { report.Line(only == null ? "No model to export." : $"No model with \"{only}\" in its path."); return; }
        string outDir = Path.Combine(to, "modelli");
        Directory.CreateDirectory(outDir);
        report.Line("Written to modelli/, to look at with the viewer:");
        foreach (var a in chosen.Take(many))
        {
            var glb = GlbWriter.Write(CgfxFile.Open(File.ReadAllBytes(a.Full))!);
            string name = Path.ChangeExtension(a.Name, null).Replace('/', '_') + ".glb";
            File.WriteAllBytes(Path.Combine(outDir, name), glb.Data);
            report.Line($"  {name}: {glb.Triangles} triangles, {glb.Bones} bones, {glb.Animations} animations");
        }

        void Fail(string when, Exception e, string file)
        {
            string key = $"{when}, {e.GetType().Name}: {e.Message.Split('\n')[0]}";
            errors[key] = errors.TryGetValue(key, out var old) ? (old.Count + 1, old.First) : (1, file);
        }
    }
}
