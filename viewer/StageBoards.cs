using System.Collections.Generic;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Le ossa che si girano verso la telecamera: restano dove le mette l'animazione, grandi quanto dice lei. Coi modi "Screen" del 3DS sono sempre di faccia
/// e diritte rispetto allo schermo; con "YAxial" girano soltanto attorno al loro asse verticale. "Viewpoint" guarda l'occhio, senza guarda il piano dello schermo.
/// </summary>
public partial class StageBoards : SkeletonModifier3D
{
    private readonly Godot.Collections.Dictionary _modes = new();
    private List<(int Bone, bool Eye, bool Upright)> _boards;

    public StageBoards() { }
    public StageBoards(Godot.Collections.Dictionary modes) => _modes = modes;
    /// <summary>La stessa, per una copia del modello.</summary>
    public StageBoards Again() => new(_modes);

    public override void _ProcessModificationWithDelta(double delta)
    {
        if (GetSkeleton() is not { } skeleton || GetViewport().GetCamera3D() is not { } camera) return;
        if (_boards == null)
        {
            _boards = new();
            foreach (var (name, mode) in _modes)
                if (skeleton.FindBone(name.AsString()) is var bone and >= 0 && mode.AsString() is var how && (how.StartsWith("Screen") || how.StartsWith("YAxial")))
                    _boards.Add((bone, how.EndsWith("Viewpoint"), how.StartsWith("Y")));
        }
        var back = skeleton.GlobalTransform.AffineInverse();
        Vector3 eye = back * camera.GlobalPosition, up = (back.Basis * camera.GlobalBasis.Y).Normalized(), plane = (back.Basis * camera.GlobalBasis.Z).Normalized();
        foreach (var (bone, toEye, upright) in _boards)
        {
            var pose = skeleton.GetBoneGlobalPose(bone);
            if (Mathf.IsZeroApprox(pose.Basis.Determinant())) continue; // rimpicciolito a zero: non si vede e non ha un verso
            var z = toEye ? (eye - pose.Origin).Normalized() : plane;
            if (upright)
            {
                var y = pose.Basis.Y.Normalized();
                var side = y.Cross(z).Normalized();
                if (side != Vector3.Zero) skeleton.SetBoneGlobalPose(bone, new Transform3D(new Basis(side, y, side.Cross(y)).ScaledLocal(pose.Basis.Scale), pose.Origin));
                continue;
            }
            var x = up.Cross(z).Normalized();
            if (x == Vector3.Zero) continue; // esattamente sopra o sotto l'occhio
            var turned = new Basis(x, z.Cross(x), z) * new Basis(Vector3.Back, pose.Basis.Orthonormalized().GetEuler().Z);
            skeleton.SetBoneGlobalPose(bone, new Transform3D(turned.ScaledLocal(pose.Basis.Scale), pose.Origin));
        }
    }
}
