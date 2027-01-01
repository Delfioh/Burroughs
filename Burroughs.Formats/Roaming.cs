using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>
/// Una sagoma della mappa (0x00448CA8, 16 byte): il suo modello map/all/symNNN.bam, da quanto lontano vede, e quanto spesso e quanto
/// forte insegue in ognuno dei tre modi: dritto addosso, tagliando la strada, in linea retta senza badare a dove vai.
/// </summary>
public sealed record ProwlerKind(int Model, float Sight, int Chase, float ChaseSpeed, int Lead, float LeadSpeed, int Charge, float ChargeSpeed);

/// <summary>Le sagome e quale spetta a ogni demone (0x00447620, un byte per demone). Stanno nel programma, non nei file.</summary>
public sealed class ProwlerKinds
{
    private const int Base = 0x100000, KindsAt = 0x448CA8, DemonsAt = 0x447620, Demons = 1000;

    public IReadOnlyList<ProwlerKind> All { get; private init; } = Array.Empty<ProwlerKind>();
    private int[] _demons = Array.Empty<int>();

    /// <summary>Chi non ha la sua porta la 1, quella di tutti.</summary>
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

    /// <summary>
    /// 0x0025C294: un gruppo si mostra con la sagoma del suo demone di livello più alto, il primo se sono pari, a meno che uno
    /// non comandi comunque.
    /// </summary>
    public int Of(Formation group, IReadOnlyList<EnemySheet> enemies) => Of(Head(group, enemies));

    /// <summary>Chi fra loro dà la sagoma, e il livello con cui Estoma Sword li pesa (0x0020AF30).</summary>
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
/// Le regole di una zona (map/all/MapSystemTable.tbb, tabella 3, 20 byte): quanti su cento sono già in giro entrando e fino a che
/// distanza, da dove a dove compaiono, quanti insieme e di quante sagome diverse.
/// </summary>
public sealed record ProwlerZone(int AtOnce, float Start, float Far, float Height, float Near, float Middle, int Seldom, int Most, int Least, int Kinds)
{
    /// <summary>0x0021BDA4: per le zone che la tabella non nomina.</summary>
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

    /// <summary>I posti dove nascono (map/all/MapEnemyTable.tbb, tabella 0, 8 byte): mappa, zona, X, Y, Z.</summary>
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
