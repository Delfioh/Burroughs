using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Carica un GLB scritto dalla sonda mentre il gioco gira, e applica ciò che glTF non sa dire: chi somma la luce, chi copre
/// chi, quali parti sono nascoste. I fondali portano anche lo shader di ogni materiale (<see cref="FixStages"/>).
/// </summary>
public static class GlbScene
{
    public static Node3D Load(string path, out Error error)
    {
        var document = new GltfDocument();
        var state = new GltfState();
        var ahead = GlbAhead.Take(path);
        error = ahead != null ? document.AppendFromBuffer(ahead.Slim, "", state) : document.AppendFromFile(GameFiles.At(path), state);
        if (error != Error.Ok) return null;
        // Qui document non serve più, e .NET può buttarlo mentre Godot ci sta ancora lavorando: lo fa la raccolta fatta partire da un altro filo (GlbAhead). Cadeva caricando, una volta ogni tanto.
        var made = document.GenerateScene(state);
        GC.KeepAlive(document);
        if (made is not Node3D model) return null;
        FixStages(model, state, path, ahead);
        FixMaterials(model);
        FixVisibility(model);
        return model;
    }

    private const int Most = 64;
    private static readonly LinkedList<(string Path, Node3D Mold, (NodePath Under, Node Ours)[] Ours)> Molds = new();

    /// <summary>
    /// Come <see cref="Load"/>, per i modelli piccoli che tornano in ogni luogo: il file si apre una volta sola e chi lo chiede ne ha una copia, coi materiali suoi, perché ognuno ha la
    /// sua luce. Forme, disegni e animazioni sono in comune: chi li cambiasse li cambierebbe a tutti. Si tengono gli ultimi usati.
    /// </summary>
    public static Node3D Copy(string path, out Error error)
    {
        error = Error.Ok;
        var at = Molds.First;
        while (at != null && at.Value.Path != path) at = at.Next;
        if (at != null) Molds.Remove(at);
        else if (Load(path, out error) is { } read) at = new((path, read, Strip(read)));
        else return null;
        Molds.AddFirst(at);
        if (Molds.Count > Most) Break();

        var mold = at.Value.Mold;
        var copy = (Node3D)mold.Duplicate((int)Node.DuplicateFlags.Groups);
        var own = new Dictionary<ulong, Material>();
        foreach (var mesh in Meshes(copy))
            for (int s = 0; s < mesh.Mesh.GetSurfaceCount(); s++)
                if (mesh.GetSurfaceOverrideMaterial(s) is { } worn) mesh.SetSurfaceOverrideMaterial(s, Own(worn, own));
        foreach (var (under, ours) in at.Value.Ours)
            copy.GetNode(under).AddChild(ours is StageMotion motion ? motion.For(m => own.TryGetValue(m.GetInstanceId(), out var mine) ? (ShaderMaterial)mine : m) : ((StageBoards)ours).Again());
        return copy;
    }

    private static void Break()
    {
        foreach (var (_, ours) in Molds.Last.Value.Ours) ours.Free();
        Molds.Last.Value.Mold.Free();
        Molds.RemoveLast();
    }

    /// <summary>
    /// All'uscita. Gli stampi non stanno nell'albero, quindi non li libera nessuno, e Godot li distrugge dopo aver già chiuso ciò che li disegnava: scriveva in memoria non più sua, e a volte
    /// il programma cadeva in chiusura (visto il 01/01 col nativo su Linux).
    /// </summary>
    public static void Clear() { while (Molds.Count > 0) Break(); }

    /// <summary>
    /// Una copia che divide i materiali col primo, e quindi anche le texture che scorrono. Le ossa voltate verso la telecamera invece sono sue: senza, i cubetti dei nemici
    /// restavano di taglio e se ne vedeva solo l'anello (dalla 0.1.11 alla 0.1.20).
    /// </summary>
    public static Node3D Twin(Node3D first)
    {
        var twin = (Node3D)first.Duplicate((int)Node.DuplicateFlags.Groups);
        foreach (var boards in All<Node>(first).OfType<StageBoards>()) twin.GetNode(first.GetPathTo(boards.GetParent())).AddChild(boards.Again());
        return twin;
    }

    /// <summary>I nostri pezzi di codice tengono i materiali e lo scheletro del primo: si tolgono dallo stampo, e a ogni copia se ne danno di suoi.</summary>
    private static (NodePath, Node)[] Strip(Node3D mold)
    {
        var ours = All<Node>(mold).Where(n => n is StageMotion or StageBoards).Select(n => (mold.GetPathTo(n.GetParent()), n)).ToArray();
        foreach (var (_, node) in ours) node.GetParent().RemoveChild(node);
        return ours;
    }

