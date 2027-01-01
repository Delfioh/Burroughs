using System;
using System.Numerics;

namespace Burroughs.Field;

/// <summary>
/// The purple panel that floats beside a walker who is poisoned (0x0020F564, called by 0x001E83FC as long as Flynn has the poison). It stays at the side, on the side the camera dictates; on the world
/// map it is in front and high up. It goes up and down, has four pictures, six steps each, shakes with the ground and turns red when the poison bites.
/// </summary>
public sealed class Bane
{
    /// <summary>The step of the wave, and how many steps a picture lasts.</summary>
    private const float Swells = 0.2f;
    private const int Lasts = 6, Pictures = 4;
    private float _swell;
    private int _age;

    /// <summary>Which of the four pictures: top left, top right, and then below.</summary>
    public int Picture { get; private set; }
    /// <summary>Where it is, counting from the walker.</summary>
    public Vector3 Offset { get; private set; }
    /// <summary>Half the side.</summary>
    public float Half { get; private set; }

    /// <param name="angle">Which way the camera looks, in degrees.</param>
    /// <param name="near">The camera is at the shortest of the three distances: then it is smaller and closer.</param>
    /// <param name="wide">On the world map.</param>
    /// <param name="shaken">By how much the ground shakes.</param>
    public void Step(float angle, bool near, bool wide, Vector3 shaken)
    {
        _swell += Swells;
        Picture = ++_age / Lasts % Pictures;
        var (turn, away, up, waves, share) = wide ? (0, 100, 400, 25, 1f) : near ? (130, 30, 150, 2, 0.5f) : (90, 50, 100, 5, 1f);
        Half = wide ? 100 : near ? 8 : 13;
        float to = (angle + turn) * MathF.PI / 180;
        Offset = new Vector3(MathF.Sin(to) * away, up + MathF.Sin(_swell) * waves, MathF.Cos(to) * away) + shaken * share;
    }

    /// <summary>The tint: white, red while the ground shakes, and in the last four steps it turns back.</summary>
    /// <param name="left">The steps left until the end of the shake; nothing if it is not shaking.</param>
    public static uint Tint(int? left) => left switch { null => 0xFFFFFFFF, <= 0 => 0xFFF0F0FF, 1 => 0xFFC0C0FF, 2 => 0xFFA0A0FF, 3 => 0xFF7070FF, _ => 0xFF4040FF };
}
