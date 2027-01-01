using System;
using System.Numerics;

namespace Burroughs.Field;

/// <summary>
/// Il riquadro viola che galleggia accanto a chi cammina avvelenato (0x0020F564, chiamata da 0x001E83FC finché Flynn ha il veleno). Sta a fianco, dalla parte che dice la telecamera; sulla mappa
/// del mondo sta davanti e in alto. Va su e giù, ha quattro disegni, sei passi l'uno, trema con la terra e quando il veleno morde si fa rosso.
/// </summary>
public sealed class Bane
{
    /// <summary>Il passo dell'onda, e quanti passi dura un disegno.</summary>
    private const float Swells = 0.2f;
    private const int Lasts = 6, Pictures = 4;
    private float _swell;
    private int _age;

    /// <summary>Quale dei quattro disegni: in alto a sinistra, in alto a destra, e poi sotto.</summary>
    public int Picture { get; private set; }
    /// <summary>Dove sta, contando da chi cammina.</summary>
    public Vector3 Offset { get; private set; }
    /// <summary>Metà del lato.</summary>
    public float Half { get; private set; }

    /// <param name="angle">Da che parte guarda la telecamera, in gradi.</param>
    /// <param name="near">La telecamera è alla distanza più corta delle tre: allora è più piccolo e più vicino.</param>
    /// <param name="wide">Sulla mappa del mondo.</param>
    /// <param name="shaken">Di quanto trema la terra.</param>
    public void Step(float angle, bool near, bool wide, Vector3 shaken)
    {
        _swell += Swells;
        Picture = ++_age / Lasts % Pictures;
        var (turn, away, up, waves, share) = wide ? (0, 100, 400, 25, 1f) : near ? (130, 30, 150, 2, 0.5f) : (90, 50, 100, 5, 1f);
        Half = wide ? 100 : near ? 8 : 13;
        float to = (angle + turn) * MathF.PI / 180;
        Offset = new Vector3(MathF.Sin(to) * away, up + MathF.Sin(_swell) * waves, MathF.Cos(to) * away) + shaken * share;
    }

    /// <summary>La tinta: bianca, rossa finché la terra trema, e negli ultimi quattro passi torna indietro.</summary>
    /// <param name="left">I passi che mancano alla fine della scossa; niente se non trema.</param>
    public static uint Tint(int? left) => left switch { null => 0xFFFFFFFF, <= 0 => 0xFFF0F0FF, 1 => 0xFFC0C0FF, 2 => 0xFFA0A0FF, 3 => 0xFF7070FF, _ => 0xFF4040FF };
}
