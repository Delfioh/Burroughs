namespace Burroughs.Field;

/// <summary>
/// Quanti punti dare al mondo in 3D perché i fotogrammi arrivino in tempo. Si guarda quanto dura in media un fotogramma, un gruppo alla volta: finché è troppo si scende. Arrivati in fondo si prova una volta il
/// pieno: se dura uguale a mancare è altro, e si resta lì; se no si torna in fondo. Il confronto si fa solo così, fra due gruppi di fila: mentre si scende la scena cambia (si apre un menu, arriva qualcuno), e
/// fino alla 0.1.13 bastava quello per credere che scendere non servisse e restare al pieno mezzo minuto. Quando si sta comodi si prova a risalire, sempre più di rado se poi non regge.
/// </summary>
public sealed class Sharpness
{
    private static readonly float[] Sizes = { 1, 0.85f, 0.7f, 0.6f, 0.5f };
    private const double Late = 1.04, Useless = 0.97, Spare = 0.92;
    private const int Rests = 30, Patient = 12, Longest = 192;

    private int _step, _rest, _calm, _wait = Patient;
    private double _bottom;
    private bool _climbs, _asks, _judged;

    public float Size => Sizes[_step];

    /// <param name="start">Da dove si comincia: quanto reggeva l'ultima volta, qui o altrove. Partire sempre dal pieno costava qualche secondo lento a ogni avvio.</param>
    public Sharpness(float start = 1) =>
        (_step, _judged) = (System.Math.Max(0, System.Array.FindLastIndex(Sizes, s => s >= start - 0.01f)), start < 1);

    /// <param name="mean">La durata media di un fotogramma del gruppo appena finito.</param>
    /// <param name="aim">Quella che si vorrebbe.</param>
    /// <param name="plain">Lo schermo va più svelto di quanto si vorrebbe: allora la durata dice anche quanto avanza, e non si prova a salire per niente.</param>
    public float Next(double mean, double aim, bool plain = false)
    {
        if (_asks)
        {
            _asks = false;
            if (mean * Useless <= _bottom) _rest = Rests; else (_step, _judged) = (Sizes.Length - 1, true);
            return Size;
        }
        if (mean <= aim * Late)
        {
            _climbs = false;
            if (plain && mean > aim * Spare) _calm = 0;
            else if (_step > 0 && ++_calm >= _wait) (_step, _calm, _climbs) = (_step - 1, 0, true);
            return Size;
        }
        _calm = 0;
        if (_climbs) (_step, _climbs, _wait) = (_step + 1, false, System.Math.Min(_wait * 2, Longest)); // non regge: si torna dov'era
        else if (_rest > 0) _rest--;
        else if (_step < Sizes.Length - 1) _step = System.Math.Min(_step + (mean > aim * 1.4 ? 3 : mean > aim * 1.2 ? 2 : 1), Sizes.Length - 1);
        else if (!_judged) (_asks, _bottom, _step) = (true, mean, 0);
        return Size;
    }
}
