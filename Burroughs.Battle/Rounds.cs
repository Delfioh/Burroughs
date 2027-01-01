using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>Che cosa può fare chi tocca: agire, perdere il turno, o nel panico lanciare un'abilità a caso.</summary>
public enum Will { Acts, Loses, Whim }

/// <summary>
/// Il giro dei turni: chi tocca e che cosa fanno gli stati alterati fra un'azione e l'altra. Letto nel codice della versione
/// USA 1.0 e confrontato con il registro di Pocky; gli indirizzi sono accanto a ogni regola.
/// </summary>
public sealed class Rounds
{
    private const int Luck = 4, Speed = 3;
    /// <summary>Nell'ordine in cui il gioco prova a guarirli.</summary>
    private static readonly Ailment[] Passing = { Ailment.Sleep, Ailment.Panic, Ailment.Bind, Ailment.Third };

    private readonly GameRandom _random;
    private readonly Queue<Fighter> _queue = new();
    /// <summary>Con che numero ognuno si è messo in fila.</summary>
    private readonly Dictionary<Fighter, int> _paces = new();

    public Rounds(GameRandom random) => _random = random;
    /// <summary>Senza il numero a caso: conta solo l'Agilità (0x002552A0).</summary>
    public bool Ranked { get; init; }

    /// <summary>
    /// L'ordine di una squadra (0x00255198, 0x0033B6E0): Agilità più un numero da −3 a 3, e 5 in più al protagonista. A parità
    /// passa prima chi sta prima nell'elenco.
    /// </summary>
    public IReadOnlyList<Fighter> Order(IEnumerable<Fighter> side)
    {
        _paces.Clear();
        foreach (var f in side.Where(f => f.Standing).ToArray()) _paces[f] = f.Stats[Speed] + (f.Hero ? 5 : 0) + (Ranked ? 0 : _random.Between(-3, 3));
        return _paces.Keys.ToArray().OrderByDescending(f => _paces[f]).ToArray();
    }

    /// <summary>
    /// Chi arriva a metà turno entra in fila dietro a chi sta agendo, al posto che gli dà l'Agilità senza il numero a caso (0x0033B3E0): se restano icone agisce
    /// già in questo turno.
    /// </summary>
    public void Joins(Fighter fresh)
    {
        if (_queue.Count == 0) return;
        var now = _queue.Dequeue();
        _paces[fresh] = fresh.Stats[Speed];
        var rest = _queue.Append(fresh).OrderByDescending(f => _paces.GetValueOrDefault(f)).ToArray();
        _queue.Clear();
        _queue.Enqueue(now);
        foreach (var f in rest) _queue.Enqueue(f);
    }

    /// <summary>I posti cambiano tutti insieme (la 127): ognuno prende il turno di chi stava lì.</summary>
    public void Relieve(IReadOnlyList<Fighter?> old, IReadOnlyList<Fighter?> fresh)
    {
        var all = _queue.Select(f => old.ToList().IndexOf(f) is >= 0 and var at ? fresh[at] : f).OfType<Fighter>().ToArray();
        _queue.Clear();
        foreach (var f in all) _queue.Enqueue(f);
    }

    /// <summary>Comincia il turno di una squadra: i suoi Tetrakarn e Makarakarn si spengono (0x001FCE34), poi si mettono in fila.</summary>
    public void Begin(IEnumerable<Fighter> side)
    {
        var all = side.ToArray();
        foreach (var f in all.Where(f => !f.Guest)) f.Tetrakarn = f.Makarakarn = false; // a un ospite restano
        foreach (var f in all.Where(f => f.Standing && f.Swollen > 0)) f.Swollen--;
        Line(all);
    }

    /// <summary>Il turno ricomincia da capo, con la fila rifatta (comando 25D, 0x00327D24): chi si proteggeva resta protetto.</summary>
    public void Line(IEnumerable<Fighter> side)
    {
        _queue.Clear();
        var all = side.ToArray();
        foreach (var f in Order(all.Any(f => !f.Guest) ? all.Where(f => !f.Guest) : all)) _queue.Enqueue(f);
    }

