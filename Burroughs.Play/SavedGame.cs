using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Burroughs.Battle;
using Burroughs.Events;

namespace Burroughs.Play;

/// <summary>Where you were: a town screen, or a point of a map with the camera.</summary>
public sealed record SavedPlace(int? Town, int Map = 0, int Part = 0, float[]? At = null, float Facing = 0, float Eye = 0, int? Floor = null);

/// <summary>The random Domain you are in: which entrance, the layout (<see cref="Burroughs.Formats.Maze.Plan"/>), the row of the chest, what it is called and where you go back on leaving.</summary>
public sealed record SavedDen(int Row, int[] Plan, int Lot, int Name, SavedPlace Mouth);

/// <summary>A written game: the format is ours, not the original game's. A list of pairs stands for number and value.</summary>
public sealed record SavedGame(string Hero, int[] Flags, FighterRecord[] Squad, int Macca, int[][] Bag, int AppPoints, int Ambush, int[] Beside, int[][] Fondness, int[] Registered,
    QuestRecord? Quests, int Leaning, int Debt, int Defeats, int Seconds, int Difficulty, SavedPlace? Place, int[]? Hoarded = null, int[]? Posts = null, int[]? Beaten = null, int[]? Apps = null, FighterRecord[]? Ledger = null, int[]? Seen = null, int[]? Sales = null, int[]? Sorts = null, int[]? Terminals = null, int[]? Charted = null, string? TerminalName = null, int[]? Spotted = null, int Zoom = 0, int[]? Deeds = null, int[]? Told = null, int[]? Sprung = null, int[]? Resting = null, bool Cleared = false, int Cycle = 0, int[]? Combed = null, int[]? Named = null, int Version = SavedGame.Current, int[]? Patrols = null, int[]? Dens = null, int[]? Surveyed = null, SavedDen? Den = null, int? Warned = null, int[]? Broken = null, int[]? Volumes = null, int[]? Noticed = null, int Chat = 0, int[]? Skilled = null, int[]? Heard = null)
{
    /// <summary>Today's format. It grows when an older file is no longer enough to resume.</summary>
    public const int Current = 1;

    /// <summary>
    /// First it writes alongside, all the way to disk, and then swaps: neither by closing the game halfway nor by a power cut is the previous one lost.
    /// </summary>
    /// <exception cref="IOException">The disk refuses.</exception>
    public void Write(string file)
    {
        if (Path.GetDirectoryName(file) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
        using (var to = File.Create(file + ".nuovo"))
        {
            JsonSerializer.Serialize(to, this, SavedJson.Default.SavedGame);
            to.Flush(true);
        }
        File.Move(file + ".nuovo", file, true);
    }

    /// <exception cref="JsonException">The file is not a save, something is missing from it, or it is of another version.</exception>
    public static SavedGame Read(string file)
    {
        var game = JsonSerializer.Deserialize(File.ReadAllText(file), SavedJson.Default.SavedGame) ?? throw new JsonException("It is empty.");
        if (game.Version != Current) throw new JsonException($"It is version {game.Version}, version {Current} is needed here.");
        // To the reader a missing field is null, even where the type says otherwise.
        object?[] needed = { game.Hero, game.Flags, game.Squad, game.Bag, game.Beside, game.Fondness, game.Registered };
        return needed.Contains(null) ? throw new JsonException("It is incomplete.") : game;
    }
}

/// <summary>The save reader written at compile time: without reflection, which where the code is all precompiled (NativeAOT) does not exist.</summary>
[JsonSerializable(typeof(SavedGame))]
internal sealed partial class SavedJson : JsonSerializerContext { }
