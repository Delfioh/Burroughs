using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>I punti di una zona, e quale si sta toccando (0x00280F3C).</summary>
public sealed class Doorways
{
    /// <summary>Le altezze a cui il gioco misura chi cammina: una per il piano da attraversare, una per la scatola in cui stare.</summary>
    private const float CrossHeight = 110, StandHeight = 105;

    public IReadOnlyList<Doorway> All { get; }

    public Doorways(IEnumerable<Doorway> here) => All = here.ToArray();

    /// <param name="body">Il corpo, non la figura che lo insegue.</param>
    /// <param name="before">Dov'era al passo prima.</param>
    public Doorway? Touched(Vector3 body, Vector3 before, float facing)
    {
        Doorway? found = null;
        // Il gioco li guarda tutti e tiene l'ultimo.
        foreach (var door in All)
            if (Crossed(door.Kind) ? Crosses(door, body, before) : (AnyWay(door.Kind) || Away(door, facing)) && Holds(door, body)) found = door;
        return found;
    }

    /// <summary>I punti che contano quando li si oltrepassa, nel verso giusto e guardando dovunque (0x00281160); negli altri basta starci dentro (0x002EAFE4).</summary>
    public static bool Crossed(DoorwayKind kind) => (int)kind is 0 or 1 or 2 or 0xA or 0xF or 0x27 or 0x29 or 0x2A or >= 0x38 and <= 0x3B;

    /// <summary>I punti che scattano da qualunque parte si arrivi (0x002E00F0): fra quelli che usiamo, gli eventi.</summary>
    public static bool AnyWay(DoorwayKind kind) => (int)kind is 0x0E or 0x11 or 0x14 or 0x16 or 0x17 or 0x19 or 0x1F or 0x25 or 0x26 or 0x28 or >= 0x2E and <= 0x37 or 0x3C;

    /// <summary>
    /// Se il Guanto esamina il posto per via di uno script, chi ha calpestato il punto deve starci sopra e guardarlo dal verso giusto: a 150 unità, o girato di più di 60 gradi, ce lo si
    /// rimette (0x001BD5F4, 0x001BD6A8). Confrontato con Pocky: e508_15, dai due lati.
    /// </summary>
    public static bool Astray(Doorway door, Vector3 at, float facing) => MathF.Abs(Turn.Between(facing, Stance(door))) > 60 || Vector3.Distance(at, door.At) >= 150;
    /// <summary>Come si guarda un punto stando al suo posto: al contrario di come è girato lui.</summary>
    public static float Stance(Doorway door) => Turn.Whole(door.Facing + 180);

    /// <summary>Negli altri si passa solo guardando dall'altra parte rispetto a lei.</summary>
    private static bool Away(Doorway door, float facing) => MathF.Abs(Turn.Between(Turn.Whole(door.Facing), Turn.Whole(facing))) > 90;

    private static (float Side, float Up, float Ahead) Within(Doorway door, Vector3 at, float height) => Within(door.At, door.Facing, at, height);
    private static (float Side, float Up, float Ahead) Within(Vector3 place, float facing, Vector3 at, float height)
    {
        var gap = at - place;
        Vector3 ahead = -Turn.Forward(facing), side = new(ahead.Z, 0, -ahead.X);
        return (Vector3.Dot(gap, side), gap.Y + height, Vector3.Dot(gap, ahead));
    }

    private static bool Crosses(Doorway door, Vector3 body, Vector3 before)
    {
        var (width, height, _) = door.Extent;
        var (side, up, ahead) = Within(door, body, CrossHeight);
        return ahead >= 0 && Within(door, before, CrossHeight).Ahead < 0 && MathF.Abs(side) <= width / 2 && up >= 0 && up <= height;
    }

    /// <summary>Se con questo passo si oltrepassa una riga per terra, alta due metri (il tipo 0x3A, che mette chi sbuca: 0x0021DC80).</summary>
    internal static bool Passes(Vector3 at, float facing, float width, Vector3 body, Vector3 before, float heading)
    {
        var (side, up, ahead) = Within(at, facing, body, CrossHeight);
        return MathF.Abs(Turn.Between(Turn.Whole(facing), Turn.Whole(heading))) > 90 && ahead >= 0 && Within(at, facing, before, CrossHeight).Ahead < 0 && MathF.Abs(side) <= width / 2 && up >= 0 && up <= 200;
    }

    /// <summary>La griglia dorata che avvisa di un passaggio: accanto a ciò che si attraversa il gioco mette un secondo volume, largo uguale, alto due metri
    /// in più sopra e sotto e profondo 800, che conta da qualunque parte si guardi (0x0027C0EC, 0x00281770). Nullo lontano da tutti.</summary>
    public Doorway? Warned(Vector3 body)
    {
        Doorway? found = null;
        foreach (var door in All)
            if (door.Warning >= 0)
            {
                var (width, height, _) = door.Extent;
                var (side, up, ahead) = Within(door, body, StandHeight + 200);
                if (MathF.Abs(side) <= width / 2 && MathF.Abs(ahead) <= 400 && up >= 0 && up <= height + 200) found = door;
            }
        return found;
    }

    private static bool Holds(Doorway door, Vector3 body)
    {
        var (width, height, depth) = door.Extent;
        var (side, up, ahead) = Within(door, body, StandHeight);
        return MathF.Abs(side) <= width / 2 && MathF.Abs(ahead) <= depth / 2 && up >= 0 && up <= height;
    }
}
