using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Models;
using SPICA.Formats.CtrH3D;
using SPICA.Formats.CtrH3D.Animation;
using SPICA.Formats.CtrH3D.Camera;

namespace Burroughs.Probe;

/// <summary>Prepares the start: the title's three scenes with their lights, the camera that goes through them and the menu entries.</summary>
internal static class TitleProbe
{
    public static void Run(Report report, (string Full, string Name)[] files, string to)
    {
        string folder = Path.Combine(to, "titolo");
        Directory.CreateDirectory(folder);
        string? At(string name) => files.FirstOrDefault(f => f.Name.Equals("title/" + name, StringComparison.OrdinalIgnoreCase)).Full;

        int scenes = 0;
        foreach (var (name, light) in new[] { ("title_1", "title"), ("title_top1", "title_top"), ("title_top2", "title_top") })
        {
            if (At(name + ".bam") is not { } from || CgfxFile.Open(File.ReadAllBytes(from)) is not { } scene || scene.Models.Count == 0) continue;
            var lit = At(light + ".bcenv") is { } environment && CgfxFile.Open(File.ReadAllBytes(environment)) is { } air ? StageLight.Read(air, figures: true) : null;
            File.WriteAllBytes(Path.Combine(folder, name + ".glb"), GlbWriter.Write(scene, stages: true, light: lit, figure: true).Data);
            scenes++;
        }
        int shots = 0;
        foreach (var (name, light) in new[] { ("title_1", "title"), ("title_top", "title_top") })
        {
            if (At(name + ".bccam") is not { } from || CgfxFile.Open(File.ReadAllBytes(from)) is not { } scene || scene.Cameras.Count == 0) continue;
            var shot = Camera(scene.Cameras[0], scene.CameraAnimations.FirstOrDefault());
            if (At(light + ".bcenv") is { } air && StageFog.Read(File.ReadAllBytes(air)) is { } fog) shot["fog"] = new[] { fog.Color.X, fog.Color.Y, fog.Color.Z, fog.Start, fog.End };
            File.WriteAllText(Path.Combine(folder, name + ".telecamera.json"), JsonSerializer.Serialize(shot));
            shots++;
        }
        if (At("TitleTable.tbb") is { } table) File.Copy(table, Path.Combine(folder, "TitleTable.tbb"), true);
        report.Line($"Title: {scenes} scenes, {shots} cameras, table of entries {(At("TitleTable.tbb") == null ? "missing" : "copied")}");
    }

