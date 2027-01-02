using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Models;

namespace Burroughs.Probe;

/// <summary>Prepares the events: scripts and texts as they are, their backgrounds in PNG, and how many arguments each command wants.</summary>
internal static class EventProbe
{
    public static void Run(Report report, (string Full, string Name)[] files, string root, string to)
    {
        string folder = Path.Combine(to, "eventi"), pictures = Path.Combine(folder, "fondali");
        Directory.CreateDirectory(pictures);
        int scripts = 0, drawn = 0;
        foreach (var f in files.Where(f => f.Name.StartsWith("event/", StringComparison.OrdinalIgnoreCase)))
        {
            if (!f.Name.EndsWith(".bf", StringComparison.OrdinalIgnoreCase) && !f.Name.EndsWith(".mbm", StringComparison.OrdinalIgnoreCase)) continue;
            File.Copy(f.Full, Path.Combine(folder, Path.GetFileName(f.Name).ToLowerInvariant()), true);
            if (f.Name.EndsWith(".bf", StringComparison.OrdinalIgnoreCase)) scripts++;
        }
        foreach (var f in files.Where(f => f.Name.StartsWith("tex/stex/bg/2dbg", StringComparison.OrdinalIgnoreCase)))
        {
            File.WriteAllBytes(Path.Combine(pictures, Path.GetFileNameWithoutExtension(f.Name)[4..] + ".png"), StexImage.Parse(File.ReadAllBytes(f.Full)).ToPng());
            drawn++;
        }
        // Those who appear standing in front of the camera: same format as the enemies in battle.
        string figures = Path.Combine(folder, "figure");
        Directory.CreateDirectory(figures);
        int standing = 0;
        foreach (var f in files.Where(f => f.Name.StartsWith("event/npcgtix/", StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)))
        {
            byte[] data = File.ReadAllBytes(f.Full);
            string? drawing = NkdwFile.Parse(data).Textures.FirstOrDefault();
            if (files.FirstOrDefault(x => x.Name.Equals($"tex/stex/char/{drawing}.stex", StringComparison.OrdinalIgnoreCase)).Full is not { } skin) continue;
            string name = Path.Combine(figures, Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant());
            File.WriteAllBytes(name + ".png", StexImage.Parse(File.ReadAllBytes(skin)).ToPng());
            File.WriteAllBytes(name + ".bin", data);
            standing++;
        }
        foreach (string table in new[] { "QuestData.tbb", "SubQuestData.tbb", "SubQuestGuest.mbm" })
            if (files.FirstOrDefault(f => f.Name.Equals("event/quest/" + table, StringComparison.OrdinalIgnoreCase)).Full is { } quests) File.Copy(quests, Path.Combine(folder, table), true);
        report.Line($"Event figures: {standing}");
        Close(files, folder, report);
        string? One(string path) => files.FirstOrDefault(f => f.Name.Equals(path, StringComparison.OrdinalIgnoreCase)).Full;
        if (One("event/smoke_fade.tbl") is { } times) File.Copy(times, Path.Combine(folder, "smoke_fade.tbl"), true);
        if (One("tex/stex/event/smoke.stex") is { } smoke) File.WriteAllBytes(Path.Combine(folder, "fumo.png"), StexImage.Parse(File.ReadAllBytes(smoke)).ToPng());
        string? At(string name) => files.FirstOrDefault(f => f.Name.Equals("event/oc/" + name, StringComparison.OrdinalIgnoreCase)).Full;
        if (At("oc_loop.bam") is { } fall && CgfxFile.Open(File.ReadAllBytes(fall)) is { Models.Count: > 0 } scene)
        {
            byte[]? air = At("oc_loop.bcenv") is { } environment ? File.ReadAllBytes(environment) : null;
            var light = air != null && CgfxFile.Open(air) is { } lit ? StageLight.Read(lit, figures: true) : null;
            File.WriteAllBytes(Path.Combine(folder, "oc_loop.glb"), GlbWriter.Write(scene, stages: true, light: light, figure: true).Data);
            foreach (string name in new[] { "oc_start", "oc_loop" })
            {
                if (At(name + ".bccam") is not { } from || CgfxFile.Open(File.ReadAllBytes(from)) is not { Cameras.Count: > 0 } view) continue;
                var shot = TitleProbe.Camera(view.Cameras[0], view.CameraAnimations.FirstOrDefault());
                if (air != null && StageFog.Read(air) is { } fog) shot["fog"] = new[] { fog.Color.X, fog.Color.Y, fog.Color.Z, fog.Start, fog.End };
                File.WriteAllText(Path.Combine(folder, name + ".telecamera.json"), JsonSerializer.Serialize(shot));
            }
            report.Line($"The fall: {scene.Models[0].Meshes.Count} pieces, {scene.SkeletalAnimations.Count + scene.MaterialAnimations.Count} animations");
        }
        var commands = TableProbe.Executable(root) is { } code ? CommandTable.Read(File.ReadAllBytes(code)) : CommandTable.Load(TextReader.Null);
        using (var file = new StreamWriter(Path.Combine(folder, "comandi.txt"))) CommandTable.Save(commands, file);
        report.Line($"Events: {scripts} scripts, {drawn} backdrops, {commands.Count} native commands read in the program");
    }

