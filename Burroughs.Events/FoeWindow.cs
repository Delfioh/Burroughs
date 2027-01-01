using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Events;

/// <summary>
/// La finestra "Analyze" della battaglia: dove sta la figurina di ogni nemico (0x00198FCC). I posti sono ritagli di tex/battlelow: cinque per riga se sono dispari, quattro se sono pari.
/// </summary>
public static class FoeWindow
{
    private const int Odd = 0, Even = 1;
    // Una riga sola sta in mezzo; se sono due, quella di dietro sta sopra.
    private static readonly int[] Middle = { 417, 422 }, Behind = { 330, 357 }, Ahead = { 315, 345 };
    public const int StripMiddle = 416, StripBehind = 415, StripAhead = 414;

    /// <param name="Who">Quale nemico, nell'ordine dato.</param>
    /// <param name="Spot">Il ritaglio che gli fa da posto.</param>
    /// <param name="Strip">Dove va la striscia, se è una schiera; le sue cinque facce partono da <paramref name="Faces"/>.</param>
    public readonly record struct Place(int Who, int Spot, int Strip, int Faces);

    /// <param name="foes">Dove stanno in campo: destra e sinistra, e quanto sono vicini.</param>
    public static Place[] Places(IReadOnlyList<(float X, float Z)> foes)
    {
        // Prima i più lontani, poi da sinistra (0x001D1C34): si confrontano i numeri interi.
        var line = Enumerable.Range(0, foes.Count).OrderBy(i => (int)foes[i].Z).ThenBy(i => (int)foes[i].X).ToArray();
        // La seconda riga comincia col primo che è più vicino di chi lo precede, e prende anche tutti gli altri.
        int far = Enumerable.Range(1, Math.Max(0, line.Length - 1)).FirstOrDefault(i => foes[line[i - 1]].Z < foes[line[i]].Z, line.Length);
        bool one = far == line.Length;
        return line.Select((who, i) =>
        {
            var (row, many, at, strip) = one ? (Middle, line.Length, i, StripMiddle) : i < far ? (Behind, far, i, StripBehind) : (Ahead, line.Length - far, i - far, StripAhead);
            return new Place(who, many % 2 == 1 ? row[Odd] + at + (5 - many) / 2 : row[Even] + at + (4 - many) / 2, strip, row[Odd]);
        }).ToArray();
    }

    /// <summary>Le cinque facce di una schiera: i suoi disegni a turno, nell'ordine del file. Misurato in Pocky su una schiera di due (153, 135, 153, 135, 153): chi le scrive non l'ho trovato.</summary>
    public static int[] Faces(IEnumerable<int> arts) => arts.Distinct().ToArray() is { Length: > 0 } some ? Enumerable.Range(0, 5).Select(i => some[i % some.Length]).ToArray() : Array.Empty<int>();
}
