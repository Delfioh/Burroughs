using System.Numerics;

namespace Burroughs.Field;

/// <summary>
/// The camera while the Gauntlet scans a new place (mode 5, 0x002083A0): six legs in a row, measured from Flynn and from where Flynn looks. In
/// only one it slows down on arrival, halving what is left each time; the others go straight.
/// </summary>
public sealed class ScanShot
{
    /// <param name="Aim">Where you look toward: degrees from where Flynn looks, distance and height. The eye the same way.</param>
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

    /// <summary>One step. On reaching the end of a leg one is lost: it serves to prepare the next (0x00282314).</summary>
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
