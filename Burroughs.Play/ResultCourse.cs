using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;

namespace Burroughs.Play;

/// <summary>
/// What happens in the results screen, step by step (0x0018BFEC): the panel comes in, the items arrive one after another, the money runs, experience is counted, whoever levels up is
/// announced. The first step is the one in which the panel is still entirely outside. Timings read in the function and in its motions (0x003B7D78), and checked in the original frame by frame.
/// </summary>
public sealed class ResultCourse
{
    /// <summary>An item has arrived; the numbers run, until it ends; someone levels up; you move on.</summary>
    public const int Arrives = 0x174, Counts = 0x17D, Rises = 0x17E, Accepts = 0x16D;
    /// <summary>How many items fit.</summary>
    public const int Rows = 6;
    private const int Wide = 400, Leaves = 4, Away = 100, Pours = 40, FirstRow = 16, RowLasts = 10, RowStep = 40, FlashRises = 2, FlashFalls = 18, NewsAt = 17, Blink = 16, Reads = 90, PurseFades = 8;
    /// <summary>The panel comes in like the tavern windows (0x00296528).</summary>
    private static readonly int[] Enters = { Wide, Wide, 245, 175, 110, 50, 0 };

    private readonly ResultCard[] _cards;
    private readonly bool[] _fresh;
    private readonly int _won;
    private readonly List<int> _queue = new(), _heard = new();
    private int _announced;
    private bool _rang;

    /// <param name="cards">The whole party in the order in which it is announced: Flynn, then the demons in the list, stock included.</param>
    /// <param name="fresh">The items, and whether it is the first time you have one.</param>
    public ResultCourse(IEnumerable<ResultCard> cards, IEnumerable<bool> fresh, int macca, int won)
    {
        (_cards, _fresh, _won) = (cards.ToArray(), fresh.Take(Rows).ToArray(), won);
        Purse = new SideTag(null, macca, won);
    }

    /// <summary>The money you have and the money still to arrive.</summary>
    public SideTag Purse { get; }
    public InfoStrip Strip { get; } = new();
    /// <summary>Who the strip is talking about.</summary>
    public int Told { get; private set; } = -1;
    public int Passed { get; private set; }
    /// <summary>Steps since it was closed; −1 if it is open.</summary>
    public int Left { get; private set; } = -1;
    public bool Gone => Left > Leaves;
    /// <summary>The numbers are running: their sound loops as long as it lasts.</summary>
    public bool Counting { get; private set; }

    /// <returns>The sounds of this step.</returns>
    public IReadOnlyList<int> Step()
    {
        _heard.Clear();
        if (Left >= 0) { Left++; Strip.Step(); return _heard; }
        Passed++;
        if (Passed == Pours) Purse.Run(_won);
        if (Purse.Tick() is > 0 and var coins) _heard.Add(coins);
        for (int i = 0; i < _fresh.Length; i++) if (Passed == Landed(i)) _heard.Add(Arrives);
        Counting = Passed >= ResultCard.CountFrom && _cards.Any(c => !c.Done);
        bool lit = _cards.Any(c => c.Flashing); // as long as there is a flash, whoever levels up makes no sound
        for (int i = 0; i < _cards.Length; i++)
        {
            if (!_cards[i].Step()) continue;
            if (!lit) { _heard.Add(Rises); (lit, _rang) = (true, true); }
            if (!_queue.Contains(i)) _queue.Add(i);
        }
        Strip.Step();
        Announce();
        return _heard;
    }

    /// <summary>The button. Before the count starts it does nothing; then it finishes it, and at the end it closes.</summary>
    /// <returns>The sounds.</returns>
    public IReadOnlyList<int> Press()
    {
        _heard.Clear();
        if (Left >= 0 || Passed < ResultCard.CountFrom) return _heard;
        if (_cards.All(c => c.Done))
        {
            Left = 0;
            Strip.Close();
            Purse.Leave();
            _heard.Add(Accepts);
            return _heard;
        }
        bool rose = false;
        foreach (var card in _cards) rose |= card.Hurry();
        Counting = false;
        if (rose && !_rang) { _rang = true; _heard.Add(Rises); }
        return _heard;
    }

    /// <summary>One name at a time (0x002961F8): the next after ninety steps, and the last one stays. Hurrying the count adds none.</summary>
    private void Announce()
    {
        if (!Strip.Open)
        {
            if (_announced >= _queue.Count) return;
            Told = _queue[_announced++];
            Strip.Show(_announced < _queue.Count ? Reads : InfoStrip.Stays);
        }
        else if (Strip.Lasts == InfoStrip.Stays && Strip.Held > Reads && _announced < _queue.Count) Strip.Close();
    }

    private static int Landed(int row) => FirstRow + RowLasts * row + RowLasts + 1;

    /// <summary>Where the panel is, on a screen 400 wide.</summary>
    public int Shift => Left >= 0 ? -Away * Math.Min(Left, Leaves) : Enters[Math.Min(Passed, Enters.Length - 1)];
    /// <summary>The stock is on the bottom screen, 320 wide: each row of cards comes in one step after the one above.</summary>
    public int ReserveShift(int row = 0) => Left >= 0 ? -Away * Math.Min(Left, Leaves) : StageChoice.Comes[Math.Clamp(Passed - 1 - row, 0, StageChoice.Opens)];
    /// <summary>The purse: where it is and how visible. It leaves by fading where it is.</summary>
    public (int Shift, float Seen) PurseAt => (StageChoice.Comes[Math.Clamp(Passed - 1, 0, StageChoice.Opens)], Left >= 0 ? 1 - Math.Min(Left, Leaves) / (float)Leaves : Math.Clamp((Passed - 1) / (float)PurseFades, 0, 1));

    /// <summary>The row of an item (0x00296390): the slots fill one after another, ten steps each.</summary>
    public (int Shift, float Seen) Row(int row) => Passed - FirstRow - RowLasts * row is > 0 and var t ? (Math.Max(0, Wide - RowStep * t), Math.Min(1, 0.5f + 0.05f * t)) : (Wide, 0);

    /// <summary>The flash on the row just arrived: how high it is and how visible.</summary>
    public (float Height, float Seen) Flash(int row)
    {
        int t = Passed - Landed(row) + 1, falls = t - FlashRises - 1;
        return t <= 0 || falls >= FlashFalls ? (1, 0) : falls <= 0 ? (1 + 0.5f * Math.Min(t, FlashRises) / FlashRises, Math.Min(1, t / (float)FlashRises)) : (1.5f - 0.5f * falls / FlashFalls, 1 - falls / (float)FlashFalls);
    }

    /// <summary>NEW, on what you never had: it comes and goes in thirty-two steps.</summary>
    public float New(int row)
    {
        int t = Passed - Landed(row) - NewsAt + 2;
        if (Left >= 0 || t <= 0 || row >= _fresh.Length || !_fresh[row]) return 0;
        t %= 2 * Blink;
        return t <= Blink ? t / (float)Blink : (2 * Blink - t) / (float)Blink;
    }
}
