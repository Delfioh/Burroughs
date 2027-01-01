using System;

namespace Burroughs.Events;

/// <summary>
/// La targhetta in alto a destra: quanti soldi si hanno (0x0029E8E8, disegno 0x00124C48), o quanti di un oggetto (0x002ED404, disegno 0x0010AAD4). Entra da destra come la finestra delle
/// risposte (0x002B9220) ed esce a sinistra di 80 a passo (moti 6 e 7 della tabella a 0x00403D8C). Quando la cifra cambia, i soldi corrono in dieci passi e gli oggetti saltano (0x001144A0).
/// </summary>
public sealed class SideTag
{
    /// <summary>I soldi che si muovono (0x001143A8); un oggetto dato o preso (0x002DBA24).</summary>
    public const int Coins = 0x170, Goods = 0x174;
    private const int Outside = 320, Leaves = 4, Away = 80, Runs = 10, Rests = 20, Most = 999999999, Bag = 99;
    private int _steps, _left = -1, _run = -1, _by, _from;

    /// <param name="item">Di che cosa si dice quanti se ne hanno; niente per i soldi.</param>
    /// <param name="total">La seconda riga, sotto i soldi: quanti ne arrivano o se ne vanno (0x0029E8C0).</param>
    public SideTag(int? item, int amount, int? total = null) => (Item, Amount, Total) = (item, amount, total);

    public int? Item { get; }
    public int Amount { get; private set; }
    public int? Total { get; private set; }
    /// <summary>Quanto manca al suo posto, in pixel dello schermo basso, largo 320.</summary>
    public int Slide => _left >= 0 ? -Away * Math.Min(_left, Leaves) : StageChoice.Comes[Math.Min(_steps, StageChoice.Opens)];
    public bool Gone => _left > Leaves;
    /// <summary>La cifra si sta muovendo: lo script aspetta (0x0030B96C, 0x002ED3E0).</summary>
    public bool Busy => _run >= 0;

    public void Run(int by) => (_run, _by, _from) = (0, by, Amount);
    public void Leave() { if (_left < 0) _left = 0; }

    /// <returns>Il suono di questo passo, o zero.</returns>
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
