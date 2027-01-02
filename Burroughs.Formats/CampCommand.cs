using System;
using System.Collections.Generic;
using System.Buffers.Binary;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// A command of the camp menu (camp/CampComTable.tbb): which menu it is in, what it opens, when it is visible.
/// </summary>
/// <param name="Id">The command.</param>
/// <param name="Menu">The menu where it appears: 1 main, 3 items, 4 Stock, 5 equipment, 6 Status, 7 quests, 8 Cathedral, 9 Burroughs, 10 fusions, 11
/// compendium.</param>
/// <param name="Opens">The menu that it opens, 0 if it does something else.</param>
/// <param name="Flag">The flag that it needs, 0 if none.</param>
/// <param name="App">The App that it needs, 0 if none.</param>
/// <remarks>
/// Readers of the row: 0x002994B4 picks the commands of a menu, 0x00292AE8 finds the one with a given number.
/// </remarks>
public sealed record CampCommand(int Id, int Menu, int Opens, string Help, int Flag, int App)
{
    public const int Row = 100;
    /// <summary>The flags of the lessons: if any is raised, the command is greyed out (0x00198E7C).</summary>
    public int[] Locks { get; init; } = Array.Empty<int>();
    public bool Locked(Func<int, bool> raised) => Locks.Any(raised);
    /// <summary>The flag without which the menu key does nothing (0x002C9C1C on the field, 0x003B8BE8 in town): raised by e010_01, with the Gauntlet.</summary>
    public const int Unlocked = 1028;
    public const int Main = 1, Pockets = 3, Stock = 4, Status = 6, Quests = 7, Mido = 8, Burroughs = 9, Fusion = 10, Compendium = 11;

    public static CampCommand[] ReadAll(TbcrFile file)
    {
        var table = file.Tables[0];
        return Enumerable.Range(0, table.RowCount).Select(i => Read(table.Row(i))).Where(c => c.Id != 0).ToArray();
    }

    private static CampCommand Read(ReadOnlySpan<byte> r)
    {
        if (r.Length < Row) throw new System.IO.InvalidDataException($"Row of {r.Length} bytes: too short for a command.");
        return new(r[0], r[1], r[2], GameTables.TextOf(r[4..0x56]), BinaryPrimitives.ReadUInt16LittleEndian(r[0x56..]), BinaryPrimitives.ReadUInt16LittleEndian(r[0x58..]))
        {
            Locks = new int[] { GameTables.U16(r, 0x5A), GameTables.U16(r, 0x5C), GameTables.U16(r, 0x5E), GameTables.U16(r, 0x60), GameTables.U16(r, 0x62) }.Where(f => f != 0).ToArray() is { Length: > 0 } locks ? locks : Array.Empty<int>(),
        };
    }

    /// <summary>The commands that a menu shows now, in the table's order.</summary>
    public static CampCommand[] Shown(IEnumerable<CampCommand> all, int menu, Func<int, bool> raised, Func<int, bool> bought) =>
        all.Where(c => c.Menu == menu && (c.Flag == 0 || raised(c.Flag)) && (c.App == 0 || bought(c.App))).ToArray();
}
