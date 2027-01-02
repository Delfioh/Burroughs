using Burroughs.Formats;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Events;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Flynn in piedi con addosso i pezzi che si guardano, dal fabbro e in Equip. Telecamera: 0x00299974 e 0x002A0DE8; posto, scala e verso: 0x0018F560;
/// scheletro e animazione: 0x00294A64; pezzi: 0x00294848; luci: status/status.bcenv, così come sono (0x002A0C54).
/// </summary>
public partial class Mannequin : SubViewport
{
    /// <summary>Lo schermo alto del 3DS, che la telecamera riempie.</summary>
    private static readonly Vector2 Whole = new(400, 240);
    private readonly string _folder;
    private readonly Dictionary<string, MeshInstance3D[]> _pieces = new();
    private readonly Variant _lights;
    private Skeleton3D _skeleton;
    private AnimationPlayer _player;
    private string[] _on = Array.Empty<string>();
    private readonly Posing _pose = new();
    private Camera3D _camera;
    private Node3D _body;
    private int _playing;
    private double _time, _unseen = Forgets;
    /// <summary>Dopo quanti passi senza vederlo torna com'era: cambiando vestito sparisce per due.</summary>
    private const int Forgets = 5;

    /// <summary>La levetta è sua: gli elenchi si scorrono con la croce.</summary>
    public static bool Poses => Engine.GetProcessFrames() - _seen <= 1;
    private static ulong _seen;
    public void Next() => _pose.Next();

    public Mannequin() { }

    /// <param name="all">I dati scritti dalla sonda.</param>
    public Mannequin(string all)
    {
        (_folder, TransparentBg, OwnWorld3D, RenderTargetUpdateMode) = (Path.Combine(all, "luoghi"), true, true, UpdateMode.Disabled);
        _lights = Json.ParseString(GameFiles.ReadAllText(Path.Combine(all, "interfaccia", "status", Lamps)));
    }

    private const string Lamps = "luci.json";
    /// <summary>Se la sonda ha già scritto ciò che serve: senza, si gioca lo stesso.</summary>
    public static bool Has(string all) => GameFiles.Exists(Path.Combine(all, "interfaccia", "status", Lamps)) && GameFiles.Exists(Path.Combine(all, "luoghi", "vesti.txt"));

    public override void _Ready()
    {
        Msaa3D = Msaa.Msaa4X; // sempre, anche quando il mondo ci rinuncia: è piccolo
        AddChild(_camera = new Camera3D { Position = Eye, Fov = 35, Near = 0.1f, Far = 25600, KeepAspect = Camera3D.KeepAspectEnum.Height, Current = true });
        var body = _body = Hero.Bare(_folder);
        AddChild(body);
        body.Position = new Vector3(1.2f, 5.3f, 0.5f);
        (_skeleton, _player) = (GlbScene.Skeletons(body).First(), GlbScene.Player(body));
        Stand();
    }

    private static readonly Vector3 Eye = new(0, 6.3f, 4.5f);

    private void Stand()
    {
        (_body.Scale, _body.RotationDegrees, _camera.Position) = (Vector3.One * _pose.Scale, new Vector3(0, _pose.Turn, 0), Eye + new Vector3(0, _pose.Lift, 0));
        string clip = Hero.Clip(_pose.Clip);
        if (_playing == _pose.Clip && _player.IsPlaying() || !_player.HasAnimation(clip)) return;
        _playing = _pose.Clip;
        _player.GetAnimation(clip).LoopMode = Animation.LoopModeEnum.Linear;
        _player.Play(clip);
    }

    public override void _Process(double delta)
    {
        if (_body == null) return;
        _time += delta * 30;
        for (; _time >= 1; _time--)
        {
            if (++_unseen > Forgets) _pose.Rest();
            else if (Poses) { var way = Fingers.Lever(); _pose.Step(way.X, way.Y); }
        }
        Stand();
    }

    /// <summary>Lo veste; i pezzi già visti restano pronti.</summary>
    public void Wear(IEnumerable<int> worn)
    {
        var on = Hero.Pieces(_folder, worn);
        if (on.SequenceEqual(_on)) return;
        foreach (string piece in on)
        {
            if (_pieces.ContainsKey(piece)) continue;
            _pieces[piece] = Hero.Put(_folder, piece, _skeleton);
            GlbScene.Shine(_lights.AsGodotDictionary(), _skeleton);
        }
        foreach (var (piece, meshes) in _pieces) foreach (var mesh in meshes) mesh.Visible = on.Contains(piece);
        _on = on;
    }

    /// <summary>Lo disegna, col bordo destro in quello dello schermo.</summary>
    /// <param name="view">Quanto è grande lo schermo, in pixel nostri.</param>
    public void Draw(CanvasItem on, Vector2 view)
    {
        float zoom = view.Y / Whole.Y;
        var size = (Vector2I)(Whole * zoom).Round();
        if (Size != size) Size = size;
        (_unseen, _seen) = (0, Engine.GetProcessFrames());
        RenderTargetUpdateMode = UpdateMode.Once; // solo quando serve: chi lo disegna lo chiede a ogni fotogramma
        on.DrawTextureRect(GetTexture(), new Rect2(view.X - size.X, 0, size), false);
    }
}