    private static Material Own(Material worn, Dictionary<ulong, Material> own)
    {
        if (own.TryGetValue(worn.GetInstanceId(), out var known)) return known;
        var mine = own[worn.GetInstanceId()] = (Material)worn.Duplicate();
        if (worn.NextPass is { } next) mine.NextPass = Own(next, own);
        return mine;
    }

    /// <summary>Un nome per Godot si costruisce una volta sola: farlo da una stringa a ogni chiamata, a ogni fotogramma, pesava.</summary>
    internal static StringName Named(string name)
    {
        if (!Names.TryGetValue(name, out var known)) Names[name] = known = name;
        return known;
    }
    private static readonly Dictionary<string, StringName> Names = new();

    /// <summary>Un valore comune a tutti i materiali di un fondale: le luci, la nebbia.</summary>
    public static void Set(Node3D model, string name, Variant value, IReadOnlyList<string> only = null, bool except = false)
    {
        var key = Named(name);
        foreach (var mesh in Meshes(model))
            for (int s = 0; s < mesh.Mesh.GetSurfaceCount(); s++)
                for (var m = mesh.GetSurfaceOverrideMaterial(s) as ShaderMaterial; m != null; m = m.NextPass as ShaderMaterial)
                    if (only == null || only.Contains(m.ResourceName) != except) m.SetShaderParameter(key, value);
    }

    /// <summary>Ai pezzi trasparenti si vede anche il retro, tranne a quelli detti.</summary>
    public static void ShowBacks(Node3D model, IReadOnlyList<string> except)
    {
        foreach (var mesh in Meshes(model))
            for (int s = 0; s < mesh.Mesh.GetSurfaceCount(); s++)
                if (mesh.GetSurfaceOverrideMaterial(s) is ShaderMaterial m && m.Shader.Code.Contains("ALPHA =") && !except.Contains(m.ResourceName))
                    m.Shader = Compiled(m.Shader.Code.Replace("cull_back", "cull_disabled"));
    }

    /// <summary>
    /// For a picture of a pack. The game's shaders choose the level themselves, and most only read the largest: one four times as large would crackle when it is drawn smaller than it is. Here the
    /// card chooses.
    /// </summary>
    private static string Reduces(string code, int slot)
    {
        string call = $"textureLod(tex{slot}, ";
        for (int at = code.IndexOf(call, StringComparison.Ordinal); at >= 0; at = code.IndexOf(call, at, StringComparison.Ordinal))
        {
            int depth = 1, comma = -1, i = at + call.Length;
            for (; depth > 0; i++) { if (code[i] == '(') depth++; else if (code[i] == ')') depth--; else if (code[i] == ',' && depth == 1) comma = i; }
            code = code[..at] + $"texture(tex{slot}, " + code[(at + call.Length)..comma] + code[(i - 1)..];
        }
        return code.Replace($"uniform sampler2D tex{slot} : filter_linear,", $"uniform sampler2D tex{slot} : filter_linear_mipmap_anisotropic,");
    }

    /// <summary>Lo stesso testo si compila una volta sola.</summary>
    internal static Shader Compiled(string code)
    {
        code = Upscale.Staged(FogCurve.Into(code));
        if (!Shaders.TryGetValue(code, out var shader)) Shaders[code] = shader = new Shader { Code = code };
        return shader;
    }

    /// <summary>Nasconde uno strato, per nome del materiale, o tutto ciò che si somma (fiamme, aloni): serve per i confronti.</summary>
    public static void Hide(Node3D model, string[] what)
    {
        foreach (var mesh in Meshes(model))
            if (mesh.GetSurfaceOverrideMaterial(0) is ShaderMaterial m &&
                (what.Contains(m.ResourceName) || what.Contains("aloni") && m.Shader.Code.Contains("blend_add"))) mesh.Visible = false;
    }

    /// <summary>Le luci del fondale, come le ha scritte la sonda. I cieli non ne hanno di proprie: prendono queste.</summary>
    public static void Shine(Node3D from, Node3D on)
    {
        var holder = Holder(from, "light");
        if (holder != null) Shine(Extra(holder, "light", default).AsGodotDictionary(), on);
    }

