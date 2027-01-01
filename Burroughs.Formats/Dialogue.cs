using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Burroughs.Formats;

/// <summary>Un personaggio cambia faccia: quale delle sue pose, e con che vestito.</summary>
public readonly record struct DialogueFace(int Person, int Pose, int Dress = 1, int Shade = 1);

/// <param name="Voice">Il numero della voce registrata (1007 è snd/voice/001007.bcwav), 0 se è muta. Sta in quattro byte: dall'evento 66 in poi due non bastano.</param>
/// <param name="Person">Chi parla, con il numero di NpcData.tbb: gli altri in scena si scuriscono. Null se il testo non lo dice.</param>
/// <param name="Faces">Chi cambia faccia quando la pagina comincia.</param>
/// <param name="Tints">Da quale lettera il testo cambia colore, e quale: 0 è quello di sempre.</param>
/// <param name="Manner">Come va detta la voce, vedi <see cref="VoiceManner"/>: 0 o 1 quasi tutte.</param>
public sealed record DialoguePage(string Speaker, string Text, int Voice, int? Person = null, DialogueFace[]? Faces = null, (int At, int Color)[]? Tints = null, int Manner = 1)
{
    /// <summary>Mette un nome o una cifra al suo posto. I colori che cominciano dopo si spostano con le parole.</summary>
    public DialoguePage Put(string hole, string? word)
    {
        string text = Text;
        var tints = Tints?.ToArray();
        word ??= "";
        for (int at = text.IndexOf(hole, StringComparison.Ordinal); at >= 0; at = text.IndexOf(hole, at + word.Length, StringComparison.Ordinal))
        {
            text = text.Remove(at, hole.Length).Insert(at, word);
            for (int i = 0; i < tints?.Length; i++) if (tints[i].At > at) tints[i].At += word.Length - hole.Length;
        }
        return this with { Text = text, Tints = tints };
    }
}

/// <summary>I modi di una voce che contano (0x001066AC, 0x002BC210). Li usano una battuta dell'evento 185 e i saluti di sedici fra botteghe e centri.</summary>
public static class VoiceManner
{
    /// <summary>A metà volume.</summary>
    public const int Soft = 3;
    /// <summary>Non la ferma nessuno: né chi gira pagina, né la voce dopo.</summary>
    public const int Kept = 4;
}

/// <summary>
/// Le battute degli eventi (.mbm): lo stesso formato degli altri testi, ma coi codici che lì si saltano. F812 dice chi parla, fino a uno
/// zero; F871 lo stesso, ma chi è lo sa il gioco; F87A il suo numero; F87B la faccia che fa; F813 la voce registrata; F804 il colore di ciò che segue; F802 aspetta il tasto e pulisce la finestra, quindi divide un messaggio in più pagine.
/// </summary>
public static class Dialogue
{
    public static Dictionary<int, DialoguePage[]> Parse(ReadOnlySpan<byte> d, Func<int, int, string>? fill = null)
    {
        if (d.Length < 0x20 || !d[4..].StartsWith("MSG2"u8)) throw new InvalidDataException("Not a text file.");
        var all = new Dictionary<int, DialoguePage[]>();
        foreach (var (id, from, size) in MessageFile.Rows(d)) all[id] = Pages(d.Slice(from, size), fill);
        return all;
    }

    private static DialoguePage[] Pages(ReadOnlySpan<byte> b, Func<int, int, string>? fill)
    {
        var pages = new List<DialoguePage>();
        var text = new StringBuilder();
        string speaker = "";
        int voice = 0, manner = 1;
        int? person = null;
        List<DialogueFace>? faces = null;
        List<(int, int)>? tints = null;
        void Close()
        {
            if (text.Length > 0) pages.Add(new(speaker, text.ToString().TrimEnd('\n'), voice, person, faces?.ToArray(), tints?.ToArray(), manner));
            text.Clear();
            (voice, manner) = (0, 1);
            faces = null;
            tints = null;
        }
        static int U16(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadUInt16LittleEndian(s[at..]);
        for (int i = 0; i + 1 < b.Length;)
        {
            if (b[i] == 0xFF && b[i + 1] == 0xFF) break;
            if (b[i] == 0xF8)
            {
                int code = b[i + 1], arguments = MessageFile.Arguments(code);
                i += 2;
                if (code == 0x12)
                {
                    int end = i;
                    while (end + 1 < b.Length && (b[end] != 0 || b[end + 1] != 0)) end += 2;
                    speaker = MessageFile.Plain(b[i..end]);
                    i = end + 2;
                    continue;
                }
                if (i + arguments * 2 > b.Length) throw new InvalidDataException("A control code of the text is truncated.");
                if (code == 1) text.Append('\n');
                else if (code == 2) Close();
                else if (code == 0x13) (manner, voice) = (U16(b, i), U16(b, i + 4) | U16(b, i + 6) << 16); // 0x002B3934: due numeri da quattro byte
                else if (code == 4) (tints ??= new()).Add((text.Length, U16(b, i)));
                else if (code == 0x7A) person = U16(b, i);
                else if (code == 0x7B) (faces ??= new()).Add(new(U16(b, i), U16(b, i + 2), U16(b, i + 4), U16(b, i + 6)));
                else if (code == 0x71) { if (fill?.Invoke(code, arguments > 0 ? U16(b, i) : 0) is { Length: > 0 } who) speaker = who; } // sta sempre in testa: è la targhetta
                else if (fill != null) text.Append(fill(code, arguments > 0 ? U16(b, i) : 0));
                i += arguments * 2;
                continue;
            }
            if (b[i] == 0) { i++; continue; }
            int size = b[i] is >= 0x81 and <= 0x9F or >= 0xE0 and <= 0xEF ? 2 : 1;
            text.Append(MessageFile.Plain(b.Slice(i, size)));
            i += size;
        }
        Close();
        return pages.ToArray();
    }
}
