using System;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>Il segno sopra un punto della mappa: quale disegno, quale cartello gli si apre accanto, e dove sta (0x002526FC).</summary>
/// <param name="Board">Il cartello, o null: le frecce larghe non ne hanno.</param>
/// <param name="Up">Quanto sopra il punto.</param>
/// <param name="Beyond">Quanto oltre il punto, dalla parte di là.</param>
/// <param name="Fixed">Girato come la porta; altrimenti guarda sempre la telecamera.</param>
/// <param name="Pose">0: il cartello si apre appena si è a portata. Gli altri aspettano che ci si metta in posa, e ognuno lo apre in un altro punto.</param>
/// <param name="Appears">Entro quanto si vede il punto di domanda, e <paramref name="Studies"/> entro quanto lo si esamina.</param>
public sealed record BeaconLook(string Icon, string? Board, float Up, float Beyond, bool Fixed, int Pose, float Appears = 700, float Studies = 300)
{
    /// <summary>Quelli visti si vedono da qui (0x001E62B0).</summary>
    public const float Seen = 2500;
    public bool Wide => Board == null;

    /// <summary>
    /// Più vicino di così alla telecamera il segno non si disegna (0x001E85E4: dalla telecamera al centro del disegno; i tipi 1, 2, 3, 4, 5 e 7 di
    /// 0x002EABF4 hanno 210, gli altri 165). Senza, arrivando da una scala il suo cartello copriva tutto lo schermo.
    /// </summary>
    public float Closest => Icon is "area_next" or "area_up" or "area_down" or "are_enter" or "area_ride" or "area_exit" ? 210 : 165;

    /// <summary>0x002EABF4 dice che segno ha ogni punto. Quelli della mappa del mondo non sono qui: hanno disegni loro.</summary>
    public static BeaconLook? Of(DoorwayKind kind, int map)
    {
        const string look = "action_investigation", enter = "action_in", mark = "scan_exclamation", odd = "test_icon009";
        static BeaconLook Arrow(string icon) => new(icon, null, 150, 50, true, 0, 1100, 800);
        // In certe mappe di Tokyo i banchi dicono "Enter" invece di "Talk".
        bool shut = map is 5 or 6, away = shut || map is >= 0x19 and <= 0x23;
        return (int)kind switch
        {
            0x00 => Arrow("area_next"),
            0x01 => Arrow("area_up"),
            0x02 => Arrow("area_down"),
            0x0A or 0x2A => Arrow("area_exit"),
            0x0B or 0x2C or 0x2D => Arrow("area_exit2"),
            0x03 or 0x12 => new("are_enter", null, 150, 50, true, 0),
            0x25 => new("area_ride", null, 150, 50, true, 0),
            0x04 => new("facility_elevator", enter, 150, 50, true, 0),
            0x06 => new("facility_weapon", away ? enter : "action_talk", 150, 50, true, 0),
            0x07 => new("facility_item", shut || map == 0x1A ? enter : "action_talk", 150, 50, true, 0),
            0x08 => new("facility_terminal", enter, 150, 50, true, 0),
            0x09 => new("facility_hunter", enter, 150, 50, true, 0),
            0x0C or 0x0D or 0x0F or 0x10 or 0x1D => new("facility_event", enter, 140, 50, true, 0),
            0x05 => new(mark, "action_down", 80, 50, true, -3),
            0x24 => new(mark, "action_down", 80, 50, true, -3),
            0x20 => new(mark, enter, 80, 50, true, -2),
            0x1F or 0x28 => new(mark, "action_down", 60, 0, false, -1),
            0x21 => new(mark, "action_up", 150, 50, true, 1),
            0x23 => new(mark, "action_up", 140, 50, true, 1),
            0x22 => new(mark, "action_jump", 120, 50, true, 0),
            0x13 or 0x1E => new(mark, look, 120, 50, true, 0),
            0x14 or 0x16 => new(mark, look, 120, 0, false, 0),
            0x15 => new(mark, look, 120, -15, true, 0),
            0x18 or 0x1B or 0x1C => new(odd, look, 150, 50, true, 0),
            0x19 => new(odd, look, 60, 0, false, -1),
            0x1A => new(odd, look, 150, 50, true, 1),
            0x2B => new(odd, look, 140, 50, true, 0),
            _ => null,
        };
    }

    /// <summary>
    /// I tesori (0x00284AA8): il gioco li dà sempre per già visti, quindi niente punto di domanda. Girano con la telecamera, e gli armadietti hanno
    /// il segno un po' più su (tipi 1D, 1E e 1F di 0x002526FC).
    /// </summary>
    public static BeaconLook Of(TreasureKind kind) => new(kind is TreasureKind.Crystal or TreasureKind.CrystalDeep or TreasureKind.Keepsake
        ? "test_icon009" : "treasure_chest", "action_investigation", kind == TreasureKind.Locker ? 140 : 110, 0, false, 0, 1000);

    /// <summary>A cartello aperto: quanto più in là, quanto più su, e di quanto il disegno si fa da parte.</summary>
    public (float Beyond, float Up, float Aside) Opened => Pose switch
    {
        0 => (0, 55, -60),
        1 => (0, 55, -30),
        -1 => (90, 25, -60),
        -2 => (30, 35, -55),
        _ => (200, 0, -70),
    };
}

/// <summary>
/// Che cosa fa un segno, trenta passi al secondo (0x001E5D84, visto passo per passo in Pocky): la prima volta è un punto di domanda, da vicino lo si
/// esamina, scoppia nel disegno vero, e da allora lo si riconosce da lontano. A chi gli si mette davanti apre il cartello.
/// </summary>
public sealed class Beacon
{
    public enum Phase { Unknown, Distant, Question, Checking, Opening, Shown, Unrolling, Open }