    /// <summary>
    /// Close-ups: the shots (event/BustUpEvent) in the order in which the game calls them (0x0043DFD8), the pictures with their number in the family, and the two
    /// tables that say which picture is which face.
    /// </summary>
    private static void Close((string Full, string Name)[] files, string folder, Report report)
    {
        string? One(string path) => files.FirstOrDefault(f => f.Name.Equals(path, StringComparison.OrdinalIgnoreCase)).Full;
        foreach (string table in new[] { "NpcData.tbb", "BgData.tbb" })
            if (One("event/" + table) is { } from) File.Copy(from, Path.Combine(folder, table), true);
        string[] order =
        {
            "d_closeup-left-slide2", "d_closeup-right-slide", "d_follow", "d_left-slide", "d_left-slide2", "d_right-slide", "d_right-slide2", "d_roll-zoom-in", "d_roll-zoom-in2", "d_roll-zoom-out",
            "d_roll-zoom-out2", "d_zoom-in", "d_zoom-in2", "d_zoom-out", "d_zoom-out2", "s_closeup-left-slide", "s_closeup-right-slide", "s_dolly-zoom-in", "s_left-slide", "s_right-slide",
            "s_roll-zoom-in", "s_roll-zoom-out", "s_zoom-in", "s_zoom-out", "boss_closeup-zoom-in", "boss_pan-up", "boss_zoom-in", "boss_zoom-out",
        };
        var cuts = new List<CloseCut>();
        foreach (string name in order)
        {
            if (One($"event/BustUpEvent/{name}.bam") is not { } places || One($"event/BustUpEvent/{name}.bccam") is not { } eye) return;
            if (CgfxFile.Open(File.ReadAllBytes(places)) is not { Models.Count: > 0 } set || CgfxFile.Open(File.ReadAllBytes(eye)) is not { Cameras.Count: > 0 } view) return;
            cuts.Add(new(name, TitleProbe.Eyes(view.Cameras[0], view.CameraAnimations.FirstOrDefault()), new[] { "BG", "A", "B", "C" }.Select(n => TitleProbe.Way(set, n)).ToArray()));
        }
        using (var file = new BinaryWriter(File.Create(Path.Combine(folder, "primi_piani.bin")))) CloseCut.Write(file, cuts);
        int drawn = 0;
        foreach (var (family, own) in new[] { ("bustup", "busti"), ("BUSTUPCHAR", "primi_piani"), ("BUSTUPBG", "sfondi"), ("event", "evento"), ("ConnectChar2D", "collegati") })
        {
            if (One($"tex/{family}.ttd") is not { } list) continue;
            var table = SpriteTable.Parse(File.ReadAllBytes(list));
            string into = Path.Combine(folder, own);
            Directory.CreateDirectory(into);
            for (int t = 0; t < table.Textures.Count; t++)
            {
                if ((One($"tex/stex/{family}/{table.Textures[t]}.stex") ?? One($"tex/stex/{family}/{table.Textures[t]}.cmp")) is not { } image) continue;
                byte[] data = File.ReadAllBytes(image);
                File.WriteAllBytes(Path.Combine(into, $"{t:000}.png"), StexImage.Parse(Lz11.Is(data) ? Lz11.Unpack(data) : data).ToPng());
                drawn++;
            }
        }
        report.Line($"Close-ups: {cuts.Count} shots, {drawn} pictures");
    }
}
