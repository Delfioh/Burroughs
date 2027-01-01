using System;

namespace Burroughs.Events;

/// <summary>
/// Flynn standing next to the character card, in Equip, on the save screens and at the blacksmith's: the stick up and down moves Flynn nearer and farther, right and left turns,
/// Start makes Flynn move (0x0018FECC in the menu, 0x00254890 and 0x00297850 at the blacksmith's). Once the page is closed it goes back to how it was.
/// </summary>
public sealed class Posing
{
    private const float Least = 0.012f, Grows = 0.0005f, Rises = 0.08f;
    /// <summary>From 0.012 until it passes 0.03: adding in floating point, the game takes one step more.</summary>
    public const int Nearest = 37;
    private const int Turns = 5, Round = 360, Facing = 350;
    /// <summary>Standing, running and walking, all three in a cycle (0x00407CA4 and 0x00402930).</summary>
    private static readonly int[] Clips = { 0, 2, 18 };
    private int _near, _clip;

    public float Scale => Least + Grows * _near;
    /// <summary>How much the camera rises when getting closer, so that the face stays in view (0x00295010).</summary>
    public float Lift => Rises * _near;
    public int Turn { get; private set; } = Facing;
    public int Clip => Clips[_clip];

    /// <param name="across">1 to the right, -1 to the left.</param>
    /// <param name="up">1 up, -1 down.</param>
    public void Step(int across, int up)
    {
        _near = Math.Clamp(_near + up, 0, Nearest);
        Turn += Turns * across;
        if (Turn > Round) Turn -= Round; else if (Turn < 0) Turn += Round;
    }

    public void Next() => _clip = (_clip + 1) % Clips.Length;
    public void Rest() => (_near, _clip, Turn) = (0, 0, Facing);
}
