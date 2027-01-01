using System;

namespace Burroughs.Events;

/// <summary>The movies by number, as command 044 calls them (table at 0x0044D060). In the game they are moflex/name(3d).moflex.</summary>
public static class Movies
{
    private static readonly string[] Names =
    {
        "cut_anim001", "cut_anim002", "cut_anim003", "cut_anim003b", "cut_anim003c", "cut_anim004", "cut_anim005", "cut_anim006", "cut_anim007",
        "cut_anim008", "cut_anim009A", "cut_anim009B", "cut_anim010A", "cut_anim010B", "cut_anim011", "cut_anim012", "cut_anim013", "cut_anim014",
        "cut_anim015", "cut_anim016", "neutral_end", "law_end", "chaos_end", "gameover", "cut_anim017", "cut_anim018",
    };
    public static int Count => Names.Length;
    public static string Name(int number) => number >= 0 && number < Names.Length ? Names[number] : throw new ArgumentOutOfRangeException(nameof(number));
}
