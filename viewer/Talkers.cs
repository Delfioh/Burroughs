using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Events;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>I demoni che parlano da vicino: il disegno grande, i suoi pezzi e come si muovono (tex/devbu.ttd, <see cref="TalkerPose"/>).</summary>
public sealed class Talkers
{
    private readonly string _folder;
    private readonly SpriteTable _table;
    private readonly MotionPack _moves;
    private readonly Dictionary<int, Texture2D> _faces = new();
    private readonly Random _random = new();

    /// <param name="all">La cartella uscita.</param>
    public Talkers(string all)
    {
        _folder = Path.Combine(all, "battaglia", "parlanti");
        string sheet = Path.Combine(_folder, "ritagli.ttd"), moves = Path.Combine(_folder, "moti.bin");
        if (File.Exists(sheet)) Sheet = new SpriteSheet(_folder, name => name[^3..]);
        if (Sheet != null) _table = Sheet.Table;
        if (File.Exists(moves)) _moves = MotionPack.Parse(File.ReadAllBytes(moves), MotionPack.Talkers);
        string places = Path.Combine(_folder, "posti.txt");
        if (Sheet == null && File.Exists(places))
            foreach (var p in File.ReadLines(places).Select(l => l.Split('\t'))) _places[int.Parse(p[0])] = new Vector2(int.Parse(p[1]), int.Parse(p[2]));
    }

    public SpriteSheet Sheet { get; }
    /// <summary>Quello che si muove; null con una cartella estratta prima che la sonda prendesse i moti.</summary>
    public TalkerPose Pose(int picture, int kind) => _table == null || _moves == null ? null : new(picture, kind, _table, _moves, _random.Next);

    private readonly Dictionary<int, Vector2> _places = new();
    /// <summary>Il disegno fermo, e dov'è sullo schermo da 400 per 240: per le cartelle estratte prima.</summary>
    public (Texture2D Face, Rect2 At)? Still(int picture)
    {
        if (!_faces.TryGetValue(picture, out var face))
        {
            string file = Path.Combine(_folder, $"{picture:000}.png");
            _faces[picture] = face = File.Exists(file) ? ImageTexture.CreateFromImage(Image.LoadFromFile(file)) : null;
        }
        return face == null ? null : (face, new Rect2(_places.GetValueOrDefault(picture), face.GetSize()));
    }
}

/// <summary>Il demone che parla da vicino, in battaglia e negli eventi (comandi 146 e 147).</summary>
public partial class NearFace : Node2D
{
    private const int Most = 6; // il corpo e quattro occhi, uno di scorta
    private static readonly CanvasItemMaterial Sum = new() { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };

    private readonly Talkers _talkers;
    private readonly Func<BattleCues> _cues;
    private readonly Func<int, int> _picture;
    private readonly Func<bool> _cleared;
    private readonly List<Node2D> _leaves = new();
    private TalkerPose _pose;
    private TalkerPiece[] _pieces = Array.Empty<TalkerPiece>();
    private int? _who;
    private double _time;

    public NearFace() { }
    /// <param name="all">La cartella uscita.</param>
    /// <param name="picture">Il disegno di un demone, dal suo numero.</param>
    /// <param name="cleared">La scena è sgombra: 063 spegne anche lui (0x00295780) finché non è finito il conto.</param>
    public NearFace(string all, Func<BattleCues> cues, Func<int, int> picture, Func<bool> cleared = null)
    {
        (_talkers, _cues, _picture, _cleared, Visible) = (new Talkers(all), cues, picture, cleared, false);
        for (int i = 0; i < Most; i++)
        {
            int k = i;
            var leaf = new Node2D();
            leaf.Draw += () => Draws(leaf, k);
            _leaves.Add(leaf);
            AddChild(leaf);
        }
    }

    /// <summary>Quanto sta più a destra, per lasciar posto a un elenco: come fa Pocky a schermo singolo (config/hud_layouts.txt, "scene").</summary>
    public float Leans { get; set; }
    private float _leaning;
    private const float Sways = 600; // nostra: ci scivola in un quinto di secondo, invece di saltarci

    public override void _Process(double delta)
    {
        var cues = _cues?.Invoke();
        _leaning = cues?.Speaker == null || cues.SpeakerAlpha <= 0 ? Leans : Mathf.MoveToward(_leaning, Leans, Sways * (float)delta);
        if (cues?.Speaker is not { } who || cues.SpeakerAlpha <= 0) { (Visible, _who, _pose) = (false, null, null); return; }
        Visible = _cleared?.Invoke() != true;
        if (who != _who || !cues.SpeakerLeaves && _left)
        {
            bool swaps = _who != null && cues.SpeakerAlpha >= 1; // una trasformazione: c'è già
            (_who, _pose, _time, _left) = (who, _talkers.Pose(_picture(who), Party.PoseOf(who)), 0, false);
            while (swaps && _pose is { Here: false }) _pose.Step();
        }
        if (cues.SpeakerLeaves) { _left = true; _pose?.Leaves(); }
        for (_time += delta * 30; _time >= 1; _time--) _pose?.Step();
        _pieces = _pose?.Pieces().Take(Most).ToArray() ?? Array.Empty<TalkerPiece>();
        // mentre compare o se ne va comanda il conto dello script, che è lo stesso ma parte un passo prima o dopo
        if (_pose is { Here: false }) for (int i = 0; i < _pieces.Length; i++) _pieces[i] = _pieces[i] with { Seen = cues.SpeakerAlpha };

        var view = GetViewport().GetVisibleRect().Size;
        float zoom = view.Y / 240;
        (Scale, Position) = (Vector2.One * zoom, new Vector2((view.X - 400 * zoom) / 2 + _leaning * zoom, 0));
        for (int i = 0; i < Most; i++)
        {
            _leaves[i].Material = i < _pieces.Length && _pieces[i].Adds ? Sum : null;
            _leaves[i].QueueRedraw();
        }
    }
    private bool _left;

    private void Draws(CanvasItem on, int i)
    {
        if (_pose == null)
        {
            if (i == 0 && _who is { } who && _talkers.Still(_picture(who)) is { } still) on.DrawTextureRect(still.Face, still.At, false, new Color(1, 1, 1, _cues().SpeakerAlpha));
            return;
        }
        if (i >= _pieces.Length || _pieces[i] is not { Seen: > 0 } piece || _talkers.Sheet.Numbered(piece.Part) is not (>= 0 and var id)) return;
        var pivot = new Vector2(piece.Pivot.X, piece.Pivot.Y);
        on.DrawSetTransform(new Vector2(piece.At.X, piece.At.Y) + pivot, piece.Turn, new Vector2(piece.Wide, piece.High));
        var laid = _talkers.Sheet.Laid(id);
        _talkers.Sheet.Draw(on, id, piece.Inside ? new Rect2(laid.Position - pivot, laid.Size) : laid, new Color(1, 1, 1, Math.Min(1, piece.Seen)));
    }
}
