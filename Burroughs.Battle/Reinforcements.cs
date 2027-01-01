using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>
/// I rinforzi (0x003BF2CC): vinto un gruppo qualunque della mappa, può arrivarne un altro della stessa zona, nella stessa battaglia. Non più di tre
/// volte. I premi si sommano e si vedono alla fine, e dalla seconda ondata gli oggetti cadono più spesso: vedi <see cref="Spoils.Of"/>.
/// </summary>
public static class Reinforcements
{
    public const int Most = 3;

    /// <param name="relief">La probabilità scritta nel gruppo appena vinto: 5 quasi sempre, 0 negli altri.</param>
    /// <param name="sides">Quante volte è passata la mano in questa ondata, da noi a loro e viceversa (gestore +0x44B5): tre punti ognuna.</param>
    /// <param name="waves">Quante ondate sono già arrivate (gestore +0x44B7).</param>
    public static bool Come(int relief, int sides, int waves, GameRandom dice) => waves < Most && relief > 0 && dice.UpTo(99) < relief + 3 * sides;

    /// <summary>
    /// Chi arriva (0x00253634): a sorte coi pesi della zona. I gruppi con una schiera non contano nella somma ma restano nell'elenco che si scorre,
    /// quindi quelli in fondo escono meno: è così nel gioco.
    /// </summary>
    /// <returns>Il numero del gruppo; 0 se non c'è nessuno.</returns>
    public static int Draw(EncounterArea area, System.Func<int, bool> swarms, GameRandom dice)
    {
        int all = 0;
        foreach (var (group, weight) in area.Groups) if (!swarms(group)) all += weight;
        int left = all > 0 ? dice.UpTo(all - 1) : 0;
        foreach (var (group, weight) in area.Groups) if ((left -= weight) < 0) return group;
        return 0;
    }
}