    public static void Shine(Godot.Collections.Dictionary lights, Node3D on)
    {
        foreach (var (name, value) in lights)
        {
            if (name.AsString() is "lent" or "fill_ambient") continue; // vedi Lent
            if (value.AsGodotArray() is { Count: > 0 } rows && rows[0].VariantType == Variant.Type.Array)
            {
                var all = rows.Select(r => r.AsFloat32Array()).ToArray();
                if (all[0].Length == 4) Set(on, name.AsString(), all.Select(r => new Vector4(r[0], r[1], r[2], r[3])).ToArray());
                else Set(on, name.AsString(), all.Select(r => new Vector3(r[0], r[1], r[2])).ToArray());
                continue;
            }
            float[] v = value.AsFloat32Array();
            if (v.Length > 4 || name.AsString() == "lamp_sheen") Set(on, name.AsString(), v);
            else Set(on, name.AsString(), v.Length == 4 ? new Vector4(v[0], v[1], v[2], v[3]) : new Vector3(v[0], v[1], v[2]));
        }
    }

    /// <summary>Se il pavimento di questo luogo ha preso la terza luce delle figure (StageLight.Lent), quanto si schiarisce da solo.</summary>
    public static Vector3? Lent(Node3D place) =>
        Holder(place, "light") is { } holder && Extra(holder, "light", default).AsGodotDictionary() is var light && light.ContainsKey("lent") ? Row(light["fill_ambient"].AsFloat32Array(), 0) : null;

    private static readonly Dictionary<string, Shader> Shaders = new();

    /// <summary>
    /// I materiali che eseguono gli stadi del 3DS: lo shader è già scritto nel file, qui gli si danno le texture e chi le
    /// fa scorrere.
    /// </summary>
    /// <param name="path">The file, to look for its pictures in a pack.</param>
    /// <param name="ahead">What was prepared in the background, if anything.</param>
    private static void FixStages(Node3D model, GltfState state, string path, GlbAhead ahead)
    {
        if (!state.Json.TryGetValue("materials", out var list)) return;
        var described = list.AsGodotArray();
        var plain = state.GetMaterials();
        var textures = new Dictionary<int, Texture2D>();
        var large = new HashSet<int>(ahead?.Large ?? (IEnumerable<int>)Array.Empty<int>());
        Texture2D Picture(int image)
        {
            if (textures.TryGetValue(image, out var known)) return known;
            Image Plain(int i)
            {
                var one = state.GetImages()[i].GetImage();
                one.ClearMipmaps();
                one.Convert(Image.Format.Rgba8);
                return one;
            }
            if (ahead != null) return textures[image] = ImageTexture.CreateFromImage(ahead.Pictures[image]);
            if (HdPack.Large(path, image, Plain) is { } hd) { large.Add(image); return textures[image] = ImageTexture.CreateFromImage(hd); }
            int[] levels = state.Json["images"].AsGodotArray()[image].AsGodotDictionary().TryGetValue("extras", out var more)
                && more.AsGodotDictionary().TryGetValue("levels", out var listed) ? listed.AsInt32Array() : null;
            return textures[image] = ImageTexture.CreateFromImage(GlbAhead.Whole(image, levels, Plain));
        }

        var moving = new Dictionary<string, List<ShaderMaterial>>();
        foreach (var mesh in Meshes(model))
            for (int s = 0; s < mesh.Mesh.GetSurfaceCount(); s++)
            {
                int at = plain.IndexOf(mesh.Mesh.SurfaceGetMaterial(s));
                if (at < 0 || !described[at].AsGodotDictionary().TryGetValue("extras", out var found)) continue;
                var extras = found.AsGodotDictionary();
                if (!extras.TryGetValue("shader", out var text)) continue;
                int[] images = extras["images"].AsInt32Array();
                string code = text.AsString();
                for (int slot = 0; slot < images.Length; slot++) if (images[slot] >= 0 && Picture(images[slot]) != null && large.Contains(images[slot])) code = Reduces(code, slot);
                var material = new ShaderMaterial { Shader = Compiled(code), ResourceName = plain[at].ResourceName.Replace("#add", "") };
                for (int slot = 0; slot < images.Length; slot++)
                {
                    if (images[slot] < 0) continue;
                    material.SetShaderParameter($"tex{slot}", Picture(images[slot]));
                    foreach (string row in new[] { $"u{slot}", $"v{slot}" }) material.SetShaderParameter(row, Row(extras[row].AsFloat32Array(), 0));
                }
                foreach (string note in new[] { "stand_in", "shadow" }) if (extras.TryGetValue(note, out var noted)) material.SetMeta(note, noted);
                mesh.SetSurfaceOverrideMaterial(s, material);
                if (!moving.TryGetValue(material.ResourceName, out var same)) moving[material.ResourceName] = same = new List<ShaderMaterial>();
                same.Add(material);
            }
        Shine(model, model);
        if (Holder(model, "boards") is { } turned && Skeletons(model).FirstOrDefault() is { } skeleton)
            skeleton.AddChild(new StageBoards(Extra(turned, "boards", default).AsGodotDictionary()));
        if (Holder(model, "motion") is { } holder) model.AddChild(new StageMotion(Extra(holder, "motion", default).AsGodotDictionary(), Extra(holder, "motions", default).Obj as Godot.Collections.Dictionary, moving, Picture));
    }

