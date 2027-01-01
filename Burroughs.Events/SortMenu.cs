using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>I criteri: righe di camp/SortMenuTable.tbb, la stessa per tutto il gioco. Qui solo quelli che usiamo.</summary>
public enum SortKey { Race = 1, Level = 2, Name = 3, Hp = 4, Mp = 5, Attack = 6, Price = 7, Summons = 8, Demon = 9, Enemy = 10, Skill = 11, Type = 12, Cost = 13, Effect = 15, Owned = 16, Range = 17, Hits = 18, Added = 19, Points = 21, Obtained = 22, Difficulty = 24, Incomplete = 25, Repeatable = 26, New = 28, Kind = 31, Owner = 32, Sort = 33, Time = 34,
    Strength = 36, Dexterity = 37, Magic = 38, Agility = 39, Luck = 40, Unregistered = 49, Resists = 50, Trinket = 51 }

/// <summary>
/// La finestra "Sort" (0x0029E644, 0x001A1E90). A ordina e la finestra resta: un'altra A sulla stessa voce inverte il verso, spostarsi lo rimette crescente.
/// Riaprendola ci si ritrova sull'ultima voce scelta, col verso che toccherebbe adesso.
/// </summary>
public sealed class SortMenu
{
    /// <summary>In quanti passi una voce diventa piena; ognuna comincia un passo dopo quella sopra (misurato in Pocky).</summary>
    public const int Fades = 4;
    private const int Falling = 0x80;
    private readonly IDictionary<int, int> _last;
    private readonly int _slot;
    private int _steps, _lit;
    private bool _rising;

    /// <summary>
    /// Con che ordine parte ogni elenco in una partita nuova (0x002CF308): la riserva dal più forte, le abilità, gli oggetti per tipo, e così via. Lo zero è un elenco che non ne ha.
    /// </summary>
    public static readonly IReadOnlyList<int> AtFirst = new[]
    {
        2, 0xB, 0xB, 0xC, 0x21, 6, 6, 6, 4, 4, 4, 0x33, 1, 0x21, 0x22, 1, 0xB, 1, 1, 1, 0, 1, 1, 0, 1, 0x23, 0x21,
    };

    /// <summary>Rimette gli ordini di partenza.</summary>
    public static void Forget(IDictionary<int, int> last)
    {
        last.Clear();
        for (int i = 0; i < AtFirst.Count; i++) if (AtFirst[i] != 0) last[i] = AtFirst[i];
    }

    public IReadOnlyList<SortKey> Keys { get; }
    public int Row { get; private set; }
    /// <summary>Prima che le voci ci siano tutte non risponde, e non ne mostra una scelta.</summary>
    public bool Ready => _steps > Keys.Count - 1 + Fades;
    /// <summary>La voce è verde: il passo dopo averla scelta.</summary>
    public bool Green => _lit > 0;

    /// <param name="last">L'ultima scelta di ogni elenco del gioco: il criterio, più 0x80 se era decrescente.</param>
    /// <param name="slot">Quale elenco è; tutti i negozi sono il 12 (0x0022FBD0).</param>
    public SortMenu(IReadOnlyList<SortKey> keys, IDictionary<int, int> last, int slot)
    {
        (Keys, _last, _slot) = (keys, last, slot);
        int was = last.TryGetValue(slot, out int known) ? known : 0;
        for (int i = 0; i < keys.Count; i++) if ((int)keys[i] == (was & ~Falling)) Row = i;
        // La prima volta di tutte non c'è bit, quindi si comincia decrescenti: le novità in cima (0x0029E53C).
        _rising = (was & Falling) != 0;
    }

    public float Alpha(int row) => Math.Clamp((_steps - row) / (float)Fades, 0, 1);

    public void Step() { _steps++; if (_lit > 0) _lit--; }

    /// <summary>Su e giù girano.</summary>
    public bool Move(int by) => To(Rolling.Turn(Row, by, Keys.Count));
    /// <summary>Destra e sinistra vanno in fondo e in cima: le voci stanno sempre in una pagina.</summary>
    public bool Leap(int by) => To(by > 0 ? Keys.Count - 1 : 0);

    private bool To(int row)
    {
        if (!Ready || row == Row) return false;
        (Row, _rising) = (row, true);
        return true;
    }

    /// <returns>Come ordinare, o null se la finestra si sta ancora aprendo.</returns>
    public (SortKey By, bool Rising)? Press()
    {
        if (!Ready) return null;
        var asked = (Keys[Row], _rising);
        _last[_slot] = (int)Keys[Row] | (_rising ? 0 : Falling);
        (_rising, _lit) = (!_rising, 2);
        return asked;
    }
}
