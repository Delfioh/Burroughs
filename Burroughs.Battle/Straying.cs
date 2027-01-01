using System.Collections.Generic;

namespace Burroughs.Battle;

/// <summary>
/// I demoni che il vento ha portato via. All'inizio di ogni battaglia si conta quante ne hanno saltate (0x003BF140), poi si tira se uno ha ritrovato la
/// strada (0x003BF1B8): se sì, al posto dei nemici si presenta lui, e non si combatte. La scena è `stray_Main` di talk.bf.
/// </summary>
public static class Straying
{
    /// <summary>Con che probabilità torna chi è mancato tante battaglie.</summary>
    public static int ChanceAfter(int missed) => missed switch { <= 1 => 25, 2 => 75, 3 => 90, _ => 99 };

    /// <param name="stock">I demoni, nell'ordine in cui li si tiene.</param>
    /// <param name="meeting">Un incontro come gli altri: nelle battaglie della storia nessuno torna.</param>
    /// <returns>Chi torna, o niente: al massimo uno per volta.</returns>
    public static Fighter? Next(IEnumerable<Fighter> stock, bool meeting, GameRandom random)
    {
        Fighter? back = null;
        foreach (var f in stock)
        {
            f.Missed = f.Astray ? f.Missed + 1 : 0;
            // Il gioco tira per ognuno, anche quando uno è già tornato. Un bit di +0x44A8 li farebbe tornare sempre: chi lo accenda non è stato cercato.
            if (meeting && f.Astray && random.UpTo(99) < ChanceAfter(f.Missed)) back ??= f;
        }
        return back;
    }

    /// <summary>Di nuovo con noi, com'era.</summary>
    public static void Return(Fighter f) => (f.Ailments, f.Missed) = (f.Ailments & ~(1 << (int)Ailment.Lost), 0);
}
