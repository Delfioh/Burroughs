using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Battle;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>Che cosa succede passando di lì.</summary>
public enum AmbushKind
{
    /// <summary>L'allarme: tutti i nemici della zona si accorgono di Flynn insieme, e i lontani gli compaiono attorno (tabella 2, 0x002D29F4).</summary>
    Alarm = 1,
    /// <summary>Uno sbuca in un punto, e resta lì a guardare (tabella 3, 0x001F9020).</summary>
    Burst = 2,
    /// <summary>Uno salta addosso, da un muro o da un piano più alto (tabella 4, 0x001F90E4).</summary>
    Leap = 3,
}

/// <summary>
/// Un agguato preparato (map/all/MapEnemyTable.tbb, tabelle 2, 3 e 4; 24, 28 e 44 byte). Quasi sempre la prima volta è sicuro, e poi capita venti o trenta volte su cento.
/// </summary>
/// <param name="Once">La bandiera che dice se è già scattato; 0 se non c'è una prima volta.</param>
/// <param name="First">Quante volte su cento c'è, finché non è scattato, e quante dopo.</param>
/// <param name="Wide">Quanto è largo il passaggio da attraversare; solo per chi sbuca.</param>
/// <param name="Packed">I richiamati si stringono di più attorno a Flynn; solo per l'allarme.</param>
/// <param name="To">Dove arriva chi salta, girato dove, in quanti passi e salendo di quanto.</param>
public sealed record Ambush(AmbushKind Kind, int Map, int Part, int After, int Until, int Once, int First, int Later, float Wide, bool Packed, Vector3 From, float Facing, Vector3 To, float Landing, int Steps, float Rise)
{
    /// <summary>Il passaggio da oltrepassare, per chi sbuca: dov'è e da che parte si va.</summary>
    public (Vector3 At, float Facing) Line { get; init; }
    /// <summary>Dove si mette piede, per gli altri due.</summary>
    internal GroundFace? Floor { get; init; }

    public static IEnumerable<Ambush> ReadAll(TbcrFile enemies)
    {
        for (int kind = 1; kind <= 3 && kind + 1 < enemies.Tables.Count; kind++)
            for (int i = 0; i < enemies.Tables[kind + 1].RowCount; i++)
            {
                var r = enemies.Tables[kind + 1].Row(i).ToArray();
                if (r[0] == 0xFF) break;
                int Short(int at) => BitConverter.ToInt16(r, at);
                Vector3 Place(int at) => new(Short(at), Short(at + 2), Short(at + 4));
                if (kind == 2)
                {
                    yield return new Ambush(AmbushKind.Burst, r[0], r[1], 0, 0, Short(0x10), r[0x12], r[0x13], Short(8), false, Place(0x14), Short(0x1A), default, 0, 0, 0) { Line = (Place(2), Short(0xA)) };
                    continue;
                }
                bool leaps = kind == 3;
                yield return new Ambush((AmbushKind)kind, r[0], r[1], Short(0x10), Short(0x12), Short(0x14), r[0x16], r[0x17], 0, !leaps && r[0xF] != 0,
                    leaps ? Place(0x18) : default, leaps ? Short(0x1E) : 0, leaps ? Place(0x20) : default, leaps ? Short(0x26) : 0, leaps ? Short(0x28) : 0, leaps ? Short(0x2A) : 0)
                    { Floor = FloorZones.Lay(Place(2), Short(8), Short(0xA), Short(0xC), (sbyte)r[0xE]) };
            }
    }

    /// <summary>Le zone dove, fra due bandiere della storia, di nemici qualunque non ne gira nessuno (tabella 1, 8 byte; 0x0021BFEC).</summary>
    public static bool Deserted(TbcrFile enemies, int map, int part, Func<int, bool> flag)
    {
        for (int i = 0; enemies.Tables.Count > 1 && i < enemies.Tables[1].RowCount; i++)
        {
            var r = enemies.Tables[1].Row(i).ToArray();
            int Short(int at) => BitConverter.ToInt16(r, at);
            if (Short(0) == map && Short(2) == part && (Short(4) == 0 || flag(Short(4))) && (Short(6) == 0 || !flag(Short(6)))) return true;
        }
        return false;
    }
}

