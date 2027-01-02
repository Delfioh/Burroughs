using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SPICA.Formats.CtrGfx;
using SPICA.Formats.CtrH3D;
using SPICA.Formats.CtrH3D.Animation;
using SPICA.Formats.CtrH3D.Model;

namespace Burroughs.Models;

/// <summary>Opens the game's models: .bcmdl (CGFX) and .bam (CGFX inside an Atlus container, ATBC).</summary>
public static class CgfxFile
{
    /// <summary>
    /// All the CGFX of the file, as (start, size). In a .bam the first one can be far ahead: effects come first (EPLSIGN). To avoid taking any data for a model,
    /// byte order and size are checked too.
    /// </summary>
    public static List<(int Start, int Size)> Find(ReadOnlySpan<byte> data)
    {
        var found = new List<(int, int)>();
        int from = 0;
        while (from < data.Length)
        {
            int at = data[from..].IndexOf("CGFX"u8);
            if (at < 0) break;
            at += from;
            from = at + 4;
            if (at + 20 > data.Length || data[at + 4] != 0xFF || data[at + 5] != 0xFE) continue;
            uint size = BitConverter.ToUInt32(data[(at + 12)..]);
            if (size < 20 || size > data.Length - at) continue;
            found.Add((at, (int)size));
            from = at + (int)size;
        }
        return found;
    }

    /// <summary>Returns null if the file holds no CGFX (some .bam are only the header).</summary>
    public static H3D? Open(byte[] data)
    {
        H3D? all = null;
        foreach (var (start, size) in Find(data))
        {
            using var stream = new MemoryStream(data, start, size, writable: false);
            var one = Gfx.Open(stream);
            NumberFogs(one, data.AsSpan(start, size));
            FindBoards(one, data.AsSpan(start, size));
            FillMatrices(one, data.AsSpan(start, size));
            if (all == null) all = one; else all.Merge(one);
        }
        return all;
    }

    /// <summary>
    /// The bones that always turn towards the camera, like the small squares of the enemies on the map: SPICA reads this too and does not report it. A bone has no
    /// signature: it is recognized by name, parent and sizes.
    /// </summary>
    private static void FindBoards(H3D scene, ReadOnlySpan<byte> cgfx)
    {
        const int Parent = 0x0C, Scale = 0x20, Board = 0xD4, Size = 0xD8;
        foreach (var model in scene.Models)
        {
            var bones = new Dictionary<string, H3DBone>();
            foreach (var bone in model.Skeleton) bones.TryAdd(bone.Name, bone);
            for (int at = 0; bones.Count > 0 && at + Size <= cgfx.Length; at += 4)
            {
                if (BitConverter.ToUInt32(cgfx[(at + Board)..]) is 0 or > 7) continue;
                int name = at + BitConverter.ToInt32(cgfx[at..]);
                if (name <= at || name >= cgfx.Length || cgfx[name..].IndexOf((byte)0) is not (> 0 and < 64 and int length)) continue;
                if (!bones.TryGetValue(Encoding.ASCII.GetString(cgfx.Slice(name, length)), out var bone)) continue;
                if (BitConverter.ToInt32(cgfx[(at + Parent)..]) != bone.ParentIndex || !Same(cgfx[(at + Scale)..], bone.Scale) || !Same(cgfx[(at + Scale + 24)..], bone.Translation)) continue;
                bone.BillboardMode = (H3DBillboardMode)BitConverter.ToInt32(cgfx[(at + Board)..]);
            }
        }

        static bool Same(ReadOnlySpan<byte> from, System.Numerics.Vector3 v) =>
            BitConverter.ToSingle(from) == v.X && BitConverter.ToSingle(from[4..]) == v.Y && BitConverter.ToSingle(from[8..]) == v.Z;
    }

