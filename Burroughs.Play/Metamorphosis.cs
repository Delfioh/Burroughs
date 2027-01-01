using System;

namespace Burroughs.Play;

/// <summary>
/// La luce con cui un demone si trasforma (stato 12 dei risultati, 0x00216D68): un'onda verde sale da sotto in otto passi, poi tutto diventa bianco, e sotto il bianco cambia il demone. Le durate
/// sono il moto 7 della schermata (0x003B7D78): 8 passi per comparire, 10 fermo, 30 per svanire. Misurato in Pocky: 58 passi in tutto.
/// </summary>
public static class Metamorphosis
{
    public const int Swaps = 16, Lasts = 58;
    private const int Whitens = 8, Comes = 8, Stays = 10, Goes = 30, High = 240, Climbs = 30;

    /// <summary>Dove sta il bordo sfumato dell'onda: sotto di lui è tutto verde. Niente quando il bianco l'ha coperta.</summary>
    public static float? Wave(int step) => step is < 1 or >= Swaps ? null : Math.Max(-High, -Climbs * step);

    /// <summary>Quanto è bianco lo schermo.</summary>
    public static float White(int step) => step - Whitens is var n && n <= 0 ? 0 : n <= Comes ? n / (float)Comes : n <= Comes + Stays ? 1 : Math.Max(0, 1 - (n - Comes - Stays) / (float)Goes);
}
