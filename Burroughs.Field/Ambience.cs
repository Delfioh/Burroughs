using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>
/// Un rumore posato su una mappa: torce, acqua, vento (map/all/MapObjTable.tbb, tabella 4, 12 byte). Con <see cref="Near"/> suona solo quando ci si avvicina;
/// gli altri partono con la zona (0x001B48C0).
/// </summary>
public sealed record Murmur(int Map, int Part, Vector3 At, int Sound, bool Near)
{
    private const int First = 0x260;

    public static IEnumerable<Murmur> ReadAll(TbcrFile table)
    {
        var rows = table.Tables[4];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i).ToArray();
            if (r[0] == 0xFF) continue;
            int sound = BitConverter.ToInt32(r, 8);
            yield return new Murmur(r[0], r[1], new Vector3(BitConverter.ToInt16(r, 2), BitConverter.ToInt16(r, 4), BitConverter.ToInt16(r, 6)), First + sound, sound != 0);
        }
        // Questi cinque il gioco li ha scritti nel codice, non nella tabella: Naraku, zona 5.
        yield return new Murmur(10, 5, new Vector3(330, -400, 2650), 0x264, true);
        yield return new Murmur(10, 5, new Vector3(-1500, -400, 2750), 0x264, true);
        yield return new Murmur(10, 5, new Vector3(1600, -400, 900), 0x263, true);
        yield return new Murmur(10, 5, new Vector3(-4700, -400, 1600), 0x263, true);
        yield return new Murmur(10, 5, new Vector3(-800, 0, -2100), 0x263, true);
    }

    /// <summary>Entro quanto comincia, suono per suono (0x00448C38).</summary>
    private static readonly float[] Reaches = { 2000, 2500, 1500, 3000, 2000, 1500, 2500, 2500 };
    public float Reach => Sound - First is >= 0 and var i && i < Reaches.Length ? Reaches[i] : 0;
}

/// <summary>I rumori della zona in cui si è (0x001D35D0, un giro a passo). Chi li fa sentire sta fuori: qui si dice solo quali.</summary>
public sealed class Ambience
{
    /// <summary>Quanti ne tiene la lista, quanti ne suonano insieme, quanto più in là si spengono, e dopo quanti passi di silenzio ricominciano.</summary>
    public const int Most = 32, Voices = 16, Beyond = 50, Silence = 8;
    /// <summary>Pieno fino a 200, poi si dimezza ogni 800: 0x00105EA0, con la regola dell'archivio dei suoni (curva 1, rapporto 0,5).</summary>
    public const float Full = 200, Halves = 800;

    private sealed class Place { public Murmur What = null!; public bool On; public int Still; }
    private readonly Place[] _all;
    private bool _hushed;

    public Ambience(IEnumerable<Murmur> here) => _all = here.Take(Most).Select(m => new Place { What = m }).ToArray();

    public Murmur this[int i] => _all[i].What;

    public static float Loudness(float distance) => distance <= Full ? 1 : MathF.Pow(0.5f, (distance - Full) / Halves);

    /// <summary>Entro quanto un rumore si avvicina al mezzo, e quanto al massimo va da una parte (0x00105EA0, 0x003773BC).</summary>
    public const float Inside = 250, Width = 0.9f;
    /// <summary>Gli altoparlanti davanti a 30 gradi, quelli dietro a 120 (0x003772D4). Oltre i secondi il suono torna verso il mezzo.</summary>
    private const float Front = MathF.PI / 6, Rear = MathF.PI * 2 / 3;

    /// <summary>
    /// Il lato, da -1 a 1, di un suono visto da chi ascolta: <paramref name="right"/> a destra, <paramref name="ahead"/> davanti, <paramref name="up"/> in alto
    /// (0x00377638 e 0x00377860). Conta l'angolo e non quanto è di traverso: già a 30 gradi è tutto da una parte. Ciò che sta sopra o sotto torna al mezzo.
    /// </summary>
    public static float Side(float right, float up, float ahead)
    {
        float flat = MathF.Sqrt(right * right + ahead * ahead), away = MathF.Sqrt(flat * flat + up * up);
        if (flat == 0) return 0;
        float angle = MathF.Abs(MathF.Atan2(right, ahead));
        float side = angle < Front ? angle / Front : angle < Rear ? 1 : (MathF.PI - angle) / (MathF.PI - Rear);
        return MathF.CopySign(side * Width * flat * MathF.Min(flat, Inside) / (away * Inside), right);
    }

    /// <summary>Quanto esce da una parte un suono che sta in mezzo: tutti quelli dell'archivio, musica compresa (0x0015C000), e le voci (0x001082D8).</summary>
    public const float Middle = 0.70710677f;

    /// <summary>Quanto si sente a sinistra e a destra, con il lato da -1 a 1: la radice, in 256 gradini (0x002A1884, tabella 0x00412D8C).</summary>
    public static (float Left, float Right) Sides(float side)
    {
        static float Part(float of) => MathF.Sqrt(1 - (int)((of + 1) / 2 * 256 + 0.5f) / 256f);
        side = Math.Clamp(side, -1, 1);
        return (Part(side), Part(-side));
    }

    /// <summary>Un passo: chi deve cominciare (vero) e chi deve smettere.</summary>
    public IEnumerable<(int Which, bool Starts)> Step(Vector3 ear, bool hushed, Func<int, bool> sounding)
    {
        if (hushed)
        {
            if (!_hushed) for (int i = 0; i < _all.Length; i++) if (_all[i].On) { (_all[i].On, _all[i].Still) = (false, 0); yield return (i, false); }
            _hushed = true;
            yield break;
        }
        _hushed = false;
        for (int i = 0; i < _all.Length; i++)
        {
            var one = _all[i];
            float away = Vector3.Distance(ear, one.What.At);
            if (!one.On)
            {
                if (one.What.Near && away >= one.What.Reach || _all.Count(p => p.On) >= Voices) continue;
                (one.On, one.Still) = (true, 0);
                yield return (i, true);
            }
            else if (one.What.Near && away > one.What.Reach + Beyond) { (one.On, one.Still) = (false, 0); yield return (i, false); }
            else if (sounding(i)) one.Still = 0;
            else if (one.What.Near && ++one.Still > Silence) { (one.On, one.Still) = (false, 0); yield return (i, false); }
        }
    }
}
