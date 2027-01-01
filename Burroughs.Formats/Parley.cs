using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>Ciò che di un demone conta quando gli si parla: dalle due tabelle di NKMBaseTable.</summary>
/// <param name="Tone">Come parla: quale TalkTone e quale Tone (+0x30 della prima tabella); il secondo è quello di chi non lo capisce.</param>
/// <param name="Bits">+0x16 della seconda: 5 si lascia reclutare, 9 può unirsi insieme a un altro, 10 può essere chiesto in cambio.</param>
/// <param name="Gifts">Gli oggetti che può lasciare, e quindi chiedere.</param>
/// <param name="Near">Si fa avanti a parlare: il bit 1 di +0xA5 dice chi no.</param>
public sealed record ParleySheet(int Tone, int OtherTone, int Race, int Level, int Bits, int[] Gifts, int Experience, int Swap, int BegMacca, int BegItem, int Special, bool Near)
{
    public bool Bit(int n) => (Bits >> n & 1) != 0;

    public static ParleySheet[] ReadAll(TbcrFile kin)
    {
        var (ours, theirs) = (kin.Tables[0], kin.Tables[1]);
        return Enumerable.Range(0, Math.Min(ours.RowCount, theirs.RowCount)).Select(i =>
        {
            ReadOnlySpan<byte> a = ours.Row(i), b = theirs.Row(i);
            if (a.Length < 0x32 || b.Length < 0xA6) throw new System.IO.InvalidDataException("Righe troppo corte per le trattative.");
            return new ParleySheet(a[0x30], a[0x31], a[2], b[2], GameTables.U16(b, 0x16),
                new[] { GameTables.U16(b, 0x58), GameTables.U16(b, 0x5E), GameTables.U16(b, 0x64) }.Select(x => (int)x).Where(x => x != 0).ToArray(),
                BinaryPrimitives.ReadInt32LittleEndian(b[0x74..]), GameTables.U16(b, 0x82), GameTables.U16(b, 0x84), GameTables.U16(b, 0x86), GameTables.U16(b, 0xA0), (b[0xA5] >> 1 & 1) == 0);
        }).ToArray();
    }
}

/// <summary>Le diciotto tabelle di TalkBaseData.tbb: numeri da due byte di fila. Che cosa siano lo sa chi le legge.</summary>
public sealed class ParleyTables
{
    private readonly int[][] _all;
    private ParleyTables(int[][] all) => _all = all;

    public static ParleyTables Read(TbcrFile file) => new(file.Tables.Select(t => Numbers(t.Bytes.Span)).ToArray());

    public int this[int table, int at] => table < _all.Length && at >= 0 && at < _all[table].Length ? _all[table][at] : 0;
    public IReadOnlyList<int> Table(int n) => n < _all.Length ? _all[n] : Array.Empty<int>();

    internal static int[] Numbers(ReadOnlySpan<byte> b)
    {
        var all = new int[b.Length / 2];
        for (int i = 0; i < all.Length; i++) all[i] = BinaryPrimitives.ReadUInt16LittleEndian(b[(i * 2)..]);
        return all;
    }
}

/// <summary>
/// Gli argomenti di cui un demone può parlare (Tone*.tbb), 124 byte l'uno: la domanda, le risposte tra cui scegliere, e per ogni risposta
/// quanto è facile che gli piaccia e che cosa dice poi.
/// </summary>
public sealed class ParleyTopics
{
    public const int RowSize = 124;
    private readonly int[] _all;
    private ParleyTopics(int[] all) => _all = all;

    public static ParleyTopics Read(TbcrFile file) => new(ParleyTables.Numbers(file.Tables[0].Bytes.Span));

    public int Count => _all.Length / (RowSize / 2);
    /// <summary>Un campo (0x00318BFC): risposta 0 per la domanda, da 1 a 3 per le risposte.</summary>
    public int this[int topic, int answer, int field] =>
        topic * (RowSize / 2) + (answer == 0 ? 0 : answer * 18 - 14) + field is var at && at >= 0 && at < _all.Length ? _all[at] : 0;
    public bool Valid(int topic) => Wide(topic, 0x74) != 0;
    /// <summary>La bandiera della storia che ci vuole, 0 nessuna.</summary>
    public int Needs(int topic) => Wide(topic, 0x78);
    private int Wide(int topic, int at) => _all[topic * (RowSize / 2) + at / 2] | _all[topic * (RowSize / 2) + at / 2 + 1] << 16;
}
