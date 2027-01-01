using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Burroughs.Formats;
using Burroughs.Models;

namespace Burroughs.Probe;

/// <summary>
/// La mappa del mondo (map/L001, L002, L003): finisce fra i luoghi col numero che ha nel gioco, 101, 102 e 103, così il visore la carica come una
/// zona qualunque. Il modello è a riquadri: per ogni zona se ne unisce uno solo, con quelli che lì si accendono.
/// </summary>
internal static class WorldProbe
{
    public static void Run(Report report, (string Full, string Name)[] files, string root, string to)
    {
        string places = Path.Combine(to, "luoghi");
        Directory.CreateDirectory(places);
        string? File_(string name) => files.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Full;
        var code = TableProbe.Executable(root) is { } program ? File.ReadAllBytes(program) : Array.Empty<byte>();
        if (code.Length == 0) report.Line("Manca exefs/code.bin: a Tokyo si vedranno tutti i riquadri in ogni zona.");
        for (int map = WorldRegion.First; map <= WorldRegion.Last; map++)
        {
            int number = map - 100;
            string folder = $"map/L{number:000}/";
            if (File_($"{folder}L{number:000}_div.bcmdl") is not { } whole || CgfxFile.Open(File.ReadAllBytes(whole)) is not { Models.Count: > 0 } world)
            {
                report.Line($"Mondo {map}: il modello non c'è o non si apre.");
                continue;
            }
            var light = File_($"{folder}e{number:000}.bcenv") is { } lit && CgfxFile.Open(File.ReadAllBytes(lit)) is { } environment ? StageLight.Read(environment) : null;
            var pieces = new byte[world.Models.Count][];
            Parallel.For(0, pieces.Length, i => pieces[i] = GlbWriter.Write(world, i, stages: true).Data);
            var parts = files.Where(f => f.Name.StartsWith($"{folder}a{number:000}_", StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(".col", StringComparison.OrdinalIgnoreCase))
                .Select(f => (f.Full, Part: int.TryParse(Path.GetFileNameWithoutExtension(f.Name)[5..], out int part) ? part : 0)).ToArray();
            int shown = 0;
            foreach (var (full, part) in parts)
            {
                File.Copy(full, Path.Combine(places, $"a{map:000}_{part:00}.col"), true);
                // Il dieci sono muri solo per la telecamera, il 99 non lo carica nessuno.
                if (part is 0 or >= WorldRegion.EyeWalls) continue;
                var on = WorldRegion.Lit(code, map, part, pieces.Length);
                File.WriteAllBytes(Path.Combine(places, $"m{map:000}_{part:00}.glb"), GlbJoin.Join($"m{map:000}_{part:00}", pieces.Where((_, i) => on[i]).ToArray(), light));
                shown++;
            }
            int moving = 0;
            foreach (int i in WorldRegion.Moving(code, map))
            {
                if (File_($"{folder}L{number:000}_{i:00}.bcanim") is not { } alive || CgfxFile.Open(File.ReadAllBytes(alive)) is not { Models.Count: > 0 } scene) continue;
                File.WriteAllBytes(Path.Combine(places, $"m{map:000}_vivo{i}.glb"), GlbWriter.Write(scene, stages: true, light: light).Data);
                moving++;
            }
            if (File_($"{folder}SKY{map:000}.TBL") is { } air) File.Copy(air, Path.Combine(places, $"sky{map:000}.tbl"), true);
            foreach (string kind in new[] { "bf", "mbm" })
                if (File_($"{folder}l{number:000}.{kind}") is { } script) File.Copy(script, Path.Combine(places, $"l{number:000}.{kind}"), true);
            report.Line($"Mondo {map}: {pieces.Length} riquadri in {shown} zone, {moving} pezzi che si muovono");
        }
        string herd = Path.Combine(places, "sagome");
        Directory.CreateDirectory(herd);
        int tokens = 0;
        foreach (string token in new[] { "lmap_pc", "lmap_ene", "lmap_boss", "lmap_hune" })
        {
            if (File_($"map/all/{token}.bcres") is not { } file || CgfxFile.Open(File.ReadAllBytes(file)) is not { Models.Count: > 0 } scene) continue;
            File.WriteAllBytes(Path.Combine(herd, token + ".glb"), GlbWriter.Write(scene, stages: true).Data);
            tokens++;
        }
        report.Line($"Pedine del mondo: {tokens} su 4 (Flynn, i nemici, quelli della storia, la barca)");
    }
}