    /// <summary>
    /// L'ospite che agisce ora, o null (0x003090A0). Gli tocca una volta per turno, dopo <see cref="Finish"/> della squadra e prima dei
    /// nemici, e non spende icone. Dopo la sua azione il gioco ripassa dalla fine del turno: va chiamato <see cref="Finish"/> un'altra
    /// volta, e la squadra ha una seconda occasione per guarire (misurato).
    /// </summary>
    public Fighter? Guest(Battlefield field)
    {
        if (!field.Team(false).Any() || !field.Side(true).Any() || field.Side(false).FirstOrDefault(f => f.Guest) is not { Ward: not { Still: true } } guest) return null;
        Line(new[] { guest });
        return guest;
    }

    /// <summary>
    /// Il turno è del posto, non di chi ci sta: chi entra agisce quando sarebbe toccato all'altro, e in un posto vuoto aspetta il giro dopo. Dedotto: nel
    /// gioco la fila tiene i numeri dei posti (0x00255198).
    /// </summary>
    public void Relieve(Fighter? old, Fighter? fresh)
    {
        var all = _queue.Select(f => f == old ? fresh : f).OfType<Fighter>().ToArray();
        _queue.Clear();
        foreach (var f in all) _queue.Enqueue(f);
    }

    /// <summary>A chi toccherà dopo di lui. Se è l'ultimo della fila l'ordine è ancora da tirare: si dice lui stesso.</summary>
    public Fighter After(Fighter who) => _queue.FirstOrDefault(f => f.Standing && f != who) ?? who;

    /// <summary>Chi è ancora in fila in questo giro, da chi tocca adesso.</summary>
    public IReadOnlyList<Fighter> Waiting => _queue.Where(f => f.Standing).ToArray();

    /// <summary>A chi tocca. null se non c'è più nessuno.</summary>
    public Fighter? Current(IEnumerable<Fighter> side)
    {
        while (_queue.TryPeek(out var f) && !f.Standing) _queue.Dequeue();
        if (_queue.Count == 0) Line(side);
        return _queue.TryPeek(out var first) ? first : null;
    }

    /// <summary>
    /// Ha agito, o ha perso il turno, e l'icona è già spesa. Se era l'ultimo della fila l'ordine si tira subito di nuovo, anche se
    /// le icone sono finite (0x00255108); poi vengono il contagio e il veleno.
    /// </summary>
    /// <returns>Quanti PV gli ha tolto il veleno.</returns>
    public int Done(Fighter who, Battlefield field)
    {
        if (_queue.TryPeek(out var first) && first == who) _queue.Dequeue();
        while (_queue.TryPeek(out var f) && !f.Standing) _queue.Dequeue();
        if (_queue.Count == 0) Line(who.Guest ? new[] { who } : field.Side(who.Enemy));
        return Suffer(who, field);
    }

    /// <summary>
    /// Finisce il turno di una squadra (0x00308E0C): ognuno dei suoi prova a guarire, e chi aveva già uno stato conta un turno in più.
    /// </summary>
    public void Finish(IEnumerable<Fighter> side)
    {
        var all = side.Where(f => f.Standing).ToArray();
        var had = all.Select(f => f.Ailments).ToArray();
        foreach (var f in all) Recover(f);
        for (int i = 0; i < all.Length; i++)
            foreach (var a in Passing) all[i].Since[(int)a] = (had[i] & 1 << (int)a) != 0 ? all[i].Since[(int)a] + 1 : 0;
    }

    /// <summary>
    /// Tocca a lui (0x003D3764, 0x003D30CC): prova ancora a guarire; se dorme o è bloccato perde il turno, e l'icona se ne va come
    /// per un'azione normale. Nel panico metà delle volte agisce lo stesso; altrimenti una volta su due lancia un'abilità a caso.
    /// </summary>
    public Will Wakes(Fighter f)
    {
        Recover(f);
        foreach (var a in Passing) if (!f.Has((int)a)) f.Since[(int)a] = 0;
        // Chi è distratto dalle chiacchiere perde il turno come chi dorme, e un turno perso per altro conta lo stesso (0x003D31A0, 0x003D3330).
        bool distracted = f.Distracted > 0;
        if (distracted) f.Distracted--;
        if (distracted || f.Has((int)Ailment.Sleep) || f.Has((int)Ailment.Bind)) return Will.Loses;
        if (!f.Has((int)Ailment.Panic) || _random.UpTo(99) < 50) return Will.Acts;
        return _random.UpTo(1) == 1 && !Ranked ? Will.Whim : Will.Loses;
    }

