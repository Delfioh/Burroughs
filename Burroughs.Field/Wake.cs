using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>
/// K-SPHRE (genere 15; 0x0021A610): particelle che girano su una sfera e si lasciano dietro un nastro, ognuna con in testa un altro effetto, piccolo. Nel secondo lampo dei terminali sono scie
/// bianche orlate di rosso, con due scintille rosa a passo.
/// </summary>
public sealed class Wake
{
    // I posti nei dati: quanto è lungo il nastro, da che passo parte la testa, i quattro colori, la misura della testa; da qui in poi, gli stessi campi di P-SPHRE.
    private const int Length = 0, Timing = 4, Heart = 8, Rim = 0xC, HeartEnd = 0x10, RimEnd = 0x14, HeadScale = 0x18, Grains = 0x1C;
    /// <summary>La testa è un decimo di quanto dice il file (0x0021A9D0).</summary>
    private const float HeadShare = 0.1f;
    /// <summary>La punta che chiude il nastro davanti: quanto di lato e quanto avanti, in larghezze (0x002FA75C).</summary>
    private static readonly (float Side, float Ahead)[] Tip = { (1, 0), (1.3f * 2 / 3, 2 / 3f), (1.7f / 3, 4 / 3f), (0, 1.7f), (-1.7f / 3, 4 / 3f), (-1.3f * 2 / 3, 2 / 3f), (-1, 0) };

    private readonly FlashNode _node;
    private readonly Plume _lead;
    private readonly List<Vector3>[] _trails;
    private readonly Plume?[] _heads;
    private readonly Func<float> _dice;
    private readonly int _long;
    private int _steps;

    public Wake(FlashNode node, Func<float> dice)
    {
        (_node, _dice, _long) = (node, dice, node.Whole(Length));
        _lead = new Plume(PlumeSheet.Read(node with { Kind = FlashKind.Orbit, Data = node.Data[Grains..] }), node.At, dice);
        _trails = Enumerable.Range(0, _lead.Room).Select(_ => new List<Vector3>()).ToArray();
        _heads = new Plume?[_lead.Room];
    }

    public bool Over => _lead.Over;
    public bool Glows => _lead.Sheet.Glows;
    public bool Deep => _lead.Sheet.Deep;
    /// <summary>Le teste di chi è ancora in volo, con l'immagine che usano.</summary>
    public IEnumerable<(FlashNode Node, Plume Plume)> Heads => _node.Inner == null ? Array.Empty<(FlashNode, Plume)>()
        : _lead.Seen.Select(m => _heads[m.Slot]).OfType<Plume>().Select(h => (_node.Inner, h));

    public void Step(List<FlashPoint> into)
    {
        _lead.Step();
        _steps++;
        foreach (var m in _lead.Seen)
        {
            var trail = _trails[m.Slot];
            // Appena nata il suo posto non conta ancora (0x0021AAD8).
            if (m.Age == 0) { trail.Clear(); _heads[m.Slot] = null; }
            else trail.Insert(0, m.At);
            if (trail.Count > _long + 1) trail.RemoveAt(_long + 1);
            Ribbon(trail, m, into);
            if (_node.Inner == null || _steps < _node.Whole(Timing)) continue;
            var head = _heads[m.Slot] ??= new Plume(PlumeSheet.Read(_node.Inner), m.At, _dice);
            (head.At, head.Zoom, head.Tint) = (m.At, m.Size * _node.Real(HeadScale) * HeadShare, new Vector4(m.R, m.G, m.B, m.A) / 255);
            head.Step();
        }
    }

    /// <summary>
    /// Il nastro (0x002F9F54): tre punti per anello, il largo sempre lungo l'alto del mondo, più stretto verso la coda; i colori vanno da un capo all'altro (0x003053C4).
    /// Il gioco potrebbe torcerlo secondo una direzione, che però resta sempre a zero.
    /// </summary>
    private void Ribbon(List<Vector3> trail, in Mote m, List<FlashPoint> into)
    {
        int n = trail.Count;
        if (n < 2) return;
        var own = new Vector4(m.R, m.G, m.B, m.A) / 255;
        float size = m.Size;
        (Vector4 Heart, Vector4 Rim) Hues(int i)
        {
            float t = i / (float)(_long + 1);
            return (Vector4.Lerp(_node.Colour(Heart), _node.Colour(HeartEnd), t) * own, Vector4.Lerp(_node.Colour(Rim), _node.Colour(RimEnd), t) * own);
        }
        Vector3 Side(int i) => i == n - 1 ? default : Vector3.UnitY * (size * (n - i) / _long);
        void Put(Vector3 at, Vector4 colour) => into.Add(new(at, default, colour));
        for (int i = 0; i < n - 1; i++)
        {
            var (near, far) = (Hues(i), Hues(i + 1));
            foreach (int way in stackalloc[] { 1, -1 })
            {
                Vector3 a = trail[i] + Side(i) * way, b = trail[i + 1] + Side(i + 1) * way;
                Put(trail[i], near.Heart); Put(a, near.Rim); Put(trail[i + 1], far.Heart);
                Put(a, near.Rim); Put(b, far.Rim); Put(trail[i + 1], far.Heart);
            }
        }
        var back = trail[1] - trail[0];
        var ahead = back.Length() > 0 ? Vector3.Normalize(-back) * Side(0).Length() : default;
        var (heart, rim) = Hues(0);
        Vector3 Round(int k) => trail[0] + Side(0) * Tip[k].Side + ahead * Tip[k].Ahead;
        for (int k = 0; k < Tip.Length - 1; k++) { Put(trail[0], heart); Put(Round(k), rim); Put(Round(k + 1), rim); }
    }
}
