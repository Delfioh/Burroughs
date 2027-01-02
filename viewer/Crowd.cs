using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Field;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>Chi sta in piedi in una zona. Chi c'è e dove lo decidono le bandiere della storia: si riguardano quando una cambia.</summary>
public partial class Crowd : Node3D
{
    private readonly List<(Passerby Person, Node3D Model, AnimationPlayer Player)> _all = new();
    private Func<int, bool> _flag = _ => false;
    /// <summary>Chi parla: gli altri intanto non si vedono, e lui sta fermo (0x00274B38).</summary>
    public Passerby Speaker { get; private set; }

    /// <summary>Uno comincia a parlare, o ha finito: mentre parla non cammina.</summary>
    public void Turn(Passerby speaker)
    {
        foreach (var (person, model, player) in _all.Where(p => p.Person == (speaker ?? Speaker)))
        {
            if (person.Walks && player?.GetAnimationList() is { Length: > 1 } clips) { player.GetAnimation(clips[0]).LoopMode = Animation.LoopModeEnum.Linear; player.Play(clips[speaker == null ? 1 : 0]); }
            model.Rotation = new Vector3(0, Mathf.DegToRad(person.Facing), 0);
        }
        Speaker = speaker;
    }
    /// <summary>Chi c'è adesso.</summary>
    public IEnumerable<Passerby> Here => _all.Where(p => p.Person.Who.Here(_flag)).Select(p => p.Person);
    public IEnumerable<Node3D> Models => _all.Select(p => p.Model);

    private const int Pawn = 19;
    private const float PawnSize = 50;

    public void Put(string folder, IEnumerable<Passerby> people, Action<Node3D> dress)
    {
        foreach (var person in people)
        {
            string file = Path.Combine(folder, "personaggi", $"npc_{person.Who.Model:00}.glb");
            if (!GameFiles.Exists(file) || GlbScene.Copy(file, out _) is not { } model) continue;
            AddChild(model);
            model.Position = new Vector3(person.At.X, person.At.Y, person.At.Z);
            model.Rotation = new Vector3(0, Mathf.DegToRad(person.Facing), 0);
            // La pedina della mappa del mondo è disegnata piccola: il gioco la ingrandisce qui, guardando solo il numero della figura (0x001E3768).
            if (person.Who.Model == Pawn) model.Scale = Vector3.One * PawnSize;
            var player = GlbScene.Player(model);
            // La prima è di chi sta fermo, la seconda di chi cammina.
            if (player?.GetAnimationList() is { Length: > 0 } clips && clips[person.Walks && clips.Length > 1 ? 1 : 0] is var clip)
            {
                player.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
                player.GetAnimation(clip).LoopMode = Animation.LoopModeEnum.Linear;
                player.Play(clip);
                player.Advance(0);
            }
            dress(model);
            BeforeThePlace(model);
            _all.Add((person, model, player));
        }
    }

    /// <summary>
    /// La figura luminosa il gioco la disegna prima della mappa: gli aloni, poi il corpo (opaco al 40%, ma scrive la profondità), poi il
    /// resto, che dietro al corpo non passa più. Si mescola quindi con gli aloni sullo sfondo vuoto, mai con la roccia che ha alle
    /// spalle. Ordine e profondità letti nei comandi alla GPU. Qui: una sagoma nera e piena, gli aloni, il corpo. Gli aloni non si
    /// fermano sul terreno: così lo scarto dal gioco è minore (misurato nel deserto), il perché non è stato letto. Su Flynn invece sì, perché
    /// anche lui viene dopo: i suoi punti sono segnati nello stencil (<see cref="Shield"/>).
    /// </summary>
    private void BeforeThePlace(Node3D model)
    {
        var skins = new List<ShaderMaterial>();
        foreach (var mesh in GlbScene.Meshes(model))
            for (int s = 0; s < mesh.Mesh.GetSurfaceCount(); s++)
                if (mesh.GetSurfaceOverrideMaterial(s) is ShaderMaterial skin) skins.Add(skin);
        if (!skins.Any(m => m.Shader.Code.Contains("blend_add"))) return;
        foreach (var body in skins.Where(m => m.Shader.Code.Contains("blend_mix") && m.Shader.Code.Contains("ALPHA =")).ToList())
        {
            foreach (var glow in skins.Where(m => m.Shader.Code.Contains("blend_add")))
            {
                glow.RenderPriority = body.RenderPriority - 1;
                glow.Shader = GlbScene.Compiled(Stenciled(Moded(glow.Shader.Code, "depth_test_disabled"), "read, compare_not_equal"));
                Glows = true;
            }
            body.NextPass = new ShaderMaterial { Shader = new Shader { Code = "shader_type spatial;\nrender_mode unshaded, cull_back;\nvoid fragment() { ALBEDO = vec3(0.0); }\n" } };
        }
    }