    /// <summary>
    /// Prepara il modello di una morte: al posto del segnaposto il disegno di chi cade, e colori già moltiplicati per quanto coprono, perché si disegna su un
    /// foglio trasparente e quello che si somma deve restare una somma anche quando il foglio va sullo schermo.
    /// </summary>
    public static void StandIn(Node3D model, Texture2D who)
    {
        foreach (var mesh in Meshes(model))
            for (int s = 0; s < mesh.Mesh.GetSurfaceCount(); s++)
            {
                if (mesh.GetSurfaceOverrideMaterial(s) is not ShaderMaterial m) continue;
                if (m.HasMeta("stand_in")) m.SetShaderParameter($"tex{m.GetMeta("stand_in").AsInt32()}", who);
                string code = m.Shader.Code;
                m.Shader = Compiled(code.Contains("blend_add")
                    ? code.Replace("blend_add", "blend_premul_alpha").Replace("ALPHA = now.a;", "ALPHA = 0.0;")
                    : code.Replace("blend_mix", "blend_premul_alpha").Replace("shown(now.rgb)", "shown(now.rgb * now.a)"));
            }
    }

    public static StageMotion Motion(Node3D model) => model.GetChildren().OfType<StageMotion>().FirstOrDefault();

    internal static Vector3 Row(float[] values, int at) => new(values[at], values[at + 1], values[at + 2]);

    private static Node Holder(Node3D model, string extra) =>
        model.FindChildren("*", "Node3D", true, false).Prepend(model).FirstOrDefault(n => Extra(n, extra, default).Obj != null);

    public static IEnumerable<MeshInstance3D> Meshes(Node model) => All<MeshInstance3D>(model);
    public static IEnumerable<Skeleton3D> Skeletons(Node model) => All<Skeleton3D>(model);
    public static AnimationPlayer Player(Node model) => All<AnimationPlayer>(model).FirstOrDefault();

    private static IEnumerable<T> All<T>(Node model) where T : Node => model.FindChildren("*", typeof(T).Name, true, false).OfType<T>();

    /// <summary>
    /// Ciò che glTF non sa dire e la sonda scrive accanto: chi somma la luce (nel nome del materiale) e chi copre chi.
    /// Senza un ordine fisso, due parti trasparenti alla stessa distanza si scambiano di posto a ogni fotogramma.
    /// </summary>
    private static void FixMaterials(Node3D model)
    {
        var clear = new List<(int Order, MeshInstance3D Mesh, int Surface, Material Material)>();
        foreach (var mesh in Meshes(model))
            for (int s = 0; s < mesh.Mesh.GetSurfaceCount(); s++)
            {
                if (mesh.GetSurfaceOverrideMaterial(s) is ShaderMaterial staged)
                {
                    if (staged.Shader.Code.Contains("ALPHA =")) clear.Add(((int)Extra(mesh, "order", 0), mesh, s, staged));
                    continue;
                }
                if (mesh.Mesh.SurfaceGetMaterial(s) is not StandardMaterial3D m) continue;
                if (m.ResourceName.EndsWith("#add")) m.BlendMode = BaseMaterial3D.BlendModeEnum.Add;
                if (m.AlbedoTexture is ImageTexture texture && texture.GetImage() is { } image && !image.HasMipmaps())
                {
                    // Senza versioni ridotte, da lontano i disegni fitti sfarfallano.
                    image.GenerateMipmaps();
                    m.AlbedoTexture = ImageTexture.CreateFromImage(image);
                }
                m.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic;
                if (m.Transparency == BaseMaterial3D.TransparencyEnum.Alpha) clear.Add(((int)Extra(mesh, "order", 0), mesh, s, m));
            }
        var places = clear.Select(c => c.Order).Distinct().Order().ToList();
        for (int i = 0; i < clear.Count; i++)
        {
            var own = clear[i].Material is ShaderMaterial ? clear[i].Material : (Material)clear[i].Material.Duplicate();
            own.RenderPriority = Rank(places.IndexOf(clear[i].Order), places.Count);
            clear[i].Mesh.SortingOffset = i * Apart; // a pari posto va prima il più lontano; alla stessa distanza, l'ordine del file
            clear[i].Mesh.SetSurfaceOverrideMaterial(clear[i].Surface, own);
        }
    }

