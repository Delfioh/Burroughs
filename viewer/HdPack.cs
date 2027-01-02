using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>
/// High-resolution pictures in place of the game's own. Not in the game: it is chosen in Options, and off it changes nothing. A pack is a folder or a zip, either made for Citra and Azahar or with the
/// names of the converted data (<see cref="TexturePack"/>). It goes in a folder called `packs`, next to `uscita` or in the app's own; on a phone the zip can also stay in Download.
/// The first time, every converted picture is compared with the names of the pack, in the background; the result is kept.
///   -- --pacchetto=path       this pack, for once, also for those who play by themselves; 0 for none
/// </summary>
public static class HdPack
{
    private static TexturePack _names;
    private static string _at;
    private static ZipArchive _zip;
    private static Dictionary<string, string> _map;
    private static int _done, _all;
    private static int _round;
    private static readonly object Door = new();

    /// <summary>Whether its pictures are in use.</summary>
    public static bool On => _map != null;
    /// <summary>What Options says.</summary>
    public static string Told => _at == null ? "Off" : _map != null ? $"{Title(_at)} ({_map.Count})" : _all == 0 ? "Reading the pack..." : $"Preparing {100L * _done / _all}%";

    private static string Title(string path) => Path.GetFileNameWithoutExtension(path) is { Length: > 24 } name ? name[..22] + "..." : Path.GetFileNameWithoutExtension(path);

    /// <summary>How pictures are read when drawn. The game's own show their points; large ones, drawn smaller than they are, would crackle.</summary>
    public static CanvasItem.TextureFilterEnum Filter => On ? CanvasItem.TextureFilterEnum.LinearWithMipmaps : CanvasItem.TextureFilterEnum.Nearest;

    private static IEnumerable<string> Homes()
    {
        yield return Path.GetFullPath(Path.Combine(Where.Data, "..", "packs"));
        yield return Path.Combine(OS.GetUserDataDir(), "packs");
    }

    private static string[] _found;
    /// <summary>The packs to choose from. Looked for once: on a phone it means opening every zip in Download.</summary>
    public static string[] Found => _found ??= Look();

