using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>Un pezzo del disegno di chi parla, pronto da disegnare.</summary>
/// <param name="Part">Il suo numero, mille per disegno.</param>
/// <param name="At">Quanto spostarlo dal posto suo.</param>
/// <param name="Pivot">Il punto fermo mentre gira o cresce.</param>
/// <param name="Inside">Il posto del ritaglio conta dall'angolo dello schermo; se no, dal punto fermo.</param>
/// <param name="Adds">Si somma a ciò che c'è sotto invece di coprirlo.</param>
public readonly record struct TalkerPiece(int Part, Vector2 At, float Seen, Vector2 Pivot = default, float Wide = 1, float High = 1, float Turn = 0, bool Adds = false, bool Inside = false);

/// <summary>
/// Come si muove il demone che parla da vicino (btlTalkBustUp). Quasi tutti si limitano a galleggiare; una trentina hanno fiamme, aloni,
/// occhi che si accendono: quale modo, lo dice il demone (NKMBaseTable 1, +0xA2). I pezzi sono di 0x0032C630 e 0x00199700, i passi di
/// 0x002063C4, il disegno di 0x00330068.
/// </summary>
public sealed class TalkerPose
{
    private const int Floats = 2;
    private readonly int _kind, _main;
    private readonly SpriteTable _table;
    private readonly Func<int, int> _chance;
    private readonly SpriteMover _body, _second, _third;
    private readonly SpriteMover[] _eyes = Array.Empty<SpriteMover>();
    private readonly bool[] _lit = new bool[4];
    private int _step;
    private bool _here, _leaves;
    private float _wide = 1, _high = 1, _turn;

    /// <param name="number">Il numero del disegno.</param>
    /// <param name="kind">Il modo di muoversi.</param>
    /// <param name="chance">Un numero a caso, da 0 a quello dato escluso.</param>
    public TalkerPose(int number, int kind, SpriteTable table, MotionPack pack, Func<int, int> chance)
    {
        (_kind, _main, _table, _chance) = (kind, number * 1000 + (kind == 8 ? 1 : 0), table, chance);
        (_body, _second, _third) = (new(pack), new(pack), new(pack));
        if (kind == 4) _eyes = Enumerable.Range(0, 4).Select(_ => new SpriteMover(pack)).ToArray();
        _body.Plays(0);
    }

    /// <summary>Se ne va: resta il disegno solo, e svanisce (0x0028C154).</summary>
    public void Leaves()
    {
        if (_leaves) return;
        (_leaves, _here) = (true, false);
        _body.Plays(1);
    }

    /// <summary>È tutto comparso.</summary>
    public bool Here => _here;

    public void Step()
    {
        if (!_here)
        {
            _body.Step();
            if (_body.Rests && !_leaves) { _here = true; Settles(); }
            _step++;
            return;
        }
        if (_kind != 5) _body.Step(); // chi ha gli occhi accesi (23) non galleggia
        switch (_kind)
        {
            case 0 or 1: break;
            case 3: _second.Step(); Breathes(_step % 60); break;
            case 4:
                for (int i = 0; i < 4; i++)
                {
                    if (_lit[i]) { _eyes[i].Step(); if (_eyes[i].Rests) _lit[i] = false; }
                    else if (_step % 10 == 0 && _chance(4) == i) { _eyes[i].Plays(6); _lit[i] = true; }
                }
                break;
            case 8: Turns(_step % 240); break;
            case 5 or 12 or 16: _second.Step(); _third.Step(); break;
            default: _second.Step(); break;
        }
        _step++;
    }

    /// <summary>Finito di comparire, ognuno comincia il suo moto (0x00199700).</summary>
    private void Settles()
    {
        int body = _kind switch { 0 or 5 => -1, 3 => 4, 19 => 19, _ => Floats };
        int second = _kind switch { 2 => 3, 3 => 5, 5 => 7, 6 => 9, 7 => 10, 9 => 11, 10 or 12 or 14 or 16 => Floats, 11 => 12, 13 => 15, 15 => 16, 17 => 17, 18 => 18, _ => -1 };
        int third = _kind switch { 5 => 8, 12 => 13, 16 => 14, _ => -1 };
        if (body >= 0) _body.Plays(body);
        if (second >= 0) _second.Plays(second);
        if (third >= 0) _third.Plays(third);
        for (int i = 0; i < _eyes.Length; i++) _eyes[i].Plays(6); // accesi si parte solo a sorte
    }