    /// <summary>L'ultimo posto per ciò che sta in un modello: dopo ci sono solo i segni, che il gioco disegna quando la mappa è finita (0x001E83FC).</summary>
    public const int Last = 120;

    private const float Apart = 1e-5f;

    private static int Rank(int at, int all)
    {
        int room = Last - (int)Material.RenderPriorityMin;
        return Last - (all <= room ? all - 1 - at : (int)((long)(all - 1 - at) * room / all));
    }

    /// <summary>
    /// Più modelli in fila insieme, come fa il gioco (0x003F8910): prima lo strato, poi la precedenza scritta nel modello (quattro bit), poi il materiale creato per primo.
    /// Sulla mappa del mondo l'acqua sta in un file suo, che si carica prima, e va sotto la sabbia e i boschi, che sono trasparenti anche loro.
    /// </summary>
    public static void Together(IEnumerable<Node3D> models)
    {
        var clear = models.SelectMany((model, m) => Meshes(model).SelectMany(mesh => Enumerable.Range(0, mesh.Mesh.GetSurfaceCount())
            .Select(s => (Material: mesh.GetSurfaceOverrideMaterial(s), Key: ((int)Extra(mesh, "layer", 0), (int)Extra(mesh, "priority", 0) & 15, m, (int)Extra(mesh, "order", 0))))))
            .Where(c => c.Material is ShaderMaterial staged ? staged.Shader.Code.Contains("ALPHA =") : c.Material is StandardMaterial3D { Transparency: BaseMaterial3D.TransparencyEnum.Alpha })
            .OrderBy(c => c.Key).ToArray();
        var places = clear.Select(c => c.Key).Distinct().ToList();
        foreach (var (material, key) in clear) material.RenderPriority = Rank(places.IndexOf(key), places.Count);
    }

    private static Variant Extra(Node node, string name, Variant otherwise) =>
        node.HasMeta("extras") && node.GetMeta("extras").Obj is Godot.Collections.Dictionary extras && extras.TryGetValue(name, out var value)
            ? value : otherwise;

    /// <summary>Le parti nascoste diventano tracce vere dell'animazione, così seguono anche pausa e ripetizione.</summary>
    private static void FixVisibility(Node3D model)
    {
        var holder = Holder(model, "visibility");
        if (holder == null) return;
        var data = Extra(holder, "visibility", default).AsGodotDictionary();
        var byName = new Dictionary<string, MeshInstance3D>();
        foreach (var mesh in Meshes(model)) byName[mesh.Name] = mesh;

        var hidden = data["hidden"].AsGodotArray().Select(n => n.AsString()).ToHashSet();
        foreach (string name in hidden) if (byName.TryGetValue(name, out var mesh)) mesh.Visible = false;
        var player = Player(model);
        if (player == null) return;

        double fps = data["fps"].AsDouble();
        var root = player.GetNode(player.RootNode);
        var animated = new HashSet<string>();
        var tracks = data["animations"].AsGodotDictionary();
        foreach (var parts in tracks.Values) foreach (var n in parts.AsGodotDictionary().Keys) animated.Add(n.AsString());
        foreach (string clip in player.GetAnimationList())
        {
            var animation = player.GetAnimation(clip);
            var parts = tracks.TryGetValue(clip, out var found) ? found.AsGodotDictionary() : new Godot.Collections.Dictionary();
            foreach (string name in animated)
            {
                if (!byName.TryGetValue(name, out var mesh)) continue;
                string frames = parts.TryGetValue(name, out var f) ? f.AsString() : hidden.Contains(name) ? "0" : "1";
                int track = animation.AddTrack(Animation.TrackType.Value);
                animation.TrackSetPath(track, $"{root.GetPathTo(mesh)}:visible");
                animation.ValueTrackSetUpdateMode(track, Animation.UpdateMode.Discrete);
                for (int i = 0; i < frames.Length; i++)
                    if (i == 0 || frames[i] != frames[i - 1]) animation.TrackInsertKey(track, i / fps, frames[i] == '1');
            }
        }
    }
}
