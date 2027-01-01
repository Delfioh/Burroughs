using System;

namespace Burroughs.Play;

/// <summary>
/// Che cosa dice Burroughs a chi sta fermo (0x001E2AF0; i conti li tiene 0x001FA840 sul campo e 0x002FB94C sulla mappa del mondo). Le frasi sono nove, in fila: chi non ha demoni salta
/// quella sui demoni, tre dipendono da quanto è passato dall'ultimo salvataggio, l'ultima da come sta Flynn.
/// </summary>
public sealed class IdleTalk
{
    public const int Lines = 9;
    /// <summary>La bandiera da cui Burroughs parla.</summary>
    public const int Awake = 22;
    /// <summary>
    /// I passi da fermi prima che parli, e il riposo prima che ricominci a contarli: il riposo scende anche camminando, e finché dura stare fermi non conta. Comincia già carico (0x001A1360).
    /// </summary>
    public const int Patience = 900, Rests = 3600;
    private const int Demons = 1, HalfHour = 5, Hour = 6, TwoHours = 7, Hurt = 8, Minutes = 60;

    private int _still, _rest = Rests;
    /// <summary>La prossima della fila.</summary>
    public int Next { get; set; }

    /// <summary>Un passo passato camminando o da fermi, senza niente che succeda.</summary>
    /// <returns>Se adesso parlerebbe.</returns>
    public bool Step(bool moved)
    {
        if (_rest > 0) _rest--;
        if (moved) { _still = 0; return false; }
        if (_rest > 0 || ++_still <= Patience) return false;
        (_still, _rest) = (0, Rests);
        return true;
    }

    /// <summary>Un evento, il menu, una porta: si ricomincia a contare.</summary>
    public void Stir() => _still = 0;

    /// <param name="saved">I secondi dall'ultimo salvataggio, o niente se non si è mai salvato.</param>
    public int Say(bool alone, int? saved, bool hurt)
    {
        int line = Next;
        if (line == Demons && alone) line++;
        if (line == HalfHour && !(saved is >= 30 * Minutes and <= 60 * Minutes)) line++;
        if (line == Hour && !(saved is >= 60 * Minutes and <= 120 * Minutes)) line++;
        if (line == TwoHours && !(saved >= 120 * Minutes)) line++;
        if (line == Hurt && !hurt) line = 0;
        Next = (line + 1) % Lines;
        return line;
    }
}