    /// <summary>Un punto di domanda da vicino, il disegno vero che si apre, il cartello.</summary>
    public const int Studied = 0x1FD, Revealed = 0x1FE, Unrolled = 0x1FF;
    public const int Checks = 31, Opens = 9, Unrolls = 11, Leans = 4;
    private const float Floor = 200;

    public BeaconLook Look { get; }
    public Vector3 Point { get; }
    public Phase Now { get; private set; }
    /// <summary>Da quanti passi dura questa fase.</summary>
    public int Time { get; private set; }
    /// <summary>Vero nel passo in cui si impara che cos'è: chi tiene la partita se lo segna.</summary>
    public bool Learned { get; private set; }
    /// <summary>Quanto manca al posto dove sta di solito: insegue il suo posto di un quarto a ogni passo, e intanto dondola.</summary>
    public float Lift { get; private set; }
    private float _swing;

    public Beacon(BeaconLook look, Vector3 point, bool known)
    {
        (Look, Point) = (look, point);
        Now = known ? Phase.Distant : Phase.Unknown;
    }

    /// <summary>Lo si è conosciuto per un'altra via: ricomincia da già visto (0x00248FA4).</summary>
    public void Reveal() { if (Now is Phase.Unknown or Phase.Question or Phase.Checking) (Now, Time) = (Phase.Distant, 0); }

    /// <param name="faced">Chi cammina è a portata, o si è messo in posa.</param>
    /// <param name="lively">Falso mentre si passa altrove o si raccoglie (0x49FB45): chi si stava esaminando torna sconosciuto, chi si vedeva torna lontano.</param>
    /// <returns>Il suono da fare, o zero.</returns>
    public int Step(Vector3 walker, bool faced, bool lively = true)
    {
        Learned = false;
        int sound = 0;
        var was = Now;
        switch (Now)
        {
            case Phase.Unknown:
                if (lively && Within(walker, Look.Appears)) Now = Phase.Question;
                break;
            case Phase.Distant:
                if (lively && Within(walker, BeaconLook.Seen)) Now = Phase.Shown;
                break;
            case Phase.Question:
                if (!lively) Now = Phase.Unknown;
                else if (Within(walker, Look.Studies)) (Now, sound) = (Phase.Checking, Studied);
                else if (!Within(walker, Look.Appears)) Now = Phase.Unknown;
                break;
            case Phase.Checking:
                if (!lively) Now = Phase.Unknown;
                else if (Time + 1 >= Checks)
                {
                    if (Look.Wide) (Now, Learned) = (Phase.Shown, true); // le frecce si aprono senza scoppio
                    else (Now, sound) = (Phase.Opening, Revealed);
                }
                else if (!Within(walker, Look.Studies)) Now = Within(walker, Look.Appears) ? Phase.Question : Phase.Unknown;
                break;
            case Phase.Opening:
                if (Time + 1 >= Opens) (Now, Learned) = (Phase.Shown, true);
                break;
            case Phase.Shown:
                if (faced) (Now, sound) = (Phase.Unrolling, Unrolled);
                else if (!lively || !Within(walker, BeaconLook.Seen)) Now = Phase.Distant;
                break;
            case Phase.Unrolling:
                if (Time + 1 >= (Look.Wide ? 7 : Unrolls)) Now = Phase.Open;
                break;
            case Phase.Open:
                if (!faced) Now = Phase.Shown;
                break;
        }
        Time = Now == was ? Time + 1 : 0;
        _swing = Now is Phase.Unknown or Phase.Distant or Phase.Opening ? 0 : _swing + 0.2f;
        // Chi non ha cartello sale lo stesso, e tutto in una volta (stati 0xD e 0xE, 0x001E7EA0 e 0x001E7F98).
        float aim = 5 * MathF.Sin(_swing) + Look.Opened.Up * (Look.Wide ? Now is Phase.Unrolling or Phase.Open ? 1 : 0 : Leaning);
        Lift += (aim - Lift) * 0.25f;
        return sound;
    }

    /// <summary>È a portata d'occhio: il velo si apre e si chiude con questo, non con ciò che il segno sta facendo (0x001E5FE8).</summary>
    public bool Near(Vector3 walker) => Look.Wide || (walker - Point).Length() <= BeaconLook.Seen;

    private bool Within(Vector3 walker, float reach) =>
        MathF.Abs(walker.Y - Point.Y) < Floor && new Vector2(walker.X - Point.X, walker.Z - Point.Z).Length() < reach;

    /// <summary>Quanto è già andato dove si apre il cartello, da 0 a 1: ci mette quattro passi.</summary>
    public float Leaning => Now switch { Phase.Unrolling => MathF.Min(1, Time / (float)Leans), Phase.Open => 1, _ => 0 };
    /// <summary>Quanto cartello si è srotolato, da sinistra, da 0 a 1.</summary>
    public float Unroll => Look.Wide ? 0 : Now switch { Phase.Unrolling => Math.Clamp((Time - Leans) / 6f, 0, 1), Phase.Open => 1, _ => 0 };
    /// <summary>"Checking" lampeggia in quattro strisce, due passi l'una.</summary>
    public int Strip => Time / 2 % 4;
    /// <summary>Mentre scoppia: quanto è cresciuto il disegno, e i due quadri bianchi che si stringono. Mezza misura; zero se non c'è.</summary>
    public (float Icon, float First, float Second) Burst
    {
        get
        {
            int at = Math.Min(16, Time * 2);
            return (10 - at * 2 / 3f, at >= 9 ? 0 : 25 - at * 25 / 9f, at < 6 ? 0 : MathF.Max(0, 25 - (at - 6) * 25 / 9f));
        }
    }
}
