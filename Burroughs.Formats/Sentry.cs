using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>A stop of a guard that moves (table 1, 60 bytes: a number and four stops of 14).</summary>
public sealed record Stop(int Map, int Part, Vector3 At, float Facing, int Minutes, string Backdrop);

/// <summary>
/// An enemy that the story puts at an exact point (map/all/ms_k_enemy_Table.tbb, table 0, 36 bytes; placed by 0x001F9290). It stands still and touching it starts a
/// story encounter.
/// </summary>
/// <param name="Mission">If not zero, it is there only while that quest is in progress: 103 is the hunt for Orthrus.</param>
/// <param name="Kind">The silhouette.</param>
/// <param name="Encounter">The encounter, in EventEncountData.</param>
/// <param name="After">The flag that must be raised, 0 if it does not matter; <paramref name="Until"/> the one that must not.</param>
/// <param name="Watches">It looks and chases like the others; otherwise it stays where it is (state 17, 0x0020C274).</param>
/// <param name="Lurks">It always starts hidden (0x001F9A54).</param>
/// <param name="Plain">It always starts in sight, even with Flynn right there (0x001F9B20): the three guards of map 13.</param>
public sealed record Sentry(int Map, int Part, Vector3 At, float Facing, int Kind, int Encounter, int Mission, int After, int Until, bool Watches, bool Lurks = false, bool Plain = false)
{
    /// <summary>Its number among those of its quest. When beaten, it raises a flag of its own for as long as the quest lasts (0x001F9880).</summary>
    public int Slot { get; init; }
    public const int FirstBeaten = 784, Slots = 16;
    public int Beaten => Mission == 0 ? 0 : FirstBeaten + Slot;
    /// <summary>The script that starts on touching it, before the battle, and the one that starts after winning (0x002D2B2C).</summary>
    public string? Ahead { get; init; }
    public string? Afterwards { get; init; }
    /// <summary>It takes turns with others like it: only one is around, the closest to Flynn (0x001F99E4). The eight of quest 129.</summary>
    public bool Shifts { get; init; }
    /// <summary>Where it goes, in a loop: quests 133, 137, 148 and 178. The others stay in place.</summary>
    public IReadOnlyList<Stop> Stops { get; init; } = Array.Empty<Stop>();

    public static IEnumerable<Sentry> ReadAll(TbcrFile table)
    {
        var rows = table.Tables[0];
        var slots = new Dictionary<int, int>();
        var tours = new Dictionary<int, Stop[]>();
        for (int i = 0; table.Tables.Count > 1 && i < table.Tables[1].RowCount; i++)
        {
            var r = table.Tables[1].Row(i).ToArray();
            tours[BitConverter.ToInt32(r, 0)] = Enumerable.Range(0, 4).Select(k => 4 + k * 14).TakeWhile(at => (sbyte)r[at] > 0)
                .Select(at => new Stop(r[at], r[at + 1], Doorway.Vector(r, at + 2), Doorway.Short(r, at + 8), Doorway.Short(r, at + 10), $"b{r[at + 12]:000}_{r[at + 13]:00}")).ToArray();
        }
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i).ToArray();
            if (r[0] is 0 or 0xFF) continue;
            int mission = Doorway.Short(r, 0x12);
            string? Named(int at) => Doorway.Short(r, at) is > 0 and var number ? $"e{number:000}_{Doorway.Short(r, at + 2):00}" : null;
            bool first = BitConverter.ToInt32(r, 0x1C) != 0; // the second script comes first
            slots[mission] = slots.GetValueOrDefault(mission, -1) + 1;
            yield return new Sentry(r[0], r[1], Doorway.Vector(r, 2), Doorway.Short(r, 8), r[0xE], Doorway.Short(r, 0x10), Doorway.Short(r, 0x12), Doorway.Short(r, 0x14), Doorway.Short(r, 0x16), r[0xB] == 1,
                Lurks: Doorway.Short(r, 0x12) != 0 && (r[0xA] == 2 || r[0xA] == 1 && Doorway.Short(r, 0xC) == 0), Plain: r[0xA] == 3)
                { Stops = mission != 0 && Doorway.Short(r, 0xC) is > 0 and var tour ? tours.GetValueOrDefault(tour, Array.Empty<Stop>()) : Array.Empty<Stop>(),
                    Slot = slots[mission], Shifts = mission != 0 && r[0xA] == 2, Ahead = first ? Named(0x20) : Named(0x18), Afterwards = first ? null : Named(0x20) };
        }
    }

    /// <param name="hunts">Whether a quest is in progress.</param>
    public bool Holds(Func<int, bool> flag, Func<int, bool>? hunts = null) => (Mission == 0 || hunts?.Invoke(Mission) == true && !flag(Beaten)) && (After == 0 || flag(After)) && (Until == 0 || !flag(Until));
}
