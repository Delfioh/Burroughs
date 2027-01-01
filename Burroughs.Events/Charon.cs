using System;

namespace Burroughs.Events;

/// <summary>
/// Whoever loses a battle ends up on the river, facing Charon (battle/gameover). Paying him takes you back to before the battle, and the fee
/// stays as a debt: he collects it as soon as you return. The second time there is level_event instead, which sends you back without asking anything.
/// </summary>
public static class Charon
{
    /// <summary>The flags: already met him, the two jailers have already spoken, talked to him about other coins.</summary>
    public const int Met = 1057, Warned = 1367, Coins = 1320;
    /// <summary>After one hour of play he has something more to say (234).</summary>
    public const int LongPlay = 3600;
    /// <summary>Charon himself, among the demons.</summary>
    public const int Ferryman = 1080;

    /// <summary>
    /// When he shows up to collect (Result.bf), right after returning from the defeat, on the map: if the money is not enough he leaves the debt (0x001B67B8,
    /// 0x001B81BC; seen in the original).
    /// </summary>
    /// <returns>The procedure, or nothing.</returns>
    public static string? Collects(int debt, bool coins) => debt != 0 || coins ? "ProcCharonRequestFirst" : null;

    /// <summary>
    /// Then he comes back at the end of the first results screen that finds enough Macca, after everyone's levels (0x0018F0CC, state 20 of 0x00296A18): this holds after
    /// a battle, a quest and a fusion.
    /// </summary>
    public static string? Settles(int debt, int macca) => debt != 0 && macca >= debt ? "ProcCharonRequestSecond" : null;

    /// <summary>
    /// How much he asks (0x003BF674): level^2.5 + 80 × level, up to double after two hours of play, times the difficulty factor (ninth column of
    /// 0x00439AE8: 1, 0.5 and 3).
    /// </summary>
    public static int Price(int level, int seconds, float factor = 1)
    {
        float minutes = Math.Min(seconds / 60, 120), worth = MathF.Pow(level, 2.5f) + level * 80f;
        return Math.Max(1, (int)(factor * (int)(worth + worth * minutes * (1 / 120f))));
    }
}
