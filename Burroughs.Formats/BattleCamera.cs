using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>Chi guarda la telecamera durante un'azione.</summary>
/// <param name="Chest">Il suo petto, o il centro della schiera.</param>
/// <param name="Row">La fila: 0 quella di tutti, 1 davanti a una schiera, 2 in fondo.</param>
/// <param name="Horde">È fatto di tante figure.</param>
public readonly record struct CameraAim(Vector3 Chest, int Row = 0, bool Horde = false);

/// <summary>
/// Le inquadrature della battaglia, com'è scritto nella funzione 0x003D8704 del gioco. La battaglia comincia con la prima
/// (0x003D5A5C). Delle altre il gioco scrive anche inclinazione (tra -6 e -10) e giro (180): non si sa ancora quando
/// valgano al posto della direzione, e qui non ci sono.
/// </summary>
/// <param name="Fov">Campo visivo verticale, in gradi.</param>
public readonly record struct BattleCamera(Vector3 Position, Vector3 Direction, float Fov)
{
    public static readonly BattleCamera[] Presets =
    {
        new(new Vector3(0, 6.3f, 44.5f), new Vector3(0, 0, -1), 35),
        new(new Vector3(0, 2.3f, 55), new Vector3(0, 0, -1), 35),
        new(new Vector3(0.7f, 5.3f, 39.6f), new Vector3(0.8f, 0, -0.6f), 35),
        new(new Vector3(1.8f, 4, 46.5f), new Vector3(0, 0, -1), 30),
        new(new Vector3(0, 2.3f, 55), new Vector3(0, 0, -1), 35),
        new(new Vector3(0, 2.3f, 53.3f), new Vector3(0, 0, -1), 35),
    };

    /// <summary>A che distanza sta il punto che si guarda (scheda della prima inquadratura, +0x30).</summary>
    public const float Gaze = 44.5f;

    /// <summary>Da dove si guarda quando tocca a uno dei nostri (0x003D6870), secondo il suo posto e la sua taglia. Il punto guardato resta dov'è: misurato in Pocky, 13,65 e 6,89 gradi di giro.</summary>
    /// <param name="away">Quanto resta dello scarto: centrando il bersaglio se ne va.</param>
    public static (Vector3 At, Vector3 To) Beside(int seat, int build, Vector3 at, Vector3 to, float away = 1)
    {
        if (seat is < 0 or > 3) return (at, to);
        var by = new Vector3(new[] { -12, -6, 6, 12 }[seat], build switch { 1 => -3.5f, 2 => 3, _ => 0 }, 0) * away;
        return (at + by, to * (Beyond / Gaze) - by);
    }

    private const float Beyond = 49.45f;

    /// <summary>Quanto resta dello scarto di chi sceglie, a un certo passo di un'azione.</summary>
    public static float Leaves(IEnumerable<CameraMove> moves, float step)
    {
        foreach (var m in moves) if (m.Kind is CameraMoveKind.Centers or CameraMoveKind.CentersToo) return 1 - m.PartAt(step);
        return 1;
    }

    /// <summary>I sei modi di spostare il punto guardato (0x004398E8).</summary>
    private static readonly Vector3[] Gazes = { new(-7.5f, 0, 0), new(5, 0, 0), new(0, 18, 0), new(0, 2, 0), new(0, 6, 0), new(0, -14, 0) };

    /// <summary>
    /// Dove sta e che cosa guarda a un certo passo di un'azione. Chi avanza o si sposta si porta dietro il punto guardato; Gazes, Turns e Sweeps muovono solo quello, ognuno da dove
    /// l'ha trovato (0x003D7470, 0x003D7338 e 0x003D6DA8, conti in 0x003D618C e 0x003D6300).
    /// </summary>
    /// <param name="aim">Chi si guarda.</param>
    /// <param name="tilt">Quanto e da che parte ci si inclina, da -1 a 1.</param>
    /// <param name="drift">Di quanto l'incontro tiene spostata la telecamera: qui è già compresa.</param>
    public (Vector3 At, Vector3 To, float Roll) During(IReadOnlyList<CameraMove> moves, float step, CameraAim aim, float tilt, Vector3 drift = default) => During(moves, moves.Count, step, aim, tilt, drift);

    private (Vector3 At, Vector3 To, float Roll) During(IReadOnlyList<CameraMove> moves, int count, float step, CameraAim aim, float tilt, Vector3 drift)
    {
        Vector3 at = Position + drift, off = default;
        float roll = 0;
        for (int i = 0; i < count; i++)
        {
            var move = moves[i];
            float part = move.PartAt(step);
            switch (move.Kind)
            {
                case CameraMoveKind.Closer: at.Z -= Nearing(move, aim) * part; break;
                case CameraMoveKind.Back: at.Z += move.By * part; break;
                case CameraMoveKind.Tilts when !aim.Horde: roll = move.By * 0.01f * part * tilt; break;
                case CameraMoveKind.Centers or CameraMoveKind.CentersToo: at += (Seen(aim) - (Position + drift + Direction * Gaze) - Vector3.UnitZ * Walked(moves, Math.Min(step, move.Step + move.Lasts), aim)) * part; break;
                case CameraMoveKind.Gazes or CameraMoveKind.Turns or CameraMoveKind.Sweeps when step >= move.Step:
                    var (from, to, _) = During(moves, i, move.Step, aim, tilt, drift);
                    var was = to - Direction * Gaze;
                    off = was + (move.Kind == CameraMoveKind.Gazes ? Gazes[Math.Clamp(move.By, 0, Gazes.Length - 1)] - was : Aside(move, moves.Take(i), from, from + to)) * part;
                    break;
            }
        }
        return (at, Direction * Gaze + off, roll);
    }

    /// <summary>Il punto che finisce in mezzo allo schermo: il petto. Di una schiera, e di chi le sta davanti, il gioco prende l'altezza e il resto dalla direzione dello sguardo (0x00344ADC).</summary>
    private Vector3 Seen(CameraAim aim) => new(aim.Horde ? Direction.X : aim.Chest.X, aim.Chest.Y, aim.Horde || aim.Row == 1 ? Direction.Z : aim.Chest.Z);

    /// <summary>
    /// Di quanto si avanza (0x00344930): mai a meno di 26 dal bersaglio, 76 se è uno della fila in fondo, che così fa arretrare. Contano la telecamera ferma e la fila. Su una schiera non si avanza.
    /// </summary>
    private float Nearing(CameraMove move, CameraAim aim) =>
        aim.Horde ? 0 : Math.Min(move.By, Math.Abs((aim.Row switch { 1 => 15, 2 => -20, _ => 0 }) - Position.Z) - (aim.Row == 2 ? 76 : 26));

    /// <summary>Di quanto ci si è allontanati fino a un certo passo.</summary>
    private float Walked(IReadOnlyList<CameraMove> moves, float step, CameraAim aim)
    {
        float walked = 0;
        foreach (var m in moves) walked += m.PartAt(step) * m.Kind switch { CameraMoveKind.Closer => -Nearing(m, aim), CameraMoveKind.Back => m.By, _ => 0 };
        return walked;
    }

    /// <summary>Di quanto si sposta il punto guardato: come se la telecamera gli girasse attorno, ma lei resta dov'è.</summary>
    private static Vector3 Aside(CameraMove move, IEnumerable<CameraMove> before, Vector3 from, Vector3 seen)
    {
        bool turns = move.Kind == CameraMoveKind.Turns;
        var by = turns ? Gazes[Math.Clamp(move.By, 0, Gazes.Length - 1)] : new Vector3(move.By, 0, 0);
        from.Y = seen.Y = 0;
        var around = seen + by;
        float far = turns ? move.Far : before.LastOrDefault(m => m.Kind == CameraMoveKind.Turns).Far; // chi spazza usa la lontananza di chi si è voltato prima
        var ahead = seen + new Vector3(turns ? 0 : move.By * 0.5f, 0, far);
        return by - (around + Vector3.Normalize(ahead - around) * Vector3.Distance(from, seen) - from);
    }

    /// <summary>
    /// Quanto è grande, nello spazio 3D, un pixel di un nemico (0x003C0D08): tanto da occupare un pixel dello schermo
    /// superiore, alto 240, nella sua fila e con la prima inquadratura. Le file sono a z 0, 15 e -20.
    /// </summary>
    public static float UnitsPerPixel(float z)
    {
        float row = z > 7.5f ? 15 : z < -10 ? -20 : 0;
        return (Presets[0].Position.Z - row) * MathF.Tan(Presets[0].Fov * MathF.PI / 360) / 120;
    }
}
