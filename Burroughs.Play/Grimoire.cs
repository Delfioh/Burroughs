using System;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;

namespace Burroughs.Play;

/// <summary>Perché un demone non si può richiamare, o una ricetta non si può fare.</summary>
public enum Hindrance { None, Unknown, Macca, Level, Owned, Room }

/// <summary>Un ingrediente di una fusione speciale.</summary>
/// <param name="Who">Il demone, dalla squadra o dal compendio; niente se non lo si è mai avuto.</param>
/// <param name="Here">È con noi: gli altri si pagano.</param>
public sealed record Ingredient(int Demon, Fighter? Who, bool Here);

/// <summary>
/// Il compendio dei demoni: quanto costa richiamarne uno com'è scritto lì (0x0029D100). Contano corpo e statistiche, resistenze per livello, le abilità di nascita e la più
/// alta fra quelle aggiunte; poi il moltiplicatore della scheda e le App dello sconto. I numeri stanno in bible/BibleCalcTable.tbb.
/// </summary>
public sealed class Grimoire
{
    private const int Elements = 8, Master = 2, Dearest = 99_999_999;
    /// <summary>Le App dello sconto: vale la migliore che si ha.</summary>
    private static readonly (int App, float Times)[] Discounts = { (45, 0.5f), (44, 0.8f), (43, 0.9f), (42, 0.95f) };
    /// <summary>Dove sta, nella seconda tabella, il valore di ogni specie di resistenza: normale, annulla, debole, riflette, assorbe, resiste.</summary>
    private static readonly int[] Shields = { 1, 3, 0, 4, 5, 2 };

    private readonly int[] _body, _shields, _ranks, _weights, _times;
    private readonly Cathedral _rules;

    public Grimoire(TbcrFile numbers, TbcrFile demons, Cathedral rules)
    {
        int[] Column(int table) => Enumerable.Range(0, numbers.Tables[table].RowCount).Select(i => BitConverter.ToInt32(numbers.Tables[table].Row(i))).ToArray();
        (_body, _shields, _ranks, _weights, _rules) = (Column(0), Column(1), Column(2), Column(3), rules);
        _times = Enumerable.Range(0, demons.Tables[0].RowCount).Select(i => BitConverter.ToUInt16(demons.Tables[0].Row(i)[0x3A..]) / 10).ToArray();
    }

    /// <summary>Le tabelle che la sonda ha messo in una cartella; niente se ne manca una.</summary>
    public static Grimoire? Open(string folder, Cathedral? rules)
    {
        var read = new[] { "BibleCalcTable.tbb", "NKMBaseTable.tbb" }.Select(n => Path.Combine(folder, n)).ToArray();
        if (rules == null || !read.All(File.Exists)) return null;
        var t = read.Select(f => TbcrFile.Parse(File.ReadAllBytes(f))).ToArray();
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
