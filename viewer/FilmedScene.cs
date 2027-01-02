using Burroughs.Formats;
using System;
using System.IO;
using System.Linq;
using Godot;

namespace Burroughs.Viewer;

/// <summary>Una scena girata: un modello che si muove da solo, portato a mano all'istante voluto, e le telecamere che lo riprendono.</summary>
public sealed class FilmedScene
{
    private readonly AnimationPlayer _player;
    private readonly StageMotion _motion;
    private readonly Shot[] _shots;

    private sealed record Shot(float Fov, float Near, float Far, float[][] Frames, float[] Fovs)
    {
        /// <summary>L'obiettivo a quel passo: nel viaggio di un terminale va da largo a strettissimo, e a metà taglia.</summary>
        public float Opening(double step)
        {
            if (Fovs == null) return Fov;
            double at = Math.Min(step, Fovs.Length - 1);
            float a = Fovs[(int)at], b = Fovs[Math.Min((int)at + 1, Fovs.Length - 1)];
            return Math.Abs(a - b) > Cuts ? a : Mathf.Lerp(a, b, (float)(at - (int)at));
        }
        public const float Cuts = 0.2f;
    }

    public Node3D Model { get; }
    /// <summary>Quanti passi dura l'animazione in corso, o la prima ripresa se il modello non ne ha.</summary>
    public int Steps => _motion?.Frames ?? (_shots.Length > 0 ? _shots[0].Frames.Length : _player == null ? 1 : Math.Max(1, (int)Math.Round(_player.CurrentAnimationLength * 30)));
    public int Shots => _shots.Length;
    public int StepsOf(int shot) => _shots[shot].Frames.Length;

    /// <param name="shots">I nomi delle riprese: file .telecamera.json nella stessa cartella.</param>
    public FilmedScene(Node parent, string folder, string name, params string[] shots)
    {
        Model = GlbScene.Load(Path.Combine(folder, name + ".glb"), out var error) ?? throw new InvalidDataException($"{name}: {error}");
        parent.AddChild(Model);
        Model.Visible = false;
        // L'ingombro è calcolato a scheletro fermo: qui le ossa vanno lontano, e il motore toglierebbe pezzi che si vedono.
        foreach (var mesh in GlbScene.Meshes(Model)) mesh.ExtraCullMargin = 16384;
        _player = GlbScene.Player(Model);
        if (_player != null) { _player.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual; _player.Play(_player.GetAnimationList().First()); }
        _motion = Model.GetChildren().OfType<StageMotion>().FirstOrDefault();
        _shots = shots.Select(s => Read(Path.Combine(folder, s + ".telecamera.json"))).ToArray();
    }

    private Shot Read(string file)
    {
        var view = Json.ParseString(GameFiles.ReadAllText(file)).AsGodotDictionary();
        var (near, far) = (view["near"].AsSingle(), view["far"].AsSingle());
        if (view.TryGetValue("fog", out var fog) && fog.AsFloat32Array() is { Length: 5 } f)
        {
            GlbScene.Set(Model, "fog_color", new Vector3(f[0], f[1], f[2]));
            GlbScene.Set(Model, "fog_strength", 1f);
            GlbScene.Set(Model, "fog_range", new Vector4(f[3], f[4], near, far));
        }
        return new Shot(view["fov"].AsSingle(), near, far, view["frames"].AsGodotArray().Select(r => r.AsFloat32Array()).ToArray(), view.TryGetValue("fovs", out var opening) ? opening.AsFloat32Array() : null);
    }

    /// <summary>
    /// Passa a un'altra animazione delle ossa, se c'è. I materiali restano sulla prima del file, come nel gioco: misurato sulle opacità
    /// che arrivano alla GPU durante la caduta, dove le due animazioni danno valori molto diversi.
    /// </summary>
    public void Play(string name)
    {
        if (_player != null && _player.HasAnimation(name)) _player.Play(name);
    }

    /// <summary>La sua animazione numero tanti, ossa e materiali insieme: nei terminali ogni ripresa ha la sua (0x00263BB4).</summary>
    public void Turn(int animation)
    {
        if (_player == null) return;
        string[] names = _player.GetAnimationList();
        if (animation >= names.Length) return;
        _player.Play(names[animation]);
        _motion?.Reset();
        if (animation > 0) _motion?.Play(names[animation]);
    }

    /// <summary>Porta modello e telecamera a quel passo, anche a metà tra due.</summary>
    public void At(double step, Camera3D camera, int shot = 0)
    {
        Pose(step);
        var view = _shots[shot];
        (camera.Fov, camera.Near, camera.Far) = (Mathf.RadToDeg(view.Opening(step)), view.Near, view.Far);
        var (from, to, up) = Eye(step, shot);
        camera.LookAtFromPosition(from, to, up);
    }

    /// <summary>Solo il modello.</summary>
    public void Pose(double step)
    {
        const double Tick = 1 / 30.0;
        _player?.Seek(step * Tick, true);
        if (_motion != null) _motion.Pinned = step * Tick;
    }

    public (float Fov, float Near, float Far) Lens(int shot = 0) => (_shots[shot].Fov, _shots[shot].Near, _shots[shot].Far);

    /// <summary>Solo la telecamera: da dove, verso dove, e quale lato sta in alto.</summary>
    public (Vector3 From, Vector3 To, Vector3 Up) Eye(double step, int shot = 0)
    {
        var view = _shots[shot];
        double at = Math.Min(step, view.Frames.Length - 1);
        var (a, b) = (view.Frames[(int)at], view.Frames[Math.Min((int)at + 1, view.Frames.Length - 1)]);
        float share = Math.Abs(view.Opening((int)at) - view.Opening((int)at + 1)) > Shot.Cuts ? 0 : (float)(at - (int)at); // dove taglia non si passa da un posto all'altro
        float V(int i) => Mathf.Lerp(a[i], b[i], share);
        return (new Vector3(V(0), V(1), V(2)), new Vector3(V(3), V(4), V(5)), a.Length > 6 ? new Vector3(V(6), V(7), V(8)) : Vector3.Up);
    }
}
