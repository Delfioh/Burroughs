using System.Collections.Generic;

namespace Burroughs.Field;

/// <summary>
/// How a weapon is swung on the map (0x002C8C90). There are four: sword, energy blade, spear and mace, and which one is told by the weapon Flynn carries
/// (MapSystemTable, table 0; 0x0020D9AC). They change the gesture, how far you move forward, when it cuts and what is heard.
/// </summary>
/// <param name="Clip">Flynn's animation.</param>
/// <param name="Lunge">By how much the hit pushes forward, step by step (0x004045AC onward, one table per weapon).</param>
/// <param name="Again">From when pressing again starts the next hit.</param>
/// <param name="Sound">The weapon's swish, at the third step.</param>
/// <param name="Voice">The first of the three voices, and how many steps before the swish.</param>
/// <param name="Shakes">How much the ground shakes at the sixth step; zero if it does not shake.</param>
public sealed record Swing(int Clip, float[] Lunge, int CutFrom, int CutTo, int Again, int Sound, int Voice, int Early, (int Steps, int By) Shakes)
{
    /// <summary>Same for all: from when you can move, and when the gesture is over.</summary>
    public const int Recovers = 17, Lasts = 27;

    public static readonly IReadOnlyList<Swing> All = new Swing[]
    {
        new(4, new float[] { 0, 0, 7, 8, 9, 10, 10, 5, 2 }, 8, 11, 24, 0x1F0, 0x22C, 0, (4, 8)), // measured in the original
        new(22, new float[] { 0, 0, 6, 6, 6, 8, 10, 5, 5 }, 6, 9, 21, 0x1F1, 0x22F, 0, default),
        new(23, new float[] { 0, 0, 8, 13, 14, 13, 12, 11, 10, 9, 8, 7, 5, 2 }, 9, 14, 26, 0x1F2, 0x232, 1, default),
        new(24, new float[] { 0 }, 8, 12, 26, 0x1F3, 0x235, 1, (6, 20)),
    };
}
