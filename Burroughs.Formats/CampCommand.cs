using System;
using System.Collections.Generic;
using System.Buffers.Binary;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>Un comando del menu del campo (camp/CampComTable.tbb): in quale menu sta, che cosa apre, quando si vede.</summary>
/// <param name="Id">Il comando.</param>
/// <param name="Menu">Il menu in cui compare: 1 il principale, 3 gli oggetti, 4 lo Stock, 5 l'equipaggiamento, 6 Status, 7 gli incarichi, 8 la Cattedrale, 9 Burroughs, 10 le fusioni, 11 il compendio.</param>
/// <param name="Opens">Il menu che si apre scegliendolo, 0 se fa altro.</param>
/// <param name="Flag">La bandiera senza la quale non compare, 0 se c'è sempre.</param>
/// <param name="App">L'App di Burroughs senza la quale non compare, 0 se non ne serve.</param>
/// <remarks>Chi legge la riga: 0x002994B4 sceglie i comandi di un menu, 0x00292AE8 trova quello con un dato numero.</remarks>
public sealed record CampCommand(int Id, int Menu, int Opens, string Help, int Flag, int App)
{
    public const int Row = 100;
    /// <summary>Le bandiere delle lezioni: basta che ne sia alzata una e il comando si vede spento (0x00198E7C).</summary>
    public int[] Locks { get; init; } = Array.Empty<int>();
    public bool Locked(Func<int, bool> raised) => Locks.Any(raised);
    /// <summary>La bandiera senza cui il tasto del menu non fa niente (0x002C9C1C sul campo, 0x003B8BE8 in città): la alza e010_01, col Guanto.</summary>
    public const int Unlocked = 1028;
    public const int Main = 1, Pockets = 3, Stock = 4, Status = 6, Quests = 7, Mido = 8, Burroughs = 9, Fusion = 10, Compendium = 11;

    public static CampCommand[] ReadAll(TbcrFile file)
    {
        var table = file.Tables[0];
        return Enumerable.Range(0, table.RowCount).Select(i => Read(table.Row(i))).Where(c => c.Id != 0).ToArray();
    }

    private static CampCommand Read(ReadOnlySpan<byte> r)
    {
        if (r.Length < Row) throw new System.IO.InvalidDataException($"Riga da {r.Length} byte: troppo corta per un comando.");
        return new(r[0], r[1], r[2], GameTables.TextOf(r[4..0x56]), BinaryPrimitives.ReadUInt16LittleEndian(r[0x56..]), BinaryPrimitives.ReadUInt16LittleEndian(r[0x58..]))
        {
            Locks = new int[] { GameTables.U16(r, 0x5A), GameTables.U16(r, 0x5C), GameTables.U16(r, 0x5E), GameTables.U16(r, 0x60), GameTables.U16(r, 0x62) }.Where(f => f != 0).ToArray() is { Length: > 0 } locks ? locks : Array.Empty<int>(),
        };
    }

    /// <summary>I comandi che un menu mostra adesso, nell'ordine della tabella.</summary>
    public static CampCommand[] Shown(IEnumerable<CampCommand> all, int menu, Func<int, bool> raised, Func<int, bool> bought) =>
        all.Where(c => c.Menu == menu && (c.Flag == 0 || raised(c.Flag)) && (c.App == 0 || bought(c.App))).ToArray();
}
