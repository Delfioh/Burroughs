using System;
using System.Linq;

namespace Burroughs.Battle;

/// <summary>
/// La carta di uno nella schermata dei risultati (0x0018BFEC, stato 5): quanto ha preso, quanto gli manca, il lampo quando sale. In passi da un trentesimo. L'esperienza è in
/// quattromilanovantaseiesimi, come nell'originale: a ogni passo un sessantesimo del guadagno, il resto al sessantunesimo. A ogni livello l'avanzo torna da contare, dopo il lampo.
/// </summary>
public sealed class ResultCard
{
    /// <summary>Da quale passo si conta; in quanti passi; quanto dura il lampo di un livello.</summary>
    public const int CountFrom = 50, CountLasts = 60, FlashLasts = 31;
    private const int Unit = 12, Grows = 4, GainFrom = 16, GainTo = 40, GainFades = 8, Lights = 8, SweepRises = 5, SweepFalls = 25, WordsFrom = 20;

    private readonly Func<int, long> _next;
    private readonly long _each;
    private long _left, _into;

    /// <param name="level">Il livello di prima.</param>
    /// <param name="had">L'esperienza che aveva già verso il prossimo.</param>
    /// <param name="next">Quanto costa passare da un livello al successivo; zero in cima.</param>
    public ResultCard(int level, long had, int gain, Func<int, long> next) => (Level, _into, Gain, _left, _each, _next) = (level, had << Unit, gain, (long)gain << Unit, ((long)gain << Unit) / CountLasts, next);

    public int Gain { get; }
    public int Level { get; private set; }
    /// <summary>Quanto manca al prossimo livello.</summary>
    public long Left => Flashing ? 0 : Math.Max(0, Cost - (_into >> Unit));
    /// <summary>Quanto è piena la barra.</summary>
    public float Filled => Flashing || Cost == 0 ? 1 : Math.Clamp((_into >> Unit) / (float)Cost, 0, 1);
    /// <summary>Passi dall'ultimo livello preso, fino alla fine del lampo; −1 se non ne ha presi.</summary>
    public int Flash { get; private set; } = -1;
    public bool Flashing => Flash >= 0 && Flash < FlashLasts;
    public bool Rose => Flash >= 0;
    public bool Done => _left == 0 && !Flashing;
    public int Passed { get; private set; }

    private long Cost => _next(Level);

    /// <returns>Se in questo passo è salito.</returns>
    public bool Step()
    {
        Passed++;
        if (Flashing) { if (++Flash == FlashLasts) _into = 0; return false; }
        if (Passed < CountFrom || _left == 0) return false;
        long by = Math.Min(_left, _each);
        (_left, _into) = (_left - by, _into + by);
        return Climb();
    }

    /// <summary>Il tasto: si va subito in fondo.</summary>
    /// <returns>Se è salito.</returns>
    public bool Hurry()
    {
        if (Flashing) (Flash, _into) = (FlashLasts, 0);
        bool rose = false;
        while (_left > 0)
        {
            (_left, _into) = (0, _into + _left);
            if (!Climb()) break;
            (Flash, _into, rose) = (FlashLasts, 0, true);
        }
        return rose;
    }

    private bool Climb()
    {
        long cost = Cost << Unit;
        if (cost <= 0 || _into < cost) return false;
        (_left, _into, Flash) = (_left + _into - cost, cost, 0);
        Level++;
        return true;
    }

    /// <summary>La cifra del guadagno: quanto è grande e quanto si vede. Cresce a una volta e mezza, torna giusta, e svanisce prima del conto.</summary>
    public (float Scale, float Alpha) GainAt()
    {
        int t = Passed - GainFrom;
        if (t <= 0 || Gain <= 0) return (1, 0);
        float scale = t <= Grows ? 1.5f * t / Grows : Math.Max(1, 1.5f - 0.5f * Math.Max(0, t - Grows - 1) / Grows);
        return (scale, Math.Clamp(Passed > GainTo ? 1 - (Passed - GainTo) / (float)GainFades : t / (float)Grows, 0, 1));
    }

    /// <summary>L'alone della barra piena, e la scritta LEVEL UP: si accendono in otto passi.</summary>
    public float Light => Flash < 0 ? 0 : Math.Min(1, Flash / (float)Lights);
    /// <summary>Quanto la scritta è più in basso, mentre arriva.</summary>
    /// <param name="from">Da dove parte: venti pixel sulla carta di chi è in campo, dodici su quella di chi è in riserva.</param>
    public int WordsDrop(int from = WordsFrom) => Flash is > 0 and < Lights ? Math.Max(0, from - 2 * Flash) : 0;

    /// <summary>La fascia verde che si apre sulla carta: quanto è alta, da zero a due volte il suo pezzo, e quanto si vede.</summary>
    public (float Height, float Alpha) Sweep => Flash switch
    {
        <= 0 or >= FlashLasts => (0, 0),
        <= SweepRises => (Flash / (float)SweepRises, Flash / (float)SweepRises),
        _ => (1 + (Flash - SweepRises - 1) / (float)SweepFalls, 1 - (Flash - SweepRises - 1) / (float)SweepFalls),
    };
}

/// <summary>I punti da distribuire a un livello preso. Si può tornare indietro finché non si conferma.</summary>
public sealed class Allotment
{
    private readonly int[] _stats;

    public Allotment(int[] stats, int points) => (_stats, Points, Added) = (stats, points, new int[stats.Length]);

    public int Points { get; }
    public int[] Added { get; }
    public int Row { get; private set; }
    public int Left => Points - Added.Sum();
    public int Before(int row) => _stats[row];
    public int Now(int row) => _stats[row] + Added[row];

    /// <summary>La lista gira in tondo.</summary>
    public void Move(int by) => Row = (Row + by % _stats.Length + _stats.Length) % _stats.Length;

    /// <summary>Destra mette un punto, sinistra lo riprende: solo quelli di adesso.</summary>
    public bool Add(int by)
    {
        if (by > 0 ? Left == 0 || Now(Row) >= 999 : Added[Row] == 0) return false;
        Added[Row] += Math.Sign(by);
        return true;
    }

    public void Reset() => Array.Clear(Added);

    /// <summary>A tutte la stessa parte, ricominciando da capo.</summary>
    public void Even()
    {
        for (int i = 0; i < Added.Length; i++) Added[i] = Math.Clamp(Points / Added.Length, 0, 999 - _stats[i]);
    }
}
