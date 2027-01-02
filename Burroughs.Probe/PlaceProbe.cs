using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Burroughs.Formats;
using Burroughs.Models;

namespace Burroughs.Probe;

/// <summary>Prepares the places on foot: model with its lights, collisions, fog and filters. All of them: about forty maps, a hundred and ninety zones.</summary>
internal static class PlaceProbe
{
    private static bool Here(string name) => name.Length > 9 && name.StartsWith("map/m", StringComparison.OrdinalIgnoreCase) && name[8] == '/' && name.AsSpan(5, 3).IndexOfAnyExceptInRange('0', '9') < 0;

    public static void Run(Report report, (string Full, string Name)[] files, string root, string to)
    {
        string places = Path.Combine(to, "luoghi");
        Directory.CreateDirectory(places);
        var here = files.Where(f => Here(f.Name)).ToArray();
        int made = 0, dark = 0;
        // The Gauntlet's card (mNNN_fast) is among the marks, and Signs makes it.
        Parallel.ForEach(here.Where(f => f.Name.EndsWith(".bam", StringComparison.OrdinalIgnoreCase) && !f.Name.EndsWith("_fast.bam", StringComparison.OrdinalIgnoreCase)), f =>
        {
            string name = Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant();
            var lit = here.FirstOrDefault(x => x.Name.EndsWith($"/e{name[1..]}.bcenv", StringComparison.OrdinalIgnoreCase)).Full;
            if (Convert(f.Full, lit, Path.Combine(places, name + ".glb"))) Interlocked.Increment(ref made);
            if (lit == null) Interlocked.Increment(ref dark);
        });
        // The scripts of the maps, with their lines: mNNN.bf and mNNN.mbm.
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
        report.Line($"Places: {made} areas of {here.Select(f => f.Name[..8]).Distinct().Count()} maps, {shots} camera shots, without lights of their own {dark}; collisions and tables copied {walls}; filters {filters}");
    }

    /// <summary>The protagonist: the skeleton with its animations, all the clothes, and which go with which.</summary>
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
        report.Line($"Hero: {made} pieces of {pieces.Length}; which go with which: {(fits == null ? "not found" : "read in the program")}");
    }

    /// <summary>The enemies seen around: the silhouettes, who has which, where they are born and by which rules.</summary>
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
        report.Line($"Area names: {names.Count}, read in the program");
        report.Line($"Enemies on the map: {made} shapes; who uses which: {(kinds == null ? "not found" : $"{kinds.All.Count} types, read in the program")}");
    }

    /// <summary>What the game puts over the map: the mark of those who have seen Flynn, the signs of the doors, the cubes of the sword's hit.</summary>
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
        // The card that the Gauntlet opens the first time in a place: map/mNNN/mNNN_fast.bam, and m099_fast for those without one.
        foreach (var f in files.Where(f => f.Name.StartsWith("map/m", StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith("_fast.bam", StringComparison.OrdinalIgnoreCase)))
            if (Convert(f.Full, null, Path.Combine(signs, Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant() + ".glb"))) models++;
        report.Line($"Map signs: {icons} icons, {models} models");
        string chests = Path.Combine(places, "tesori");
        Directory.CreateDirectory(chests);
        int things = 0;
        foreach (var f in files.Where(f => f.Name.StartsWith("map/unit/", StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(".bam", StringComparison.OrdinalIgnoreCase)))
            if (Convert(f.Full, null, Path.Combine(chests, Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant() + ".glb"))) things++;
        foreach (string table in new[] { "map/all/ms_takara_Table.tbb", "map/all/TakaraTable.tbb", "map/all/ms_k_enemy_Table.tbb", "map/all/ms_kekai_Table.tbb", "map/all/ms_search_Table.tbb", "map/all/SearchPointTable.tbb", "map/all/MapObjTable.tbb" })
            if (files.FirstOrDefault(f => f.Name.Equals(table, StringComparison.OrdinalIgnoreCase)).Full is { } from) File.Copy(from, Path.Combine(places, Path.GetFileName(table)), true);
        report.Line($"Treasures: {things} models");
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
        report.Line($"Characters standing on the maps: {people} models");
    }

    /// <summary>The Domains: the plans from the program, and the pieces of corridor that they are built with.</summary>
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
        // The hanging blocks of map 22 (Isles).
        things += files.Where(f => f.Name.StartsWith("map/m", StringComparison.OrdinalIgnoreCase) && f.Name.Contains("_blk", StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(".bam", StringComparison.OrdinalIgnoreCase))
            .Count(f => Convert(f.Full, null, Path.Combine(places, "oggetti", Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant() + ".glb")));
        Plumes(report, files, places);
        report.Line($"Domains: {all.Count} floor plans, {pieces} corridor pieces; map objects: {things}");
    }

    /// <summary>Steam, fog and insects placed on the maps: the files that the table names, and the pictures that they want (0x002FC16C).</summary>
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
            if (Of($"effect_editor/{name}.EPL") is not { } file || PlumeSheet.Read(File.ReadAllBytes(file)) is not { } sheet) { report.Line($"Effect {name}: not read"); continue; }
            File.Copy(file, Path.Combine(folder, name + ".epl"), true);
            sheets++;
            string picture = $"be_{sheet.Picture + 1:0000}";
            if (Of($"effect/tex/{picture}.stex") is { } image) File.WriteAllBytes(Path.Combine(folder, picture + ".png"), StexImage.Parse(File.ReadAllBytes(image)).ToPng());
        }
        report.Line($"Effects placed on the maps: {spots.Length} spots, {sheets} effects");
    }

    private static bool Convert(string from, string? lit, string to)
    {
        if (CgfxFile.Open(File.ReadAllBytes(from)) is not { } scene || scene.Models.Count == 0) return false;
        var light = lit != null && CgfxFile.Open(File.ReadAllBytes(lit)) is { } environment ? StageLight.Read(environment) : null;
        File.WriteAllBytes(to, GlbWriter.Write(scene, stages: true, light: light).Data);
        return true;
    }
}
