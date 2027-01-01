using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// Chi va portato sano e salvo durante un incarico: una persona, una cosa, una candela accesa. È un demone come gli altri, con in più queste regole
/// (terza parte di SubQuestData.tbb, 16 byte per riga; 0x0022A0C4). Se cade, la battaglia finisce lì e l'incarico va male.
/// </summary>
/// <param name="Hidden">I nemici non mirano a lui (0x003C8608).</param>
/// <param name="Still">Non agisce (0x00245DE4).</param>
/// <param name="Shields">Flynn non prende stati alterati finché c'è lui (0x0023DE18).</param>
/// <param name="Shares">Quanta parte dei colpi che prende Flynn si sente anche lui, in centesimi (0x003CE230).</param>
/// <param name="Burns">Quanti PV perde da solo, e <paramref name="Every"/> quanti turni (0x003CBCB0). Zero se non ne perde.</param>
public sealed record Escort(int Demon, bool Hidden, bool Still, bool Shields, int Shares, int Burns, int Every)
{
    /// <summary>Che cosa si legge quando non può muoversi, quando si fa male con Flynn e quando si consuma: numeri di event/quest/SubQuestGuest.mbm (0x003C8A78, +8, 0x003C8AA8).</summary>
    public (int Idle, int Hurt, int Burns) Says { get; init; }

    private const int Size = 16;

    public static Dictionary<int, Escort> ReadAll(TbcrFile file)
    {
        if (file.Tables.Count < 3) return new();
        // La tabella si dice da 8 byte per riga: il gioco le legge a due a due.
        var table = file.Tables[2];
        byte[] all = Enumerable.Range(0, table.RowCount).SelectMany(i => table.Row(i).ToArray()).ToArray();
        int U16(int at) => BitConverter.ToUInt16(all, at);
        return Enumerable.Range(0, all.Length / Size).Select(i => i * Size)
            .Select(at => new Escort(U16(at), all[at + 2] != 0, all[at + 3] != 0, (U16(at + 4) & 1) != 0, U16(at + 6), U16(at + 10), U16(at + 14)) { Says = (U16(at + 4) >> 1, U16(at + 8), U16(at + 12)) })
            .Where(e => e.Demon != 0).GroupBy(e => e.Demon).ToDictionary(g => g.Key, g => g.First());
    }
}
