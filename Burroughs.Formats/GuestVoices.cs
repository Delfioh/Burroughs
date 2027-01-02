using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// What those who go with Flynn say in battle (battle/btlGuestVoceTable.tbb, 80-byte rows, 0x00245BE8): the guest's number or, for someone to protect, its demon;
/// then three groups of six voices, numbers of files in snd/voice.
/// </summary>
public sealed class GuestVoices
{
    /// <summary>
    /// At the start of the battle (0x00338E6C) and on their turn (0x00309268). The third group is for when they are revived (0x00346C3C: bit 0x80 of the result,
    /// which only 0x003BD2EC sets), and it is never heard: that function skips those with mark 0x20, which is the guest (measured: Flynn 7, Walter 0x21).
    /// </summary>
    public const int Greets = 0, Acts = 1, Raised = 2;
    private const int Size = 80, Groups = 3, Each = 6;

    private readonly Dictionary<int, int[][]> _guests = new(), _wards = new();
    private int _last;

    public static GuestVoices Read(TbcrFile file)
    {
        var all = new GuestVoices();
        var rows = file.Tables[0].Cut(Size); // la tabella ne dichiara 76
        for (int i = 0; i < rows.RowCount; i++)
        {
            byte[] r = rows.Row(i).ToArray();
            int At(int at) => BinaryPrimitives.ReadInt32LittleEndian(r.AsSpan(at));
            var said = Enumerable.Range(0, Groups).Select(g => Enumerable.Range(0, Each).Select(k => At(8 + (g * Each + k) * 4)).TakeWhile(v => v != 0).ToArray()).ToArray();
            if (At(0) != 0) all._guests.TryAdd(At(0), said);
            if (At(4) != 0) all._wards.TryAdd(At(4), said);
        }
        return all;
    }

    public IEnumerable<int> Numbers => _guests.Values.Concat(_wards.Values).SelectMany(g => g).SelectMany(v => v).Distinct();

    /// <summary>
    /// A random one, never the same as before: those who have only one say it every other time.
    /// </summary>
    /// <param name="upTo">A random number from 0 to the given one, included.</param>
    public int Pick(int guest, bool ward, int kind, Func<int, int> upTo)
    {
        if (!(ward ? _wards : _guests).TryGetValue(guest, out var groups)) return _last = 0;
        var left = groups[kind].Where(v => v != _last).ToArray();
        return _last = left.Length == 0 ? 0 : left[upTo(left.Length - 1)];
    }
}
