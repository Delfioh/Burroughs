using System;
using System.Collections.Generic;
using System.Linq;

namespace Touch;

/// <summary>I tasti di un joypad che si possono mettere sullo schermo.</summary>
public enum PadKey { A, B, X, Y, L, R, Start, Select, Up, Down, Left, Right }

/// <summary>Che cosa può stare sotto un dito: un tasto, la croce, le due levette (<see cref="Look"/> è la destra).</summary>
public enum PadPart { Stick, Look, Cross, A, B, X, Y, L, R, Start, Select }

/// <summary>Un pezzo del controller. Le misure sono in altezze dello schermo, dal lato scelto e dal basso: così un telefono lungo non allontana i pollici.</summary>
public readonly record struct PadPiece(PadPart Part, bool Right, float Across, float Up, float Radius);

/// <summary>Un pezzo al suo posto, in punti dello schermo.</summary>
public readonly record struct PadPlace(PadPart Part, float X, float Y, float Radius);

/// <summary>Quanto togliere a ogni lato per tacca e angoli.</summary>
public readonly record struct PadInsets(float Left, float Top, float Right, float Bottom);

/// <summary>
/// La logica di un controller a schermo: quali dita stanno su che cosa, e quali tasti ne vengono fuori. Non conosce nessun motore e nessun gioco.
/// Un dito resta sul pezzo che ha preso anche se scivola fuori; sulla croce può passare da una direzione all'altra senza alzarsi.
/// </summary>
public sealed class TouchBoard
{
    /// <summary>Quanto si può mancare un pezzo, in raggi.</summary>
    private const float Slack = 1.3f;
    /// <summary>Il centro morto di levetta e croce, in raggi.</summary>
    private const float Dead = 0.18f, Hub = 0.25f;

    private sealed class Finger { public PadPart Part; public float X, Y, FromX, FromY; }

    private readonly Dictionary<int, Finger> _fingers = new();
    private readonly HashSet<PadKey> _told = new();
    private (float X, float Y) _leant, _looked;
    private IReadOnlyList<PadPiece> _pieces = Array.Empty<PadPiece>();
    private float _width = 1, _height = 1, _scale = 1;
    private PadInsets _insets;

    public IReadOnlyList<PadPlace> Places { get; private set; } = Array.Empty<PadPlace>();

    /// <summary>La levetta, da -1 a 1; in giù è positivo, come sugli assi dei joypad.</summary>
    public (float X, float Y) Stick { get; private set; }

    /// <summary>La levetta destra. Il suo centro è dove si posa il dito: per guardarsi intorno conta il gesto, non il punto.</summary>
    public (float X, float Y) Look { get; private set; }

    /// <summary>I tasti tenuti, qualunque sia il dito.</summary>
    public IReadOnlySet<PadKey> Held { get; private set; } = new HashSet<PadKey>();

    public void Arrange(float width, float height, PadInsets insets = default, float scale = 1)
    {
        (_width, _height, _insets, _scale) = (width, height, insets, scale);
        Settle();
    }

    /// <summary>Cambia i pezzi. Un dito su un pezzo che non c'è più è come alzato, gli altri restano.</summary>
    public void Use(IReadOnlyList<PadPiece> pieces)
    {
        _pieces = pieces;
        Settle();
    }

    /// <summary>Un dito tocca. Falso se lì non c'è niente: il tocco è di qualcun altro.</summary>
    public bool Down(int finger, float x, float y)
    {
        _fingers.Remove(finger);
        var near = Places.Where(p => Away(p, x, y) <= Slack).OrderBy(p => Away(p, x, y)).ToArray();
        if (near.Length > 0) _fingers[finger] = new Finger { Part = near[0].Part, X = x, Y = y, FromX = x, FromY = y };
        Weigh();
        return near.Length > 0;
    }

    public bool Move(int finger, float x, float y)
    {
        if (!_fingers.TryGetValue(finger, out var one)) return false;
        (one.X, one.Y) = (x, y);
        Weigh();
        return true;
    }

    public bool Up(int finger)
    {
        bool ours = _fingers.Remove(finger);
        Weigh();
        return ours;
    }

    /// <summary>Tutte le dita via: il telefono ha perso il fuoco, o il controller sparisce.</summary>
    public void Clear()
    {
        _fingers.Clear();
        Weigh();
    }

    /// <summary>Che cosa è cambiato dall'ultima volta: prima i tasti lasciati, poi quelli premuti.</summary>
    public (IReadOnlyList<(PadKey Key, bool Pressed)> Keys, bool Leans) Changes()
    {
        var keys = _told.Except(Held).Select(k => (k, false)).Concat(Held.Except(_told).Select(k => (k, true))).ToArray();
        _told.Clear();
        _told.UnionWith(Held);
        bool leans = _leant != Stick || _looked != Look;
        (_leant, _looked) = (Stick, Look);
        return (keys, leans);
    }

    private static float Away(PadPlace p, float x, float y) => MathF.Sqrt((x - p.X) * (x - p.X) + (y - p.Y) * (y - p.Y)) / p.Radius;

    private void Settle()
    {
        float left = _insets.Left, right = _width - _insets.Right, top = _insets.Top, bottom = _height - _insets.Bottom, unit = (bottom - top) * _scale;
        Places = _pieces.Select(p =>
        {
            float r = p.Radius * unit, x = p.Right ? right - p.Across * unit : left + p.Across * unit, y = bottom - p.Up * unit;
            return new PadPlace(p.Part, Within(x, left + r, right - r), Within(y, top + r, bottom - r), r); // ingrandendo, niente esce
        }).ToArray();
        foreach (int gone in _fingers.Where(f => Places.All(p => p.Part != f.Value.Part)).Select(f => f.Key).ToArray()) _fingers.Remove(gone);
        Weigh();
    }

    private static float Within(float v, float low, float high) => low > high ? (low + high) / 2 : Math.Clamp(v, low, high);

    private void Weigh()
    {
        var held = new HashSet<PadKey>();
        var (stick, look) = ((X: 0f, Y: 0f), (X: 0f, Y: 0f));
        foreach (var f in _fingers.Values)
        {
            var place = Places.First(p => p.Part == f.Part);
            bool looks = f.Part == PadPart.Look;
            float x = (f.X - (looks ? f.FromX : place.X)) / place.Radius, y = (f.Y - (looks ? f.FromY : place.Y)) / place.Radius, far = MathF.Sqrt(x * x + y * y);
            if (f.Part is PadPart.Stick or PadPart.Look)
            {
                if (far <= Dead) continue;
                float push = Math.Min(1, (far - Dead) / (1 - Dead)) / far;
                if (looks) look = (x * push, y * push); else stick = (x * push, y * push);
            }
            else if (f.Part == PadPart.Cross)
            {
                if (far > Hub) held.Add(MathF.Abs(x) > MathF.Abs(y) ? x > 0 ? PadKey.Right : PadKey.Left : y > 0 ? PadKey.Down : PadKey.Up);
            }
            else held.Add(Enum.Parse<PadKey>(f.Part.ToString()));
        }
        (Held, Stick, Look) = (held, stick, look);
    }
}
