using System;
using System.Collections.Generic;

namespace Burroughs.Formats;

/// <summary>
/// Which picture for which face: event/NpcData.tbb and BgData.tbb. The first table lists the characters; then there is one for each character with several faces,
/// which starts with its number and has twelve poses of ten numbers: the bust (tex/bustup.ttd) and nine close-ups (tex/BUSTUPCHAR.ttd), three outfits by three
/// shades. Read as 0x002AEF6C does.
/// </summary>
public sealed class CastTable
{
    private const int PoseSize = 20, Poses = 12;
    private readonly Dictionary<int, TblTable> _faces = new();
    private readonly TblTable? _pictures, _backdrops;

    public CastTable(ReadOnlyMemory<byte> people, ReadOnlyMemory<byte> backdrops)
    {
        var tables = TbcrFile.Parse(people).Tables;
        for (int i = 1; i < tables.Count; i++)
            if (tables[i].Bytes.Length >= 4 + PoseSize * Poses) _faces.TryAdd(BitConverter.ToInt32(tables[i].Bytes.Span), tables[i]);
        var backs = TbcrFile.Parse(backdrops).Tables;
        _pictures = backs.Count > 0 ? backs[0] : null;
        _backdrops = backs.Count > 1 ? backs[1] : null;
    }

    private int? Read(int person, int pose, int column) =>
        pose is >= 1 and <= Poses && _faces.TryGetValue(person, out var own) ? BitConverter.ToUInt16(own.Bytes.Span[(4 + (pose - 1) * PoseSize + column * 2)..]) : null;

    public int? Bust(int person, int pose) => Read(person, pose, 0);
    public int? Close(int person, int pose, int dress = 1, int shade = 1) => dress is >= 1 and <= 3 && shade is >= 1 and <= 3 ? Read(person, pose, 1 + (dress - 1) * 3 + shade - 1) : null;
    /// <summary>The picture of a close-up's background, counted from one.</summary>
    public int? Backdrop(int number) => Of(_backdrops, number);
    /// <summary>The still picture of command 095 (tex/bg.ttd), counted from one.</summary>
    public int? Picture(int number) => Of(_pictures, number);

    private static int? Of(TblTable? table, int number) => table is { } all && number >= 1 && number * 2 <= all.Bytes.Length ? BitConverter.ToInt16(all.Bytes.Span[((number - 1) * 2)..]) : null;
}
