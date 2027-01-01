using System;

namespace Burroughs.Events;

/// <summary>
/// Flynn in piedi accanto alla sua scheda, in Equip, sui salvataggi e dal fabbro: la levetta in su e in giù lo avvicina e lo allontana, a destra e a sinistra lo gira,
/// Start lo fa muovere (0x0018FECC nel menu, 0x00254890 e 0x00297850 dal fabbro). Chiusa la pagina torna com'era.
/// </summary>
public sealed class Posing
{
    private const float Least = 0.012f, Grows = 0.0005f, Rises = 0.08f;
    /// <summary>Da 0,012 finché non passa 0,03: sommando in virgola mobile il gioco fa un passo in più.</summary>
    public const int Nearest = 37;
    private const int Turns = 5, Round = 360, Facing = 350;
    /// <summary>Fermo, di corsa e al passo, tutti e tre in tondo (0x00407CA4 e 0x00402930).</summary>
    private static readonly int[] Clips = { 0, 2, 18 };
    private int _near, _clip;

    public float Scale => Least + Grows * _near;
    /// <summary>Quanto sale la telecamera avvicinandosi, perché resti in vista il viso (0x00295010).</summary>
    public float Lift => Rises * _near;
    public int Turn { get; private set; } = Facing;
    public int Clip => Clips[_clip];

    /// <param name="across">1 a destra, -1 a sinistra.</param>
    /// <param name="up">1 in su, -1 in giù.</param>
    public void Step(int across, int up)
    {
        _near = Math.Clamp(_near + up, 0, Nearest);
        Turn += Turns * across;
        if (Turn > Round) Turn -= Round; else if (Turn < 0) Turn += Round;
    }

    public void Next() => _clip = (_clip + 1) % Clips.Length;
    public void Rest() => (_near, _clip, Turn) = (0, 0, Facing);
}
