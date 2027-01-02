using Burroughs.Formats;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Un GLB letto in sottofondo: il file senza le sue immagini, e le immagini già decompresse. Qui si fanno solo conti sui byte: materiali, texture e nodi li crea
/// <see cref="GlbScene.Load"/> sul filo principale, perché due fili che ne creano insieme si confondono gli identificativi (visto in una partita senza finestra).
/// </summary>
public sealed class GlbAhead
{
    private const int Most = 12;
    private static readonly List<(string Path, Task<GlbAhead> Making)> Coming = new();

    public byte[] Slim { get; private init; }
    /// <summary>Le immagini, con i loro livelli, secondo il numero che hanno nel file; niente per quelle che sono solo un livello di un'altra.</summary>
    public IReadOnlyDictionary<int, Image> Pictures { get; private init; }
    /// <summary>Which of them come from a pack (<see cref="HdPack"/>).</summary>
    public IReadOnlySet<int> Large { get; private init; }

    /// <summary>Comincia a leggere un modello che servirà fra poco. Va chiamata dal filo principale, come Take.</summary>
    public static void Begin(string path)
    {
        path = Path.GetFullPath(path);
        if (Coming.Any(c => c.Path == path) || !GameFiles.Exists(path)) return;
        Coming.Add((path, Task.Run(() => Read(GameFiles.ReadAllBytes(path), path))));
        if (Coming.Count > Most) Coming.RemoveAt(0);
    }

    /// <summary>Ciò che si è preparato; niente se nessuno l'aveva chiesto o se il file non si presta. Se manca poco lo si aspetta: non ha bisogno di questo filo.</summary>
    public static GlbAhead Take(string path)
    {
        path = Path.GetFullPath(path);
        int at = Coming.FindIndex(c => c.Path == path);
        if (at < 0) return null;
        var making = Coming[at].Making;
        Coming.RemoveAt(at);
        try { return making.GetAwaiter().GetResult(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException) { return null; } // ci riprova chi carica, e l'errore lo dice lui
    }

    /// <summary>The pictures in a file as they are written, by number, without the reduced versions of another.</summary>
    internal static IEnumerable<(int Number, byte[] Png)> Within(string path)
    {
        byte[] file = GameFiles.ReadAllBytes(path);
        int length = BitConverter.ToInt32(file, 12), start = 28 + length;
        var json = JsonNode.Parse(file.AsSpan(20, length)).AsObject();
        if (json["images"] is not JsonArray images || json["bufferViews"] is not JsonArray views) yield break;
        var reduced = images.SelectMany(i => i["extras"]?["levels"]?.AsArray().Select(l => (int)l) ?? Array.Empty<int>()).ToHashSet();
        for (int i = 0; i < images.Count; i++)
            if (!reduced.Contains(i) && images[i]["bufferView"] is { } at && views[(int)at] is { } view)
                yield return (i, file.AsSpan(start + ((int?)view["byteOffset"] ?? 0), (int)view["byteLength"]).ToArray());
    }

    private static GlbAhead Read(byte[] file, string path)
    {
        int length = BitConverter.ToInt32(file, 12), start = 28 + length;
        var json = JsonNode.Parse(file.AsSpan(20, length)).AsObject();
        if (json["images"] is not JsonArray images || json["bufferViews"] is not JsonArray views || json["materials"] is not JsonArray materials) return null;
        // Chi non ha il suo shader usa le immagini così come le carica Godot.
        if (images.Any(i => i["bufferView"] == null) || materials.Any(m => m["extras"]?["shader"] == null)) return null;

        Image Plain(int i)
        {
            var view = views[(int)images[i]["bufferView"]];
            var one = new Image();
            if (one.LoadPngFromBuffer(file.AsSpan(start + ((int?)view["byteOffset"] ?? 0), (int)view["byteLength"]).ToArray()) != Error.Ok) throw new InvalidDataException($"immagine {i}");
            one.Convert(Image.Format.Rgba8);
            return one;
        }
        var used = materials.SelectMany(m => m["extras"]["images"].AsArray()).Select(i => (int)i).Where(i => i >= 0).Distinct();
        var large = new HashSet<int>();
        var pictures = used.ToDictionary(i => i, i => HdPack.Large(path, i, Plain) is { } hd && large.Add(i) ? hd : Whole(i, images[i]["extras"]?["levels"]?.AsArray().Select(l => (int)l).ToArray(), Plain));

        // Al loro posto un puntino, uno per tutte: Godot vuole trovarne quante ne dice il file.
        using var point = Image.CreateEmpty(1, 1, false, Image.Format.Rgba8); // using anche perché non sparisca a metà lavoro
        byte[] dot = point.SavePngToBuffer();
        int body = BitConverter.ToInt32(file, start - 8), padded = dot.Length + 3 & ~3;
        views.Add((JsonNode)new JsonObject { ["buffer"] = 0, ["byteOffset"] = body, ["byteLength"] = dot.Length });
        foreach (var image in images) image["bufferView"] = views.Count - 1;
        json["buffers"][0]["byteLength"] = body + padded;
        byte[] text = System.Text.Encoding.UTF8.GetBytes(json.ToJsonString());
        int wide = text.Length + 3 & ~3;
        var slim = new byte[28 + wide + body + padded];
        void Put(int at, int value) => BitConverter.TryWriteBytes(slim.AsSpan(at), value);
        file.AsSpan(0, 8).CopyTo(slim);
        Put(8, slim.Length);
        Put(12, wide);
        file.AsSpan(16, 4).CopyTo(slim.AsSpan(16));
        slim.AsSpan(20, wide).Fill((byte)' ');
        text.CopyTo(slim, 20);
        Put(20 + wide, body + padded);
        file.AsSpan(start - 4, 4 + body).CopyTo(slim.AsSpan(24 + wide));
        dot.CopyTo(slim, 28 + wide + body);
        return new GlbAhead { Slim = slim, Pictures = pictures, Large = large };
    }

    /// <summary>
    /// Un'immagine con le sue versioni ridotte, che nel file sono immagini a parte. Godot vuole la serie intera, e il resto non si vede mai: lo shader si ferma prima.
    /// </summary>
    public static Image Whole(int image, int[] levels, Func<int, Image> plain)
    {
        var pixels = plain(image);
        if (levels == null) return pixels;
        var (all, last) = (new List<byte>(pixels.GetWidth() * pixels.GetHeight() * 16 / 3 + 64), pixels);
        all.AddRange(pixels.GetData());
        foreach (int level in levels) all.AddRange((last = plain(level)).GetData());
        last.GenerateMipmaps();
        all.AddRange(last.GetData().AsSpan(last.GetWidth() * last.GetHeight() * 4));
        var whole = Image.CreateFromData(pixels.GetWidth(), pixels.GetHeight(), true, Image.Format.Rgba8, all.ToArray());
        GC.KeepAlive(last);
        return whole;
    }
}
