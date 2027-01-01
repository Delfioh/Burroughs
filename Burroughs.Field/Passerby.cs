using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>Una persona su una mappa: ferma, o in giro lungo la sua strada (0x0021E128), trenta passi al secondo.</summary>
public sealed class Passerby
{
    /// <summary>Quanto cammina a passo, e quanto tiene lontano Flynn: chi cammina meno di chi sta fermo (0x0027FAB8).</summary>
    private const float Speed = 4, Body = 50, Stands = 20;
    /// <summary>Da quanto lontano le si parla, e di quanto Flynn può guardare altrove (0x001D3410); sulla mappa del mondo conta solo la distanza (0x001FA75C).</summary>
    private const float Near = 90, Aside = 70, NearInWorld = 200;

    private readonly Vector3[] _way;
    private int _step;

    public MapPerson Who { get; }
    public Vector3 At { get; private set; }
    public float Facing { get; private set; }
    public bool Walks => _way.Length > 1;

    /// <param name="ways">Le strade della zona.</param>
    public Passerby(MapPerson who, IReadOnlyList<Vector3[]> ways)
    {
        Who = who;
        _way = who.Route is { } n && n < ways.Count ? ways[n] : Array.Empty<Vector3>();
        (At, Facing) = Walks ? (_way[0], 0) : (who.At, who.Facing);
    }

    /// <summary>Un passo. In fondo alla strada ricompare all'inizio: fa così il gioco.</summary>
    public void Step()
    {
        if (!Walks) return;
        var gap = _way[_step + 1] - At;
        float far = gap.Length();
        if (far < Speed)
        {
            if (++_step + 1 >= _way.Length) _step = 0;
            At = _way[_step];
            return;
        }
        float way = MathF.Atan2(gap.X, gap.Z) * Turn.Degrees, turn = Turn.Between(Facing, way), size = MathF.Abs(turn), step = MathF.Max(1, size / 6);
        Facing = Turn.Whole(size <= step ? way : turn < 0 ? Facing - step : Facing + step);
        At += gap / far * Speed;
    }

    /// <summary>Se conta come in vista (0x00274EB8, il segno a +1 della sua voce): entro 50 gradi da dove guarda la telecamera, a gradi interi.</summary>
    public static bool InView(Vector3 at, Vector3 eye, Vector3 look)
    {
        float Way(Vector3 to) { float way = MathF.Atan2(to.X - eye.X, to.Z - eye.Z) * Turn.Degrees; return way < 0 ? way + 360 : way; }
        return MathF.Abs(Turn.Between(Way(look), Way(at))) < 50;
    }

    /// <summary>Sta addosso alla telecamera, sotto di lei: non si disegna, se no coprirebbe tutto (0x00274C50). Le figure 5 e 6 sono più basse.</summary>
    public bool Covers(Vector3 eye) => MathF.Sqrt((At.X - eye.X) * (At.X - eye.X) + (At.Z - eye.Z) * (At.Z - eye.Z)) < 85 && At.Y < eye.Y && eye.Y - At.Y < (Who.Model is 5 or 6 ? 130 : 250);

    /// <summary>Le figure che restano anche mentre uno script tiene la telecamera ferma (0x00274AD4): sono arredi, non persone.</summary>
    public bool Furniture => Who.Model is 16 or 17 or 22;

    /// <summary>
    /// Chi si vede adesso e chi conta per l'ombra (0x00274A08). Sulla mappa del mondo contano solo i tre più vicini a Flynn; altrove chi sta nell'inquadratura, tolto dal
    /// disegno chi copre la telecamera. Con la telecamera ferma di uno script restano solo gli arredi; mentre uno parla si vede solo lui.
    /// </summary>
    /// <param name="here">Chi c'è, per le bandiere.</param>
    public static (HashSet<Passerby> InView, HashSet<Passerby> Drawn) Seen(IReadOnlyList<Passerby> here, Passerby? speaker, bool staged, bool world, Vector3 hero, Vector3 eye, Vector3 look)
    {
        var view = new HashSet<Passerby>(world ? here.OrderBy(p => Vector3.Distance(p.At, hero)).Take(3) : here.Where(p => InView(p.At, eye, look)));
        if (speaker != null) return (view, new() { speaker });
        return (view, new(here.Where(p => staged ? p.Furniture : view.Contains(p) && !p.Covers(eye))));
    }

    /// <summary>Chi ci finisce contro viene rimesso fuori, in piano.</summary>
    public Vector3 Push(Vector3 to)
    {
        var gap = new Vector3(to.X - At.X, 0, to.Z - At.Z);
        float far = gap.Length(), room = Body + (Walks ? 0 : Stands);
        if (far > room) return to;
        return new Vector3(At.X, to.Y, At.Z) + gap / (far == 0 ? 0.01f : far) * room;
    }

    /// <summary>A chi si parla premendo A: il più vicino fra quelli che si hanno davanti.</summary>
    public static Passerby? Heard(IEnumerable<Passerby> all, Vector3 body, float facing, bool world = false) => world
        ? all.FirstOrDefault(p => Vector3.Distance(p.At, body) < NearInWorld)
        : all.Where(p => Vector3.Distance(p.At, body) < Near && MathF.Abs(Turn.Between(facing, MathF.Atan2(p.At.X - body.X, p.At.Z - body.Z) * Turn.Degrees)) < Aside)
            .MinBy(p => Vector3.Distance(p.At, body));

    /// <summary>
    /// Da dove la si guarda mentre parla (0x002712D4): in faccia, a mezzo busto. Se chi passeggia ha un muro davanti si gira di un quarto per volta, cominciando dalla
    /// parte di Flynn; se è chiuso da ogni lato resta com'è, e la telecamera prende la vista più lunga.
    /// </summary>
    public (Vector3 From, float Facing) Portrait(Ground ground, Vector3 flynn)
    {
        var chest = At + new Vector3(0, 100, 0);
        Vector3 Eye(float facing) => chest + Turn.Forward(facing) * Away;
        float shown = Facing;
        if (Walks && ground.Blocked(chest, Eye(Facing), out var stop))
        {
            float far = Vector3.Distance(chest, stop), side = Turn.Between(Facing, MathF.Atan2(flynn.X - At.X, flynn.Z - At.Z) * Turn.Degrees) < 0 ? -90 : 90;
            for (int i = 0; i < 4; i++)
            {
                float facing = Turn.Whole(Facing + side * i);
                if (!ground.Blocked(chest, Eye(facing), out stop)) { shown = Facing = facing; break; }
                if (Vector3.Distance(chest, stop) > far) (far, shown) = (Vector3.Distance(chest, stop), facing);
            }
        }
        return (Eye(shown), Turn.Whole(shown + 180));
    }

    private const float Away = 400;
}
