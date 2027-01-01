using System;

namespace Burroughs.Battle;

/// <summary>
/// The escape scene, step by step (0x003CA6DC and 0x003CBF10): the camera pulls back, the enemies turn black and, if it succeeds, vanish
/// (0x003CFEB0); if it fails the camera snaps back and they regain their color (0x003D044C). Seen in the original, both successful and not.
/// </summary>
public static class Getaway
{
    /// <summary>The sentences of common.mbm: the first always, the second if it fails.</summary>
    public const int Escaping = 1, Caught = 2;
    /// <summary>Between the command and step zero: measured, the icons go away in that time.</summary>
    public const int Leads = 5;
    /// <summary>When the streaks of the snap start (cam_zoom02), and when the sentence for a failed escape appears.</summary>
    public const int Streaks = 32, Tells = 37;
    /// <summary>Where escape is impossible: from the command to the notice, and from the command to the menu open again. Measured in the original.</summary>
    public const int Refuses = 12, Reopens = 56;
    private const int Backs = 15, Snaps = 35, Homes = 41;

    /// <summary>How long it lasts: 66 steps if it succeeds, 44 if not.</summary>
    public static int Lasts(bool away) => away ? 66 : 44;

    /// <summary>How much further back the camera is, and how many degrees wider it sees.</summary>
    public static (float Back, float Wider) Camera(float step, bool away)
    {
        static float Eased(float step, float of) => MathF.Sin(MathF.PI / 2 * Math.Clamp(step / of, 0, 1));
        float so = Eased((away ? step : Math.Min(step, Snaps)) - Backs, 50);
        if (away || step < Snaps) return (6 * so, 8 * so);
        // it restarts from zero and overshoots: by how much it had pulled back, plus half a unit (0x003D0510)
        float back = -(6 * so + 0.5f) * Eased(step - Snaps, 6);
        return (back * (1 - Math.Clamp((step - Homes) / 2, 0, 1)), 8 * so * (1 - Eased(step - Snaps, 6)));
    }

    /// <summary>How lit the enemies are: 0 is black.</summary>
    public static float Light(float step, bool away) => away || step < 30 ? 1 - Math.Clamp((step - 20) / 10, 0, 1) : Math.Clamp((step - 30) / 5, 0, 1);

    /// <summary>How visible they are: once fully black, they disappear in two steps (0x0023C4C4).</summary>
    public static float There(float step, bool away) => away ? 1 - Math.Clamp((step - 30) / 2, 0, 1) : 1;
}
