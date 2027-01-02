using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Burroughs.Formats;
using Burroughs.Models;

namespace Burroughs.Probe;

/// <summary>Prepares the city (mikado) and its rooms (npc_room): the models with lights and shots, the marks on the places, tables, scripts and texts.</summary>
internal static class CityProbe
{
    public static void Run(Report report, (string Full, string Name)[] files, string to)
    {
        string folder = Path.Combine(to, "citta");
        Directory.CreateDirectory(folder);
        string? One(string path) => files.FirstOrDefault(f => f.Name.Equals(path, StringComparison.OrdinalIgnoreCase)).Full;
        foreach (string table in new[] { "mikado/MikadoTable.tbb", "npc_room/NpcRoomTable.tbb" })
            if (One(table) is { } from) File.Copy(from, Path.Combine(folder, Path.GetFileName(table)), true);

        int scripts = 0, scenes = 0, shots = 0;
        foreach (var f in files.Where(f => new[] { "mikado/", "ones_room/" }.Any(d => f.Name.StartsWith(d, StringComparison.OrdinalIgnoreCase)) || f.Name.StartsWith("npc_room/", StringComparison.OrdinalIgnoreCase)))
        {
            string name = Path.GetFileName(f.Name).ToLowerInvariant();
            if (name.EndsWith(".bf") || name.EndsWith(".mbm")) { File.Copy(f.Full, Path.Combine(folder, Path.GetFileName(f.Name)), true); scripts++; }
            if (!name.EndsWith(".bam") || CgfxFile.Open(File.ReadAllBytes(f.Full)) is not { Models.Count: > 0 } scene) continue;
            // The marks on the places are named like the model plus the letter, and take its lights.
            string bare = name[..^4], home = new[] { "mikado_country", "mikado_castle", "akyura_park" }.FirstOrDefault(h => bare.StartsWith(h)) ?? "akyura_park";
            byte[]? air = One($"mikado/{home}.bcenv") is { } environment ? File.ReadAllBytes(environment) : null;
            var light = air != null && CgfxFile.Open(air) is { } lit ? StageLight.Read(lit, figures: false) : null;
            File.WriteAllBytes(Path.Combine(folder, bare + ".glb"), GlbWriter.Write(scene, stages: true, light: light).Data);
            scenes++;
            if (One($"mikado/{bare}.bccam") is not { } views || CgfxFile.Open(File.ReadAllBytes(views)) is not { Cameras.Count: > 0 } set) continue;
            // The first camera has no animation when there is one more: it is the starting one.
            int still = set.Cameras.Count - set.CameraAnimations.Count;
            for (int i = 0; i < set.Cameras.Count; i++)
            {
                var shot = TitleProbe.Camera(set.Cameras[i], i < still ? null : set.CameraAnimations[i - still]);
                if (air != null && StageFog.Read(air) is { } fog) shot["fog"] = new[] { fog.Color.X, fog.Color.Y, fog.Color.Z, fog.Start, fog.End };
                File.WriteAllText(Path.Combine(folder, $"{bare}_{i}.telecamera.json"), JsonSerializer.Serialize(shot));
                shots++;
            }
        }
        report.Line($"Towns: {scenes} models and signs, {shots} camera shots, {scripts} scripts and texts");
        Tavern(report, files, Path.Combine(to, "taverna"));
        string shops = Path.Combine(to, "negozi");
        Directory.CreateDirectory(shops);
        foreach (var f in files.Where(f => f.Name.StartsWith("shop/", StringComparison.OrdinalIgnoreCase))) File.Copy(f.Full, Path.Combine(shops, Path.GetFileName(f.Name)), true);
    }

    /// <summary>The terminals (terminal): the two models, the three shots, scripts and texts. Where they are is in the program.</summary>
    public static void Terminals(Report report, (string Full, string Name)[] files, string root, string to)
    {
        string folder = Path.Combine(to, "terminali");
        Directory.CreateDirectory(folder);
        byte[]? One(string name) => files.FirstOrDefault(f => f.Name.Equals("terminal/" + name, StringComparison.OrdinalIgnoreCase)).Full is { } full ? File.ReadAllBytes(full) : null;
        foreach (string name in new[] { "tmnl_scr.bf", "mes_data.mbm" }) if (One(name) is { } data) File.WriteAllBytes(Path.Combine(folder, name), data);
        var light = One("terminal.bcenv") is { } air && CgfxFile.Open(air) is { } lit ? StageLight.Read(lit, figures: false) : null;
        if (One("terminal.bcenv") is { } lamps && CgfxFile.Open(lamps) is { } on && StageLight.Read(on, figures: true) is { } figure) File.WriteAllText(Path.Combine(folder, "luci.json"), figure.ToJson().ToJsonString());
        int scenes = 0, shots = 0;
        foreach (string name in new[] { "terminal", "terminal2" })
            if (One(name + ".bam") is { } model && CgfxFile.Open(model) is { Models.Count: > 0 } scene) { File.WriteAllBytes(Path.Combine(folder, name + ".glb"), GlbWriter.Write(scene, stages: true, light: light).Data); scenes++; }
        foreach (var (name, i) in new[] { "terminal", "terminal02", "terminal03" }.Select((n, i) => (n, i)))
            if (One(name + ".bccam") is { } view && CgfxFile.Open(view) is { Cameras.Count: > 0 } set)
            {
                File.WriteAllText(Path.Combine(folder, $"ripresa_{i}.telecamera.json"), JsonSerializer.Serialize(TitleProbe.Camera(set.Cameras[0], set.CameraAnimations.Count > 0 ? set.CameraAnimations[0] : null)));
                shots++;
            }
        var spots = TableProbe.Executable(root) is { } code ? TerminalSpot.Read(File.ReadAllBytes(code)) : null;
        if (spots != null) using (var table = new StreamWriter(Path.Combine(folder, "terminali.txt"))) TerminalSpot.Save(table, spots);
        int flashes = Flashes(files, Path.Combine(folder, "lampi"));
        report.Line($"Terminali: {scenes} modelli, {shots} riprese, {flashes} lampi, {(spots == null ? "elenco non trovato: serve exefs/code.bin della USA 1.0" : $"{spots.Length} luoghi")}");
    }

