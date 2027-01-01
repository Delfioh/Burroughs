using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using SPICA.Formats.CtrH3D.Animation;
using SPICA.Formats.CtrH3D.Model;
using SPICA.Math3D;

namespace Burroughs.Models;

/// <summary>
/// Posa di uno scheletro 3DS a un fotogramma. Stesse regole di SPICA (DAEExporter): rotazioni di Eulero X, Y, Z,
/// compensazione della scala del genitore, tracce a matrice già in coordinate del modello.
/// </summary>
internal sealed class SkeletonPose
{
    private readonly H3DModel _model;
    private readonly H3DAnimationElement?[] _tracks;

    public int Count { get; }
    /// <summary>Tracce che non corrispondono a nessun osso di questo modello.</summary>
    public int Unmatched { get; }
    public int Matched { get; }

    public SkeletonPose(H3DModel model, H3DAnimation? animation)
    {
        _model = model;
        Count = model.Skeleton.Count;
        _tracks = new H3DAnimationElement?[Count];
        if (animation == null) return;

        var byName = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < Count; i++) byName.TryAdd(model.Skeleton[i].Name, i);
        foreach (var e in animation.Elements)
        {
            if (e.Content is not (H3DAnimTransform or H3DAnimQuatTransform or H3DAnimMtxTransform)) continue;
            if (byName.TryGetValue(e.Name, out int bone)) { _tracks[bone] = e; Matched++; }
            else Unmatched++;
        }
    }

    /// <summary>Le tracce a matrice valgono solo sui fotogrammi interi: tra uno e l'altro il file non dice nulla.</summary>
    public bool HasBetween(int bone) => _tracks[bone]?.Content is H3DAnimTransform or H3DAnimQuatTransform;

    /// <summary>Matrici locali (rispetto al genitore) di tutte le ossa.</summary>
    public Matrix4x4[] Local(float frame)
    {
        var scale = new Vector3[Count];
        var move = new Vector3[Count];
        var turn = new Matrix4x4[Count];
        var local = new Matrix4x4[Count];
        var world = new Matrix4x4[Count];
        var state = new byte[Count]; // 0 da fare, 1 in corso, 2 fatto
        var fixedWorld = new bool[Count];

        for (int i = 0; i < Count; i++)
        {
            var bone = _model.Skeleton[i];
            scale[i] = bone.Scale;
            move[i] = bone.Translation;
            var euler = bone.Rotation;
            var content = _tracks[i]?.Content;
            if (content is H3DAnimTransform t)
            {
                scale[i] = At(t.ScaleX, t.ScaleY, t.ScaleZ, frame, scale[i]);
                move[i] = At(t.TranslationX, t.TranslationY, t.TranslationZ, frame, move[i]);
                euler = At(t.RotationX, t.RotationY, t.RotationZ, frame, euler);
            }
            turn[i] = Matrix4x4.CreateRotationX(euler.X) * Matrix4x4.CreateRotationY(euler.Y) * Matrix4x4.CreateRotationZ(euler.Z);
            if (content is H3DAnimQuatTransform q)
            {
                int f = (int)frame;
                float w = frame - f;
                if (q.HasScale) scale[i] = Vector3.Lerp(q.GetScaleValue(f), q.GetScaleValue(f + 1), w);
                if (q.HasTranslation) move[i] = Vector3.Lerp(q.GetTranslationValue(f), q.GetTranslationValue(f + 1), w);
                if (q.HasRotation)
                {
                    var r = Quaternion.Slerp(q.GetRotationValue(f), q.GetRotationValue(f + 1), w);
                    if (r.LengthSquared() > 0) turn[i] = Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(r));
                }
            }
            if (content is H3DAnimMtxTransform { Frames.Count: > 0 } m)
            {
                world[i] = Affine(m.GetTransform((int)frame));
                fixedWorld[i] = true;
            }
        }

        for (int i = 0; i < Count; i++) Resolve(i);
        return local;

        Matrix4x4 Resolve(int i)
        {
            if (state[i] == 2) return world[i];
            if (state[i] == 1) throw new InvalidDataException("Lo scheletro ha un ciclo.");
            state[i] = 1;
            var bone = _model.Skeleton[i];
            int parent = bone.ParentIndex;
            var up = parent < 0 ? Matrix4x4.Identity : Resolve(parent);
            if (fixedWorld[i])
            {
                if (!Matrix4x4.Invert(up, out var inverse)) throw new InvalidDataException("Osso genitore schiacciato a zero.");
                local[i] = world[i] * inverse;
            }
            else
            {
                bool compensate = parent >= 0 && (bone.Flags & H3DBoneFlags.IsSegmentScaleCompensate) != 0
                    && scale[parent].X != 0 && scale[parent].Y != 0 && scale[parent].Z != 0;
                local[i] = Matrix4x4.CreateScale(scale[i]) * turn[i]
                    * Matrix4x4.CreateTranslation(compensate ? move[i] * scale[parent] : move[i]);
                if (compensate) local[i] *= Matrix4x4.CreateScale(Vector3.One / scale[parent]);
                world[i] = local[i] * up;
            }
            state[i] = 2;
            return world[i];
        }
    }

    private static Vector3 At(H3DFloatKeyFrameGroup x, H3DFloatKeyFrameGroup y, H3DFloatKeyFrameGroup z, float frame, Vector3 rest) =>
        new(x.Exists ? x.GetFrameValue(frame) : rest.X,
            y.Exists ? y.GetFrameValue(frame) : rest.Y,
            z.Exists ? z.GetFrameValue(frame) : rest.Z);

    internal static Matrix4x4 Affine(Matrix3x4 m) => new(
        m.M11, m.M12, m.M13, 0, m.M21, m.M22, m.M23, 0, m.M31, m.M32, m.M33, 0, m.M41, m.M42, m.M43, 1);
}
