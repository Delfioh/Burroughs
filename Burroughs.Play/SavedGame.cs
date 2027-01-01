using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Burroughs.Battle;
using Burroughs.Events;

namespace Burroughs.Play;

/// <summary>Dove si era: una schermata della città, o un punto di una mappa con la telecamera.</summary>
public sealed record SavedPlace(int? Town, int Map = 0, int Part = 0, float[]? At = null, float Facing = 0, float Eye = 0, int? Floor = null);

/// <summary>Il Dominio a caso in cui si è: quale ingresso, la pianta (<see cref="Burroughs.Formats.Maze.Plan"/>), la riga del forziere, come si chiama e dove si torna uscendo.</summary>
public sealed record SavedDen(int Row, int[] Plan, int Lot, int Name, SavedPlace Mouth);

/// <summary>Una partita scritta: il formato è nostro, non quello del gioco. Una lista di coppie sta per numero e valore.</summary>
public sealed record SavedGame(string Hero, int[] Flags, FighterRecord[] Squad, int Macca, int[][] Bag, int AppPoints, int Ambush, int[] Beside, int[][] Fondness, int[] Registered,
    QuestRecord? Quests, int Leaning, int Debt, int Defeats, int Seconds, int Difficulty, SavedPlace? Place, int[]? Hoarded = null, int[]? Posts = null, int[]? Beaten = null, int[]? Apps = null, FighterRecord[]? Ledger = null, int[]? Seen = null, int[]? Sales = null, int[]? Sorts = null, int[]? Terminals = null, int[]? Charted = null, string? TerminalName = null, int[]? Spotted = null, int Zoom = 0, int[]? Deeds = null, int[]? Told = null, int[]? Sprung = null, int[]? Resting = null, bool Cleared = false, int Cycle = 0, int[]? Combed = null, int[]? Named = null, int Version = SavedGame.Current, int[]? Patrols = null, int[]? Dens = null, int[]? Surveyed = null, SavedDen? Den = null, int? Warned = null, int[]? Broken = null, int[]? Volumes = null, int[]? Noticed = null, int Chat = 0, int[]? Skilled = null, int[]? Heard = null)
{
    /// <summary>Il formato di oggi. Cresce quando un file di prima non basta più a riprendere.</summary>
    public const int Current = 1;

    /// <summary>
    /// Prima si scrive accanto, fino in fondo sul disco, e poi si scambia: né chiudendo il gioco a metà né se va via la corrente si perde quello di prima.
    /// </summary>
    /// <exception cref="IOException">Il disco non ne vuole sapere.</exception>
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

    /// <exception cref="JsonException">Il file non è un salvataggio, gli manca qualcosa, o è di un'altra versione.</exception>
    public static SavedGame Read(string file)
    {
        var game = JsonSerializer.Deserialize(File.ReadAllText(file), SavedJson.Default.SavedGame) ?? throw new JsonException("È vuoto.");
        if (game.Version != Current) throw new JsonException($"È della versione {game.Version}, qui serve la {Current}.");
        // Per il lettore un campo che manca è nullo, anche dove il tipo dice di no.
        object?[] needed = { game.Hero, game.Flags, game.Squad, game.Bag, game.Beside, game.Fondness, game.Registered };
        return needed.Contains(null) ? throw new JsonException("È incompleto.") : game;
    }
}

/// <summary>Il lettore dei salvataggi scritto alla compilazione: senza riflessione, che dove il codice è tutto precompilato (NativeAOT) non c'è.</summary>
[JsonSerializable(typeof(SavedGame))]
internal sealed partial class SavedJson : JsonSerializerContext { }
