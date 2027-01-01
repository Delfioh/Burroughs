using System;
using System.IO;

namespace Burroughs.Formats;

/// <summary>
/// La compressione LZ11 di Nintendo (i file .cmp): primo byte 0x11, tre byte di lunghezza, poi gruppi di otto pezzi annunciati
/// da un byte di segni. Un pezzo è un byte com'è, oppure una copia di qualcosa già uscito.
/// </summary>
public static class Lz11
{
    public static bool Is(ReadOnlySpan<byte> data) => data.Length > 4 && data[0] == 0x11;

    public static byte[] Unpack(ReadOnlySpan<byte> data)
    {
        if (!Is(data)) throw new InvalidDataException("Not LZ11.");
        var output = new byte[data[1] | data[2] << 8 | data[3] << 16];
        int at = 4, done = 0;
        try
        {
            while (done < output.Length)
            {
                int flags = data[at++];
                for (int bit = 7; bit >= 0 && done < output.Length; bit--)
                {
                    if ((flags >> bit & 1) == 0) { output[done++] = data[at++]; continue; }
                    // La lunghezza sta in 4, 8 o 16 bit, secondo quanto valgono i primi quattro.
                    int first = data[at++], length;
                    switch (first >> 4)
                    {
                        case 0:
                            length = (first << 4 | data[at] >> 4) + 0x11;
                            first = data[at++];
                            break;
                        case 1:
                            length = ((first & 15) << 12 | data[at] << 4 | data[at + 1] >> 4) + 0x111;
                            first = data[at + 1];
                            at += 2;
                            break;
                        default:
                            length = (first >> 4) + 1;
                            break;
                    }
                    int from = done - ((first & 15) << 8 | data[at++]) - 1;
                    if (from < 0 || done + length > output.Length) throw new InvalidDataException("LZ11: a copy reaches outside the data.");
                    for (int i = 0; i < length; i++) output[done++] = output[from++];
                }
            }
        }
        catch (IndexOutOfRangeException) { throw new InvalidDataException("LZ11: the data ends early."); }
        return output;
    }
}