/// <summary>
/// Gli agguati di una zona. Entrando si tira a sorte quali ci sono (0x002791FC, 0x0021DB28); poi ognuno scatta una volta sola.
/// </summary>
public sealed class Ambushes
{
    private readonly List<Ambush> _set = new();
    public IReadOnlyList<Ambush> Set => _set;

    public Ambushes(IEnumerable<Ambush> all, int map, int part, Func<int, bool> flag, GameRandom random)
    {
        foreach (var a in all.Where(a => a.Map == map && a.Part == part))
        {
            if (a.After != 0 && !flag(a.After) || a.Until != 0 && flag(a.Until)) continue;
            int chance = a.Once != 0 && !flag(a.Once) ? a.First : a.Later;
            if (random.UpTo(99) <= chance) _set.Add(a);
        }
    }

    /// <summary>Quelli scattati con questo passo, che non ci sono più. Uno per tipo: il gioco non ne guarda altri.</summary>
    public IEnumerable<Ambush> Step(Vector3 body, Vector3 before, float facing)
    {
        foreach (var kind in new[] { AmbushKind.Burst, AmbushKind.Alarm, AmbushKind.Leap })
        {
            var sprung = _set.FirstOrDefault(a => a.Kind == kind && (a.Floor is { } floor ? FloorZones.Touches(floor, body) : Doorways.Passes(a.Line.At, a.Line.Facing, a.Wide, body, before, facing)));
            if (sprung == null) continue;
            _set.Remove(sprung);
            yield return sprung;
        }
    }
}

public sealed partial class Prowlers
{
    private const float Far = 1500;
    /// <summary>Chi può essere chiamato: non le guardie, e solo le sagome fino alla decima.</summary>
    private static bool Common(Prowler e) => e.Post == null && Slight(e);
    /// <summary>Quanti sono già ricomparsi attorno a Flynn con questo allarme, e se stretti.</summary>
    private int _around;
    private bool _packed;

    /// <param name="eye">Da che parte guarda la telecamera: i richiamati si dispongono a ventaglio da lì.</param>
    public void Spring(Ambush a, float eye)
    {
        Eye = eye;
        if (a.Kind == AmbushKind.Alarm)
        {
            (_around, _packed) = (0, a.Packed);
            foreach (var e in All.Where(Common))
                if (e.Mood == ProwlerMood.Hidden) Turn(e, ProwlerMood.Summoned);
                else if (e.Mood is ProwlerMood.Watching or ProwlerMood.Choosing or ProwlerMood.Strolling) Turn(e, ProwlerMood.Roused);
            return;
        }
        if (All.FirstOrDefault(e => Common(e) && e.Mood == ProwlerMood.Hidden) is not { } one) return;
        (one.Home, one.At, one.Facing, one.Jump) = (a.From, a.From, a.Facing, a); // da lì in poi casa sua è quella (0x001F90B0, 0x001F9258)
        Turn(one, a.Kind == AmbushKind.Leap ? ProwlerMood.Leaping : ProwlerMood.Bursting);
    }

    /// <summary>L'angolo della telecamera a questo passo: chi compare più tardi si dispone su quello, non su quello di quando è scattato l'allarme.</summary>
    public float Eye { get; set; }

    /// <summary>
    /// 0x002DFAD4: un posto da cui si veda Flynn, alla sua altezza. Il primo in fondo alla vista, gli altri aprendosi a destra e a sinistra; dal quattordicesimo più vicini. Quattro tentativi.
    /// </summary>
    private bool Gather(Prowler e, Vector3 hero)
    {
        for (int i = 0; i < 4; i++)
        {
            int k = _around++;
            float angle = Eye + (k + 1) / 2 * (_packed ? 25 : 35) * ((k & 1) != 0 ? -1 : 1);
            float away = _random.UpTo(50) + (_packed ? k > 12 ? 500 : 900 : k > 12 ? 250 : 560);
            var at = hero + Field.Turn.Forward(angle) * away;
            if (!Clear(at, hero, 35)) continue;
            (e.At, e.Facing) = (at, Toward(at, hero));
            return true;
        }
        return false;
    }

    /// <summary>Ha visto Flynn, o almeno sa dov'è.</summary>
    private void Spot(Prowler e, int time = 0)
    {
        Hunters++;
        (e.Lost, e.Age, e.Grunt) = (0, 0, 0);
        Turn(e, ProwlerMood.Alert);
        e.Time = time;
    }

