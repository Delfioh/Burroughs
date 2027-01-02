using Burroughs.Formats;
using Label = Godot.Label;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Mostra i GLB scritti dalla sonda, caricandoli mentre gira: niente importazione, quindi niente copie del gioco nel progetto.
///   -- --modelli=cartella      dove cercarli (predefinita: ../uscita/modelli)
///   -- --foto=file.png         salva un'immagine e chiude
/// </summary>
public partial class Viewer : Node3D
{
    private readonly List<string> _files = new();
    private readonly List<string> _clips = new();
    private Node3D _model;
    private AnimationPlayer _player;
    private Camera3D _camera;
    private Label _label;
    private int _file, _clip;
    private float _yaw = 0.5f, _pitch = 0.15f, _distance = 3;
    private Vector3 _center;
    private bool _turning = true;

    public override void _Ready()
    {
        var world = new WorldEnvironment { Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.16f, 0.18f, 0.22f),
        } };
        AddChild(world);
        AddChild(_camera = new Camera3D { Fov = 40 });
        var layer = new CanvasLayer();
        AddChild(layer);
        layer.AddChild(_label = new Label { Position = new Vector2(16, 12) });

        string folder = Where.Part("modelli");
        if (Directory.Exists(folder)) _files.AddRange(GameFiles.List(folder, "*.glb").OrderBy(f => f, StringComparer.Ordinal));
        if (_files.Count == 0)
        {
            _label.Text = $"No .glb in {folder}\nRun the probe first: dotnet run --project Burroughs.Probe -- <smt4-extract folder>";
            GD.PrintErr(_label.Text);
            return;
        }
        Show(0);
        if (Argument("foto") is { } photo) TakePhoto(photo);
    }

    internal static string Argument(string name) =>
        Where.Said.Where(a => a.StartsWith($"--{name}=")).Select(a => a[(name.Length + 3)..]).FirstOrDefault();

    private static uint _sown;

    /// <summary>Da dove parte un dado: dall'orologio, o da --seme=N, ogni dado il suo, perché due giri con lo stesso seme siano uguali.</summary>
    internal static uint Luck => uint.TryParse(Argument("seme"), out uint seed) ? seed + 104729 * ++_sown : (uint)System.Environment.TickCount;

    /// <summary>Senza schermo (--headless) niente si disegna, e nessuno avvisa di averlo fatto.</summary>
    internal static bool Blind => DisplayServer.GetName() == "headless";

    /// <summary>Quando il quadro è disegnato; senza schermo, o col pilota che non disegna, al giro dopo.</summary>
    internal static SignalAwaiter Drawn(Node who) => Blind || !RenderingServer.RenderLoopEnabled ? who.ToSignal(who.GetTree(), SceneTree.SignalName.ProcessFrame)
        : who.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);

    private void Show(int index)
    {
        _file = Mathf.PosMod(index, _files.Count);
        _model?.QueueFree();
        _model = null;
        _player = null;
        _clips.Clear();

        _model = GlbScene.Load(_files[_file], out var error);
        if (_model == null) { _label.Text = $"{Path.GetFileName(_files[_file])}: does not load ({error})"; GD.PrintErr(_label.Text); return; }
        AddChild(_model);

        _player = GlbScene.Player(_model);
        if (_player != null) _clips.AddRange(_player.GetAnimationList());
        Frame();
        Play(0);
        GD.Print($"[visore] {Path.GetFileName(_files[_file])}: {Skeletons().Sum(s => s.GetBoneCount())} ossa, {_clips.Count} animazioni");
    }

    private IEnumerable<MeshInstance3D> Meshes() => GlbScene.Meshes(_model);
    private IEnumerable<Skeleton3D> Skeletons() => GlbScene.Skeletons(_model);

    /// <summary>I modelli del gioco hanno misure molto diverse: la telecamera si adatta a ciascuno.</summary>
    private void Frame()
    {
        Aabb? all = null;
        foreach (var mesh in Meshes())
        {
            var box = mesh.GlobalTransform * mesh.GetAabb();
            all = all?.Merge(box) ?? box;
        }
        var bounds = all ?? new Aabb(Vector3.Zero, Vector3.One);
        _center = bounds.GetCenter();
        _distance = Mathf.Max(bounds.Size.Length(), 0.01f) * 1.3f;
        _camera.Near = _distance / 200;
        _camera.Far = _distance * 10;
    }

    private void Play(int index)
    {
        if (_clips.Count > 0)
        {
            _clip = Mathf.PosMod(index, _clips.Count);
            // Un'animazione muove solo le ossa che le servono: le altre resterebbero dove le ha lasciate quella di prima.
            _player.Stop();
            foreach (var skeleton in Skeletons()) skeleton.ResetBonePoses();
            _player.GetAnimation(_clips[_clip]).LoopMode = Animation.LoopModeEnum.Linear;
            _player.Play(_clips[_clip]);
        }
        _label.Text = $"{Path.GetFileName(_files[_file])}  ({_file + 1}/{_files.Count})\n" +
            (_clips.Count > 0 ? $"{_clips[_clip]}  ({_clip + 1}/{_clips.Count})" : "no animation") +
            "\n\nleft/right: model   up/down: animation   space: stop turning   mouse: turn and zoom   B: battle";
    }

    public override void _Process(double delta)
    {
        if (_turning) _yaw += (float)delta * 0.4f;
        var offset = new Vector3(Mathf.Sin(_yaw) * Mathf.Cos(_pitch), Mathf.Sin(_pitch), Mathf.Cos(_yaw) * Mathf.Cos(_pitch));
        _camera.LookAtFromPosition(_center + offset * _distance, _center);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Keycode: Key.B }) { GetTree().ChangeSceneToFile("res://Battle.tscn"); return; }
        if (_files.Count == 0) return;
        if (e.IsActionPressed("ui_right")) Show(_file + 1);
        else if (e.IsActionPressed("ui_left")) Show(_file - 1);
        else if (e.IsActionPressed("ui_down")) Play(_clip + 1);
        else if (e.IsActionPressed("ui_up")) Play(_clip - 1);
        else if (e.IsActionPressed("ui_accept")) _turning = !_turning;
        else if (e is InputEventMouseMotion m && (m.ButtonMask & MouseButtonMask.Left) != 0)
        {
            _turning = false;
            _yaw -= m.Relative.X * 0.01f;
            _pitch = Mathf.Clamp(_pitch + m.Relative.Y * 0.01f, -1.5f, 1.5f);
        }
        else if (e is InputEventMouseButton { Pressed: true } b)
        {
            if (b.ButtonIndex == MouseButton.WheelUp) _distance *= 0.9f;
            if (b.ButtonIndex == MouseButton.WheelDown) _distance *= 1.1f;
        }
    }

    private async void TakePhoto(string path)
    {
        _turning = false;
        for (int i = 0; i < 20; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(path);
        Viewer.Close(GetTree());
    }

    private static bool _closing;

    /// <summary>
    /// L'unica uscita. Il motore libera i suoni un po' dopo averli fermati, da un altro filo: chi esce subito li lascia appesi. Un decimo di secondo gli basta.
    /// </summary>
    public static async void Close(SceneTree tree, int code = 0)
    {
        if (_closing) return;
        _closing = true;
        tree.Paused = true; // nessuno ne comincia altri
        var since = System.Diagnostics.Stopwatch.StartNew();
        // Una scena che sta entrando può cominciarne altri, e il suo caricamento può durare più dell'attesa: si conta dall'ultimo fermato, e anche in fotogrammi.
        for (int still = 0; still < 6 || since.ElapsedMilliseconds < 100; still++)
        {
            foreach (var player in tree.Root.FindChildren("*", nameof(AudioStreamPlayer), true, false).OfType<AudioStreamPlayer>().Where(p => p.Playing || p.StreamPaused))
            {
                player.Stop();
                player.StreamPaused = false;
                still = 0;
                since.Restart();
            }
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        }
        // I tasti premuti lasciano centinaia di oggetti ancora da raccogliere: se il motore si spegne mentre li si raccoglie, una volta ogni tanto si schianta.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        tree.Quit(code);
    }
}
