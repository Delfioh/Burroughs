using System;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>Un punto della curva con cui un effetto colora la scena: quale dei <see cref="SceneTint.Colors"/>, e a che passo.</summary>
public readonly record struct TintKey(int Color, int At);

/// <summary>
/// Il colore che prende il fondale durante un'azione: la luce d'ambiente della scena, che ferma vale mezzo. Le figure non la sentono.
/// La muove la coda del file dell'effetto (0x001C2A48 comincia, 0x002009C0 va avanti, 0x00221B18 lascia), sessanta passi al secondo come gli effetti.
/// </summary>
public sealed class SceneTint
{
    private const int FadesIn = 10;
    public static readonly Vector3 Still = new(0.5f);

    /// <summary>normal, agi, bufu, zio, zan, megido, mudo, hama, phyA, phyB, phyC, dia, bufA, bufB: i nomi sono del gioco (0x00433A70, i valori da 0x003ECDAC).</summary>
    public static readonly Vector3[] Colors =
    {
        Still, new(0.46f, 0.33f, 0.39f), new(0.18f, 0.41f, 0.48f), new(0.11f, 0.22f, 0.43f), new(0.22f, 0.36f, 0.13f), new(0.48f, 0.36f, 0.47f), new(0.36f, 0.28f, 0.26f),
        new(0.62f, 0.64f, 0.54f), new(0.54f, 0.4f, 0.3f), new(0.6f, 0.45f, 0.3f), new(0.5f, 0.64f, 0.5f), new(0.4f, 0.55f, 0.45f), new(0.25f, 0.6f, 0.5f), new(0.6f, 0.3f, 0.5f),
    };

    private enum Phase { None, Moving, Held, Leaving }

    private Phase _phase;
    private TintKey[] _keys = Array.Empty<TintKey>();
    private Vector3 _step, _goal;
    private int _key, _wait, _lasts, _age, _ends;
    private bool _taken;

    public Vector3 Color { get; private set; } = Still;

    /// <summary>Si apre un effetto. In un'azione conta solo il primo che ha una curva (0x003D9C18).</summary>
    public void Begin(EffectFile file)
    {
        if (_taken || file.Tint.Length == 0 || file.Tint[^1].At <= 0) return;
        _taken = true;
        _keys = file.Tint;
        // chi arriva mentre un'altra tinta se ne va riparte da dov'è: il conto dei passi resta quello
        if (_phase == Phase.None) (_age, Color) = (0, Of(_keys[0]));
        (_phase, _key, _wait, _lasts, _ends) = (Phase.Moving, 0, 0, 0, _age + _keys[^1].At);
        Next();
    }

    /// <summary>L'azione è finita: si torna alla luce di sempre in dieci passi, contati però dalla fine della curva. Chi è rimasto fermo più a lungo ci torna di colpo.</summary>
    public void Leave()
    {
        if (!_taken) return;
        _taken = false;
        (_phase, _step) = (Phase.Leaving, (Still - Color) * 0.1f);
    }

    public void Forget() => (_phase, _taken, Color) = (Phase.None, false, Still);

    public void Step()
    {
        if (_phase == Phase.Moving)
        {
            if (_key >= _keys.Length) Color = Still;
            else if (++_wait > _lasts) { _wait = 0; Next(); } // qui il colore non si muove
            else Color = Toward(Color, _step, _goal);
            if (_age >= _ends) _phase = Phase.Held;
        }
        else if (_phase == Phase.Leaving)
        {
            Color = Toward(Color, _step, Still);
            if (_age >= _ends + FadesIn) Forget();
        }
        _age++;
    }

    /// <summary>La prossima chiave che viene dopo questa: quelle con lo stesso tempo si saltano (0x001EDFB4).</summary>
    private void Next()
    {
        if (_key == _keys.Length - 1) { _key++; return; }
        for (int next = _key + 1; next < _keys.Length; next++)
        {
            _lasts = _keys[next].At - _keys[_key].At;
            if (_lasts <= 0) continue;
            _goal = Of(_keys[next]);
            _step = (_goal - Of(_keys[_key])) / _lasts;
            _key = next;
            return;
        }
    }

    private static Vector3 Of(TintKey key) => Colors[key.Color < Colors.Length ? key.Color : 0];

    private static Vector3 Toward(Vector3 now, Vector3 step, Vector3 goal)
    {
        static float One(float now, float step, float goal) => step < 0 ? Math.Max(now + step, goal) : Math.Min(now + step, goal);
        return new Vector3(One(now.X, step.X, goal.X), One(now.Y, step.Y, goal.Y), One(now.Z, step.Z, goal.Z));
    }
}
