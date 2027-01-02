using Burroughs.Formats;
using System;
using System.IO;
using System.Linq;
using Godot;

namespace Burroughs.Viewer;

/// <summary>Quanta memoria tiene il gioco, e di che cosa: per trovare ciò che non si libera.</summary>
public static class Memory
{
    /// <summary>
    /// Butta ciò che nessuno usa più. Immagini e modelli stanno nella memoria di Godot, che il raccoglitore di .NET non vede: da solo aspetterebbe troppo. Si chiama a schermo
    /// nero, appena cambiata la scena.
    /// </summary>
    public static void Sweep()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
    }

    /// <summary>
    /// Mette via solo ciò che si è appena caricato, finché c'è un'immagine ferma: se no la raccolta arriva da sola qualche secondo dopo, in mezzo alla battaglia, e lì si vede
    /// (75-90 ms su un PC, 31/12). Una generazione in meno di quante ce ne sono: Mono ne ha due, .NET tre.
    /// </summary>
    public static void Tidy() => GC.Collect(GC.MaxGeneration - 1);

    public static string Told()
    {
        // Con --raccogli prima si butta tutto ciò che nessuno tiene più: quello che resta è trattenuto davvero.
        if (Viewer.Argument("raccogli") != null)
            for (int i = 0; i < 2; i++) Sweep();
        double Of(Performance.Monitor what) => Performance.GetMonitor(what);
        return $"memoria {Resident()} MB, di Godot {Of(Performance.Monitor.MemoryStatic) / 1048576:0}, di .NET {GC.GetTotalMemory(false) / 1048576} su {GC.GetGCMemoryInfo().TotalCommittedBytes / 1048576} presi; oggetti {Of(Performance.Monitor.ObjectCount)}, risorse {Of(Performance.Monitor.ObjectResourceCount)}, nodi {Of(Performance.Monitor.ObjectNodeCount)}, orfani {Of(Performance.Monitor.ObjectOrphanNodeCount)}; disegni annunciati {EnemySprite.Awaited}; video {Of(Performance.Monitor.RenderVideoMemUsed) / 1048576:0} (immagini {Of(Performance.Monitor.RenderTextureMemUsed) / 1048576:0}, modelli {Of(Performance.Monitor.RenderBufferMemUsed) / 1048576:0}), privati {System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64 / 1048576}; raccolte {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}{Strays()}";
    }

    /// <summary>I nodi che nessuno ha più nell'albero, senza i figli e contati per tipo: con --raccogli, per trovare chi li tiene.</summary>
    private static string Strays()
    {
        if (Viewer.Argument("raccogli") == null) return "";
        var all = ClassDB.ClassCallStatic("Node", "get_orphan_node_ids").AsGodotArray(); // quella di Node taglia i numeri a 32 bit
        var kinds = all.Select(id => GodotObject.InstanceFromId(id.AsUInt64()) as Node).Where(n => n != null && n.GetParent() == null).GroupBy(n => n is Node3D ? "modelli tenuti da parte" : $"{n.GetType().Name} {n.Name}".Split('@')[0].Trim() + (n.GetChildCount() > 0 ? $" ({n.GetChildCount()} figli)" : "")).OrderByDescending(g => g.Count()).Take(24);
        return $"; orfani, {all.Count}: " + string.Join(", ", kinds.Select(g => $"{g.Key} {g.Count()}"));
    }

    private static long Resident()
    {
        const string status = "/proc/self/status";
        if (!GameFiles.Exists(status)) return System.Environment.WorkingSet / 1048576;
        return File.ReadLines(status).Where(l => l.StartsWith("VmRSS")).Select(l => long.Parse(new string(l.Where(char.IsDigit).ToArray())) / 1024).FirstOrDefault();
    }
}
