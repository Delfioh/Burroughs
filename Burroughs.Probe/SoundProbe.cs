using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Probe;

/// <summary>
/// I suoni che la versione C# usa finora, com'erano (li legge CtrWave), col loro elenco: numero, volume, file. Le onde brevi e i
/// brani tutti, e tutte le voci. E i filmati, in un formato
/// che Godot sa leggere: nel gioco i due occhi sono fotogrammi alterni, qui resta il sinistro.
/// </summary>
internal static class SoundProbe
{
    public static void Run(Report report, (string Full, string Name)[] files, string to, string? ffmpeg)
    {
        string folder = Path.Combine(to, "suoni");
        string? At(string name) => files.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Full;
        if (At("snd/sdds4.bcsar") is not { } archive) { report.Line("The sound archive is missing."); return; }
        foreach (string own in new[] { "onde", "brani", "voci" }) Directory.CreateDirectory(Path.Combine(folder, own));

        var sounds = SoundArchive.Read(File.ReadAllBytes(archive));
        int waves = 0, tracks = 0;
        using (var list = new StreamWriter(Path.Combine(folder, "elenco.txt")))
            foreach (var s in sounds)
            {
                string own;
                if (s.Wave != null) { own = $"onde/{s.Number:X3}.bcwav"; File.WriteAllBytes(Path.Combine(folder, own), s.Wave); waves++; }
                else if (s.Path != null && At("snd/" + s.Path) is { } track) { own = $"brani/{s.Number:X3}.bcstm"; File.Copy(track, Path.Combine(folder, own), true); tracks++; }
                else continue;
                list.WriteLine($"{s.Number:X3}\t{s.Volume}\t{own}\t{s.Name}\t{s.Sent}");
            }

        // Le voci tutte: 337 MB. Prima erano solo quelle dei primi dodici eventi, e il resto della storia restava muto senza che nessuno se ne accorgesse.
        int spoken = 0;
        foreach (var (full, name) in files)
        {
            if (!name.StartsWith("snd/voice/", StringComparison.OrdinalIgnoreCase) || !name.EndsWith(".bcwav", StringComparison.OrdinalIgnoreCase)) continue;
            var copy = new FileInfo(Path.Combine(folder, "voci", Path.GetFileName(name)));
            if (!copy.Exists || copy.Length != new FileInfo(full).Length) File.Copy(full, copy.FullName, true);
            spoken++;
        }
        if (At("snd/voice_pan.tbl") is { } sides) File.Copy(sides, Path.Combine(folder, "voice_pan.tbl"), true);
        report.Line($"Sounds: {sounds.Count} in all; copied {waves} short waves, {tracks} tracks, {spoken} voices");

        var films = files.Where(f => f.Name.EndsWith(".moflex", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (ffmpeg == null) { report.Line($"Movies: {films.Length}, not converted (--ffmpeg is missing)"); return; }
        string screen = Path.Combine(to, "filmati");
        Directory.CreateDirectory(screen);
        int made = 0;
        films.AsParallel().WithDegreeOfParallelism(4).ForAll(f =>
        {
            string name = Path.Combine(screen, Path.GetFileNameWithoutExtension(f.Name).Replace("(3d)", "") + ".ogv"), draft = name + ".parte.ogv";
            if (File.Exists(name)) { System.Threading.Interlocked.Increment(ref made); return; }
            var how = new ProcessStartInfo(ffmpeg) { UseShellExecute = false };
            foreach (string a in new[] { "-hide_banner", "-v", "error", "-nostdin", "-y", "-i", f.Full, "-map", "0:v", "-map", "0:a", "-vf", "select='not(mod(n,2))',setpts=N/30/TB", "-r", "30",
                "-c:v", "libtheora", "-q:v", "9", "-c:a", "libvorbis", "-q:a", "6", draft }) how.ArgumentList.Add(a);
            using var work = Process.Start(how)!;
            work.WaitForExit();
            if (work.ExitCode != 0) return;
            File.Move(draft, name, true);
            System.Threading.Interlocked.Increment(ref made);
        });
        report.Line($"Movies: {made} of {films.Length} converted");
    }
}
