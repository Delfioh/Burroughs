using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Burroughs.Viewer;

/// <summary>Fa scorrere le texture, alternare le immagini e pulsare i colori di un fondale: un valore per fotogramma del gioco, sempre in ciclo.</summary>
public partial class StageMotion : Node
{
    private sealed record Clip(double Fps, int Frames, List<Track> Tracks)
    {
        /// <summary>L'ultimo valore: quello finale, o il penultimo se la sonda è di prima del 30/12.</summary>
        public int Last => Tracks.Count == 0 ? Frames - 1 : Math.Min(Frames, Tracks.Min(t => t.Values.Length / t.Size) - 1);
    }
    private sealed record Track(ShaderMaterial[] On, string Name, float[] Values, int Size);
    private readonly Dictionary<string, Clip> _clips = new();
    private Clip _clip;
    private readonly Clip _first;
    private double _time;
    private readonly Func<int, Texture2D> _pictures;
    private readonly int? _still = int.TryParse(Viewer.Argument("fotogramma"), out int still) ? still : null;
    private int _shown = -1;

    public int Frames => _clip?.Frames ?? 0;

    /// <summary>Se c'è, l'istante da mostrare: per ciò che segue un gesto invece di girare per conto suo.</summary>
    public double? Pinned { get; set; }

    public StageMotion() { }
    /// <param name="others">Quelle legate a un gesto, per nome: vedi <see cref="Play"/>.</param>
    public StageMotion(Godot.Collections.Dictionary data, Godot.Collections.Dictionary others, Dictionary<string, List<ShaderMaterial>> materials, Func<int, Texture2D> pictures)
    {
        _pictures = pictures;
        Clip Read(Godot.Collections.Dictionary from)
        {
            var clip = new Clip(from["fps"].AsDouble(), from["frames"].AsInt32(), new());
            foreach (var (material, moves) in from["tracks"].AsGodotDictionary())
                if (materials.TryGetValue(material.AsString(), out var on))
                    foreach (var (name, values) in moves.AsGodotDictionary())
                        clip.Tracks.Add(new(on.ToArray(), name.AsString(), values.AsFloat32Array(), name.AsString() switch { "diffuse" => 4, var n when n.StartsWith("tex") => 1, _ => 3 }));
            return clip;
        }
        _clip = _first = Read(data);
        if (others != null) foreach (var (name, clip) in others) _clips[name.AsString()] = Read(clip.AsGodotDictionary());
    }

    private StageMotion(StageMotion like, Func<ShaderMaterial, ShaderMaterial> own)
    {
        _pictures = like._pictures;
        Clip Mine(Clip clip) => clip with { Tracks = clip.Tracks.Select(t => t with { On = t.On.Select(own).ToArray() }).ToList() };
        _clip = _first = Mine(like._first);
        foreach (var (name, clip) in like._clips) _clips[name] = Mine(clip);
    }

    /// <summary>La stessa, dall'inizio, sui materiali di una copia: vedi <see cref="GlbScene.Copy"/>.</summary>
    /// <param name="own">Quale materiale della copia sta al posto di uno del primo.</param>
    public StageMotion For(Func<ShaderMaterial, ShaderMaterial> own) => new(this, own);

    /// <summary>Passa a un'altra animazione, dall'inizio. Se quel nome non c'è resta com'è.</summary>
    public void Play(string name)
    {
        if (_clips.TryGetValue(name, out var clip)) (_clip, _time, _shown) = (clip, 0, -1);
    }

    /// <summary>Torna a quella di partenza, che non ha nome.</summary>
    public void Reset() => (_clip, _time, _shown) = (_first, 0, -1);

    public override void _Process(double delta)
    {
        _time += delta;
        int frame = Pinned is { } pinned ? Math.Clamp((int)(pinned * _clip.Fps + 0.01), 0, _clip.Last) : (_still ?? (int)(_time * _clip.Fps)) % _clip.Frames;
        bool smooth = Pace.Smooth && Pinned == null && _still == null;
        if (frame == _shown && !smooth) return;
        bool turned = frame != _shown;
        _shown = frame;
        float share = smooth ? (float)(_time * _clip.Fps % 1) : 0;
        foreach (var (on, name, v, size) in _clip.Tracks)
        {
            int at = frame * size;
            if (size == 1 && !turned) continue;
            if (share > 0 && size > 1 && Halfway(v, at, size, share) is { } half)
            {
                Variant between = size == 4 ? new Vector4(half[0], half[1], half[2], half[3]) : GlbScene.Row(half, 0);
                foreach (var material in on) material.SetShaderParameter(GlbScene.Named(name), between);
                continue;
            }
            if (!turned) continue;
            Variant value = size == 1 ? _pictures((int)v[at]) : size == 4 ? new Vector4(v[at], v[at + 1], v[at + 2], v[at + 3]) : GlbScene.Row(v, at);
            foreach (var material in on) material.SetShaderParameter(GlbScene.Named(name), value);
        }
    }

    /// <summary>A metà strada verso il valore dopo; niente se sta fermo, o se il giro ricomincia: lì salta anche nel gioco.</summary>
    private static float[] Halfway(float[] v, int at, int size, float share)
    {
        if (at + size * 2 > v.Length) return null;
        var half = new float[size];
        bool moves = false;
        for (int i = 0; i < size; i++)
        {
            float by = v[at + size + i] - v[at + i];
            if (Math.Abs(by) > 0.2f) return null;
            moves |= by != 0;
            half[i] = v[at + i] + by * share;
        }
        return moves ? half : null;
    }
}
