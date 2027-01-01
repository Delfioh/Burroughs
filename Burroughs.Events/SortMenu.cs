using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>The criteria: rows of camp/SortMenuTable.tbb, the same for the whole game. Here only the ones we use.</summary>
public enum SortKey { Race = 1, Level = 2, Name = 3, Hp = 4, Mp = 5, Attack = 6, Price = 7, Summons = 8, Demon = 9, Enemy = 10, Skill = 11, Type = 12, Cost = 13, Effect = 15, Owned = 16, Range = 17, Hits = 18, Added = 19, Points = 21, Obtained = 22, Difficulty = 24, Incomplete = 25, Repeatable = 26, New = 28, Kind = 31, Owner = 32, Sort = 33, Time = 34,
    Strength = 36, Dexterity = 37, Magic = 38, Agility = 39, Luck = 40, Unregistered = 49, Resists = 50, Trinket = 51 }

/// <summary>
/// The "Sort" window (0x0029E644, 0x001A1E90). A sorts and the window stays: another A on the same entry reverses the direction, moving sets it back to ascending.
/// On reopening it you are back on the last entry chosen, with the direction that would come next.
/// </summary>
public sealed class SortMenu
{
    /// <summary>In how many steps an entry becomes solid; each one starts one step after the one above (measured in the original).</summary>
    public const int Fades = 4;
    private const int Falling = 0x80;
    private readonly IDictionary<int, int> _last;
    private readonly int _slot;
    private int _steps, _lit;
    private bool _rising;

    /// <summary>
    /// The order each list starts with in a new game (0x002CF308): the stock from the strongest, the skills, the items by type, and so on. Zero is a list that has none.
    /// </summary>
    public static readonly IReadOnlyList<int> AtFirst = new[]
    {
        2, 0xB, 0xB, 0xC, 0x21, 6, 6, 6, 4, 4, 4, 0x33, 1, 0x21, 0x22, 1, 0xB, 1, 1, 1, 0, 1, 1, 0, 1, 0x23, 0x21,
    };

    /// <summary>Puts back the starting orders.</summary>
    public static void Forget(IDictionary<int, int> last)
    {
        last.Clear();
        for (int i = 0; i < AtFirst.Count; i++) if (AtFirst[i] != 0) last[i] = AtFirst[i];
    }

    public IReadOnlyList<SortKey> Keys { get; }
    public int Row { get; private set; }
    /// <summary>Until all the entries are there it does not respond, and shows none as chosen.</summary>
    public bool Ready => _steps > Keys.Count - 1 + Fades;
    /// <summary>The entry is green: the step after choosing it.</summary>
    public bool Green => _lit > 0;

    /// <param name="last">The last choice of every list of the game: the criterion, plus 0x80 if it was descending.</param>
    /// <param name="slot">Which list it is; all the shops are 12 (0x0022FBD0).</param>
    public SortMenu(IReadOnlyList<SortKey> keys, IDictionary<int, int> last, int slot)
    {
        (Keys, _last, _slot) = (keys, last, slot);
        int was = last.TryGetValue(slot, out int known) ? known : 0;
        for (int i = 0; i < keys.Count; i++) if ((int)keys[i] == (was & ~Falling)) Row = i;
        // The very first time there is no bit, so it starts descending: the new ones on top (0x0029E53C).
        _rising = (was & Falling) != 0;
    }

    public float Alpha(int row) => Math.Clamp((_steps - row) / (float)Fades, 0, 1);

    public void Step() { _steps++; if (_lit > 0) _lit--; }

    /// <summary>Up and down wrap around.</summary>
    public bool Move(int by) => To(Rolling.Turn(Row, by, Keys.Count));
    /// <summary>Right and left go to the bottom and to the top: the entries always fit on one page.</summary>
    public bool Leap(int by) => To(by > 0 ? Keys.Count - 1 : 0);

    private bool To(int row)
    {
        if (!Ready || row == Row) return false;
        (Row, _rising) = (row, true);
        return true;
    }

    /// <returns>How to sort, or null if the window is still opening.</returns>
    public (SortKey By, bool Rising)? Press()
    {
        if (!Ready) return null;
        var asked = (Keys[Row], _rising);
        _last[_slot] = (int)Keys[Row] | (_rising ? 0 : Falling);
        (_rising, _lit) = (!_rising, 2);
        return asked;
    }
}
