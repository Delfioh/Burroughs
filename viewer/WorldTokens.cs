using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Field;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>Ciò che sta in piedi sulla mappa del mondo: la pedina di Flynn, quelle dei nemici, i segni dei luoghi e il cartello di quello che si tocca.</summary>
public partial class WorldTokens : Node3D
{
    /// <summary>I segni stanno in piedi e girano solo con la telecamera: visti da lassù sembrano schiacciati (0x0025AB10). Chi sta davanti li copre (0x001E8460).</summary>
    private const string Code = @"shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled;
uniform sampler2D icon : filter_linear, repeat_disable;
uniform float part = 1.0;
void fragment() { vec4 c = texture(icon, vec2(UV.x * part, UV.y)); ALBEDO = c.rgb; ALPHA = c.a; }";
    private static readonly Shader Paint = new() { Code = Code };
    /// <summary>Il tappeto si somma a quello che ha sotto (0x001E8B34).</summary>
    private static readonly Shader Shine = new() { Code = Code.Replace("blend_mix", "blend_add") };

    /// <summary>Una pedina è grande cinquanta volte il suo modello (0x00266050).</summary>
    private const float Scale_ = 50;
    /// <summary>Un segno: il disegno, il suo cartello e le nove caselle stese a terra (Lmap_scan, 0x001E8B7C).</summary>
    private sealed record Sign(Doorway Door, Landmark Mark, MeshInstance3D Icon, MeshInstance3D Board, MeshInstance3D Rug);

    private sealed class Piece
    {
        public Node3D Model;
        public AnimationPlayer Player;
        public Vector3 From, To;
        public string Clip;
    }

    private readonly Dictionary<Wanderer, Piece> _foes = new();
    private readonly List<Sign> _signs = new();
    /// <summary>I segni già trovati: sta nella partita.</summary>
    private ISet<int> _known = new HashSet<int>();
    private string _folder;
    private Action<Node3D> _dress;
    private Piece _hero;
    private float _pace = 1, _size = 1, _sizeBefore = 1;

    /// <summary>0x002EABF4: quale segno sta su quale punto, e che cosa dice il cartello.</summary>
    private static (string Icon, string Board) Of(Doorway door) => door.Kind switch
    {
        DoorwayKind.Place => ("lmap_ar_map", "lmap_action_in"),
        DoorwayKind.Challenge => ("lmap_ar_event02", "lmap_action_in"),
        DoorwayKind.Digging => ("lmap_ar_treasure", "lmap_action_investigation"),
        _ when door.Speaks => ("lmap_ar_event02", "lmap_action_in"),
        _ => (null, null),
    };

    public void Prepare(string folder, Action<Node3D> dress)
    {
        (_folder, _dress) = (folder, dress);
        _hero = Load("lmap_pc");
    }

    private Piece Load(string name)
    {
        string file = Path.Combine(_folder, "sagome", name + ".glb");
        if (!GameFiles.Exists(file)) return null;
        var model = GlbScene.Load(file, out var error) ?? throw new InvalidDataException($"{name}.glb: {error}");
        AddChild(model);
        model.Scale = Vector3.One * Scale_;
        _dress(model);
        var piece = new Piece { Model = model, Player = GlbScene.Player(model) };
        if (piece.Player == null) return piece;
        piece.Player.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        foreach (string clip in piece.Player.GetAnimationList()) piece.Player.GetAnimation(clip).LoopMode = Animation.LoopModeEnum.Linear;
        piece.Player.Play(piece.Clip = piece.Player.GetAnimationList()[0]);
        return piece;
    }

    private MeshInstance3D Quad(string name, Shader shader, int priority)
    {
        string file = Path.Combine(_folder, "segni", name + ".png");
        if (!GameFiles.Exists(file)) return null;
        var paint = new ShaderMaterial { Shader = shader, RenderPriority = priority };
        paint.SetShaderParameter("icon", HdPack.Load(file));
        var quad = new MeshInstance3D { Mesh = new QuadMesh(), MaterialOverride = paint, Visible = false };
        AddChild(quad);
        return quad;
    }