    private void Breathes(int n)
    {
        _wide += n switch { < 10 => -0.01f, < 20 => 0, < 30 => -0.005f, < 40 => 0.005f, < 50 => 0, _ => 0.01f };
        _high += n < 30 ? -0.005f : 0.005f;
    }

    /// <summary>Si capovolge: mezzo giro in venti passi, resta così per cento, e si raddrizza.</summary>
    private void Turns(int n) => _turn = n switch
    {
        < 100 => 0,
        < 120 => MathF.Min(3.14f, _turn + 0.3f - 0.015f * (n - 100)),
        < 220 => 3.14f,
        _ => MathF.Min(6.28f, _turn + 0.3f - 0.015f * (n - 220)),
    };

    /// <summary>I pezzi, dal più lontano.</summary>
    public IEnumerable<TalkerPiece> Pieces()
    {
        var at = _body.At;
        var pivot = _kind switch { 3 => Middle(_main), 8 => Between(_main - 1, _main), _ => default };
        var body = new TalkerPiece(_main, at, _body.Seen, pivot, _wide, _high, _turn, Inside: _kind == 3);
        if (!_here)
        {
            yield return body with { Adds = _kind is 12 or 16 };
            yield break;
        }
        TalkerPiece Ring(SpriteMover of, int part, int around) => new(part, of.At, of.Seen, Middle(around), of.Scale, of.Scale, Adds: true);
        switch (_kind)
        {
            case 2 or 17: yield return Ring(_second, _main + 1, _main + 2); yield return body; break;
            case 3: yield return body; yield return body with { At = _second.At, Seen = _second.Seen, Adds = true }; break;
            case 4:
                yield return body;
                for (int i = 0; i < 4; i++) if (_eyes[i].Seen > 0 && Spot(_main + 5 + i) is { } spot) yield return new(_main + 1 + i, at + spot, _eyes[i].Seen, Adds: true);
                break;
            case 5: yield return Ring(_second, _main + 1, _main + 3); yield return body; yield return Ring(_third, _main + 2, _main + 3); break;
            case 6: yield return body; yield return new(_main + 1, at, _second.Seen, Adds: true); break;
            case 15: yield return body; yield return new(_main, at, _second.Seen, Adds: true); break;
            case 7 or 18: yield return body; yield return new(_main + 1, at, _second.Seen, Between(_main, _main + 1), _second.Scale, _second.Scale, Adds: _kind == 7); break;
            case 9 or 11 or 14: yield return body with { Adds = true }; yield return new(_main + 1, at, _second.Seen); break;
            case 10: yield return body; if (_step % 190 is 21 or 23) yield return new(_main + 1, _second.At, 1, Adds: true); break;
            case 12 or 16: yield return body with { Adds = true }; yield return new(_main + 1, _second.At, 1); yield return new(_main + 2, at, _third.Seen, Adds: true); break;
            case 13: yield return body; yield return new(_main + 1, at, _second.Seen); break;
            case 19: yield return new(_main + 1, at, 1, Adds: true); yield return body; break;
            default: yield return body; break;
        }
    }

    private SpritePart? Part(int number) => _table.Numbered(number) is >= 0 and var id ? _table.Parts[id] : null;
    private Vector2? Spot(int part) => Part(part) is { } p ? new(p.OffsetX, p.OffsetY) : null;
    /// <summary>Il centro di un ritaglio (0x00296154).</summary>
    private Vector2 Middle(int part) => Part(part) is { } p ? new Vector2(p.OffsetX, p.OffsetY) + new Vector2((p.Paint?.Width ?? p.Width) / 2, (p.Paint?.Height ?? p.Height) / 2) : default;
    /// <summary>Lo scarto fra due ritagli dello stesso disegno (0x00262448).</summary>
    private Vector2 Between(int first, int second) => (Spot(first) ?? default) - (Spot(second) ?? default);
}