    /// <summary>0x0020C56C: chi era già in giro. Se da dov'è lo vede, parte; se no gli compare vicino.</summary>
    private void Rouse(Prowler e, Quarry hero)
    {
        Pass(e, ProwlerPose.Standing);
        e.Rallied = true;
        if (MathF.Abs(hero.Shown.Y - e.At.Y) < 120 && Vector3.Distance(hero.Shown, e.At) < Far && Clear(hero.Shown, e.At, 35)) Spot(e);
        else Turn(e, ProwlerMood.Answering);
    }

    /// <summary>
    /// 0x0020C808: chi era nascosto. Vicino sbuca al suo posto, lontano compare attorno a Flynn. Se in giro ce n'è già troppi, o non c'è posto, resta nascosto (nel gioco finisce fra quelli fermi, ma senza figura).
    /// </summary>
    private void Heed(Prowler e, Quarry hero)
    {
        if (Active >= Most) { Turn(e, ProwlerMood.Hidden); return; }
        if (Vector3.Distance(hero.Body, e.At) < Far) e.At = e.Home;
        else if (!Gather(e, hero.Shown)) { Turn(e, ProwlerMood.Hidden); return; }
        Active++;
        e.Rallied = true;
        Turn(e, ProwlerMood.Answering);
        (e.Time, e.Delay, e.Pose) = (1, 0, ProwlerPose.Rising);
    }

    /// <summary>0x0020C69C: sbuca, e dopo venti passi, due di più per ognuno prima di lui, sa dov'è Flynn. Se in mezzo c'è un muro si ferma lì.</summary>
    private void Answer(Prowler e, Quarry hero, int turn)
    {
        if (e.Time == 0)
        {
            if (!Gather(e, hero.Shown)) { Rest(e, 30); return; }
            e.Rallied = true;
        }
        if (e.Time == 1) Cries?.Invoke(e, Mumble);
        if (Pass(e, ProwlerPose.Rising) <= 20 + 2 * turn) return;
        if (Clear(hero.Shown, e.At, 35)) Spot(e); else Rest(e, 30);
    }

    /// <summary>0x0020CCC8: venti passi, e poi resta di guardia.</summary>
    private void Burst(Prowler e)
    {
        if (e.Time == 0)
        {
            if (Active >= Most) return;
            Active++;
            Cries?.Invoke(e, Mumble);
        }
        if (Pass(e, ProwlerPose.Rising) <= 20) return;
        Turn(e, ProwlerMood.Watching);
        (e.Patience, e.Age, e.Grunt, e.Pose) = (9999, 0, 0, ProwlerPose.Standing);
    }

    /// <summary>0x0020C974: un arco da un punto all'altro; il grido al quarto passo, e negli ultimi quattro si volta verso Flynn. Atterrato, gli corre dietro.</summary>
    private void Leap(Prowler e, Quarry hero)
    {
        var jump = e.Jump!;
        if (e.Time == 0)
        {
            if (Active >= Most) return;
            Active++;
        }
        Pass(e, ProwlerPose.Leaping);
        e.At = e.Time > jump.Steps ? jump.To : jump.From + (jump.To - jump.From) * e.Time / jump.Steps + new Vector3(0, MathF.Sin(MathF.PI * e.Time / jump.Steps) * jump.Rise, 0);
        e.Facing = e.Time >= jump.Steps - 4 ? Swing(e.Facing, e.At, hero.Shown, 10) : Swing(e.Facing, jump.Landing, 2);
        if (e.Time == 4) Cries?.Invoke(e, Shout);
        if (e.Time == jump.Steps - 4) Lands?.Invoke(jump.To, false);
        if (e.Time == jump.Steps) Lands?.Invoke(jump.To, true);
        if (e.Time <= jump.Steps) return;
        if (Clear(hero.Shown, e.At, 35)) { Spot(e, 6); return; }
        Turn(e, ProwlerMood.Watching);
        e.Patience = 10;
    }

    /// <summary>Chi salta sta per toccare terra, e poi la tocca: allora trema tutto.</summary>
    public event Action<Vector3, bool>? Lands;
}
