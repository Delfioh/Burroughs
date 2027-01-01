using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>
/// Reinforcements (0x003BF2CC): once any group on the map is beaten, another one from the same area may arrive, in the same battle. No more than three
/// times. The rewards add up and are shown at the end, and from the second wave on items drop more often: see <see cref="Spoils.Of"/>.
/// </summary>
public static class Reinforcements
{
    public const int Most = 3;

    /// <param name="relief">The probability written in the group just beaten: 5 almost always, 0 in the others.</param>
    /// <param name="sides">How many times the hand has passed in this wave, from us to them and back (manager +0x44B5): three points each.</param>
    /// <param name="waves">How many waves have already arrived (manager +0x44B7).</param>
    public static bool Come(int relief, int sides, int waves, GameRandom dice) => waves < Most && relief > 0 && dice.UpTo(99) < relief + 3 * sides;

    /// <summary>
    /// Who arrives (0x00253634): drawn with the area's weights. Groups with a horde do not count in the sum but stay in the list that is walked,
    /// so those at the bottom come out less often: that is how it is in the game.
    /// </summary>
    /// <returns>The group number; 0 if there is none.</returns>
    public static int Draw(EncounterArea area, System.Func<int, bool> swarms, GameRandom dice)
    {
        int all = 0;
        foreach (var (group, weight) in area.Groups) if (!swarms(group)) all += weight;
        int left = all > 0 ? dice.UpTo(all - 1) : 0;
        foreach (var (group, weight) in area.Groups) if ((left -= weight) < 0) return group;
        return 0;
    }
}
