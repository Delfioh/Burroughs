using System;

namespace Burroughs.Battle;

/// <summary>
/// La scena della fuga, passo per passo (0x003CA6DC e 0x003CBF10): la telecamera arretra, i nemici diventano neri e, se riesce, svaniscono
/// (0x003CFEB0); se fallisce la telecamera torna di scatto e loro riprendono colore (0x003D044C). Vista in Pocky, riuscita e no.
/// </summary>
public static class Getaway
{
    /// <summary>Le frasi di common.mbm: la prima sempre, la seconda se non riesce.</summary>
    public const int Escaping = 1, Caught = 2;
    /// <summary>Fra il comando e il passo zero: misurato, le icone se ne vanno in quel tempo.</summary>
    public const int Leads = 5;
    /// <summary>Le strisce dello scatto (cam_zoom02) e la frase di chi non ce l'ha fatta.</summary>
    public const int Streaks = 32, Tells = 37;
    /// <summary>Dove non si può scappare: dal comando all'avviso, e dal comando al menu di nuovo aperto. Misurati in Pocky.</summary>
    public const int Refuses = 12, Reopens = 56;
    private const int Backs = 15, Snaps = 35, Homes = 41;

    /// <summary>Quanto dura: 66 passi se riesce, 44 se no.</summary>
    public static int Lasts(bool away) => away ? 66 : 44;

    /// <summary>Di quanto la telecamera sta più indietro, e di quanti gradi vede più largo.</summary>
    public static (float Back, float Wider) Camera(float step, bool away)
    {
        static float Eased(float step, float of) => MathF.Sin(MathF.PI / 2 * Math.Clamp(step / of, 0, 1));
        float so = Eased((away ? step : Math.Min(step, Snaps)) - Backs, 50);
        if (away || step < Snaps) return (6 * so, 8 * so);
        // riparte da zero e va oltre: di quanto era arretrata, più mezza unità (0x003D0510)
        float back = -(6 * so + 0.5f) * Eased(step - Snaps, 6);
        return (back * (1 - Math.Clamp((step - Homes) / 2, 0, 1)), 8 * so * (1 - Eased(step - Snaps, 6)));
    }

    /// <summary>Quanto sono illuminati i nemici: 0 è nero.</summary>
    public static float Light(float step, bool away) => away || step < 30 ? 1 - Math.Clamp((step - 20) / 10, 0, 1) : Math.Clamp((step - 30) / 5, 0, 1);

    /// <summary>Quanto si vedono: neri del tutto, spariscono in due passi (0x0023C4C4).</summary>
    public static float There(float step, bool away) => away ? 1 - Math.Clamp((step - 30) / 2, 0, 1) : 1;
}
