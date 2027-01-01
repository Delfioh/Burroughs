namespace Burroughs.Events;

/// <summary>
/// I titoli di coda: dodici tavole una sotto l'altra che salgono di un punto a passo (0x002CABCC, 0x0030947C). Sulla 3DS passano dallo schermo basso a quello
/// alto; qui lo schermo è uno, e l'altezza la decide chi disegna.
/// </summary>
public sealed class Credits
{
    public const int Tables = 12;
    /// <summary>Quanto dura un velo, e quanto si resta sull'ultima riga.</summary>
    public const int Fade = 60, Holds = 165;

    public enum Phases { Lighting, Rolling, Holding, Dimming, Gone }

    private readonly float _travel;
    private readonly bool _seen;
    private int _since;

    /// <param name="travel">Quanta strada fa la prima tavola prima che l'ultima sia uscita.</param>
    /// <param name="seen">Se si sono già visti una volta: solo allora un tasto li chiude (bandiera 0x565).</param>
    public Credits(float travel, bool seen) => (_travel, _seen) = (travel, seen);

    public Phases Phase { get; private set; }
    /// <summary>Di quanto sono salite.</summary>
    public float Risen { get; private set; }

    /// <summary>Da 0, si vede tutto, a 1, buio.</summary>
    public float Dark => Phase switch
    {
        Phases.Lighting => 1 - _since / (float)Fade,
        Phases.Dimming => _since / (float)Fade,
        Phases.Gone => 1,
        _ => 0,
    };

    public void Press() { if (_seen && Phase == Phases.Rolling) Turn(Phases.Dimming); }

    public void Step()
    {
        _since++;
        switch (Phase)
        {
            case Phases.Lighting when _since >= Fade: Turn(Phases.Rolling); break;
            case Phases.Rolling when Risen > _travel: Turn(Phases.Holding); break;
            case Phases.Rolling: Risen++; break;
            case Phases.Holding when _since > Holds: Turn(Phases.Dimming); break;
            case Phases.Dimming when _since >= Fade: Turn(Phases.Gone); break;
        }
    }

    private void Turn(Phases to) => (Phase, _since) = (to, 0);
}
