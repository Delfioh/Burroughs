using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;

namespace Burroughs.Play;

/// <summary>
/// What is wanted from a fusion. Empty, anything goes. The tests are those of the game: on demon, race and ingredients 0x003C8FDC, on skills and resistances
/// 0x003C997C, which looks together at the innate ones and those the parents can leave.
/// </summary>
public sealed record FusionSearch
{
    /// <summary>Beyond this, the game says there are too many (0x001DE310, 0x001DE9D0).</summary>
    public const int Most = 300, MostWithRecords = 2000;
    /// <summary>The race of the Elements.</summary>
    public const int Elements = 0x26;
    public const int Affinities = 8;

    /// <summary>The ingredients that must all be there, and those that must not be: two at most.</summary>
    public int[] With { get; init; } = Array.Empty<int>();
    public int[] Without { get; init; } = Array.Empty<int>();
    public int? Race { get; init; }
    public int? Demon { get; init; }
    /// <summary>The skill's group (<see cref="Formats.Heirloom.Kind"/>).</summary>
    public int? SkillType { get; init; }
    public int? Skill { get; init; }
    /// <summary>What it must resist, from 0 (physical) to 7 (dark).</summary>
    public int? Affinity { get; init; }
    public bool TopTen { get; init; }
    public bool NewOnly { get; init; }
    public bool Records { get; init; }
    public bool NoElements { get; init; }

    /// <summary>The passive skills that give the resistance even to those who do not have it innately (0x003C9A50).</summary>
    public static (int From, int To) Guards(int element) => element switch { < 6 => (401 + 4 * element, 404 + 4 * element), 6 => (427, 428), _ => (425, 426) };

    /// <param name="known">Who has already been with us.</param>
    public bool Fits(Union union, Cathedral rules, Func<int, bool> known)
    {
        var child = rules.Sheet(union.Child)!;
        int a = union.First.Demon, b = union.Second.Demon;
        if (Demon is { } wanted ? union.Child != wanted : Race is { } race && child.Race != race) return false;
        if (NewOnly && known(union.Child)) return false;
        if (NoElements && (rules.Sheet(a)?.Race == Elements || rules.Sheet(b)?.Race == Elements)) return false;
        if (With.Any(d => d != a && d != b) || Without.Any(d => d == a || d == b)) return false;
        if (Skill == null && SkillType == null && Affinity == null) return true;
        var pool = rules.Pool(union);
        if (Skill is { } skill ? !pool.Contains(skill) : SkillType is { } type && !pool.Any(s => rules.KindOf(s) == type)) return false;
        if (Affinity is not { } element) return true;
        var (from, to) = Guards(element);
        return child.Resistances[element].Kind is not (0 or 2) || pool.Any(s => s >= from && s <= to);
    }

    /// <summary>The ten different demons Mido would recommend among those found.</summary>
    public static IEnumerable<Union> Best(IEnumerable<Union> found, Cathedral rules)
    {
        var all = found.ToArray();
        var ten = all.OrderByDescending(rules.Score).ThenBy(u => u.Child).Select(u => u.Child).Distinct().Take(10).ToHashSet();
        return all.Where(u => ten.Contains(u.Child));
    }
}
