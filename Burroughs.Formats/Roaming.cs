using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>
/// A silhouette of the map (0x00448CA8, 16 bytes): its model map/all/symNNN.bam, how far it sees, and how often and how hard it chases in each of the three ways:
/// straight at Flynn, cutting his way, in a straight line without minding where he goes.
/// </summary>
public sealed record ProwlerKind(int Model, float Sight, int Chase, float ChaseSpeed, int Lead, float LeadSpeed, int Charge, float ChargeSpeed);

/// <summary>The silhouettes and which one each demon gets (0x00447620, one byte per demon). They are in the program, not in the files.</summary>
public sealed class ProwlerKinds
{
    private const int Base = 0x100000, KindsAt = 0x448CA8, DemonsAt = 0x447620, Demons = 1000;

    public IReadOnlyList<ProwlerKind> All { get; private init; } = Array.Empty<ProwlerKind>();
    private int[] _demons = Array.Empty<int>();

    /// <summary>Those without their own get number 1, everyone's.</summary>
    public int Of(int demon) => demon >= 0 && demon < _demons.Length ? _demons[demon] : 1;

    public static ProwlerKinds? Read(ReadOnlySpan<byte> code)
    {
        if (code.Length < KindsAt - Base + 16 || code.Length < DemonsAt - Base + Demons) return null;
        var all = new List<ProwlerKind>();
        for (var r = code[(KindsAt - Base)..]; r.Length >= 16 && Short(r, 0) > 0; r = r[16..])
        {
            if (all.Count == 64) return null;
            all.Add(new ProwlerKind(Short(r, 0), Short(r, 1), Short(r, 2), Short(r, 3), Short(r, 4), Short(r, 5), Short(r, 6), Short(r, 7)));
        }
        var demons = code.Slice(DemonsAt - Base, Demons).ToArray().Select(b => (int)b).ToArray();
        return all.Count == 0 || demons.Max() >= all.Count ? null : new ProwlerKinds { All = all, _demons = demons };
    }

    /// <summary> 0x0025C294: a group shows with the silhouette of its demon of highest level, the first if they are even, unless one leads in any case. </summary>
    public int Of(Formation group, IReadOnlyList<EnemySheet> enemies) => Of(Head(group, enemies));

    /// <summary>Which of them gives the silhouette, and the level by which Estoma Sword weighs them (0x0020AF30).</summary>
    public static int Head(Formation group, IReadOnlyList<EnemySheet> enemies)
    {
        int first = 0;
        foreach (int demon in group.Demons)
        {
            if (demon >= enemies.Count) continue;
            if (enemies[demon].Chief) return demon;
            if (first == 0 || enemies[demon].Level > enemies[first].Level) first = demon;
        }
        return first;
    }

    private static short Short(ReadOnlySpan<byte> r, int index) => BinaryPrimitives.ReadInt16LittleEndian(r[(index * 2)..]);

    public void Save(TextWriter to)
    {
        foreach (var k in All)
            to.WriteLine(string.Join(' ', new[] { k.Model, k.Sight, k.Chase, k.ChaseSpeed, k.Lead, k.LeadSpeed, k.Charge, k.ChargeSpeed }.Select(x => x.ToString(CultureInfo.InvariantCulture))));
        to.WriteLine("demoni " + string.Join(' ', _demons));
    }

    public static ProwlerKinds Load(TextReader from)
    {
        var all = new List<ProwlerKind>();
        var demons = Array.Empty<int>();
        while (from.ReadLine() is { } line)
        {
            var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) continue;
            if (words[0] == "demoni") { demons = words.Skip(1).Select(int.Parse).ToArray(); continue; }
            var n = words.Select(w => int.Parse(w, CultureInfo.InvariantCulture)).ToArray();
            all.Add(new ProwlerKind(n[0], n[1], n[2], n[3], n[4], n[5], n[6], n[7]));
        }
        return new ProwlerKinds { All = all, _demons = demons };
    }
}

/// <summary>
/// The rules of a zone (map/all/MapSystemTable.tbb, table 3, 20 bytes): how many out of a hundred are already around on entering and up to what distance, from
/// where to where they appear, how many together and of how many different silhouettes.
/// </summary>
public sealed record ProwlerZone(int AtOnce, float Start, float Far, float Height, float Near, float Middle, int Seldom, int Most, int Least, int Kinds)
{
    /// <summary>0x0021BDA4: for the zones that the table does not name.</summary>
    public static readonly ProwlerZone Default = new(30, 3500, 2000, 500, 150, 1000, 70, 8, 4, 4);

    public static ProwlerZone Of(TbcrFile system, int map, int part)
    {
        var rows = system.Tables[3];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i);
            if (r[0] != map || r[1] != part) continue;
            return new ProwlerZone((sbyte)r[3], Short(r, 4), Short(r, 6), Short(r, 8), Short(r, 10), Short(r, 12), Short(r, 14), Short(r, 16), (sbyte)r[18], (sbyte)r[19]);
        }
        return Default;
    }

    /// <summary>The places where they are born (map/all/MapEnemyTable.tbb, table 0, 8 bytes): map, zone, X, Y, Z.</summary>
    public static Vector3[] Places(TbcrFile enemies, int map, int part)
    {
        var rows = enemies.Tables[0];
        var places = new List<Vector3>();
        for (int i = 0; i < rows.RowCount; i++)
            if (rows.Row(i) is var r && r[0] == map && r[1] == part) places.Add(new Vector3(Short(r, 2), Short(r, 4), Short(r, 6)));
        return places.ToArray();
    }

    private static short Short(ReadOnlySpan<byte> r, int at) => BinaryPrimitives.ReadInt16LittleEndian(r[at..]);
}
