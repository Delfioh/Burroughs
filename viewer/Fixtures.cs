using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>Le cose che la storia posa su una mappa e poi toglie: la barriera di un Dominio, un varco chiuso.</summary>
public partial class Fixtures : Node3D
{
    private readonly List<(Fixture What, Node3D Model)> _all = new();

    public void Put(string folder, IEnumerable<Fixture> fixtures, Action<Node3D> dress)
    {
        foreach (var f in fixtures)
        {
            string file = Path.Combine(folder, "oggetti", f.Model + ".glb");
            if (!GameFiles.Exists(file) || GlbScene.Copy(file, out _) is not { } model) continue;
            AddChild(model);
            (model.Position, model.Rotation) = (new Vector3(f.At.X, f.At.Y, f.At.Z), new Vector3(0, Mathf.DegToRad(f.Facing), 0));
            dress(model);
            Play(model, f.Model + "_m00", loops: true);
            _all.Add((f, model));
        }
    }

    private static void Play(Node3D model, string clip, bool loops)
    {
        if (GlbScene.Player(model) is not { } player || !player.HasAnimation(clip)) return;
        player.GetAnimation(clip).LoopMode = loops ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
        player.Play(clip);
    }

    /// <summary>La colonna di luce più vicina si accende (figura 15; 0x0021DE1C).</summary>
    public void Kindle(Vector3 at)
    {
        if (_all.Where(f => f.What.Unit == 15).OrderBy(f => f.Model.Position.DistanceTo(at)).Select(f => f.Model).FirstOrDefault() is { } model) Play(model, "u015_m01", loops: false);
    }

    /// <summary>Le figure che fanno parte del luogo: ci sono sempre.</summary>
    public void Stand(string folder, IEnumerable<Board> boards, Action<Node3D> dress)
    {
        foreach (var b in boards)
        {
            string file = Path.Combine(folder, "oggetti", b.Model + ".glb");
            if (!GameFiles.Exists(file) || GlbScene.Copy(file, out _) is not { } model) continue;
            AddChild(model);
            (model.Position, model.Rotation) = (new Vector3(b.At.X, b.At.Y, b.At.Z), new Vector3(0, Mathf.DegToRad(b.Facing), 0));
            dress(model);
        }
    }

    public void Watch(Func<int, bool> flag) { foreach (var (what, model) in _all) model.Visible = what.Holds(flag); }
}
