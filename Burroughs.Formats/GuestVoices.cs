using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// Che cosa dice in battaglia chi accompagna Flynn (battle/btlGuestVoceTable.tbb, righe da 80 byte, 0x00245BE8): il numero dell'ospite o, se è uno da
/// proteggere, il suo demone; poi tre gruppi di sei voci, numeri di file in snd/voice.
/// </summary>
public sealed class GuestVoices
{
    /// <summary>
    /// All'inizio della battaglia (0x00338E6C) e quando tocca a lui (0x00309268). Il terzo gruppo è per quando lo rimettono in piedi (0x00346C3C: bit 0x80 del
    /// risultato, che mette solo 0x003BD2EC), e non si sente mai: quella funzione salta chi ha il segno 0x20, che è l'ospite (misurato: Flynn 7, Walter 0x21).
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

    /// <summary>Una a caso, mai la stessa di prima: chi ne ha una sola la dice una volta sì e una no.</summary>
    /// <param name="upTo">Un numero a caso da 0 a quello dato, compreso.</param>
    public int Pick(int guest, bool ward, int kind, Func<int, int> upTo)
    {
        if (!(ward ? _wards : _guests).TryGetValue(guest, out var groups)) return _last = 0;
        var left = groups[kind].Where(v => v != _last).ToArray();
        return _last = left.Length == 0 ? 0 : left[upTo(left.Length - 1)];
    }
}
