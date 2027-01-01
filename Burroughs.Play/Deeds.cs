using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Play;

/// <summary>What the game counts, with the number the scripts use too (commands 06E and 06F) and the first column of PlayLogTable.tbb.</summary>
public enum Deed
{
    Earned = 0, Encounters = 2, Preemptive = 3, Escapes = 4, FailedEscapes = 5, Dealt = 6, Sustained = 7,
    PaidToCharon = 0x11, Kilometres = 0x12, Relics = 0x13, Swings = 0x14, Struck = 0x15, Traps = 0x16, Burnt = 0x17, Chests = 0x18, Bodies = 0x19, Domains = 0x1B,
    Facilities = 0x1C, Idle = 0x1D, Bought = 0x1E, Sold = 0x1F, Saves = 0x20, Terminals = 0x21, Challenges = 0x22, ChallengeMacca = 0x23, ChallengeItems = 0x24,
    InCathedral = 0x25, Fusions = 0x26, Accidents = 0x27, OnCompendium = 0x28, GivenUp = 0x29,
}

/// <summary>The forty-two counters of the Play Log (0x002544E4). They only go up (0x0029C0FC), and whoever goes back with Charon finds them as they were.</summary>
public sealed class Deeds
{
    public const int Count = 42;
    /// <summary>One kilometer, in map units (0x001FAF58).</summary>
    private const float Kilometre = 100_000;

    private readonly int[] _of = new int[Count];
    private float _walked;

    public int this[int what] => (uint)what < Count ? _of[what] : 0;

    public void Add(Deed what, int by = 1) => Add((int)what, by);
    /// <summary>A paid quest: only Challenge Quests count (0x002CE020).</summary>
    public void Pay(QuestPaid due)
    {
        if (due.Quest.Main) return;
        Add(Deed.Challenges);
        Add(Deed.ChallengeMacca, due.Pay.Macca);
        Add(Deed.ChallengeItems, due.Goods.Sum(g => g.Many));
    }

    public void Add(int what, int by)
    {
        if ((uint)what < Count && by > 0) _of[what] = (int)Math.Min(int.MaxValue, (long)_of[what] + by);
    }

    /// <summary>Of these the highest is kept (0x002CDDD8).</summary>
    public void Peak(int what, int value)
    {
        if ((uint)what < Count) _of[what] = Math.Max(_of[what], value);
    }

    public void Walk(float distance)
    {
        if ((_walked += distance) <= Kilometre) return;
        _walked -= Kilometre;
        Add(Deed.Kilometres);
    }

    public int[] Kept() => (int[])_of.Clone();
    public void Restore(int[]? from)
    {
        Array.Clear(_of);
        from?.AsSpan(0, Math.Min(from.Length, Count)).CopyTo(_of);
    }
}

/// <summary>A row of the Play Log (interface: PlayLogTable.tbb, 64 bytes): which counter, what it is called, what it is measured in.</summary>
public sealed record PlayLogLine(int What, string Name, string Unit, bool Time)
{
    /// <summary>The total time is not among the counters.</summary>
    public const int Played = -1;

    /// <summary>
    /// The rows to show with their values: those still at zero are not there (0x00194F4C), and the give-ups are counted from the second one (0x00194FE4).
    /// </summary>
    public static IEnumerable<(PlayLogLine Line, string Value)> Shown(IEnumerable<PlayLogLine> all, Deeds deeds, int seconds)
    {
        foreach (var line in all)
        {
            int value = line.What == Played ? seconds : deeds[line.What];
            if (line.What == (int)Deed.GivenUp) value--;
            if (value > 0) yield return (line, line.Says(value));
        }
    }

    /// <summary>Time is in seconds and is said in hours and minutes (0x00194CC8).</summary>
    public string Says(int value) => Time ? $"{value / 3600}H {value % 3600 / 60}M" : Unit == "" ? $"{value}" : $"{value} {Unit}";

    public static IEnumerable<PlayLogLine> ReadAll(Burroughs.Formats.TbcrFile table)
    {
        var rows = table.Tables[0];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i).ToArray();
            string unit = Text(r, 0x37);
            yield return new PlayLogLine(BitConverter.ToInt16(r), Text(r, 2), unit == "0" ? "" : unit, r[0x3F] == 1);
        }
        static string Text(byte[] r, int at) { int end = Array.IndexOf(r, (byte)0, at); return System.Text.Encoding.ASCII.GetString(r, at, (end < 0 ? r.Length : end) - at); }
    }
}
