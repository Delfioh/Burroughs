using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Burroughs.Formats;

/// <summary>A character changes face: which pose, and in which outfit.</summary>
public readonly record struct DialogueFace(int Person, int Pose, int Dress = 1, int Shade = 1);

/// <param name="Voice">Number of the recorded voice (1007 is snd/voice/001007.bcwav), 0 if silent. It takes four bytes: from event 66 on two are not
/// enough.</param> <param name="Person">Who speaks, as a number of NpcData.tbb: the others on stage get darker. Null if the text does not say.</param> <param
/// name="Faces">Who changes face when the page starts.</param> <param name="Tints">From which letter the text changes color, and to which: 0 is the usual
/// one.</param> <param name="Manner">How the voice is played, see <see cref="VoiceManner"/>: 0 or 1 for almost all.</param>
public sealed record DialoguePage(string Speaker, string Text, int Voice, int? Person = null, DialogueFace[]? Faces = null, (int At, int Color)[]? Tints = null, int Manner = 1)
{
    /// <summary>Puts a name or a figure in its place. Colors that start later move with the words.</summary>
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

/// <summary>The manners of a voice that matter (0x001066AC, 0x002BC210). Used by a line of event 185 and by the greetings of sixteen shops and centers.</summary>
public static class VoiceManner
{
    /// <summary>At half volume.</summary>
    public const int Soft = 3;
    /// <summary>Nothing stops it: neither turning the page nor the next voice.</summary>
    public const int Kept = 4;
}

/// <summary>
/// The lines of the events (.mbm): the same format as the other texts, with the codes that are skipped there. F812 says who speaks, up to a zero; F871 the same, but the game knows
/// who; F87A their number; F87B the face they make; F813 the recorded voice; F804 the color of what follows; F802 waits for the key and clears the window, so it splits a message
/// into pages.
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
                else if (code == 0x13) (manner, voice) = (U16(b, i), U16(b, i + 4) | U16(b, i + 6) << 16); // 0x002B3934: two four-byte numbers
                else if (code == 4) (tints ??= new()).Add((text.Length, U16(b, i)));
                else if (code == 0x7A) person = U16(b, i);
                else if (code == 0x7B) (faces ??= new()).Add(new(U16(b, i), U16(b, i + 2), U16(b, i + 4), U16(b, i + 6)));
                else if (code == 0x71) { if (fill?.Invoke(code, arguments > 0 ? U16(b, i) : 0) is { Length: > 0 } who) speaker = who; } // always first: it is the name plate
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
