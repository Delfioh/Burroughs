using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Burroughs.Models;

namespace Burroughs.Probe;

/// <summary>
/// Prepares the Cathedral of Shadows in three dimensions: the room, those who enter, and the rites with two, three and four demons, each with its camera
/// (camp/jakyou*).
/// </summary>
internal static class RiteProbe
{
    public static void Run(Report report, (string Full, string Name)[] files, string to)
    {
        var all = files.Where(f => f.Name.StartsWith("camp/jakyou", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (all.Length == 0) return;
        string folder = Path.Combine(to, "rito");
        Directory.CreateDirectory(folder);
        string? At(string name) => all.FirstOrDefault(f => f.Name.Equals("camp/" + name, StringComparison.OrdinalIgnoreCase)).Full;
        var air = At("jakyou.bcenv") is { } environment ? File.ReadAllBytes(environment) : null;
        var lit = air != null && CgfxFile.Open(air) is { } around ? StageLight.Read(around, figures: true, split: true) : null;
        int scenes = 0, shots = 0;
        foreach (var (full, name) in all.Where(f => f.Name.EndsWith(".bam", StringComparison.OrdinalIgnoreCase)))
        {
            if (CgfxFile.Open(File.ReadAllBytes(full)) is not { } scene || scene.Models.Count == 0) continue;
            File.WriteAllBytes(Path.Combine(folder, Path.GetFileNameWithoutExtension(name) + ".glb"), GlbWriter.Write(scene, stages: true, light: lit, figure: true).Data);
            scenes++;
        }
        foreach (var (full, name) in all.Where(f => f.Name.EndsWith(".bccam", StringComparison.OrdinalIgnoreCase)))
        {
            if (CgfxFile.Open(File.ReadAllBytes(full)) is not { } scene || scene.Cameras.Count == 0) continue;
            var shot = TitleProbe.Camera(scene.Cameras[0], scene.CameraAnimations.FirstOrDefault());
            if (air != null && StageFog.Read(air) is { } fog) shot["fog"] = new[] { fog.Color.X, fog.Color.Y, fog.Color.Z, fog.Start, fog.End };
            File.WriteAllText(Path.Combine(folder, Path.GetFileNameWithoutExtension(name) + ".telecamera.json"), JsonSerializer.Serialize(shot));
            shots++;
        }
        report.Line($"Ritual: {scenes} scenes and {shots} cameras");
    }
}
