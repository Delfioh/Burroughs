namespace Burroughs.Battle;

/// <summary>
/// The battle's random numbers, with the game's generator (0x0023EC3C, 0x00256020): same seed, same numbers.
/// This way a battle can be replayed identically, or compared with the original.
/// </summary>
public sealed class GameRandom
{
    public uint State { get; set; }

    public GameRandom(uint seed) => State = seed;

    private uint Next() => (State = unchecked(State * 0x41C64E6D + 0x3039)) >> 16;

    /// <summary>From 0 to <paramref name="last"/>, ends included. It takes the high bits: target selection uses it.</summary>
    public int UpTo(int last) => (int)((Next() * (uint)(last + 1)) >> 16);

    /// <summary>Between two numbers, ends included. It takes the remainder of the division: the scripts use it.</summary>
    public int Between(int a, int b)
    {
        if (a > b) (a, b) = (b, a);
        return a + (int)(Next() % (uint)(b - a + 1));
    }
}