    private static string[] Look()
    {
        var all = new List<string>();
        void Try(string folder, bool any)
        {
            try
            {
                if (!Directory.Exists(folder)) return;
                if (any) all.AddRange(Directory.EnumerateDirectories(folder));
                all.AddRange(Directory.EnumerateFiles(folder, "*.zip").Where(z => any || Holds(z)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // without permission nothing is seen
        }
        foreach (string home in Homes().Distinct()) Try(home, true);
        if (OS.HasFeature("android")) foreach (var dir in new[] { OS.SystemDir.Downloads, OS.SystemDir.Documents }) Try(OS.GetSystemDir(dir), false);
        return all.Distinct().OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static bool Holds(string zip)
    {
        try { using var all = ZipFile.OpenRead(zip); return all.Entries.Take(500).Any(e => TexturePack.Parse(e.Name) != null); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>At startup: the pack chosen last time, or the one asked for.</summary>
    public static void Begin(string chosen)
    {
        string asked = Viewer.Argument("pacchetto");
        if (asked == "0" || asked == null && Pace.Alone) return;
        // the title screen comes next: if the list is there from last time it is read at once, and the title already has its pictures
        Use(asked ?? chosen, asked != null || chosen is { Length: > 0 } && File.Exists(List(chosen)) && !OS.HasFeature("android"));
    }

    /// <param name="path">The folder or the zip; null for none.</param>
    /// <param name="wait">Waits for it to be ready.</param>
    public static void Use(string path, bool wait = false)
    {
        int round = ++_round;
        lock (Door) { _zip?.Dispose(); (_zip, _map, _names, _at, _done, _all) = (null, null, null, null, 0, 0); }
        Changed();
        if (string.IsNullOrEmpty(path) || !Directory.Exists(path) && !File.Exists(path)) return;
        _at = path;
        var work = Task.Run(() => Prepare(path, round));
        if (wait) { work.Wait(); Changed(); }
    }

    /// <summary>What was read with the other pictures is read again.</summary>
    private static void Changed()
    {
        SpriteSheet.Forget(); GameText.Forget(); EnemySprite.Forget(); GlbScene.Clear();
        if (Engine.GetMainLoop() is SceneTree { Root: { } root }) root.CanvasItemDefaultTextureFilter = On ? Viewport.DefaultCanvasItemTextureFilter.LinearWithMipmaps : Viewport.DefaultCanvasItemTextureFilter.Nearest;
    }

    private static void Prepare(string path, int round)
    {
        try
        {
            string data = Path.GetFullPath(Where.Data);
            bool zipped = File.Exists(path);
            var zip = zipped ? ZipFile.OpenRead(path) : null;
            var files = zipped ? zip.Entries.Select(e => (Name: e.FullName, Size: e.Length)).ToList()
                : new DirectoryInfo(path).EnumerateFiles("*", SearchOption.AllDirectories).Select(f => (Name: Path.GetRelativePath(path, f.FullName), Size: f.Length)).ToList();
            var names = new TexturePack(files.Select(f => f.Name));
            string mark = $"2|{data}|{files.Count}|{files.Sum(f => f.Size)}", kept = List(path);
            var map = Kept(kept, mark) ?? Match(names, data, round);
            if (map == null || round != _round) { zip?.Dispose(); return; }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
                File.WriteAllLines(kept, map.Select(m => $"{m.Key}\t{m.Value}").Prepend(mark));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { GD.PrintErr($"The list of the pack cannot be saved: {e.Message}"); }
            lock (Door) { if (round == _round) (_zip, _names, _map) = (zip, names, map); else zip?.Dispose(); }
            GD.Print($"[pack] {Title(path)}: {map.Count} pictures of the game replaced, {names.Count} in the pack");
            Callable.From(Changed).CallDeferred();
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            GD.PrintErr($"The pack cannot be read: {e.Message}");
            if (round == _round) _at = null;
        }
    }

    private static Dictionary<string, string> Kept(string file, string mark)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var lines = File.ReadAllLines(file);
            return lines.Length > 0 && lines[0] == mark ? lines.Skip(1).Select(l => l.Split('\t')).Where(l => l.Length == 2).ToDictionary(l => l[0], l => l[1]) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    /// <summary>Compares every converted picture with the names of the pack. Only those of a size that the pack has are opened.</summary>
    private static Dictionary<string, string> Match(TexturePack names, string data, int round)
    {
        var (map, files) = (new System.Collections.Concurrent.ConcurrentDictionary<string, string>(), Directory.GetFiles(data, "*.png", SearchOption.AllDirectories).Concat(names.Hashed > 0 ? Directory.GetFiles(data, "*.glb", SearchOption.AllDirectories) : Array.Empty<string>()).ToArray());
        _all = Math.Max(1, files.Length);
        Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, System.Environment.ProcessorCount / 2) }, (file, state) =>
        {
            if (round != _round) { state.Stop(); return; }
            string path = Path.GetRelativePath(data, file).Replace('\\', '/');
            if (path.EndsWith(".glb"))
            {
                foreach (var (number, png) in GlbAhead.Within(file))
                    if (Measure(new MemoryStream(png)) is var (w, h) && names.May(w, h))
                    {
                        using var image = new Image();
                        if (image.LoadPngFromBuffer(png) == Error.Ok && Dots(image) is { } dots && names.Find(dots, w, h) is { } name) map[$"{path}#{number}"] = name;
                    }
            }
            else if (names.At(path) is { } same) map[path] = same;
            else if (names.Hashed > 0 && Measure(file) is var (width, height) && names.May(width, height))
            {
                using var image = Image.LoadFromFile(file);
                if (image != null && Dots(image) is { } dots && names.Find(dots, width, height) is { } name) map[path] = name;
            }
            Interlocked.Increment(ref _done);
        });
        return round == _round ? new(map) : null;
    }

    private static byte[] Dots(Image image)
    {
        if (image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
        return image.GetData();
    }

    /// <summary>The size written at the start of a PNG, without opening it.</summary>
    private static (int Width, int Height)? Measure(string file) { using var from = File.OpenRead(file); return Measure(from); }

    private static (int Width, int Height)? Measure(Stream from)
    {
        Span<byte> head = stackalloc byte[24];
        return from.ReadAtLeast(head, 24, false) == 24 ? (System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(head[16..]), System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(head[20..])) : null;
    }

    private static string List(string path) => Path.Combine(OS.GetUserDataDir(), "packs", Title(path) + ".txt");

    private static string NameOf(string file)
    {
        if (_map is not { } map || GameFiles.Replaced(file.Split('#')[0])) return null; // what a mod brings wins over a pack
        string path = Path.GetRelativePath(Path.GetFullPath(Where.Data), Path.GetFullPath(file)).Replace('\\', '/');
        return map.GetValueOrDefault(path);
    }

    private static Image Read(string name)
    {
        byte[] bytes;
        lock (Door)
        {
            if (_at == null) return null;
            if (_zip == null) bytes = File.ReadAllBytes(Path.Combine(_at, name));
            else
            {
                if (_zip.GetEntry(name) is not { } entry) return null;
                using var from = entry.Open();
                bytes = new byte[entry.Length];
                from.ReadExactly(bytes);
            }
        }
        var image = new Image();
        return image.LoadPngFromBuffer(bytes) == Error.Ok ? image : null;
    }

    /// <summary>The large picture that takes the place of this file, as it is in the pack; null if there is none. Also from a background thread.</summary>
    public static Image Large(string file)
    {
        if (NameOf(file) is not { } name) return null;
        try { return Read(name); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { GD.PrintErr($"{name}: {e.Message}"); return null; }
    }

    /// <summary>The same for a picture inside a model, with its reduced versions.</summary>
    /// <param name="original">The game's own: some shaders read the colors also where it is transparent, and whoever edits a picture usually loses them.</param>
    public static Image Large(string model, int number, Func<int, Image> original)
    {
        if (!On || Large($"{model}#{number}") is not { } large) return null;
        large.ClearMipmaps();
        using (var small = original(number)) large = Under(large, small);
        large.GenerateMipmaps();
        return large;
    }

    /// <summary>
    /// Where the large one is fully transparent it takes the colors of the small one. The clouds over Mikado are drawn with the red of a sheet whose transparency is zero there: in the pack that was
    /// tried they were gone, and a white band was left in their place.
    /// </summary>
    private static Image Under(Image large, Image small)
    {
        if (TexturePack.Hides(Dots(small)))
        {
            var (width, height) = (large.GetWidth(), large.GetHeight());
            small.Resize(width, height, Image.Interpolation.Bilinear);
            var mixed = Image.CreateFromData(width, height, false, Image.Format.Rgba8, TexturePack.Under(Dots(large), small.GetData()));
            large.Dispose();
            return mixed;
        }
        return large;
    }

    /// <summary>A texture that says it is as large as the original: places and cutouts stay in the game's points.</summary>
    public static ImageTexture Texture(Image large, int width, int height)
    {
        if (!large.HasMipmaps()) large.GenerateMipmaps();
        var texture = ImageTexture.CreateFromImage(large);
        texture.SetSizeOverride(new Vector2I(width, height));
        return texture;
    }

    /// <summary>The picture of the converted data, or the one that takes its place.</summary>
    public static ImageTexture Load(string file) => Load(file, out _);

    /// <param name="weight">How many bytes it takes.</param>
    public static ImageTexture Load(string file, out long weight)
    {
        if (Large(file) is { } large && Measure(GameFiles.At(file)) is var (width, height)) { weight = 16L * large.GetWidth() * large.GetHeight() / 3; return Texture(large, width, height); }
        var image = Image.LoadFromFile(GameFiles.At(file));
        weight = image == null ? 0 : 4L * image.GetWidth() * image.GetHeight();
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>A sheet of letters, which is not a file of the converted data: it is looked for when it is needed.</summary>
    /// <param name="alpha">The letters are transparency only.</param>
    public static ImageTexture Letters(byte[] alpha, int width, int height)
    {
        if (_map == null || _names is not { } names || !names.May(width, height)) return null;
        var dots = new byte[alpha.Length * 4];
        for (int i = 0; i < alpha.Length; i++) dots[i * 4 + 3] = alpha[i];
        try { return names.Find(dots, width, height) is { } name && Read(name) is { } large ? Texture(large, width, height) : null; }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return null; }
    }
}
