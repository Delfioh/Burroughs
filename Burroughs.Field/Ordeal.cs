using System;
using System.Numerics;

namespace Burroughs.Field;

/// <summary>Che cosa può fare un pavimento a chi ci cammina: bruciarlo o prenderlo in un laccio.</summary>
public enum Harm { None, Burn, Snare }

/// <summary>
/// Quanto manca alla prossima scottatura (0x001FB03C, `+0x15C`). Si paga la prima appena ci si mette piede, poi una ogni 500 unità percorse; fuori dal pavimento
/// cattivo quel che resta si consuma camminando, quindi chi esce e rientra subito non paga due volte.
/// </summary>
public sealed class Scorch
{
    private const float Every = 500, EverySlow = 1500, Spared = 100;
    /// <summary>I primi cento passati a piedi sono gratis: così comincia ogni volta che si apre la mappa (0x001D2B14).</summary>
    private float _left = Spared;

    /// <summary>In 5/9 si paga più di rado, ma il 5% invece del 3 (0x001FB088, 0x00272B34).</summary>
    public static bool Slow(int map, int part) => (map, part) == (5, 9);
    public static int Percent(int map, int part) => Slow(map, part) ? 5 : 3;
    /// <summary>Con che probabilità, su cento, avvelena anche.</summary>
    public static int Poisons(int map, int part) => Slow(map, part) ? 5 : 15;

    public bool Step(bool burning, float moved, bool slow)
    {
        if (!burning)
        {
            _left = MathF.Max(0, _left - moved);
            return false;
        }
        _left -= moved;
        if (_left >= 0) return false;
        _left = slow ? EverySlow : Every;
        return true;
    }
}

/// <summary>
/// Flynn che si scotta (stato 0x20, 0x00272A4C) o che finisce in un laccio (stato 0x1F, 0x00272754), un passo alla volta. Dal laccio ci si libera da soli in 120
/// passi; con la leva e coi tasti ci si mette meno. Intanto i nemici si muovono e possono raggiungerlo.
/// </summary>
public sealed class Ordeal
{
    private const int Stings = 10, Springs = 20, Holds = 120, Frees = 10;

    public Harm Kind { get; }
    /// <summary>L'animazione di Flynn, e in quanti passi ci si arriva.</summary>
    public (int Clip, float Blend) Pose { get; private set; }
    /// <summary>Il primo passo: si sente, trema la terra, si perdono i PV.</summary>
    public bool Strikes { get; private set; }
    /// <summary>I panni, in questo passo.</summary>
    public bool Rustles { get; private set; }
    /// <summary>Il laccio si apre adesso.</summary>
    public bool Loosens { get; private set; }
    public bool Over { get; private set; }

    private int _phase, _time, _struggle;

    public Ordeal(Harm kind) => Kind = kind;

    /// <param name="stick">La leva.</param>
    /// <param name="mashed">Uno dei tasti premuto adesso.</param>
    public void Step(Vector2 stick, bool mashed)
    {
        (Strikes, Rustles, Loosens) = (false, false, false);
        if (Over) return;
        if (_phase == 0)
        {
            (Strikes, _phase, _time) = (true, 1, 0);
            (Pose, Rustles) = Kind == Harm.Burn ? ((3, 2), true) : ((9, 0), false);
            return;
        }
        _time++;
        if (Kind == Harm.Burn) { Over = _time > Stings; return; }
        switch (_phase)
        {
            case 1:
                Rustles = _time == 6;
                if (_time > Springs) (Pose, _phase, _time, _struggle) = ((10, 3), 2, 0, 0);
                break;
            case 2:
                if (Pulls(stick)) _struggle += 2;
                if (mashed) _struggle += 3;
                Rustles = _time is 10 or 40 or 75 or 110 or 145;
                if (_time + _struggle > Holds) (Loosens, Rustles, Pose, _phase, _time) = (true, true, (11, 3), 3, 0);
                break;
            default:
                Over = _time > Frees;
                break;
        }
    }

    /// <summary>
    /// La leva conta a ogni passo in cui è inclinata di più di mezzo, da qualunque parte tranne dritta in su. Il gioco confronta la direzione con l'ultima, ma l'ultima non
    /// la scrive mai: resta zero, cioè su (0x002728E4). L'abbiamo lasciato così.
    /// </summary>
    private static bool Pulls(Vector2 stick)
    {
        if (MathF.Abs(stick.X) <= 0.5f && MathF.Abs(stick.Y) <= 0.5f) return false;
        int eighth = (int)MathF.Round(Turn.Whole(MathF.Atan2(stick.X, stick.Y) * Turn.Degrees) / 45) % 8;
        return eighth != 0;
    }
}