    /// <summary>The four flashes of the journey, and the pictures that they want (0x001D9BC0).</summary>
    private static int Flashes((string Full, string Name)[] files, string folder)
    {
        string? Of(string name) => files.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Full;
        Directory.CreateDirectory(folder);
        int copied = 0;
        for (int i = 1; i <= 4; i++)
        {
            if (Of($"effect_editor/FLASH{i:00}.EPL") is not { } file) continue;
            File.Copy(file, Path.Combine(folder, $"flash{i:00}.epl"), true);
            copied++;
            foreach (int n in FlashFile.Read(File.ReadAllBytes(file)).Select(x => x.Picture).Distinct())
                if (Of($"effect/tex/be_{n + 1:0000}.stex") is { } image) File.WriteAllBytes(Path.Combine(folder, $"be_{n + 1:0000}.png"), StexImage.Parse(File.ReadAllBytes(image)).ToPng());
        }
        return copied;
    }

    /// <summary>Where quests are taken (quest_center): the four places with their drinkers, the scripts, who is there and the ranking.</summary>
    private static void Tavern(Report report, (string Full, string Name)[] files, string folder)
    {
        const string root = "quest_center/";
        Directory.CreateDirectory(folder);
        int copied = 0, scenes = 0, shots = 0;
        string? One(string path) => files.FirstOrDefault(f => f.Name.Equals(path, StringComparison.OrdinalIgnoreCase)).Full;
        foreach (var f in files.Where(f => f.Name.StartsWith(root, StringComparison.OrdinalIgnoreCase)))
            if (Path.GetExtension(f.Name).ToLowerInvariant() is ".bf" or ".mbm" or ".tbb") { File.Copy(f.Full, Path.Combine(folder, Path.GetFileName(f.Name).ToLowerInvariant()), true); copied++; }
        foreach (string pub in Burroughs.Events.Tavern.Scenes)
        {
            string from = $"{root}bg/{pub}/";
            var air = One(from + pub + ".bcenv") is { } lamps ? CgfxFile.Open(File.ReadAllBytes(lamps)) : null;
            var (light, aside) = air == null ? (null, null) : (StageLight.Read(air, figures: false), StageLight.Read(air, figures: true));
            foreach (var f in files.Where(f => f.Name.StartsWith(from, StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(".bam", StringComparison.OrdinalIgnoreCase)))
            {
                if (CgfxFile.Open(File.ReadAllBytes(f.Full)) is not { Models.Count: > 0 } scene) continue;
                // All the materials are in the first group of lights, the figures': here only Light_Player2, a spotlight, is on. It only shows on the glow of the
                // chosen one, which is amber and not white; the others already have full emission. Read in the file and measured in the original: (1; 0.95; 0.72)
                // is added.
                bool glows = f.Name.EndsWith("_add1.bam", StringComparison.OrdinalIgnoreCase);
                File.WriteAllBytes(Path.Combine(folder, Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant() + ".glb"), GlbWriter.Write(scene, stages: true, light: glows ? aside : light, figure: glows).Data);
                scenes++;
            }
            if (One(from + pub + ".bccam") is { } views && CgfxFile.Open(File.ReadAllBytes(views)) is { Cameras.Count: > 0 } set)
                for (int i = 0; i < set.Cameras.Count; i++, shots++)
                    File.WriteAllText(Path.Combine(folder, $"{pub}_{i}.telecamera.json"), JsonSerializer.Serialize(TitleProbe.Camera(set.Cameras[i], i < set.CameraAnimations.Count ? set.CameraAnimations[i] : null)));
        }
        report.Line($"Tavern: {scenes} models, {shots} camera shots, {copied} scripts, texts and tables");
    }
}