    /// <summary>
    /// Animations written as ready-made matrices, one per frame (the lids of some chests): SPICA recognizes them but leaves the list empty. A track: name at 4,
    /// kind 9 at 8, then from 0x10 start, end, a flag, and end - start + 2 matrices of 3x4 by rows.
    /// </summary>
    internal static void FillMatrices(H3D scene, ReadOnlySpan<byte> cgfx)
    {
        const int Matrices = 9, First = 0x1C, Size = 48;
        for (int at = cgfx.IndexOf("CANM"u8); at >= 0;)
        {
            string? called = Name(cgfx, at + 8);
            var animation = scene.SkeletalAnimations.FirstOrDefault(a => a.Name == called);
            int list = cgfx[at..].IndexOf("DICT"u8) + at;
            int count = animation == null || list < at || list + 12 > cgfx.Length ? 0 : BitConverter.ToInt32(cgfx[(list + 8)..]);
            for (int i = 0; i < count; i++)
            {
                int link = list + 0x1C + i * 16 + 12;
                if (link + 4 > cgfx.Length) break;
                int e = link + BitConverter.ToInt32(cgfx[link..]);
                if (e < 0 || e + First > cgfx.Length || BitConverter.ToInt32(cgfx[(e + 8)..]) != Matrices) continue;
                string? bone = Name(cgfx, e + 4);
                if (animation!.Elements.FirstOrDefault(x => x.Name == bone)?.Content is not H3DAnimMtxTransform { Frames.Count: 0 } track) continue;
                int frames = (int)(BitConverter.ToSingle(cgfx[(e + 0x14)..]) - BitConverter.ToSingle(cgfx[(e + 0x10)..])) + 2;
                for (int f = 0; f < frames && e + First + (f + 1) * Size <= cgfx.Length; f++)
                {
                    var m = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(cgfx.Slice(e + First + f * Size, Size));
                    track.Frames.Add(new SPICA.Math3D.Matrix3x4(m[0], m[4], m[8], m[1], m[5], m[9], m[2], m[6], m[10], m[3], m[7], m[11]));
                }
            }
            int next = cgfx[(at + 4)..].IndexOf("CANM"u8);
            at = next < 0 ? -1 : at + 4 + next;
        }

        static string? Name(ReadOnlySpan<byte> d, int at)
        {
            if (at + 4 > d.Length) return null;
            int name = at + BitConverter.ToInt32(d[at..]);
            return name > 0 && name < d.Length && d[name..].IndexOf((byte)0) is >= 0 and int length ? Encoding.ASCII.GetString(d.Slice(name, length)) : null;
        }
    }

    /// <summary>
    /// Which fog and which group of lights each material wants: SPICA reads the numbers but does not report them. Fog matters because an environment has a single
    /// one, number 0, and the four materials of the Minotaur's arena (b002_02) ask for number 1: there the game lays none, even if the table has one. Checked in
    /// the game both ways, by writing 1 in Naraku and 0 in the arena.
    /// </summary>
    private static void NumberFogs(H3D scene, ReadOnlySpan<byte> cgfx)
    {
        const int Name = 8, Lights = 0x294, Fog = 0x298; // contando dalla sigla
        for (int at = cgfx.IndexOf("MTOB"u8); at >= 0;)
        {
            if (at + Fog + 4 > cgfx.Length) return;
            int name = at + Name + BitConverter.ToInt32(cgfx[(at + Name)..]);
            if (name > 0 && name < cgfx.Length && cgfx[name..].IndexOf((byte)0) is >= 0 and int length)
            {
                string called = Encoding.ASCII.GetString(cgfx.Slice(name, length));
                foreach (var model in scene.Models)
                    foreach (var material in model.Materials)
                        if (material.Name == called) (material.MaterialParams.LightSetIndex, material.MaterialParams.FogIndex) =
                            ((ushort)BitConverter.ToInt32(cgfx[(at + Lights)..]), (ushort)BitConverter.ToInt32(cgfx[(at + Fog)..]));
            }
            int next = cgfx[(at + 4)..].IndexOf("MTOB"u8);
            at = next < 0 ? -1 : at + 4 + next;
        }
    }
}
