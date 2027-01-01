using System;

namespace Burroughs.Events;

/// <summary>
/// The name plate at the top right: how much money there is (0x0029E8E8, drawing 0x00124C48), or how many of an item (0x002ED404, drawing 0x0010AAD4). It comes in from the right like the window of the
/// answers (0x002B9220) and leaves to the left by 80 per step (motions 6 and 7 of the table at 0x00403D8C). When the figure changes, money runs in ten steps and items jump (0x001144A0).
/// </summary>
public sealed class SideTag
{
    /// <summary>Money moving (0x001143A8); an item given or taken (0x002DBA24).</summary>
    public const int Coins = 0x170, Goods = 0x174;
    private const int Outside = 320, Leaves = 4, Away = 80, Runs = 10, Rests = 20, Most = 999999999, Bag = 99;
    private int _steps, _left = -1, _run = -1, _by, _from;

    /// <param name="item">The thing whose owned count is told; nothing for money.</param>
    /// <param name="total">The second line, under the money: how much is coming in or going out (0x0029E8C0).</param>
    public SideTag(int? item, int amount, int? total = null) => (Item, Amount, Total) = (item, amount, total);

    public int? Item { get; }
    public int Amount { get; private set; }
    public int? Total { get; private set; }
    /// <summary>How far it is from its place, in pixels of the bottom screen, 320 wide.</summary>
    public int Slide => _left >= 0 ? -Away * Math.Min(_left, Leaves) : StageChoice.Comes[Math.Min(_steps, StageChoice.Opens)];
    public bool Gone => _left > Leaves;
    /// <summary>The figure is moving: the script waits (0x0030B96C, 0x002ED3E0).</summary>
    public bool Busy => _run >= 0;

    public void Run(int by) => (_run, _by, _from) = (0, by, Amount);
    public void Leave() { if (_left < 0) _left = 0; }

    /// <returns>The sound of this step, or zero.</returns>
    public int Tick()
    {
        if (_left >= 0) _left++; else _steps++;
        if (_run < 0) return 0;
        int sound = 0;
        if (Item != null)
        {
            if (_run == 0) Amount = Math.Clamp(_from + _by, 0, Bag);
            if (_by == 0 || _run >= Runs) { _run = -1; return 0; }
        }
        else
        {
            if (_run == 0 && _by != 0) sound = Coins;
            if (_by != 0 && _run < Runs) { Amount = Math.Clamp(Amount + _by / Runs, 0, Most); if (Total is { } left) Total = left - _by / Runs; }
            else if (_run == Runs) { Amount = Math.Clamp(_from + _by, 0, Most); if (Total != null) Total = 0; }
            if (_by == 0 || _run >= Rests) { _run = -1; return sound; }
        }
        _run++;
        return sound;
    }
}