    /// <summary>
    /// One row per frame: eye, aim, and the up vector if the camera turns instead of aiming, or if it aims while tilted (0x002AE18C, 0x001457B8). The field of view
    /// never changes.
    /// </summary>
    internal static Dictionary<string, object> Camera(H3DCamera camera, H3DAnimation? moves)
    {
        var projection = (H3DCameraProjectionPerspective)camera.Projection;
        var place = moves?.Elements.FirstOrDefault(e => e.Content is H3DAnimTransform)?.Content as H3DAnimTransform;
        var aim = moves?.Elements.FirstOrDefault(e => e.Name == "ViewUpdater.TargetPosition")?.Content as H3DAnimVector3D;
        var (eye, look) = (camera.TransformTranslation, camera.View is H3DCameraViewAim a ? a.Target : camera.TransformTranslation - System.Numerics.Vector3.UnitZ);
        var turn = moves?.Elements.FirstOrDefault(e => e.Name == "ViewUpdater.ViewRotate")?.Content as H3DAnimVector3D;
        var opening = (moves?.Elements.FirstOrDefault(e => e.Name == "ProjectionUpdater.Fovy")?.Content as H3DAnimFloat)?.Value;
        var twist = (moves?.Elements.FirstOrDefault(e => e.Name == "ViewUpdater.Twist")?.Content as H3DAnimFloat)?.Value;
        float slant = (camera.View as H3DCameraViewAim)?.Twist ?? 0;
        bool leans = slant != 0 || twist is { Exists: true };
        var rows = new List<float[]>();
        for (int f = 0; f < Math.Max(1, (int)(moves?.FramesCount ?? 1)); f++)
        {
            float Value(H3DFloatKeyFrameGroup? track, float still) => track == null || !track.Exists ? still : track.GetFrameValue(f);
            if (camera.View is H3DCameraViewRotation still)
            {
                var from = new System.Numerics.Vector3(Value(place?.TranslationX, eye.X), Value(place?.TranslationY, eye.Y), Value(place?.TranslationZ, eye.Z));
                var turned = System.Numerics.Matrix4x4.CreateRotationX(Value(turn?.X, still.Rotation.X)) * System.Numerics.Matrix4x4.CreateRotationY(Value(turn?.Y, still.Rotation.Y))
                    * System.Numerics.Matrix4x4.CreateRotationZ(Value(turn?.Z, still.Rotation.Z));
                var at = from - System.Numerics.Vector3.TransformNormal(System.Numerics.Vector3.UnitZ, turned);
                var up = System.Numerics.Vector3.TransformNormal(System.Numerics.Vector3.UnitY, turned);
                rows.Add(new[] { from.X, from.Y, from.Z, at.X, at.Y, at.Z, up.X, up.Y, up.Z });
                continue;
            }
            var stand = new System.Numerics.Vector3(Value(place?.TranslationX, eye.X), Value(place?.TranslationY, eye.Y), Value(place?.TranslationZ, eye.Z));
            var goal = new System.Numerics.Vector3(Value(aim?.X, look.X), Value(aim?.Y, look.Y), Value(aim?.Z, look.Z));
            if (!leans) { rows.Add(new[] { stand.X, stand.Y, stand.Z, goal.X, goal.Y, goal.Z }); continue; }
            var back = System.Numerics.Vector3.Normalize(stand - goal);
            var side = System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(System.Numerics.Vector3.UnitY, back));
            var (sin, cos) = MathF.SinCos(Value(twist, slant));
            var top = System.Numerics.Vector3.Cross(back, side) * cos - side * sin;
            rows.Add(new[] { stand.X, stand.Y, stand.Z, goal.X, goal.Y, goal.Z, top.X, top.Y, top.Z });
        }
        var view = new Dictionary<string, object> { ["fov"] = projection.FOVY, ["near"] = projection.ZNear, ["far"] = projection.ZFar, ["frames"] = rows };
        // When the lens opens or closes during the shot, one value per step.
        if (opening is { Exists: true }) view["fovs"] = Enumerable.Range(0, rows.Count).Select(f => opening.GetFrameValue(f)).ToArray();
        return view;
    }

    /// <summary>The same camera for a close-up shot: it always aims, and can tilt.</summary>
    internal static CloseEye[] Eyes(H3DCamera camera, H3DAnimation? moves)
    {
        var shot = Camera(camera, moves);
        var rows = (List<float[]>)shot["frames"];
        var wide = shot.TryGetValue("fovs", out var each) ? (float[])each : null;
        float still = (camera.View as H3DCameraViewAim)?.Twist ?? 0;
        var twist = (moves?.Elements.FirstOrDefault(e => e.Name == "ViewUpdater.Twist")?.Content as H3DAnimFloat)?.Value;
        return rows.Select((r, f) => new CloseEye(new(r[0], r[1], r[2]), new(r[3], r[4], r[5]), twist is { Exists: true } ? twist.GetFrameValue(f) : still, wide?[f] ?? (float)shot["fov"])).ToArray();
    }

    /// <summary>Where a first-level node is, step by step; null if it does not exist.</summary>
    internal static System.Numerics.Vector3[]? Way(H3D set, string node)
    {
        if (set.Models[0].Skeleton.FirstOrDefault(b => b.Name == node) is not { } bone) return null;
        var moves = set.SkeletalAnimations.FirstOrDefault();
        if (moves?.Elements.FirstOrDefault(e => e.Name == node)?.Content is not H3DAnimTransform way) return new[] { bone.Translation };
        float Value(H3DFloatKeyFrameGroup track, float still, int f) => track.Exists ? track.GetFrameValue(f) : still;
        return Enumerable.Range(0, Math.Max(1, (int)moves.FramesCount)).Select(f => new System.Numerics.Vector3(Value(way.TranslationX, bone.Translation.X, f), Value(way.TranslationY, bone.Translation.Y, f), Value(way.TranslationZ, bone.Translation.Z, f))).ToArray();
    }
}
