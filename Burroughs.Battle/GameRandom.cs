namespace Burroughs.Battle;

/// <summary>
/// I numeri casuali della battaglia, con il generatore del gioco (0x0023EC3C, 0x00256020): stesso seme, stessi numeri.
/// Così una battaglia si può rigiocare identica, o confrontare con l'originale.
/// </summary>
public sealed class GameRandom
{
    public uint State { get; set; }

    public GameRandom(uint seed) => State = seed;

    private uint Next() => (State = unchecked(State * 0x41C64E6D + 0x3039)) >> 16;

    /// <summary>Da 0 a <paramref name="last"/>, estremi compresi. Prende i bit alti: la usano le scelte dei bersagli.</summary>
    public int UpTo(int last) => (int)((Next() * (uint)(last + 1)) >> 16);

    /// <summary>Tra due numeri, estremi compresi. Prende il resto della divisione: la usano gli script.</summary>
    public int Between(int a, int b)
    {
        if (a > b) (a, b) = (b, a);
        return a + (int)(Next() % (uint)(b - a + 1));
    }
}