    public void Mark(IEnumerable<Doorway> doors, ISet<int> known, Vector3 hero)
    {
        var before = _signs.ToDictionary(s => s.Door, s => s.Mark); // cambia una bandiera: chi c'era resta com'era
        foreach (var sign in _signs) foreach (var part in new[] { sign.Icon, sign.Board, sign.Rug }) part?.QueueFree();
        _signs.Clear();
        _known = known;
        foreach (var door in doors)
        {
            var (name, board) = Of(door);
            if (name == null || Quad(name, Paint, GlbScene.Last + 3) is not { } icon) continue;
            if (!before.TryGetValue(door, out var mark)) (mark = new Landmark(door.At, known.Contains(door.Row))).Arrive(Plain(hero));
            var sign = new Sign(door, mark, icon, Quad(board, Paint, GlbScene.Last + 2), Quad("lmap_scan", Shine, GlbScene.Last + 1));
            // Colori intatti, come nei sotterranei: filtro e bagliore non li toccano. Il tappeto invece si mescola con la strada.
            icon.Layers = 1 | 1u << Signs.Alone - 1;
            if (sign.Board != null) sign.Board.Layers = icon.Layers;
            if (sign.Rug != null)
                sign.Rug.Transform = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(door.Facing)) * new Basis(Vector3.Right, -Mathf.Pi / 2)
                    * Basis.FromScale(new Vector3(Landmark.Rug, Landmark.Rug, 1)), To(door.At) + Vector3.Up * Landmark.Up);
            _signs.Add(sign);
        }
    }

    public void Arrive(Vector3 hero) { foreach (var sign in _signs) sign.Mark.Arrive(Plain(hero)); }

    private static System.Numerics.Vector3 Plain(Vector3 v) => new(v.X, v.Y, v.Z);
    private static Vector3 To(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

    private void Place(Sign sign, float turned)
    {
        var (mark, door) = (sign.Mark, sign.Door);
        var basis = new Basis(Vector3.Up, turned);
        var at = To(door.At) + Vector3.Up * (Landmark.Up + mark.Height);
        sign.Icon.Visible = mark.Visible;
        sign.Icon.Transform = new Transform3D(basis * Basis.FromScale(new Vector3(2 * mark.Half, 2 * mark.Half, 1)), at + basis * new Vector3(mark.Aside, 0, 0));
        if (sign.Rug != null) sign.Rug.Visible = mark.Visible;
        if (sign.Board == null) return;
        if (sign.Board.Visible = Landmark.BoardWide * mark.Unroll > 1) Unroll(sign.Board, at, basis, mark.Aside, mark.Unroll);
    }

    private static void Unroll(MeshInstance3D board, Vector3 at, Basis basis, float aside, float part)
    {
        float wide = Landmark.BoardWide * part;
        ((ShaderMaterial)board.MaterialOverride).SetShaderParameter("part", part);
        board.Transform = new Transform3D(basis * Basis.FromScale(new Vector3(wide, Landmark.BoardHigh, 1)), at + basis * new Vector3(aside - Landmark.BoardBack + wide / 2, -Landmark.BoardDown, 0));
    }

    private MeshInstance3D _talk;
    private bool _heard;

    /// <summary>
    /// Il cartello "Talk" sopra chi ha qualcosa da dire, già tutto aperto: 500 più su della persona e spostato di 360 come quelli dei luoghi (0x001E8F34). Mentre uno script gira non si vede.
    /// Solo qui: nei sotterranei la stessa bandiera viene sempre spenta (0x001D3444).
    /// </summary>
    public void Hail(System.Numerics.Vector3? who, float turned)
    {
        _heard = who != null;
        if (who is not { } at) return;
        if (_talk == null && (_talk = Quad("lmap_action_talk", Paint, GlbScene.Last + 2)) != null) _talk.Layers = 1 | 1u << Signs.Alone - 1;
        if (_talk != null) Unroll(_talk, To(at) + Vector3.Up * 500, new Basis(Vector3.Up, turned), -360, 1);
    }

    /// <param name="look">Quale dei tre aspetti ha la pedina: ferma dritta, o piegata da un lato.</param>
    /// <param name="lean">Quanto si inclinano i nemici: <see cref="Wanderers.Lean"/>.</param>
    public void Follow(Vector3 hero, Token token, int look, IEnumerable<Wanderer> foes, Doorway touched, float turned, float lean, Action<int, Vector3> play)
    {
        (_sizeBefore, _size, _pace) = (_size, token.Size, token.Pace);
        if (_hero != null)
        {
            (_hero.From, _hero.To) = (_hero.To == default ? hero : _hero.To, hero);
            string clip = _hero.Player?.GetAnimationList().FirstOrDefault(c => c.StartsWith($"lmap_pc_{look}"));
            if (clip != null && clip != _hero.Clip) _hero.Player.Play(_hero.Clip = clip);
        }
        var here = foes.Where(f => !f.Hidden).ToHashSet();
        foreach (var gone in _foes.Keys.Where(k => !here.Contains(k)).ToArray()) { _foes[gone]?.Model.QueueFree(); _foes.Remove(gone); }
        foreach (var foe in here)
        {
            float bend = foe.Staged ? 0 : lean; // chi ha messo la storia sta dritto e guarda dove dice la tabella (0x003962B8)
            var at = new Vector3(foe.At.X, foe.At.Y + foe.Depth + bend * Wanderers.Lifts, foe.At.Z);
            if (!_foes.TryGetValue(foe, out var piece)) { _foes[foe] = piece = Load(foe.Staged ? "lmap_boss" : "lmap_ene"); if (piece != null) piece.To = at; }
            if (piece == null) continue;
            (piece.From, piece.To) = (piece.To, at);
            piece.Model.Rotation = bend > 0 ? new Vector3(-Mathf.DegToRad(Wanderers.Tilts) * bend, turned, 0) : new Vector3(0, Mathf.DegToRad(foe.Post?.Facing ?? 0), 0);
        }
        foreach (var sign in _signs)
        {
            if (_known.Contains(sign.Door.Row)) sign.Mark.Reveal();
            int sound = sign.Mark.Step(Plain(hero), touched == sign.Door);
            if (sound != 0) play(sound, new Vector3(sign.Mark.Point.X, sound == Beacon.Unrolled ? hero.Y + 120 : sign.Mark.Point.Y + Landmark.Up + sign.Mark.Height, sign.Mark.Point.Z));
            if (sign.Mark.Learned && sign.Door.Row >= 0) _known.Add(sign.Door.Row);
            Place(sign, turned);
        }
    }

    /// <summary>Fermo subito dov'è, senza sfumare da dov'era.</summary>
    public void Cut()
    {
        _sizeBefore = _size;
        if (_hero != null) _hero.From = _hero.To;
    }

    /// <param name="playing">Se gira uno script.</param>
    public void Draw(float share, bool playing)
    {
        if (_talk != null) _talk.Visible = _heard && !playing;
        if (_hero != null)
        {
            _hero.Model.Position = _hero.From.Lerp(_hero.To, share);
            float size = Mathf.Lerp(_sizeBefore, _size, share);
            _hero.Model.Visible = size > 0.1f; // 0x00265E24
            _hero.Model.Scale = Vector3.One * Scale_ * Mathf.Max(size, 0.01f);
        }
        foreach (var piece in _foes.Values.Where(p => p != null)) piece.Model.Position = piece.From.Lerp(piece.To, share);
    }

    public void Advance(double seconds)
    {
        _hero?.Player?.Advance(seconds * _pace);
        foreach (var piece in _foes.Values) piece?.Player?.Advance(seconds);
    }
}
