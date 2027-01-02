using Burroughs.Formats;
using System.IO;
using Godot;
using Burroughs.Field;

namespace Burroughs.Viewer;

/// <summary>
/// Lo scoppio di cubi rossi sul nemico che la spada ha preso (0x00253BA8 lo chiede, 0x00274910 lo fa nascere): "damage", un metro e dieci sopra di lui, girato verso Flynn.
/// Chi è cacciato via non ce l'ha, e sulla mappa del mondo nemmeno.
/// </summary>
public partial class Field
{
    private const string Shards = "damage";
    /// <summary>I passi dal colpo a quando nasce, e dal colpo a quando il gioco lo dimentica (0x002749E8).</summary>
    private const int Bursts = 2, Settles = 50;
    private Node3D _burst;
    private AnimationPlayer _bursting;
    private int _burstAge = -1;

    /// <summary>Si carica con la zona: al momento del colpo non c'è tempo.</summary>
    private void Prime(string folder)
    {
        (_burst, _bursting, _burstAge) = (null, null, -1);
        string file = Path.Combine(folder, "segni", Shards + ".glb");
        if (Wide || !GameFiles.Exists(file) || GlbScene.Copy(file, out _) is not { } model) return;
        _things.AddChild(model);
        (_burst, _bursting) = (model, GlbScene.Player(model));
        model.Visible = false;
        if (_bursting?.HasAnimation(Shards) != true) return;
        _bursting.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        _bursting.GetAnimation(Shards).LoopMode = Animation.LoopModeEnum.None;
    }

    private void Burst(System.Numerics.Vector3 at)
    {
        if (!IsInstanceValid(_burst)) return;
        var way = _walker.Shown - at;
        (_burst.Position, _burst.Rotation) = (To(at) + Vector3.Up * 110, new Vector3(0, Mathf.Atan2(way.X, way.Z), 0));
        (_burst.Visible, _burstAge) = (false, 0);
    }

    /// <summary>A ogni passo.</summary>
    private void Scatter()
    {
        if (_burstAge < 0 || !IsInstanceValid(_burst) || ++_burstAge < Bursts) return;
        _burst.Visible = _burstAge <= Settles;
        if (_burstAge > Settles) { _burstAge = -1; return; }
        if (_bursting?.HasAnimation(Shards) != true) return;
        if (_burstAge == Bursts) _bursting.Play(Shards);
        _bursting.Seek((_burstAge - Bursts) / 30.0, true);
    }
}
