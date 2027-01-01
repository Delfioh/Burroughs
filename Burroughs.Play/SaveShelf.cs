using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Burroughs.Play;

/// <summary>Un salvataggio che si può riaprire.</summary>
/// <param name="Name">Il nome del file, senza il resto: <see cref="SaveShelf.Auto"/>, <see cref="SaveShelf.Kept"/> o uno di <see cref="SaveShelf.Slots"/>.</param>
public sealed record Shelved(string Name, SavedGame Game, DateTime Written);

/// <summary>
/// I salvataggi in una cartella: quello che si fa da sé, quello del tasto rapido e i due posti del gioco. Nessuno nasconde gli altri: si sceglie dal titolo.
/// </summary>
public sealed class SaveShelf
{
    public const string Auto = "automatico", Kept = "salvataggio";

    /// <summary>I posti fra cui si sceglie nel menu: due, come nell'originale (0x00214964).</summary>
    public static readonly string[] Slots = { "posto1", "posto2" };

    private readonly string _folder;
    private readonly Action<string> _warn;

    private readonly Action<SavedGame>? _trial;

    /// <param name="warn">A chi dire che un file non si legge.</param>
    /// <param name="trial">Prova ad aprirlo davvero, e se non può lancia un'eccezione: un file rovinato si scopre qui, non a schermo già nero.</param>
    public SaveShelf(string folder, Action<string>? warn = null, Action<SavedGame>? trial = null) => (_folder, _warn, _trial) = (folder, warn ?? (_ => { }), trial);

    private string PathOf(string name) => Path.Combine(_folder, name + ".json");

    /// <summary>
    /// Quello automatico, con la squadra a pezzi, non si fa se ce n'è già uno: davanti a chi l'ha ridotta così non resterebbe che perdere ancora.
    /// </summary>
    /// <returns>Se è stato scritto.</returns>
    public bool Store(string name, SavedGame game, bool fit)
    {
        if (name == Auto && !fit && File.Exists(PathOf(Auto))) return false;
        try { game.Write(PathOf(name)); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _warn($"Non riesco a salvare: {e.Message}"); return false; }
    }

    /// <summary>Quelli che si leggono, dal più recente. Degli altri si dice perché no.</summary>
    public IReadOnlyList<Shelved> All() => new[] { Auto, Kept }.Concat(Slots).Select(Find).OfType<Shelved>().OrderByDescending(s => s.Written).ToArray();

    /// <summary>Uno solo; niente se non c'è o non si legge.</summary>
    public Shelved? Find(string name)
    {
        if (!File.Exists(PathOf(name))) return null;
        try
        {
            var game = SavedGame.Read(PathOf(name));
            if (game.Place == null && !game.Cleared) throw new JsonException("Non dice dove si era.");
            try { _trial?.Invoke(game); } catch (Exception e) { throw new JsonException($"È rovinato: {e.Message}", e); }
            return new(name, game, File.GetLastWriteTimeUtc(PathOf(name)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { _warn($"Il salvataggio {name} non si legge: {e.Message}"); return null; }
    }

    /// <summary>Se in quel posto c'è già un file, anche se non si legge: scriverci sopra lo perde.</summary>
    public bool Taken(string name) => File.Exists(PathOf(name));
}
