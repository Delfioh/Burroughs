using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Burroughs.Formats;
using Burroughs.Models;

namespace Burroughs.Probe;

/// <summary>Prepara i luoghi in cui si cammina: modello con le sue luci, collisioni, nebbia e filtri. Tutti: una quarantina di mappe, centonovanta zone.</summary>
internal static class PlaceProbe
{
    private static bool Here(string name) => name.Length > 9 && name.StartsWith("map/m", StringComparison.OrdinalIgnoreCase) && name[8] == '/' && name.AsSpan(5, 3).IndexOfAnyExceptInRange('0', '9') < 0;

    public static void Run(Report report, (string Full, string Name)[] files, string root, string to)
    {
        string places = Path.Combine(to, "luoghi");
        Directory.CreateDirectory(places);
        var here = files.Where(f => Here(f.Name)).ToArray();
        int made = 0, dark = 0;
        // La scheda del Guanto (mNNN_fast) sta fra i segni, e la fa Signs.
        Parallel.ForEach(here.Where(f => f.Name.EndsWith(".bam", StringComparison.OrdinalIgnoreCase) && !f.Name.EndsWith("_fast.bam", StringComparison.OrdinalIgnoreCase)), f =>
        {
            string name = Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant();
            var lit = here.FirstOrDefault(x => x.Name.EndsWith($"/e{name[1..]}.bcenv", StringComparison.OrdinalIgnoreCase)).Full;
            if (Convert(f.Full, lit, Path.Combine(places, name + ".glb"))) Interlocked.Increment(ref made);
            if (lit == null) Interlocked.Increment(ref dark);
        });
        // Gli script delle mappe, con le loro frasi: mNNN.bf e mNNN.mbm.
        foreach (var f in here.Where(f => f.Name.Length <= 17 && (f.Name.EndsWith(".bf", StringComparison.OrdinalIgnoreCase) || f.Name.EndsWith(".mbm", StringComparison.OrdinalIgnoreCase))))
            File.Copy(f.Full, Path.Combine(places, Path.GetFileName(f.Name).ToLowerInvariant()), true);
        foreach (var f in files.Where(f => f.Name.StartsWith("map/sky/", StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(".bam", StringComparison.OrdinalIgnoreCase)))
            Convert(f.Full, null, Path.Combine(places, Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant() + ".glb"));
        int walls = 0;
        foreach (var f in here.Where(f => f.Name.EndsWith(".col", StringComparison.OrdinalIgnoreCase) || f.Name.EndsWith(".TBL", StringComparison.OrdinalIgnoreCase)))
        {
            File.Copy(f.Full, Path.Combine(places, Path.GetFileName(f.Name).ToLowerInvariant()), true);
            walls++;
        }
        int shots = 0;
        foreach (var f in here.Where(f => f.Name.EndsWith(".bccam", StringComparison.OrdinalIgnoreCase)))
        {
            if (CgfxFile.Open(File.ReadAllBytes(f.Full)) is not { Cameras.Count: > 0 } view) continue;
            File.WriteAllText(Path.Combine(places, Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant() + ".telecamera.json"),
                System.Text.Json.JsonSerializer.Serialize(TitleProbe.Camera(view.Cameras[0], view.CameraAnimations.FirstOrDefault())));
            shots++;
        }
        int filters = 0;
        foreach (var f in files.Where(f => f.Name.StartsWith("tex/stex/MAPFILTER/LAYER", StringComparison.OrdinalIgnoreCase)))
        {
            File.WriteAllBytes(Path.Combine(places, $"filtro_{Path.GetFileNameWithoutExtension(f.Name)[5..]}.png"), StexImage.Parse(Lz11.Unpack(File.ReadAllBytes(f.Full))).ToPng());
            filters++;
        }
        Dress(report, files, root, places);
        Roam(report, files, root, places);
        Signs(report, files, places);
        Mazes(report, files, root, places);
        report.Line($"Luoghi: {made} zone di {here.Select(f => f.Name[..8]).Distinct().Count()} mappe, {shots} riprese, senza luci proprie {dark}; collisioni e tabelle copiate {walls}; filtri {filters}");
    }

    /// <summary>Il protagonista: lo scheletro con le sue animazioni, tutti i vestiti, e quali vanno con quali.</summary>
    private static void Dress(Report report, (string Full, string Name)[] files, string root, string places)
    {
        string wardrobe = Path.Combine(places, "vestiti");
        Directory.CreateDirectory(wardrobe);
        int made = 0;
        var pieces = files.Where(f => (f.Name.StartsWith("player/", StringComparison.OrdinalIgnoreCase) || f.Name.StartsWith("player_arms/", StringComparison.OrdinalIgnoreCase)) && f.Name.EndsWith(".bam", StringComparison.OrdinalIgnoreCase)).ToArray();
        Parallel.ForEach(pieces, f =>
        {
            if (CgfxFile.Open(File.ReadAllBytes(f.Full)) is not { } scene || scene.Models.Count == 0) return;
            File.WriteAllBytes(Path.Combine(wardrobe, Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant() + ".glb"), GlbWriter.Write(scene, stages: true, figure: true).Data);
            Interlocked.Increment(ref made);
        });
        if (files.FirstOrDefault(f => f.Name.Equals("item/ItemTable.tbb", StringComparison.OrdinalIgnoreCase)).Full is { } items) File.Copy(items, Path.Combine(places, "ItemTable.tbb"), true);
        var fits = TableProbe.Executable(root) is { } code ? Outfit.Read(File.ReadAllBytes(code)) : null;
        if (fits != null) using (var file = new StreamWriter(Path.Combine(places, "vesti.txt"))) fits.Save(file);
        report.Line($"Protagonista: {made} pezzi su {pieces.Length}; quali vanno con quali: {(fits == null ? "non trovato" : "letto nel programma")}");
    }

    /// <summary>I nemici che si vedono in giro: le sagome, chi porta quale, dove nascono e con che regole.</summary>
    private static void Roam(Report report, (string Full, string Name)[] files, string root, string places)
    {
        string herd = Path.Combine(places, "sagome");
        Directory.CreateDirectory(herd);
        int made = 0;
        foreach (var f in files.Where(f => f.Name.StartsWith("map/all/sym", StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(".bam", StringComparison.OrdinalIgnoreCase)))
        {
            if (CgfxFile.Open(File.ReadAllBytes(f.Full)) is not { } scene || scene.Models.Count == 0) continue;
            File.WriteAllBytes(Path.Combine(herd, Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant() + ".glb"), GlbWriter.Write(scene, stages: true, figure: true).Data);
            made++;
        }
        foreach (string table in new[] { "map/all/MapEnemyTable.tbb", "map/all/MapSystemTable.tbb", "map/all/MapHaichiTable.tbb", "map/all/MapYukaTable.tbb", "map/all/mapsys_scr.bf", "map/all/mapsys_mes.mbm", "map/all/ibutu_scr.bf", "map/all/ibutu_mes.mbm", "battle/EncountData.tbb", "battle/NKMBaseTable.tbb" })
            if (files.FirstOrDefault(f => f.Name.Equals(table, StringComparison.OrdinalIgnoreCase)).Full is { } from) File.Copy(from, Path.Combine(places, Path.GetFileName(table)), true);
        var kinds = TableProbe.Executable(root) is { } code ? ProwlerKinds.Read(File.ReadAllBytes(code)) : null;
        if (kinds != null) using (var file = new StreamWriter(Path.Combine(places, "sagome.txt"))) kinds.Save(file);
        var names = TableProbe.Executable(root) is { } program ? ZoneName.Read(File.ReadAllBytes(program)) : Array.Empty<ZoneName>();
        using (var file = new StreamWriter(Path.Combine(places, "zone.txt"))) ZoneName.Save(names, file);
        if (TableProbe.Executable(root) is { } whole && DomainNames.Read(File.ReadAllBytes(whole)) is { } domains)
            using (var file = new StreamWriter(Path.Combine(places, "dominii.txt"))) domains.Save(file);
        report.Line($"Nomi delle zone: {names.Count}, letti nel programma");
        report.Line($"Nemici sulla mappa: {made} sagome; chi porta quale: {(kinds == null ? "non trovato" : $"{kinds.All.Count} tipi, letti nel programma")}");
    }

    /// <summary>Ciò che il gioco mette sopra la mappa: il bollo di chi ti ha visto, i segni delle porte, i cubi del colpo di spada.</summary>
    private static void Signs(Report report, (string Full, string Name)[] files, string places)
    {
        string signs = Path.Combine(places, "segni");
        Directory.CreateDirectory(signs);
        int icons = 0, models = 0;
        foreach (var f in files.Where(f => f.Name.StartsWith("tex/stex/map/", StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(".stex", StringComparison.OrdinalIgnoreCase)))
        {
            File.WriteAllBytes(Path.Combine(signs, Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant() + ".png"), StexImage.Parse(File.ReadAllBytes(f.Full)).ToPng());
            icons++;
        }
        if (files.FirstOrDefault(f => f.Name.Equals("test/kemuri.tmx", StringComparison.OrdinalIgnoreCase)).Full is { } smoke) File.WriteAllBytes(Path.Combine(signs, "fumo.png"), TmxImage.ToPng(File.ReadAllBytes(smoke)));
        foreach (var f in files.Where(f => f.Name.StartsWith("map/all/", StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(".bam", StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(f.Name).StartsWith("sym", StringComparison.OrdinalIgnoreCase)))
            if (Convert(f.Full, null, Path.Combine(signs, Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant() + ".glb"))) models++;
        // La scheda che il Guanto apre la prima volta in un posto: map/mNNN/mNNN_fast.bam, e per chi non ne ha una m099_fast.
        foreach (var f in files.Where(f => f.Name.StartsWith("map/m", StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith("_fast.bam", StringComparison.OrdinalIgnoreCase)))
            if (Convert(f.Full, null, Path.Combine(signs, Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant() + ".glb"))) models++;
        report.Line($"Segni sulla mappa: {icons} icone, {models} modelli");
        string chests = Path.Combine(places, "tesori");
        Directory.CreateDirectory(chests);
        int things = 0;
        foreach (var f in files.Where(f => f.Name.StartsWith("map/unit/", StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(".bam", StringComparison.OrdinalIgnoreCase)))
            if (Convert(f.Full, null, Path.Combine(chests, Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant() + ".glb"))) things++;
        foreach (string table in new[] { "map/all/ms_takara_Table.tbb", "map/all/TakaraTable.tbb", "map/all/ms_k_enemy_Table.tbb", "map/all/ms_kekai_Table.tbb", "map/all/ms_search_Table.tbb", "map/all/SearchPointTable.tbb", "map/all/MapObjTable.tbb" })
            if (files.FirstOrDefault(f => f.Name.Equals(table, StringComparison.OrdinalIgnoreCase)).Full is { } from) File.Copy(from, Path.Combine(places, Path.GetFileName(table)), true);
        report.Line($"Tesori: {things} modelli");
        string crowd = Path.Combine(places, "personaggi");
        Directory.CreateDirectory(crowd);
        int people = 0;
        foreach (var f in files.Where(f => f.Name.StartsWith("character/npc/", StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(".bam", StringComparison.OrdinalIgnoreCase)))
        {
            if (CgfxFile.Open(File.ReadAllBytes(f.Full)) is not { } scene || scene.Models.Count == 0) continue;
            File.WriteAllBytes(Path.Combine(crowd, Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant() + ".glb"), GlbWriter.Write(scene, stages: true, figure: true).Data);
            people++;
        }
        if (files.FirstOrDefault(f => f.Name.Equals("map/all/MapNaviTable.tbb", StringComparison.OrdinalIgnoreCase)).Full is { } navi) File.Copy(navi, Path.Combine(places, "MapNaviTable.tbb"), true);
        if (files.FirstOrDefault(f => f.Name.Equals("map/all/MapNpcTable.tbb", StringComparison.OrdinalIgnoreCase)).Full is { } where) File.Copy(where, Path.Combine(places, "MapNpcTable.tbb"), true);
        report.Line($"Personaggi in piedi sulle mappe: {people} modelli");
    }

    /// <summary>I Dominii: le piante dal programma, e i pezzi di corridoio con cui si montano.</summary>
    private static void Mazes(Report report, (string Full, string Name)[] files, string root, string places)
    {
        if (TableProbe.Executable(root) is not { } program) return;
        var all = Maze.Read(File.ReadAllBytes(program));
        using (var file = new StreamWriter(Path.Combine(places, "domini.txt"))) Maze.Save(all, file);
        var lit = files.FirstOrDefault(x => x.Name.EndsWith("/e024_01.bcenv", StringComparison.OrdinalIgnoreCase)).Full;
        int pieces = files.Where(f => (f.Name.StartsWith("map/mr01/", StringComparison.OrdinalIgnoreCase) || f.Name.StartsWith("map/mr02/", StringComparison.OrdinalIgnoreCase)) && f.Name.EndsWith(".bam", StringComparison.OrdinalIgnoreCase))
            .Count(f => Convert(f.Full, lit, Path.Combine(places, Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant() + ".glb")));
        Directory.CreateDirectory(Path.Combine(places, "oggetti"));
        int things = files.Where(f => f.Name.StartsWith("map/unit/", StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(".bam", StringComparison.OrdinalIgnoreCase))
            .Count(f => Convert(f.Full, null, Path.Combine(places, "oggetti", Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant() + ".glb")));
        things += files.Where(f => f.Name.StartsWith("map/obj/", StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(".bam", StringComparison.OrdinalIgnoreCase))
            .Count(f => Convert(f.Full, null, Path.Combine(places, "oggetti", Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant() + ".glb")));
        // I blocchi sospesi della mappa 22 (Isles).
        things += files.Where(f => f.Name.StartsWith("map/m", StringComparison.OrdinalIgnoreCase) && f.Name.Contains("_blk", StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(".bam", StringComparison.OrdinalIgnoreCase))
            .Count(f => Convert(f.Full, null, Path.Combine(places, "oggetti", Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant() + ".glb")));
        Plumes(report, files, places);
        report.Line($"Dominii: {all.Count} piante, {pieces} pezzi di corridoio; oggetti delle mappe: {things}");
    }

    /// <summary>Vapore, nebbia e insetti posati sulle mappe: i file che la tabella nomina, e le immagini che vogliono (0x002FC16C).</summary>
    private static void Plumes(Report report, (string Full, string Name)[] files, string places)
    {
        string? Of(string name) => files.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Full;
        if (Of("map/all/MapObjTable.tbb") is not { } table) return;
        string folder = Path.Combine(places, "effetti");
        Directory.CreateDirectory(folder);
        var spots = PlumeSpot.ReadAll(TbcrFile.Parse(File.ReadAllBytes(table))).ToArray();
        int sheets = 0;
        foreach (string name in spots.Select(s => s.Name).Distinct())
        {
            if (Of($"effect_editor/{name}.EPL") is not { } file || PlumeSheet.Read(File.ReadAllBytes(file)) is not { } sheet) { report.Line($"Effetto {name}: non letto"); continue; }
            File.Copy(file, Path.Combine(folder, name + ".epl"), true);
            sheets++;
            string picture = $"be_{sheet.Picture + 1:0000}";
            if (Of($"effect/tex/{picture}.stex") is { } image) File.WriteAllBytes(Path.Combine(folder, picture + ".png"), StexImage.Parse(File.ReadAllBytes(image)).ToPng());
        }
        report.Line($"Effetti posati sulle mappe: {spots.Length} posti, {sheets} effetti");
    }

    private static bool Convert(string from, string? lit, string to)
    {
        if (CgfxFile.Open(File.ReadAllBytes(from)) is not { } scene || scene.Models.Count == 0) return false;
        var light = lit != null && CgfxFile.Open(File.ReadAllBytes(lit)) is { } environment ? StageLight.Read(environment) : null;
        File.WriteAllBytes(to, GlbWriter.Write(scene, stages: true, light: light).Data);
        return true;
    }
}
