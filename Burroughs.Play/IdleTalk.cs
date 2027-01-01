using System;

namespace Burroughs.Play;

/// <summary>
/// What Burroughs says to someone standing still (0x001E2AF0; the counts are kept by 0x001FA840 on the field and 0x002FB94C on the world map). The lines are nine, in order: someone with no demons skips
/// the one about demons, three depend on how long it has been since the last save, the last one on how Flynn is doing.
/// </summary>
public sealed class IdleTalk
{
    public const int Lines = 9;
    /// <summary>The flag from which Burroughs speaks.</summary>
    public const int Awake = 22;
    /// <summary>
    /// The steps standing still before it speaks, and the rest before it starts counting them again: the rest runs down while walking too, and as long as it lasts standing still does not count. It starts already loaded (0x001A1360).
    /// </summary>
    public const int Patience = 900, Rests = 3600;
    private const int Demons = 1, HalfHour = 5, Hour = 6, TwoHours = 7, Hurt = 8, Minutes = 60;

    private int _still, _rest = Rests;
    /// <summary>The next one in the line.</summary>
    public int Next { get; set; }

    /// <summary>A step gone by walking or standing, with nothing happening.</summary>
    /// <returns>Whether it would speak now.</returns>
    public bool Step(bool moved)
    {
        if (_rest > 0) _rest--;
        if (moved) { _still = 0; return false; }
        if (_rest > 0 || ++_still <= Patience) return false;
        (_still, _rest) = (0, Rests);
        return true;
    }

    /// <summary>An event, the menu, a door: the counting starts over.</summary>
    public void Stir() => _still = 0;

    /// <param name="saved">The seconds since the last save, or nothing if never saved.</param>
    public int Say(bool alone, int? saved, bool hurt)
    {
        int line = Next;
        if (line == Demons && alone) line++;
        if (line == HalfHour && !(saved is >= 30 * Minutes and <= 60 * Minutes)) line++;
        if (line == Hour && !(saved is >= 60 * Minutes and <= 120 * Minutes)) line++;
        if (line == TwoHours && !(saved >= 120 * Minutes)) line++;
        if (line == Hurt && !hurt) line = 0;
        Next = (line + 1) % Lines;
        return line;
    }
}
