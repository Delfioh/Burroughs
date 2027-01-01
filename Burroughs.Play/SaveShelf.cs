using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Burroughs.Play;

/// <summary>A save that can be reopened.</summary>
/// <param name="Name">The file name, without the rest: <see cref="SaveShelf.Auto"/>, <see cref="SaveShelf.Kept"/> or one of <see cref="SaveShelf.Slots"/>.</param>
public sealed record Shelved(string Name, SavedGame Game, DateTime Written);

/// <summary>
/// The saves in a folder: the automatic one, the quick-save one and the two slots of the game. None hides the others: you choose from the title screen.
/// </summary>
public sealed class SaveShelf
{
    public const string Auto = "automatico", Kept = "salvataggio";

    /// <summary>The slots you choose among in the menu: two, as in the original (0x00214964).</summary>
    public static readonly string[] Slots = { "posto1", "posto2" };

    private readonly string _folder;
    private readonly Action<string> _warn;

    private readonly Action<SavedGame>? _trial;

    /// <param name="warn">Whom to tell that a file cannot be read.</param>
    /// <param name="trial">Tries to really open it, and if it cannot throws an exception: a damaged file is found here, not when the screen is already black.</param>
    public SaveShelf(string folder, Action<string>? warn = null, Action<SavedGame>? trial = null) => (_folder, _warn, _trial) = (folder, warn ?? (_ => { }), trial);

    private string PathOf(string name) => Path.Combine(_folder, name + ".json");

    /// <summary>
    /// The automatic one, with the party in tatters, is not made if there is one already: whoever had reduced it like that would be left with nothing but losing again.
    /// </summary>
    /// <returns>Whether it was written.</returns>
    public bool Store(string name, SavedGame game, bool fit)
    {
        if (name == Auto && !fit && File.Exists(PathOf(Auto))) return false;
        try { game.Write(PathOf(name)); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _warn($"Cannot save: {e.Message}"); return false; }
    }

    /// <summary>Those that can be read, from the most recent. For the others it says why not.</summary>
    public IReadOnlyList<Shelved> All() => new[] { Auto, Kept }.Concat(Slots).Select(Find).OfType<Shelved>().OrderByDescending(s => s.Written).ToArray();

    /// <summary>Just one; nothing if it is not there or cannot be read.</summary>
    public Shelved? Find(string name)
    {
        if (!File.Exists(PathOf(name))) return null;
        try
        {
            var game = SavedGame.Read(PathOf(name));
            if (game.Place == null && !game.Cleared) throw new JsonException("It does not say where you were.");
            try { _trial?.Invoke(game); } catch (Exception e) { throw new JsonException($"It is damaged: {e.Message}", e); }
            return new(name, game, File.GetLastWriteTimeUtc(PathOf(name)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { _warn($"The save {name} cannot be read: {e.Message}"); return null; }
    }

    /// <summary>Whether there is already a file in that slot, even if it cannot be read: writing over it loses it.</summary>
    public bool Taken(string name) => File.Exists(PathOf(name));
}
