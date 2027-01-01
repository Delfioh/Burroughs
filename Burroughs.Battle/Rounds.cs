using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>What the one whose turn it is can do: act, lose the turn, or in panic cast a random skill.</summary>
public enum Will { Acts, Loses, Whim }

/// <summary>
/// The cycle of turns: whose turn it is and what ailments do between one action and the next. Read in the code of the USA 1.0
/// version and compared with the log of the original; the addresses are next to each rule.
/// </summary>
public sealed class Rounds
{
    private const int Luck = 4, Speed = 3;
    /// <summary>In the order in which the game tries to cure them.</summary>
    private static readonly Ailment[] Passing = { Ailment.Sleep, Ailment.Panic, Ailment.Bind, Ailment.Third };

    private readonly GameRandom _random;
    private readonly Queue<Fighter> _queue = new();
    /// <summary>The number with which each one got in line.</summary>
    private readonly Dictionary<Fighter, int> _paces = new();

    public Rounds(GameRandom random) => _random = random;
    /// <summary>Without the random number: only Agility counts (0x002552A0).</summary>
    public bool Ranked { get; init; }

    /// <summary>
    /// The order of one side (0x00255198, 0x0033B6E0): Agility plus a number from −3 to 3, and 5 more for the protagonist. On a tie
    /// whoever comes first in the list goes first.
    /// </summary>
    public IReadOnlyList<Fighter> Order(IEnumerable<Fighter> side)
    {
        _paces.Clear();
        foreach (var f in side.Where(f => f.Standing).ToArray()) _paces[f] = f.Stats[Speed] + (f.Hero ? 5 : 0) + (Ranked ? 0 : _random.Between(-3, 3));
        return _paces.Keys.ToArray().OrderByDescending(f => _paces[f]).ToArray();
    }

    /// <summary>
    /// One who arrives mid-turn gets in line behind the one acting, at the place given by Agility without the random number (0x0033B3E0): if icons remain they act
    /// already in this turn.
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

    /// <summary>The places change all together (127): each takes the turn of the one who was there.</summary>
    public void Relieve(IReadOnlyList<Fighter?> old, IReadOnlyList<Fighter?> fresh)
    {
        var all = _queue.Select(f => old.ToList().IndexOf(f) is >= 0 and var at ? fresh[at] : f).OfType<Fighter>().ToArray();
        _queue.Clear();
        foreach (var f in all) _queue.Enqueue(f);
    }

    /// <summary>A side's turn begins: its Tetrakarn and Makarakarn go off (0x001FCE34), then they get in line.</summary>
    public void Begin(IEnumerable<Fighter> side)
    {
        var all = side.ToArray();
        foreach (var f in all.Where(f => !f.Guest)) f.Tetrakarn = f.Makarakarn = false; // a partner keeps them
        foreach (var f in all.Where(f => f.Standing && f.Swollen > 0)) f.Swollen--;
        Line(all);
    }

    /// <summary>The turn starts over, with the line rebuilt (command 25D, 0x00327D24): whoever was protected stays protected.</summary>
    public void Line(IEnumerable<Fighter> side)
    {
        _queue.Clear();
        var all = side.ToArray();
        foreach (var f in Order(all.Any(f => !f.Guest) ? all.Where(f => !f.Guest) : all)) _queue.Enqueue(f);
    }

    /// <summary>
    /// The partner acting now, or null (0x003090A0). Their turn comes once per turn, after <see cref="Finish"/> of the party and before the
    /// enemies, and spends no icons. After their action the game goes through the end of the turn again: <see cref="Finish"/> must be called once
    /// more, and the party has a second chance to recover (measured).
    /// </summary>
    public Fighter? Guest(Battlefield field)
    {
        if (!field.Team(false).Any() || !field.Side(true).Any() || field.Side(false).FirstOrDefault(f => f.Guest) is not { Ward: not { Still: true } } guest) return null;
        Line(new[] { guest });
        return guest;
    }

