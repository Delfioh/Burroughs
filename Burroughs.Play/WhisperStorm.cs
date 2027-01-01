using System;
using Burroughs.Battle;

namespace Burroughs.Play;

/// <summary>
/// Ciò che gira attorno a un demone che insegna (WhisperEffect: nasce a 0x002F6734, si muove a 0x00203B98, si disegna a 0x0022404C). Due anelli di scritte che tremano, tre veli che girano
/// piano, e cinque parole che si spostano e cambiano lingua. I numeri dei ritagli sono quelli del foglio "wisp", mille per texture.
/// </summary>
public sealed class WhisperStorm
{
    /// <summary>Un ritaglio attorno al suo centro, sullo schermo di sopra. Gli angoli sono in radianti.</summary>
    public readonly record struct Piece(int Part, float X, float Y, float Scale, float Turn, float Seen);

    private readonly GameRandom _dice;
    private readonly float[] _ring = new float[2];
    private readonly (float X, float Y)[] _shakes = new (float, float)[2];
    private float _slow, _third;
    private readonly (int Way, int Blink, int Word, int Tick)[] _roams = new (int, int, int, int)[5];
    private int _age;
    private bool _closes;

    public float Seen { get; private set; } = 1;
    public bool Gone => Seen <= 0;

    public WhisperStorm(GameRandom dice)
    {
        _dice = dice;
        for (int i = 0; i < 2; i++) _ring[i] = dice.UpTo(255);
        for (int i = 0; i < 5; i++) _roams[i].Word = dice.UpTo(Words[i].Length - 1);
    }

    /// <summary>Finisce: ogni passo ne resta il settanta per cento (0x0020414C).</summary>
    public void Close() => _closes = true;

    private static readonly float[] Spins = { 0.1659259f, 0.1066667f };
    private const int Opens = 28, Grows = 328, Settles = 828;

    // Da 0x0044DC68: dove passa ogni parola {passo, x, y, grandezza}, quando si vede {fino a, sì o no}, e quali parole sono.
    private static readonly (int At, float X, float Y, float Scale)[][] Ways =
    {
        new[] { (0, 267f, 102f, 1.2f), (34, 302f, 67f, 1.5f), (89, 345f, 47f, 1.8f) },
        new[] { (0, 145f, 150f, 1.2f), (40, 110f, 140f, 1.5f), (94, 50f, 130f, 1.8f) },
        new[] { (0, 179f, 119f, 1.5f), (78, 128f, 100f, 1.8f), (168, 94f, 80f, 2.1f) },
        new[] { (0, 225f, 145f, 1.2f), (30, 280f, 160f, 1.5f), (58, 327f, 150f, 2.8f) },
        new[] { (0, 215f, 121f, 1.5f), (50, 220f, 98f, 1.8f), (98, 205f, 70f, 1.9f) },
    };
    private static readonly (int Dark, int Lit)[] Blinks = { (19, 44), (16, 41), (58, 78), (13, 28), (23, 48) };
    private static readonly int[][] Words =
    {
        new[] { 4002, 4007, 4006, 4010, 4015, 4003, 4008, 4020, 4008, 4003, 4015, 4010, 4006, 4007 },
        new[] { 4009, 4019, 4018, 4012, 4021, 4016, 4017, 4001, 4017, 4016, 4021, 4012, 4018, 4019 },
        new[] { 4022, 4014, 4013, 4011, 4001, 4005, 4001, 4011, 4013, 4014 },
        new[] { 4017, 4000, 4013, 4022, 4007, 4020, 4007, 4022, 4013, 4000 },
        new[] { 4022, 4012, 4015, 4010, 4009, 4001, 4019, 4002, 4019, 4001, 4009, 4010, 4015, 4012 },
    };
    private const int WordLasts = 4;

    public void Step()
    {
        if (Gone) return;
        _age++;
        for (int i = 0; i < 2; i++)
        {
            if (_age % 3 == 0) _shakes[i] = (200 + (Chance() - 0.5f) * 10, 128 + (Chance() - 0.5f) * 10);
            _ring[i] = Turned(_ring[i] + Spins[i]);
        }
        if (_age >= Opens) _slow = Turned(_slow + 0.02844445f); // il primo velo si muove solo quando è pieno
        _third = Turned(_third + 0.09756097f);
        for (int i = 0; i < 5; i++)
        {
            var (way, blink, word, tick) = _roams[i];
            if (++way >= Ways[i][2].At) way -= Ways[i][2].At;
            if (++blink >= Blinks[i].Lit) blink -= Blinks[i].Lit;
            if (blink >= Blinks[i].Dark && ++tick >= WordLasts) (tick, word) = (0, (word + 1) % Words[i].Length);
            _roams[i] = (way, blink, word, tick);
        }
        if (_closes && (Seen *= 0.7f) < 0.01f) Seen = 0;

        float Chance() => _dice.UpTo(65535) / 65536f;
        static float Turned(float at) => at > 256 ? at - 256 : at;
    }

    private const float Unit = MathF.PI / 128;

    /// <summary>I due anelli, che si sommano a ciò che coprono. Il primo è quello più carico.</summary>
    public Piece Ring(int i)
    {
        float scale = i == 0 ? _age >= 300 ? 1.9f : 1.7f + 0.2f * _age / 300 : _age >= 300 ? 1.75f : 1.55f + 0.25f * _age / 300;
        return new(i == 0 ? 3000 : 2000, _shakes[i].X, _shakes[i].Y, scale, _ring[i] * Unit, Math.Min(1, _age / 20f) * Seen);
    }

    /// <summary>
    /// I tre veli sopra agli anelli. Aperti i primi due, il gioco toglie i ventotto passi dopo aver moltiplicato e non prima (0x00204040, 0x00204070): la luce del primo fa un gradino, e la grandezza del secondo
    /// riparte da poco meno di cinque. È così.
    /// </summary>
    public Piece Veil(int i)
    {
        float late = Math.Clamp((_age - Opens) / (float)(Grows - Opens), 0, 1), early = Math.Min(1, _age / (float)Opens);
        var (part, scale, turn, seen) = i switch
        {
            0 => (0, _age < Opens ? 2.6f + 0.4f * early : 3 + 0.3f * late, _slow, _age < Opens ? 0.86f * early : _age >= Grows ? 0.45f : 0.86f - (0.41f * _age - Opens) / (Grows - Opens)),
            1 => (0, _age < Opens ? 1.8f + 0.2f * early : _age >= Grows ? 5.5f : 5 + (0.5f * _age - Opens) / (Grows - Opens), 0f, _age < Opens ? 0 : 0.5f),
            _ => (1000, 2.6f - 0.15f * Math.Min(1, _age / (float)Settles), _third, Math.Clamp((_age - Opens) / 24f, 0, 0.5f)),
        };
        return new(part, 200, 128, scale, turn * Unit, seen * Seen);
    }

    /// <summary>Le parole, davanti a tutto; niente se in quel momento è spenta.</summary>
    public Piece? Word(int i)
    {
        var (n, blink, word, _) = _roams[i];
        if (blink < Blinks[i].Dark || Gone) return null;
        var (from, to) = n < Ways[i][1].At ? (Ways[i][0], Ways[i][1]) : (Ways[i][1], Ways[i][2]);
        float done = (n - from.At) / (float)(to.At - from.At);
        return new(Words[i][word], from.X + (to.X - from.X) * done, from.Y + (to.Y - from.Y) * done, from.Scale + (to.Scale - from.Scale) * done, 0, Seen);
    }
}
