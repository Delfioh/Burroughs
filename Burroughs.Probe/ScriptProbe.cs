using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Burroughs.Formats;

namespace Burroughs.Probe;

internal static class ScriptProbe
{
    public static void Run(Report report, (string Full, string Name)[] files, string to)
    {
        var all = new ScriptCensus();
        var groups = new SortedDictionary<string, ScriptCensus>(StringComparer.Ordinal);
        var errors = new Dictionary<string, (int Count, string First)>();
        var labels = new SortedDictionary<int, int>();
        int big = 0, messages = 0;
        foreach (var f in files.Where(f => f.Name.EndsWith(".bf", StringComparison.OrdinalIgnoreCase)))
        {
            Flw0File script;
            try { script = Flw0File.Parse(File.ReadAllBytes(f.Full)); }
            catch (InvalidDataException e)
            {
                errors[e.Message] = errors.TryGetValue(e.Message, out var old) ? (old.Count + 1, old.First) : (1, f.Name);
                continue;
            }
            all.Add(script);
            string[] parts = f.Name.Split('/');
            // battle/AI (i nemici) e battle/event (le scene) sono lavori diversi: si contano a parte.
            string group = parts.Length == 1 ? "(radice)" : parts[0] == "battle" && parts.Length > 2 ? $"battle/{parts[1]}" : parts[0];
            if (!groups.TryGetValue(group, out var census)) groups[group] = census = new ScriptCensus();
            census.Add(script);
            labels[script.LabelSize] = labels.GetValueOrDefault(script.LabelSize) + 1;
            if (script.BigEndian) big++;
            if (script.EmbeddedMessageBytes > 0) messages++;
        }

        report.Line($"Script .bf letti: {all.Scripts}, non letti: {errors.Values.Sum(e => e.Count)}");
        foreach (var (message, e) in errors.OrderByDescending(e => e.Value.Count).Take(8))
            report.Line($"  {e.Count} volte: {message} (primo: {e.First})");
        if (all.Scripts == 0) return;
        report.Line($"Procedure: {all.Procedures}, istruzioni: {all.Instructions}");
        report.Line($"Etichette per misura: {string.Join(", ", labels.Select(l => $"{l.Key} byte in {l.Value}"))}; " +
            $"big endian: {big}; con testi incorporati: {messages}");
        report.Line($"Comandi nativi usati davvero: {all.Calls.Count} (il gioco ne registra {ScriptCensus.NativeCommands})");
        foreach (var (name, c) in groups)
        {
            var steps = c.Path();
            int At(int percent) => steps.First(p => p.Scripts * 100L >= c.Scripts * (long)percent).Commands;
            report.Line($"  {name}: {c.Scripts} script, {c.Calls.Count} comandi diversi (metà degli script con {At(50)}, il 90% con {At(90)})");
        }

        report.Line("Quanti comandi servono perché gli script girino per intero:");
        var path = all.Path();
        foreach (int percent in new[] { 10, 25, 50, 75, 90, 100 })
        {
            var step = path.First(p => p.Scripts * 100L >= all.Scripts * (long)percent);
            report.Line($"  {percent}% degli script: {step.Commands} comandi");
        }
        report.Line("I 60 comandi usati da più script (numero: script, chiamate):");
        foreach (var row in all.ByUse().Take(60).Chunk(6))
            report.Line("  " + string.Join("  ", row.Select(c => $"{c.Command:X3}: {c.Scripts}, {c.Calls}")));

        File.WriteAllLines(Path.Combine(to, "comandi.csv"),
            all.ByUse().Select(c => $"{c.Command:X4};{c.Scripts};{c.Calls};" +
                string.Join(' ', groups.Where(g => g.Value.Calls.ContainsKey(c.Command)).Select(g => g.Key)))
                .Prepend("comando;script;chiamate;cartelle"), new UTF8Encoding(true));
    }
}
