using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Burroughs.Formats;

/// <param name="Volume">Da 0 a 127, come scritto nell'archivio.</param>
/// <param name="Path">Il brano, in un file a parte dentro snd; null se il suono sta nell'archivio, e allora c'è <see cref="Wave"/>.</param>
/// <param name="Sent">Da 0 a 127, quanto del suono passa anche dalle due uscite di riserva: vedi <see cref="SideReturn"/>.</param>
public sealed record SoundEntry(int Number, string Name, int Volume, string? Path, byte[]? Wave, int Sent = 0);

/// <summary>
/// L'elenco di tutti i suoni (snd/sdds4.bcsar, CSAR). Il gioco li chiama per numero, col primo byte a 1: 0x01000026 è il suono 0x26.
/// In questo gioco sono brani a blocchi in file propri, oppure onde brevi di una nota sola; sequenze non ce ne sono.
/// </summary>
public static class SoundArchive
{
    public static IReadOnlyList<SoundEntry> Read(ReadOnlySpan<byte> d)
    {
        if (!d.StartsWith("CSAR"u8)) throw new InvalidDataException("Non è un archivio di suoni.");
        try { return Entries(d); }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException) { throw new InvalidDataException("Archivio di suoni troncato."); }
    }

    private static List<SoundEntry> Entries(ReadOnlySpan<byte> d)
    {
        int text = Block(d, 0x2000) + 8, info = Block(d, 0x2001) + 8, body = Block(d, 0x2002) + 8;
        int names = text + I32(d, text + 4), sounds = info + Reference(d, info, 0x2100), banks = info + Reference(d, info, 0x2103), files = info + Reference(d, info, 0x2106);
        var all = new List<SoundEntry>();
        for (int i = 0; i < I32(d, sounds); i++)
        {
            int own = Item(d, sounds, i), flags = I32(d, own + 20), kind = U16(d, own + 12), file = Item(d, files, I32(d, own) & 0xFFFFFF);
            string name = (flags & 1) == 0 ? $"{i:X3}" : Text(d, names + I32(d, names + 4 + (I32(d, own + 24) & 0xFFFFFF) * 12 + 4));
            string? path = null;
            byte[]? wave = null;
            int sent = 0;
            if (U16(d, file) == 0x220D) path = Text(d, file + I32(d, file + 4));
            else if (kind == 0x2202)
            {
                int group = Inside(d, body, file), index = I32(d, own + I32(d, own + 16));
                wave = Wave(d, group, index, banks, files, body);
                sent = Sent(d, group, index);
            }
            all.Add(new SoundEntry(i, name, d[own + 8], path, wave, sent));
        }
        return all;
    }

    /// <summary>Dal numero dentro il gruppo alla nota, dalla nota all'archivio di onde, e di lì all'onda.</summary>
    private static byte[] Wave(ReadOnlySpan<byte> d, int group, int index, int banks, int files, int body)
    {
        if (!d[group..].StartsWith("CWSD"u8)) throw new InvalidDataException("Il gruppo di onde non è dove dovrebbe.");
        int top = group + Block(d[group..], 0x6800) + 8, waves = top + I32(d, top + 4), own = Item(d, top + I32(d, top + 12), index);
        int note = Item(d, own + I32(d, own + 20), 0), at = waves + 4 + I32(d, note) * 8;
        int bank = Inside(d, body, Item(d, files, I32(d, Item(d, banks, I32(d, at) & 0xFFFFFF)) & 0xFFFFFF));
        if (!d[bank..].StartsWith("CWAR"u8)) throw new InvalidDataException("L'archivio di onde non è dove dovrebbe.");
        int list = bank + Block(d[bank..], 0x6800) + 8, data = bank + Block(d[bank..], 0x6801) + 8, row = list + 4 + I32(d, at + 4) * 12;
        return d.Slice(data + I32(d, row + 4), I32(d, row + 8)).ToArray();
    }

    /// <summary>
    /// Le mandate di un'onda: dopo le bandiere ogni campo che c'è prende quattro byte, e quello del segno 8 porta a sei byte: uscita, quante sono le altre, prima, seconda.
    /// </summary>
    private static int Sent(ReadOnlySpan<byte> d, int group, int index)
    {
        int top = group + Block(d[group..], 0x6800) + 8, own = Item(d, top + I32(d, top + 12), index), about = own + I32(d, own + 4);
        uint flags = (uint)I32(d, about);
        if ((flags >> 8 & 1) == 0) return 0;
        int at = about + I32(d, about + 4 + System.Numerics.BitOperations.PopCount(flags & 0xFF) * 4);
        return d[at + 2] + d[at + 3];
    }

    private static int Inside(ReadOnlySpan<byte> d, int body, int file) => body + I32(d, file + I32(d, file + 4) + 4);
    private static int Item(ReadOnlySpan<byte> d, int table, int i) =>
        i >= 0 && i < I32(d, table) ? table + I32(d, table + 8 + i * 8) : throw new InvalidDataException($"Nell'archivio di suoni manca la voce {i}.");

    private static int Reference(ReadOnlySpan<byte> d, int at, int kind)
    {
        for (int i = 0; i < 8; i++) if (U16(d, at + i * 8) == kind) return I32(d, at + i * 8 + 4);
        throw new InvalidDataException("All'archivio di suoni manca una tabella.");
    }

    private static int Block(ReadOnlySpan<byte> d, int kind)
    {
        for (int i = 0; i < U16(d, 16); i++) if (U16(d, 20 + i * 12) == kind) return I32(d, 24 + i * 12);
        throw new InvalidDataException("All'archivio di suoni manca un blocco.");
    }

    private static string Text(ReadOnlySpan<byte> d, int at) { var from = d[at..]; int end = from.IndexOf((byte)0); return Encoding.ASCII.GetString(from[..(end < 0 ? from.Length : end)]); }
    private static int U16(ReadOnlySpan<byte> d, int at) => ReadUInt16LittleEndian(d[at..]);
    private static int I32(ReadOnlySpan<byte> d, int at) => ReadInt32LittleEndian(d[at..]);
}
