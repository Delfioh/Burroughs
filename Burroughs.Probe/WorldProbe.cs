using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Burroughs.Formats;
using Burroughs.Models;

namespace Burroughs.Probe;

/// <summary>
/// The overworld (map/L001, L002, L003): it goes among the places with the number that it has in the game, 101, 102 and 103, so the viewer loads it like any zone.
/// The model is made of tiles: for every zone a single one is joined, with those that are switched on there.
/// </summary>
internal static class WorldProbe
{
    public static void Run(Report report, (string Full, string Name)[] files, string root, string to)
    {
        string places = Path.Combine(to, "luoghi");
        Directory.CreateDirectory(places);
        string? File_(string name) => files.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Full;
        var code = TableProbe.Executable(root) is { } program ? File.ReadAllBytes(program) : Array.Empty<byte>();
        if (code.Length == 0) report.Line("exefs/code.bin is missing: in Tokyo every tile will show in every area.");
        for (int map = WorldRegion.First; map <= WorldRegion.Last; map++)
        {
            int number = map - 100;
            string folder = $"map/L{number:000}/";
            if (File_($"{folder}L{number:000}_div.bcmdl") is not { } whole || CgfxFile.Open(File.ReadAllBytes(whole)) is not { Models.Count: > 0 } world)
            {
                report.Line($"World {map}: the model is missing or does not open.");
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
                // Number ten is walls for the camera only, number 99 is not loaded by anyone.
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
            report.Line($"World {map}: {pieces.Length} tiles in {shown} areas, {moving} moving pieces");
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
        report.Line($"World tokens: {tokens} of 4 (Flynn, the enemies, those of the story, the boat)");
    }
}
