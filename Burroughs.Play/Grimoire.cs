using System;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;

namespace Burroughs.Play;

/// <summary>Why a demon cannot be recalled, or a recipe cannot be made.</summary>
public enum Hindrance { None, Unknown, Macca, Level, Owned, Room }

/// <summary>An ingredient of a special fusion.</summary>
/// <param name="Who">The demon, from the party or from the compendium; nothing if you have never had it.</param>
/// <param name="Here">It is with us: the others are paid for.</param>
public sealed record Ingredient(int Demon, Fighter? Who, bool Here);

/// <summary>
/// The demon compendium: how much it costs to recall one as it is written there (0x0029D100). Body and stats count, resistances by level, the innate skills and the highest
/// of the added ones; then the multiplier of the sheet and the discount Apps. The numbers are in bible/BibleCalcTable.tbb.
/// </summary>
public sealed class Grimoire
{
    private const int Elements = 8, Master = 2, Dearest = 99_999_999;
    /// <summary>The discount Apps: the best one you have counts.</summary>
    private static readonly (int App, float Times)[] Discounts = { (45, 0.5f), (44, 0.8f), (43, 0.9f), (42, 0.95f) };
    /// <summary>Where the value of each kind of resistance is in the second table: normal, null, weak, repel, drain, resist.</summary>
    private static readonly int[] Shields = { 1, 3, 0, 4, 5, 2 };

    private readonly int[] _body, _shields, _ranks, _weights, _times;
    private readonly Cathedral _rules;

    public Grimoire(TbcrFile numbers, TbcrFile demons, Cathedral rules)
    {
        int[] Column(int table) => Enumerable.Range(0, numbers.Tables[table].RowCount).Select(i => BitConverter.ToInt32(numbers.Tables[table].Row(i))).ToArray();
        (_body, _shields, _ranks, _weights, _rules) = (Column(0), Column(1), Column(2), Column(3), rules);
        _times = Enumerable.Range(0, demons.Tables[0].RowCount).Select(i => BitConverter.ToUInt16(demons.Tables[0].Row(i)[0x3A..]) / 10).ToArray();
    }

    /// <summary>The tables the probe put in a folder; nothing if one is missing.</summary>
    public static Grimoire? Open(string folder, Cathedral? rules)
    {
        var read = new[] { "BibleCalcTable.tbb", "NKMBaseTable.tbb" }.Select(n => Path.Combine(folder, n)).ToArray();
        if (rules == null || !read.All(GameFiles.Exists)) return null;
        var t = read.Select(f => TbcrFile.Parse(GameFiles.ReadAllBytes(f))).ToArray();
        return new Grimoire(t[0], t[1], rules);
    }

    public int Price(Fighter f, int difficulty, Func<int, bool> bought)
    {
        int Of(int[] column, int rank) => column[Math.Min(rank, column.Length - 1)];
        float Grown(float value, int divisor, int power) => MathF.Pow(divisor < 0 ? value : value / (_body[divisor] * 0.01f), _body[power] * 0.01f);

        int body = (int)(Grown(f.MaxHp, 0, 1) + Grown(f.MaxMp, 2, 3) + Grown(f.Stats.Sum(), -1, 4));
        int guard = Math.Max(0, f.Resistances.Take(Elements).Sum(r => r.Kind < Shields.Length ? _shields[Shields[r.Kind]] / 100 : 0));
        int shield = (int)(MathF.Pow(guard, _shields[6] * 0.01f) * f.Level);
        var native = _rules.Native(f.Demon);
        int born = native.Sum(s => _rules.RankOf(s) is { } rank ? Of(_ranks, rank) : 0);
        int added = Of(_ranks, f.Skills.Except(native).Max(s => _rules.RankOf(s)) ?? 0);

        long worth = ((long)body * _weights[0] + (long)shield * _weights[1] + (long)born * _weights[2] + (long)added * _weights[3]) * _times[f.Demon];
        if (difficulty == Master) worth *= 3;
        foreach (var (app, times) in Discounts) if (bought(app)) { worth = (long)(worth * times); break; }
        return (int)Math.Min(worth, Dearest);
    }
}