    /// <summary>L'abilità lanciata nel panico (0x003CF454), fra quelle che si prestano. null: non ne ha, e perde il turno.</summary>
    public Skill? Whim(Fighter f, Func<int, Skill?> skill)
    {
        var some = f.Skills.Select(skill).Where(s => s is { Whim: true }).OrderByDescending(s => s!.Id).ToArray();
        return some.Length == 0 ? null : some[_random.UpTo(some.Length - 1)];
    }

    /// <summary>Contro chi la lancia: chi capita, fra quelli che può colpire. Un'abilità per i suoi la usa su di sé.</summary>
    public IReadOnlyList<Fighter> Anyone(Fighter f, Skill skill, Battlefield field)
    {
        var all = field.Side(skill.Reach is Reach.OneAlly or Reach.AllAllies == f.Enemy).ToArray();
        return skill.Reach switch
        {
            Reach.Everyone => field.Fighters.Where(x => x.Standing).ToArray(),
            Reach.OneAlly => new[] { f },
            Reach.OneFoe when all.Length > 0 => new[] { all[_random.UpTo(all.Length - 1)] },
            _ => all.Where(x => !x.Guest).ToArray(),
        };
    }

    /// <summary>
    /// Guarire (0x00245E78): 5, 25, 30 o 20 su 100 secondo lo stato, più altrettanti punti percentuali per ogni punto di Fortuna, fino
    /// a 80; poi 20 in più per ogni turno passato.
    /// </summary>
    public static float RecoveryOf(Fighter f, Ailment a)
    {
        float chance = a switch { Ailment.Third => 5, Ailment.Panic => 25, Ailment.Sleep => 30, Ailment.Bind => 20, _ => 0 };
        return Math.Min(80, chance + chance * f.Stats[Luck] * 0.01f) + f.Since[(int)a] * 20;
    }

    private void Recover(Fighter f)
    {
        foreach (var a in Passing)
            if (f.Has((int)a) && _random.UpTo(99) < RecoveryOf(f, a)) f.Ailments &= ~(1 << (int)a);
    }

    /// <summary>
    /// Dopo un'azione (0x003CB854), se c'è ancora qualcuno da combattere: la malattia può passare a un compagno, ma solo nella
    /// squadra del giocatore (0x003CF20C), e il veleno toglie un ottavo dei PV massimi, o fra 100 e 115 se è di più.
    /// </summary>
    private int Suffer(Fighter who, Battlefield field)
    {
        if (!field.Side(!who.Enemy).Any()) return 0;
        var team = field.Team(false).ToArray();
        var well = team.Where(f => !f.Has((int)Ailment.Sick) && f.Against(15).Kind is not (1 or 3 or 4) && !f.Passives.Any(p => (p.Protects & 1 << 15) != 0)).ToArray();
        if (well.Length > 0 && team.Any(f => f.Has((int)Ailment.Sick)) && _random.UpTo(99) < 15)
        {
            var next = well[_random.UpTo(well.Length - 1)];
            next.Ailments |= 1 << (int)Ailment.Sick;
            next.Smirking = false;
        }
        if (!who.Standing || !who.Has((int)Ailment.Poison)) return 0;
        int lost = who.MaxHp / 8;
        if (lost > 100) lost = 100 + _random.UpTo(15);
        int before = who.Hp;
        who.Hp = Math.Max(0, who.Hp - lost);
        if (!who.Standing) BattleRules.Endure(who);
        if (!who.Standing) who.Fall();
        return Math.Min(before, lost);
    }
}
