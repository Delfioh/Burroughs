using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// The only door to the converted data. With a mod on, a file that the mod has takes the place of the game's: whoever asks does not know. Everything that reads the
/// data goes through here, and a path outside the data is left as it is.
/// </summary>
public static class GameFiles
{
    private static string? _data, _over;
    private static Dictionary<string, string> _own = new();

    /// <summary>Whether something takes the place of the game's files.</summary>
    public static bool Changed => _own.Count > 0;

    /// <param name="data">The folder of the converted data.</param>
    /// <param name="over">A folder laid out in the same way, with the files to use instead; null for none.</param>
    public static void Lay(string data, string? over)
    {
        (_data, _over) = (Full(data), over == null ? null : Full(over));
        _own = _over == null || !Directory.Exists(_over) ? new()
            : Directory.GetFiles(_over, "*", SearchOption.AllDirectories).ToDictionary(f => Key(Path.GetRelativePath(_over, f)), f => f);
    }

    private static string Full(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    private static string Key(string path) => path.Replace('\\', '/').ToLowerInvariant();

    /// <summary>Where a file of the data really is.</summary>
    public static string At(string path) => Own(path) ?? path;

    /// <summary>Whether a mod has its own.</summary>
    public static bool Replaced(string path) => Own(path) != null;

    private static string? Own(string path)
    {
        if (_own.Count == 0 || string.IsNullOrEmpty(path)) return null;
        string full = Path.GetFullPath(path);
        return full.Length > _data!.Length + 1 && full.StartsWith(_data, StringComparison.OrdinalIgnoreCase) && full[_data.Length] is '/' or '\\' ? _own.GetValueOrDefault(Key(full[(_data.Length + 1)..])) : null;
    }

    public static bool Exists(string? path) => path != null && File.Exists(At(path));
    public static byte[] ReadAllBytes(string path) => File.ReadAllBytes(At(path));
    public static string[] ReadAllLines(string path) => File.ReadAllLines(At(path));
    public static string ReadAllText(string path) => File.ReadAllText(At(path));
    public static FileStream OpenRead(string path) => File.OpenRead(At(path));

    /// <summary>The files of a folder, with the path that they have in the data, those of the mod too.</summary>
    public static string[] List(string folder, string pattern = "*")
    {
        var all = Directory.Exists(folder) ? Directory.GetFiles(folder, pattern) : Array.Empty<string>();
        if (_own.Count == 0) return all;
        string full = Full(folder);
        if (!full.StartsWith(_data!, StringComparison.OrdinalIgnoreCase)) return all;
        string over = Path.Combine(_over!, Path.GetRelativePath(_data!, full));
        if (!Directory.Exists(over)) return all;
        var known = all.Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return all.Concat(Directory.GetFiles(over, pattern).Select(Path.GetFileName).Where(n => !known.Contains(n)).Select(n => Path.Combine(folder, n!))).ToArray();
    }
}
