namespace Burroughs.Events;

/// <summary>
/// The end credits: twelve plates one below the other, rising one point per step (0x002CABCC, 0x0030947C). On the 3DS they move from the bottom screen to the
/// top one; here there is one screen, and whoever draws decides the height.
/// </summary>
public sealed class Credits
{
    public const int Tables = 12;
    /// <summary>How long a fade lasts, and how long it stays on the last line.</summary>
    public const int Fade = 60, Holds = 165;

    public enum Phases { Lighting, Rolling, Holding, Dimming, Gone }

    private readonly float _travel;
    private readonly bool _seen;
    private int _since;

    /// <param name="travel">How far the first plate goes before the last one has left.</param>
    /// <param name="seen">Whether they have already been seen once: only then does a button close them (flag 0x565).</param>
    public Credits(float travel, bool seen) => (_travel, _seen) = (travel, seen);

    public Phases Phase { get; private set; }
    /// <summary>How far they have risen.</summary>
    public float Risen { get; private set; }

    /// <summary>From 0, fully visible, to 1, dark.</summary>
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
