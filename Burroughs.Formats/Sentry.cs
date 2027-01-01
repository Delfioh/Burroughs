using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>Una tappa di una guardia che si sposta (tabella 1, 60 byte: un numero e quattro tappe da 14).</summary>
public sealed record Stop(int Map, int Part, Vector3 At, float Facing, int Minutes, string Backdrop);

/// <summary>
/// Un nemico che la storia mette in un punto preciso (map/all/ms_k_enemy_Table.tbb, tabella 0, 36 byte; lo mette lì 0x001F9290). Sta fermo e chi lo
/// tocca combatte un incontro della storia.
/// </summary>
/// <param name="Mission">Se non è zero c'è solo mentre quell'incarico è in corso: 103 è la caccia a Orthrus.</param>
/// <param name="Kind">La sagoma.</param>
/// <param name="Encounter">L'incontro, in EventEncountData.</param>
/// <param name="After">La bandiera che deve essere accesa, 0 se non importa; <paramref name="Until"/> quella che deve essere spenta.</param>
/// <param name="Watches">Guarda e insegue come gli altri; se no resta fermo dov'è (stato 17, 0x0020C274).</param>
/// <param name="Lurks">Comincia sempre nascosto (0x001F9A54).</param>
/// <param name="Plain">Comincia sempre in vista, anche con Flynn addosso (0x001F9B20): le tre guardie della mappa 13.</param>
public sealed record Sentry(int Map, int Part, Vector3 At, float Facing, int Kind, int Encounter, int Mission, int After, int Until, bool Watches, bool Lurks = false, bool Plain = false)
{
    /// <summary>Che numero ha fra quelle del suo incarico. Battuta, alza una bandiera sua finché l'incarico dura (0x001F9880).</summary>
    public int Slot { get; init; }
    public const int FirstBeaten = 784, Slots = 16;
    public int Beaten => Mission == 0 ? 0 : FirstBeaten + Slot;
    /// <summary>Lo script che parte toccandola, prima della battaglia, e quello che parte dopo averla vinta (0x002D2B2C).</summary>
    public string? Ahead { get; init; }
    public string? Afterwards { get; init; }
    /// <summary>Fa a turno con le altre come lei: in giro ce n'è una sola, la più vicina a Flynn (0x001F99E4). Le otto dell'incarico 129.</summary>
    public bool Shifts { get; init; }
    /// <summary>Dove va, a giro: incarichi 133, 137, 148 e 178. Le altre stanno ferme al loro posto.</summary>
    public IReadOnlyList<Stop> Stops { get; init; } = Array.Empty<Stop>();

    public static IEnumerable<Sentry> ReadAll(TbcrFile table)
    {
        var rows = table.Tables[0];
        var slots = new Dictionary<int, int>();
        var tours = new Dictionary<int, Stop[]>();
        for (int i = 0; table.Tables.Count > 1 && i < table.Tables[1].RowCount; i++)
        {
            var r = table.Tables[1].Row(i).ToArray();
            tours[BitConverter.ToInt32(r, 0)] = Enumerable.Range(0, 4).Select(k => 4 + k * 14).TakeWhile(at => (sbyte)r[at] > 0)
                .Select(at => new Stop(r[at], r[at + 1], Doorway.Vector(r, at + 2), Doorway.Short(r, at + 8), Doorway.Short(r, at + 10), $"b{r[at + 12]:000}_{r[at + 13]:00}")).ToArray();
        }
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i).ToArray();
            if (r[0] is 0 or 0xFF) continue;
            int mission = Doorway.Short(r, 0x12);
            string? Named(int at) => Doorway.Short(r, at) is > 0 and var number ? $"e{number:000}_{Doorway.Short(r, at + 2):00}" : null;
            bool first = BitConverter.ToInt32(r, 0x1C) != 0; // il secondo script passa davanti
            slots[mission] = slots.GetValueOrDefault(mission, -1) + 1;
            yield return new Sentry(r[0], r[1], Doorway.Vector(r, 2), Doorway.Short(r, 8), r[0xE], Doorway.Short(r, 0x10), Doorway.Short(r, 0x12), Doorway.Short(r, 0x14), Doorway.Short(r, 0x16), r[0xB] == 1,
                Lurks: Doorway.Short(r, 0x12) != 0 && (r[0xA] == 2 || r[0xA] == 1 && Doorway.Short(r, 0xC) == 0), Plain: r[0xA] == 3)
                { Stops = mission != 0 && Doorway.Short(r, 0xC) is > 0 and var tour ? tours.GetValueOrDefault(tour, Array.Empty<Stop>()) : Array.Empty<Stop>(),
                    Slot = slots[mission], Shifts = mission != 0 && r[0xA] == 2, Ahead = first ? Named(0x20) : Named(0x18), Afterwards = first ? null : Named(0x20) };
        }
    }

    /// <param name="hunts">Se un incarico è in corso.</param>
    public bool Holds(Func<int, bool> flag, Func<int, bool>? hunts = null) => (Mission == 0 || hunts?.Invoke(Mission) == true && !flag(Beaten)) && (After == 0 || flag(After)) && (Until == 0 || !flag(Until));
}
