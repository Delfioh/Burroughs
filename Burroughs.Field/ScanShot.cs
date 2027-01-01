using System.Numerics;

namespace Burroughs.Field;

/// <summary>
/// La telecamera mentre il Guanto esamina un posto nuovo (modo 5, 0x002083A0): sei tratti di fila, misurati da Flynn e da dove guarda. In
/// uno solo rallenta arrivando, dimezzando ogni volta ciò che manca; gli altri vanno dritti.
/// </summary>
public sealed class ScanShot
{
    /// <param name="Aim">Verso dove si guarda: gradi da dove guarda Flynn, distanza e altezza. L'occhio allo stesso modo.</param>
    private readonly record struct Leg(int Steps, (float Turn, float Away, float Up) Aim, (float Turn, float Away, float Up) Eye, bool Slows = false);

    private static readonly Leg[] Legs =
    {
        new(30, (0, 300, 120), (-155, 250, 160)),
        new(90, (0, 370, 120), (-155, 200, 160)),
        new(10, (0, 370, 50), (-155, 250, 250)),
        new(80, (0, 370, 50), (-155, 250, 280)),
        new(15, (-15, 350, 140), (-160, 150, 150), Slows: true),
        new(105, (-18, 350, 140), (-165, 120, 150)),
    };

    private readonly Vector3 _from;
    private readonly float _facing;
    private int _leg, _passed;
    private Vector3 _startEye, _startLook;

    public Vector3 Eye { get; private set; }
    public Vector3 Look { get; private set; }
    public bool Over => _leg >= Legs.Length;

    public ScanShot(Vector3 flynn, float facing, Vector3 eye, Vector3 look) => (_from, _facing, Eye, Look, _startEye, _startLook) = (flynn, facing, eye, look, eye, look);

    /// <summary>Un passo. Arrivati in fondo a un tratto se ne perde uno: serve a preparare il prossimo (0x00282314).</summary>
    public void Step()
    {
        if (Over) return;
        var leg = Legs[_leg];
        Vector3 look = At(leg.Aim), eye = At(leg.Eye);
        if (_passed == leg.Steps)
        {
            (Eye, Look, _startEye, _startLook) = (eye, look, eye, look);
            (_leg, _passed) = (_leg + 1, 0);
            return;
        }
        _passed++;
        if (leg.Slows) (Eye, Look) = (Eye + (eye - Eye) / 2, Look + (look - Look) / 2);
        else (Eye, Look) = (Vector3.Lerp(_startEye, eye, _passed / (float)leg.Steps), Vector3.Lerp(_startLook, look, _passed / (float)leg.Steps));
    }

    private Vector3 At((float Turn, float Away, float Up) spot) => _from + Turn.Forward(_facing + spot.Turn) * spot.Away + new Vector3(0, spot.Up, 0);
}
