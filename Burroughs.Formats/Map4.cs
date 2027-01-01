using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>
/// Una faccia di collisione: tre o quattro vertici (<paramref name="D"/> vale −1 nei triangoli), la sua normale già
/// calcolata, e quattro byte dal significato ignoto.
/// </summary>
public readonly record struct Map4Face(int A, int B, int C, int D, int Normal, uint Flags)
{
    public bool IsTriangle => D < 0;
}

/// <summary>
/// Collisioni di una mappa (.col). Da 0x10 sei coppie (posizione, numero): vertici (16 byte, il quarto numero è sporco),
/// normali (16), poi le facce (24): pavimenti a triangoli e a quadrilateri, pareti a triangoli e a quadrilateri.
/// </summary>
public sealed class Map4File
{
    public IReadOnlyList<Vector3> Vertices { get; private init; } = Array.Empty<Vector3>();
    public IReadOnlyList<Vector3> Normals { get; private init; } = Array.Empty<Vector3>();
    public IReadOnlyList<Map4Face> Floors { get; private init; } = Array.Empty<Map4Face>();
    public IReadOnlyList<Map4Face> Walls { get; private init; } = Array.Empty<Map4Face>();

    /// <summary>Collisioni fatte a mano e non lette da un file.</summary>
    public static Map4File Of(IReadOnlyList<Vector3> vertices, IReadOnlyList<Vector3> normals, IReadOnlyList<Map4Face> floors, IReadOnlyList<Map4Face> walls) =>
        new() { Vertices = vertices, Normals = normals, Floors = floors, Walls = walls };

    public static bool IsMap4(ReadOnlySpan<byte> data) => data.StartsWith("MAP4"u8);

    public static Map4File Parse(ReadOnlySpan<byte> data)
    {
        if (!IsMap4(data) || data.Length < 0x40) throw new InvalidDataException("Non è un file MAP4.");
        var vertices = Vectors(data, 0);
        var normals = Vectors(data, 1);
        var floors = new List<Map4Face>();
        var walls = new List<Map4Face>();
        ReadFaces(data, 2, 3, vertices.Length, normals.Length, floors);
        ReadFaces(data, 3, 4, vertices.Length, normals.Length, floors);
        ReadFaces(data, 4, 3, vertices.Length, normals.Length, walls);
        ReadFaces(data, 5, 4, vertices.Length, normals.Length, walls);
        return new Map4File { Vertices = vertices, Normals = normals, Floors = floors, Walls = walls };
    }

    private static void ReadFaces(ReadOnlySpan<byte> data, int table, int corners, int vertices, int normals, List<Map4Face> to)
    {
        var rows = Table(data, table, 24, out int count);
        for (int i = 0; i < count; i++)
        {
            var r = rows.Slice(i * 24, 24);
            uint a = U32(r, 0), b = U32(r, 4), c = U32(r, 8), d = U32(r, 12), n = U32(r, 16);
            bool whole = corners == 3 ? d == uint.MaxValue : d < vertices;
            if (Math.Max(a, Math.Max(b, c)) >= vertices || !whole || n >= normals)
                throw new InvalidDataException($"Tabella {table}, faccia {i}: vertice o normale che non c'è.");
            to.Add(new Map4Face((int)a, (int)b, (int)c, (int)d, (int)n, U32(r, 20)));
        }
    }

    private static Vector3[] Vectors(ReadOnlySpan<byte> data, int table)
    {
        var rows = Table(data, table, 16, out int count);
        var to = new Vector3[count];
        for (int i = 0; i < count; i++)
            to[i] = new Vector3(BinaryPrimitives.ReadSingleLittleEndian(rows[(i * 16)..]),
                BinaryPrimitives.ReadSingleLittleEndian(rows[(i * 16 + 4)..]), BinaryPrimitives.ReadSingleLittleEndian(rows[(i * 16 + 8)..]));
        return to;
    }

    private static ReadOnlySpan<byte> Table(ReadOnlySpan<byte> data, int index, int row, out int count)
    {
        uint at = U32(data, 0x10 + index * 8), n = U32(data, 0x14 + index * 8);
        if (n > 0 && at + (long)n * row > data.Length) throw new InvalidDataException($"La tabella {index} esce dal file.");
        count = (int)n;
        return n == 0 ? default : data.Slice((int)at, (int)n * row);
    }

    private static uint U32(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadUInt32LittleEndian(s[at..]);
}