    /// <summary>Se qui c'è una figura luminosa.</summary>
    public bool Glows { get; private set; }

    /// <summary>Gli aloni non passano sopra a questa figura.</summary>
    public static void Shield(Node3D figure)
    {
        foreach (var mesh in GlbScene.Meshes(figure))
            for (int s = 0; s < mesh.Mesh.GetSurfaceCount(); s++)
                if (mesh.GetSurfaceOverrideMaterial(s) is ShaderMaterial skin && !skin.Shader.Code.Contains("stencil_mode") && !skin.Shader.Code.Contains("blend_add"))
                    skin.Shader = GlbScene.Compiled(Stenciled(skin.Shader.Code, "write, compare_always"));
    }

    private static string Stenciled(string code, string mode)
    {
        int end = code.IndexOf(';', code.IndexOf("render_mode", StringComparison.Ordinal)) + 1;
        return code[..end] + $"\nstencil_mode {mode}, 1;" + code[end..];
    }

    private static string Moded(string code, string mode)
    {
        int end = code.IndexOf(';', code.IndexOf("render_mode", StringComparison.Ordinal));
        return code[..end] + ", " + mode + code[end..];
    }

    public void Watch(Func<int, bool> flag) => _flag = flag;

    /// <summary>Chi conta per l'ombra, dall'ultima volta che si è guardato.</summary>
    public IReadOnlyCollection<Passerby> InView { get; private set; } = Array.Empty<Passerby>();

    /// <summary>Chi si disegna da qui (<see cref="Passerby.Seen"/>).</summary>
    public void See(bool staged, bool world, System.Numerics.Vector3 hero, Vector3 eye, Vector3 look)
    {
        var (view, drawn) = Passerby.Seen(Here.ToList(), Speaker, staged, world, hero, new(eye.X, eye.Y, eye.Z), new(look.X, look.Y, look.Z));
        InView = view;
        foreach (var p in _all) p.Model.Visible = drawn.Contains(p.Person);
    }

    /// <summary>Un passo, trenta al secondo.</summary>
    public void Step()
    {
        if (Speaker != null) return;
        foreach (var (person, model, _) in _all.Where(p => p.Person.Walks))
        {
            person.Step();
            model.Position = new Vector3(person.At.X, person.At.Y, person.At.Z);
            model.Rotation = new Vector3(0, Mathf.DegToRad(person.Facing), 0);
        }
    }

    /// <summary>I fotogrammi in cui chi cammina posa un piede e poi l'altro.</summary>
    private static readonly int[] One = { 1, 41, 81 }, Other = { 21, 61, 101 };

    /// <param name="treads">Chi ha posato un piede, dove, e se è il primo dei due.</param>
    public void Advance(double seconds, Action<System.Numerics.Vector3, bool> treads)
    {
        foreach (var (person, model, player) in _all)
        {
            if (player == null || !person.Who.Here(_flag) || Speaker != null && Speaker != person) continue; // chi non si disegna si muove e si sente lo stesso
            double before = player.CurrentAnimationPosition * 30;
            player.Advance(seconds);
            if (!person.Walks || Speaker != null) continue;
            double now = player.CurrentAnimationPosition * 30;
            bool one = One.Any(f => before < f && now >= f);
            if (one || Other.Any(f => before < f && now >= f)) treads(person.At, one);
        }
    }
}
