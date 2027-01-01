using System;

namespace Burroughs.Events;

/// <summary>
/// La striscia "info" in fondo allo schermo (0x0011B1BC; la apre 0x0027E9E4, la chiude 0x00295E48). Sale da sotto in otto passi e scende in quattro (moti a 0x00403AA8). Quanto resta lo dice chi la
/// apre: di solito trenta passi.
/// </summary>
public sealed class InfoStrip
{
    /// <summary>Quanto resta di solito (0x0027EA10), e per chi vuole che non se ne vada da sola.</summary>
    public const int Usual = 30, Stays = -1;
    /// <summary>Quando parla Burroughs sulla mappa: conta da quando si apre, non da quando è ferma (0x001E813C). E la scritta entra da destra, rallentando (misurato, passo per passo).</summary>
    public const int Spoken = 90;
    private const int FarRight = 320;
    private bool _runs, _asks;
    private int _since;
    /// <summary>Quanto la scritta è più a destra del suo posto.</summary>
    public int Shift
    {
        get
        {
            if (!_runs || _stage == Stage.Leaves) return 0;
            int n = _stage == Stage.Holds ? _step - 1 : 0; // ogni passo ne toglie cinque di meno: 55, 50, 45...
            return Math.Max(0, FarRight - (n > 10 ? FarRight : n * 55 - 5 * n * (n - 1) / 2));
        }
    }
    private const int Rises = 8, Falls = 4, Below = 64;
    private enum Stage { Closed, Opens, Holds, Leaves }
    private Stage _stage;
    private int _step;

    public bool Open => _stage != Stage.Closed;
    /// <summary>Da quanti passi è ferma al suo posto.</summary>
    public int Held => _stage == Stage.Holds ? _step : 0;
    public int Lasts { get; private set; }
    /// <summary>Quanto è più in basso del suo posto.</summary>
    public int Drop => _stage switch { Stage.Opens => Below - Below / Rises * Math.Min(_step, Rises), Stage.Holds => 0, Stage.Leaves => Below / Falls * Math.Min(_step, Falls), _ => Below };

    public void Show(int lasts = Usual) => (_stage, _step, Lasts, _runs, _asks, _since) = (Stage.Opens, 0, lasts, false, false, 0);
    public void Speak() { Show(Stays); _runs = true; }
    /// <summary>La domanda della città: entra allo stesso modo, e resta finché non si sceglie.</summary>
    public void Ask() { Speak(); _asks = true; }
    public void Close() { if (_stage is Stage.Opens or Stage.Holds) (_stage, _step) = (Stage.Leaves, 0); }
    /// <summary>Via di colpo.</summary>
    public void Drown() => (_stage, _step) = (Stage.Closed, 0);

    public void Step()
    {
        if (_stage == Stage.Closed) return;
        if (_stage == Stage.Holds && Lasts >= 0 && _step > Lasts) { Close(); return; }
        if (_runs && !_asks && _stage != Stage.Leaves && ++_since > Spoken) { Close(); return; }
        _step++;
        if (_stage == Stage.Opens && _step > Rises) (_stage, _step) = (Stage.Holds, 1);
        else if (_stage == Stage.Leaves && _step > Falls) Drown();
    }
}
