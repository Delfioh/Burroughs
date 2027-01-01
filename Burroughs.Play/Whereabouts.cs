using System;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Play;

/// <summary>
/// Le bandiere che non alza nessuno script, ma il gioco da sé: in quale Tokyo si è, dove si è stati, chi si accompagna, e i Fiend. Porte, persone, incarichi e script le guardano
/// come tutte le altre.
/// </summary>
public sealed partial class Playthrough
{
    /// <summary>Si è nella Tokyo della Legge, in quella del Caos, nella foresta della mappa 21, o nella mappa 22 (0x0021BB08).</summary>
    public const int Lawful = 0x223, Chaotic = 0x224, Wooded = 0x295, Purged = 0x465;

    /// <summary>Si arriva in un luogo, o in una parte della mappa del mondo (0x0021BB08): si sa in che mondo si è, e che lì ci si è stati.</summary>
    /// <param name="maze">Il numero del Dominio, 0 se non lo è: alcuni stanno nell'uno o nell'altro mondo.</param>
    /// <param name="places">map/all/MapSystemTable.tbb: la bandiera di ogni luogo.</param>
    public void Reach(int map, int maze, TbcrFile? places)
    {
        if (places != null && PlaceNames.Seen(places, map) is > 0 and var seen) Flags.Add(seen);
        if (maze is >= 6 and <= 10) { (this[Lawful], this[Chaotic]) = (maze < 8, maze >= 8); return; } // le altre due restano com'erano
        (this[Lawful], this[Chaotic]) = (map is >= 25 and <= 30 or 102, map is >= 31 and <= 35 or 103);
        (this[Wooded], this[Purged]) = (map == 21, map == 22);
    }

    private bool this[int flag] { set { if (value) Flags.Add(flag); else Flags.Remove(flag); } }

    /// <summary>I due che, accompagnandoci, cambiano ciò che si trova in giro: il demone e la sua bandiera (0x002562E4, 0x00290374).</summary>
    private static readonly (int Demon, int Flag)[] Guests = { (675, 0x262), (677, 0x263) };

    /// <summary>
    /// I sette Fiend: dove stanno, e la bandiera che li fa trovare; quella dopo li tiene lontani per sempre, e nessuno script la alza (0x0026FD14). L'ultimo vuole anche che
    /// la storia sia arrivata a una certa bandiera.
    /// </summary>
    public static readonly (int Map, int Part, int Flag, int After)[] Fiends =
        { (14, 1, 0x570, 0), (3, 8, 0x572, 0), (5, 6, 0x574, 0), (7, 1, 0x576, 0), (8, 1, 0x578, 0), (12, 1, 0x57A, 0), (13, 1, 0x57C, 0x648) };

    /// <summary>
    /// Aprendo una partita ogni Fiend si tira a sorte da sé, uno su 256. Fa eccezione quello del posto in cui si era salvato, che resta com'era: se no basterebbe salvare davanti
    /// e riaprire finché non c'è.
    /// </summary>
    /// <param name="upTo">Un numero a caso da 0 a quello dato, compreso.</param>
    public void Haunt(Func<int, int>? upTo = null)
    {
        upTo ??= _dice.UpTo;
        foreach (var (map, part, flag, after) in Fiends)
        {
            int roll = upTo(255);
            if (Place is { } here && (here.Map, here.Part) == (map, part)) continue;
            this[flag] = roll == 0 && !Flags.Contains(flag + 1) && (after == 0 || Flags.Contains(after));
        }
    }
}
