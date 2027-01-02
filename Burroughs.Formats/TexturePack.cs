using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// The pictures of a high-resolution pack, by name. Two ways of naming them are understood. Packs for Citra and Azahar name each file by the original texture:
/// tex1_{width}x{height}_{hash}_{format}.png, where the hash is that of the decoded texture, last row first (their "old" hash, used by packs without a pack.json or with
/// use_new_hash off). Packs made for Burroughs use the path that the picture has among the converted data, such as interfaccia/status/status_up001.png.
/// </summary>
public sealed class TexturePack
{
    private readonly Dictionary<(int Width, int Height), HashSet<int>> _sizes = new();
    private readonly Dictionary<(int Width, int Height, int Format, ulong Hash), string> _hashed = new();
    private readonly Dictionary<string, string> _pathed = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How many pictures it has.</summary>
    public int Count => _hashed.Count + _pathed.Count;
    /// <summary>How many are named in the emulators' way.</summary>
    public int Hashed => _hashed.Count;

    /// <param name="names">The files of the pack, with their path inside it.</param>
    public TexturePack(IEnumerable<string> names)
    {
        foreach (string name in names)
        {
            if (!name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) continue;
            string plain = name.Replace('\\', '/'), file = plain[(plain.LastIndexOf('/') + 1)..];
            if (Parse(file) is { } key)
            {
                if (!_sizes.TryGetValue((key.Width, key.Height), out var formats)) _sizes[(key.Width, key.Height)] = formats = new();
                formats.Add(key.Format);
                _hashed.TryAdd(key, name);
            }
            else if (!file.StartsWith("tex1_", StringComparison.OrdinalIgnoreCase)) _pathed.TryAdd(plain, name);
        }
    }

    /// <summary>"tex1_256x128_23AE0D92F50CAC2E_5_mip0.png"; null if it is not such a name, or if it is a reduced version or a relief map.</summary>
    public static (int Width, int Height, int Format, ulong Hash)? Parse(string file)
    {
        string[] dots = file.Split('.');
        if (dots.Length != 2) return null; // "name.norm.png" is a relief map
        string[] p = dots[0].Split('_');
        if (p.Length is not (4 or 5) || p[0] != "tex1" || p.Length == 5 && p[4] != "mip0") return null;
        string[] size = p[1].Split('x');
        return size.Length == 2 && int.TryParse(size[0], out int w) && int.TryParse(size[1], out int h) && ulong.TryParse(p[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong hash)
            && int.TryParse(p[3], out int format) ? (w, h, format, hash) : null;
    }

    /// <summary>Whether a picture of this size can be in the pack: if not, there is no need to read it.</summary>
    public bool May(int width, int height) => _sizes.ContainsKey((width, height));

    /// <summary>The picture with this path among the converted data, in the pack's root or in a folder of it.</summary>
    public string? At(string path)
    {
        path = path.Replace('\\', '/');
        if (_pathed.TryGetValue(path, out string? name)) return name;
        return _pathed.Keys.FirstOrDefault(k => k.EndsWith("/" + path, StringComparison.OrdinalIgnoreCase)) is { } deep ? _pathed[deep] : null;
    }

    /// <summary>The picture that takes the place of this one; null if there is none.</summary>
    /// <param name="rgba">Four bytes per point, first row first.</param>
    public string? Find(ReadOnlySpan<byte> rgba, int width, int height)
    {
        if (!_sizes.TryGetValue((width, height), out var formats) || rgba.Length < width * height * 4) return null;
        ulong? plain = null;
        foreach (int format in formats)
        {
            ulong hash = format > 4 ? plain ??= CityHash.Of(Stored(rgba, width, height, format)) : CityHash.Of(Stored(rgba, width, height, format));
            if (_hashed.TryGetValue((width, height, format, hash), out string? name)) return name;
        }
        return null;
    }

    /// <summary>Whether there are colors under points that are fully transparent.</summary>
    public static bool Hides(ReadOnlySpan<byte> rgba)
    {
        for (int i = 0; i + 3 < rgba.Length; i += 4) if (rgba[i + 3] == 0 && (rgba[i] | rgba[i + 1] | rgba[i + 2]) != 0) return true;
        return false;
    }

    /// <summary>The first picture, with the colors of the second wherever it is fully transparent. They have the same size.</summary>
    public static byte[] Under(ReadOnlySpan<byte> rgba, ReadOnlySpan<byte> colors)
    {
        var to = rgba.ToArray();
        for (int i = 0; i + 3 < to.Length; i += 4) if (to[i + 3] == 0) colors.Slice(i, 3).CopyTo(to.AsSpan(i));
        return to;
    }

    /// <summary>
    /// The bytes that the emulators compute the hash on, last row first. The first five formats of the 3DS stay as they are in memory: RGBA8 from the last byte to the first, RGB8 likewise, RGB5A1, RGB565
    /// and RGBA4 in two bytes. All the others are decoded to RGBA. Checked on a pack of 1,575 pictures, of which 1,425 find their original among the converted pictures.
    /// </summary>
    public static byte[] Stored(ReadOnlySpan<byte> rgba, int width, int height, int format)
    {
        int each = format switch { 0 => 4, 1 => 3, 2 or 3 or 4 => 2, _ => 4 }, n = 0;
        var to = new byte[width * height * each];
        for (int y = height - 1; y >= 0; y--)
        {
            var row = rgba.Slice(y * width * 4, width * 4);
            if (format > 4) { row.CopyTo(to.AsSpan(n)); n += row.Length; continue; }
            for (int x = 0; x < row.Length; x += 4)
            {
                var (r, g, b, a) = (row[x], row[x + 1], row[x + 2], row[x + 3]);
                switch (format)
                {
                    case 0: (to[n], to[n + 1], to[n + 2], to[n + 3]) = (a, b, g, r); break;
                    case 1: (to[n], to[n + 1], to[n + 2]) = (b, g, r); break;
                    default:
                        int two = format switch { 2 => r >> 3 << 11 | g >> 3 << 6 | b >> 3 << 1 | a >> 7, 3 => r >> 3 << 11 | g >> 2 << 5 | b >> 3, _ => r >> 4 << 12 | g >> 4 << 8 | b >> 4 << 4 | a >> 4 };
                        (to[n], to[n + 1]) = ((byte)two, (byte)(two >> 8));
                        break;
                }
                n += each;
            }
        }
        return to;
    }
}