    /// <summary>
    /// The turn belongs to the place, not to whoever is in it: one who comes in acts when the other would have, and in an empty place waits for the next cycle. Inferred: in the
    /// game the line holds the place numbers (0x00255198).
    /// </summary>
    public void Relieve(Fighter? old, Fighter? fresh)
    {
        var all = _queue.Select(f => f == old ? fresh : f).OfType<Fighter>().ToArray();
        _queue.Clear();
        foreach (var f in all) _queue.Enqueue(f);
    }

    /// <summary>Whose turn comes after theirs. If they are last in line the order is still to be rolled: they are named themselves.</summary>
    public Fighter After(Fighter who) => _queue.FirstOrDefault(f => f.Standing && f != who) ?? who;

    /// <summary>Who is still in line in this cycle, starting from the one whose turn it is now.</summary>
    public IReadOnlyList<Fighter> Waiting => _queue.Where(f => f.Standing).ToArray();

    /// <summary>Whose turn it is. null if there is nobody left.</summary>
    public Fighter? Current(IEnumerable<Fighter> side)
    {
        while (_queue.TryPeek(out var f) && !f.Standing) _queue.Dequeue();
        if (_queue.Count == 0) Line(side);
        return _queue.TryPeek(out var first) ? first : null;
    }

    /// <summary>
    /// They have acted, or lost the turn, and the icon is already spent. If they were last in line the order is rolled again at once, even if
    /// the icons have run out (0x00255108); then come contagion and poison.
    /// </summary>
    /// <returns>How many HP the poison took from them.</returns>
    public int Done(Fighter who, Battlefield field)
    {
        if (_queue.TryPeek(out var first) && first == who) _queue.Dequeue();
        while (_queue.TryPeek(out var f) && !f.Standing) _queue.Dequeue();
        if (_queue.Count == 0) Line(who.Guest ? new[] { who } : field.Side(who.Enemy));
        return Suffer(who, field);
    }

    /// <summary>
    /// A side's turn ends (0x00308E0C): each of its members tries to recover, and whoever already had an ailment counts one more turn.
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
    /// Their turn comes (0x003D3764, 0x003D30CC): they try once more to recover; if asleep or bound they lose the turn, and the icon goes as
    /// for a normal action. In panic half the time they act anyway; otherwise one time in two they cast a random skill.
    /// </summary>
    public Will Wakes(Fighter f)
    {
        Recover(f);
        foreach (var a in Passing) if (!f.Has((int)a)) f.Since[(int)a] = 0;
        // One distracted by chatter loses the turn like one asleep, and a turn lost for another reason counts all the same (0x003D31A0, 0x003D3330).
        bool distracted = f.Distracted > 0;
        if (distracted) f.Distracted--;
        if (distracted || f.Has((int)Ailment.Sleep) || f.Has((int)Ailment.Bind)) return Will.Loses;
        if (!f.Has((int)Ailment.Panic) || _random.UpTo(99) < 50) return Will.Acts;
        return _random.UpTo(1) == 1 && !Ranked ? Will.Whim : Will.Loses;
    }

    /// <summary>The skill cast in panic (0x003CF454), among those that lend themselves to it. null: they have none, and lose the turn.</summary>
    public Skill? Whim(Fighter f, Func<int, Skill?> skill)
    {
        var some = f.Skills.Select(skill).Where(s => s is { Whim: true }).OrderByDescending(s => s!.Id).ToArray();
        return some.Length == 0 ? null : some[_random.UpTo(some.Length - 1)];
    }

    /// <summary>Whom it is cast at: whoever comes up, among those it can hit. A skill for its own side is used on themselves.</summary>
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
    /// Recovering (0x00245E78): 5, 25, 30 or 20 in 100 depending on the ailment, plus as many percent of that for each point of Luck, up
    /// to 80; then 20 more for each turn passed.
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
    /// After an action (0x003CB854), if there is still someone to fight: sickness can pass to a companion, but only in the
    /// player's party (0x003CF20C), and poison takes an eighth of maximum HP, or between 100 and 115 if that is more.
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
