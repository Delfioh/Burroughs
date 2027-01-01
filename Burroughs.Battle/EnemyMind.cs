using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

public enum ActionKind { None = 0, Attack = 1, Skill = 2, DoNothing = 11, Summon = 12 }

/// <param name="Value">L'abilità, o il demone da chiamare.</param>
public sealed record Decision(ActionKind Kind, int Value, IReadOnlyList<Fighter> Targets)
{
    /// <summary>Il demone che arriva se l'abilità è una chiamata (<see cref="EnemyMind.Call"/>); 0 se nessuno.</summary>
    public int Calls { get; init; }
}

/// <summary>
/// Che cosa fa un nemico nel suo turno: esegue il suo script (battle/AI) con gli 86 comandi che gli script usano.
/// Il significato di ognuno è stato letto nel codice del gioco; accanto c'è l'indirizzo nella versione USA 1.0.
/// </summary>
public sealed class EnemyMind
{
    /// <summary>Tutti i comandi noti. Servono anche a chi vuole solo sapere se uno script si può eseguire.</summary>
    public IReadOnlyDictionary<int, NativeCommand> Commands => _commands;

    private readonly Battlefield _field;
    private readonly Fighter _self;
    private readonly Func<int, Skill?> _skill;
    private readonly Dictionary<int, NativeCommand> _commands = new();
    private ActionKind _kind;
    private int _value, _calls;
    /// <summary>L'abilità con cui un nemico ne chiama un altro: lo script dice prima chi (14D), poi la usa.</summary>
    public const int Call = 141;
    private List<Fighter> _targets = new();

    public EnemyMind(Battlefield field, Fighter self, Func<int, Skill?> skill)
    {
        (_field, _self, _skill) = (field, self, skill);
        Register();
    }

    /// <summary>
    /// La risposta a una domanda sulla battaglia: le stesse le fanno anche gli script che la accompagnano (`Systematic_*`). Niente se il comando non è una domanda, ma
    /// una mossa o un bersaglio.
    /// </summary>
    /// <param name="argument">L'argomento numero tanto.</param>
    public int? Answer(int command, Func<int, int> argument) =>
        command is >= 0x14A and <= 0x14D or >= 0x1D1 and <= 0x1EB or < 0x100 || !_commands.TryGetValue(command, out var asked) ? null
        : asked.Run(Enumerable.Range(0, asked.Arguments).Select(argument).ToArray());

    public Decision Decide(Flw0File script)
    {
        (_kind, _value, _calls, _targets) = (ActionKind.None, 0, 0, new List<Fighter>());
        new ScriptRunner(script, _commands).Run();
        return new Decision(_kind, _value, _targets) { Calls = _kind == ActionKind.Skill && _value == Call ? _calls : 0 };
    }

    private void Register()
    {
        void Ask(int id, int arguments, Func<int[], bool> question) => _commands[id] = new(arguments, a => question(a) ? 1 : 0);
        void Do(int id, int arguments, Action<int[]> action) => _commands[id] = new(arguments, a => { action(a); return 0; });
        var random = _field.Random;

        // Azioni
        Do(0x14A, 0, _ => (_kind, _value) = (ActionKind.Attack, 0));                      // 2F0160
        Do(0x14B, 1, a => (_kind, _value) = (ActionKind.Skill, a[0]));                    // 2E3ABC
        Do(0x14C, 0, _ => { _kind = ActionKind.DoNothing; Aim(15, 0); });                 // 2F01C8
        Do(0x14D, 1, a => { (_kind, _value, _calls) = (ActionKind.Summon, a[0], a[0]); Aim(15, 0); });  // 2F0204
        // Bersagli: da 1D1 in poi, un comando per ogni modo di 24C828. Alcuni prendono un argomento
        for (int mode = 1; mode <= 27; mode++)
        {
            int m = mode;
            bool takes = m is 7 or 8 or 9 or 10 or 13 or 14 or >= 17;
            Do(0x1D0 + m, takes ? 1 : 0, a => Aim(m, takes ? a[0] : 0));
        }

        // Caso
        _commands[0x250] = new(1, a => random.Between(0, a[0]));                          // 205AF0
        _commands[0x00B] = new(1, a => random.Between(0, a[0]));                          // 1B4B98

        // Tempo, icone, segnalibri
        Ask(0x194, 1, a => _field.Turn <= a[0]);                                          // 2DBE50
        Ask(0x195, 1, a => _field.Turn >= a[0]);                                          // 2F0FA4
        _commands[0x1F4] = new(1, a => a[0] == 0 ? 0 : _field.Turn % a[0]);               // 2FFDC4
        _commands[0x1FE] = new(0, _ => Math.Max(_field.Icons, _field.OtherIcons));        // 2E3EB4
        Ask(0x1FC, 1, a => Math.Max(_field.Icons, _field.OtherIcons) <= a[0]);            // 2E3E4C
        _commands[0x23A] = new(0, _ => _field.Icons);                                     // 31256C
        Ask(0x17E, 0, _ => _field.EnemiesFirst);                                           // 2FFD94
        Ask(0x1F8, 1, a => (_field.ScriptFlags & 1 << a[0]) != 0);                        // 2F14A0
        Do(0x1F9, 1, a => _field.ScriptFlags |= 1 << a[0]);                               // 2E42AC
        Do(0x1FA, 1, a => _field.ScriptFlags &= ~(1 << a[0]));                            // 2F14D8

        // Io
        Ask(0x152, 1, a => _self.HpPercent <= a[0]);                                      // 2DBB4C
        Ask(0x15A, 1, a => _self.Level >= a[0]);                                          // 2F06EC
        Ask(0x162, 1, a => _self.Has(a[0]));                                              // 2E3C28
        Ask(0x16E, 1, a => BoostOf(_self, a[0]) >= 1);                                    // 312148
        Ask(0x172, 1, a => BoostOf(_self, a[0]) <= -1);                                   // 318494
        Ask(0x264, 2, a => BoostOf(_self, a[0]) == a[1]);                                 // 2F067C
        Ask(0x18E, 1, a => _self.LastSkill == a[0]);                                      // 30B2A8
        Ask(0x1B8, 1, a => _self.Demon == a[0]);                                          // 2DBB9C
        Ask(0x1BB, 1, a => _self.Skills.Any(s => _skill(s)?.Element == a[0]));            // 312028
        Ask(0x1C7, 0, _ => _self.Charged);                                                // 31F124
        Ask(0x1CC, 0, _ => _self.Concentrated);                                           // 327BD0

        // Almeno uno dei miei
        Ask(0x158, 1, a => Mine().Any(f => f.HpPercent <= a[0]));                         // 2DBA40
        Ask(0x164, 1, a => Mine().Any(f => f.Has(a[0])));                                 // 2E3AF8
        Ask(0x16D, 1, a => Mine().Any(f => f.Demon == a[0]));                             // 2DBAD4
        Ask(0x170, 1, a => Mine().Any(f => BoostOf(f, a[0]) >= 1));                       // 311DF4
        Ask(0x174, 1, a => Mine().Any(f => BoostOf(f, a[0]) <= -1));                      // 31822C
        Ask(0x177, 0, _ => Mine().Any(f => f.Tetrakarn));                                 // 324EF8
        Ask(0x179, 0, _ => Mine().Any(f => f.Makarakarn));                                // 32781C
        Ask(0x17B, 0, _ => Mine().Any(f => f.Tetraja));                                   // 323064
        Ask(0x184, 1, a => Mine().Any(f => Takes(f, a[0], 3)));                           // 2FED1C
        Ask(0x186, 1, a => Mine().Any(f => Takes(f, a[0], 4)));                           // 2FF180
        Ask(0x188, 1, a => Mine().Any(f => Takes(f, a[0], 1)));                           // 2F6F08
        Ask(0x18A, 1, a => Mine().Any(f => Takes(f, a[0], 2)));                           // 2F05AC
        Ask(0x18D, 1, a => Mine().Any(f => LastElement(f) == a[0]));                      // 30B04C
        Ask(0x190, 1, a => Mine().Any(f => f.LastSkill == a[0]));                         // 30B0D0
        Ask(0x1A5, 2, a => Mine().Any(f => f.Demon == a[0] && f.HpPercent <= a[1]));      // 2F03D0
        Ask(0x160, 1, a => Mine().Count() <= a[0]);                                       // 2E3B7C
        _commands[0x1EE] = new(0, _ => Mine().Count());                                   // 2E3E98
        Ask(0x1BA, 1, a => PercentOf(Mine()) <= a[0]);                                    // 2F6CF0

        // Almeno uno degli avversari. L'ultimo argomento dice quali: vedi Foes
        Ask(0x154, 2, a => Foes(a[1]).Any(f => f.HpPercent <= a[0]));                     // 2DBC2C
        Ask(0x163, 2, a => Foes(a[1]).Any(f => f.Has(a[0])));                             // 2E3C68
        Ask(0x23D, 2, a => Foes(a[1]).Any(f => !f.Has(a[0])));                            // 2FFC8C
        Ask(0x16C, 2, a => Foes(a[1]).Any(f => f.Demon == a[0]));                         // 2DBD58
        Ask(0x16F, 2, a => Foes(a[1]).Any(f => BoostOf(f, a[0]) >= 1));                   // 3121AC
        Ask(0x173, 2, a => Foes(a[1]).Any(f => BoostOf(f, a[0]) <= -1));                  // 3184F8
        Ask(0x265, 3, a => Foes(a[0]).Any(f => BoostOf(f, a[1]) == a[2]));                // 2F0888: qui "quali" è il primo
        Ask(0x176, 1, a => Foes(a[0]).Any(f => f.Tetrakarn));                             // 32502C
        Ask(0x178, 1, a => Foes(a[0]).Any(f => f.Makarakarn));                            // 327950
        Ask(0x17A, 1, a => Foes(a[0]).Any(f => f.Tetraja));                               // 323158
        Ask(0x183, 2, a => Foes(a[1]).Any(f => Takes(f, a[0], 3)));                       // 2FF3B4
        Ask(0x185, 2, a => Foes(a[1]).Any(f => Takes(f, a[0], 4)));                       // 2FFB7C
        Ask(0x187, 2, a => Foes(a[1]).Any(f => Takes(f, a[0], 1)));                       // 2F73DC
        Ask(0x189, 2, a => Foes(a[1]).Any(f => Takes(f, a[0], 2)));                       // 2F0E94
        Ask(0x1BD, 2, a => Foes(a[1]).Any(f => Takes(f, a[0], 0) || Takes(f, a[0], 2)));  // 2F74EC
        Ask(0x18C, 2, a => Foes(a[1]).Any(f => LastElement(f) == a[0]));                  // 323354
        Ask(0x18F, 2, a => Foes(a[1]).Any(f => f.LastSkill == a[0]));                     // 323460
        Ask(0x198, 3, a => Foes(a[2]).Any(f => f.Demon == a[0] && f.Level >= a[1]));      // 2FF928
        Ask(0x19B, 3, a => Foes(a[2]).Any(f => f.Demon == a[0] && BoostOf(f, a[1]) >= 1)); // 31CAE8
        Ask(0x15F, 2, a => Foes(a[1]).Count() <= a[0]);                                   // 2E3D70
        Ask(0x15B, 2, a => Foes(a[1]).ToArray() is var f && (f.Length == 0 ? 0 : f.Sum(x => x.Level) / f.Length) >= a[0]); // 2F0D84
        Ask(0x1B9, 2, a => PercentOf(Foes(a[1])) <= a[0]);                                // 2F7168
        Ask(0x161, 1, a => (_field.Fighters.Any(f => f.Hero) ? 1 : 0) <= a[0]);           // 2FF2E0
    }

    // "Miei" e "avversari" nel gioco sono sempre nemici e squadra del giocatore, chiunque stia decidendo. L'ospite è della squadra (0x00249B0C).
    private IEnumerable<Fighter> Mine() => _field.Side(true);

    /// <summary>
    /// 0: tutta la squadra, protagonista compreso. −1: solo i demoni. Da 1 a 4 il gioco intende una delle sue squadre, e il
    /// protagonista resta fuori: qui ce n'è una sola.
    /// </summary>
    private IEnumerable<Fighter> Foes(int which) => _field.Side(false).Where(f => which == 0 || !f.Hero);

    /// <summary>L'elemento dell'ultima abilità usata (0x002459C0), −1 se non ne ha usate.</summary>
    private int LastElement(Fighter f) => _skill(f.LastSkill)?.Element ?? -1;
    private static int BoostOf(Fighter f, int which) => which is >= 0 and < 3 ? f.Boosts[which] : 0;
    private static bool Takes(Fighter f, int element, int kind) => element >= 0 && element < f.Resistances.Length && f.Resistances[element].Kind == kind;
    private static int PercentOf(IEnumerable<Fighter> side) => side.ToArray() is { Length: > 0 } f && f.Sum(x => x.MaxHp) is > 0 and var max ? f.Sum(x => x.Hp) * 100 / max : 0;

    /// <summary>
    /// Sceglie i bersagli (0x0024C828). Le azioni che colpiscono un gruppo lo prendono tutto; per le altre conta il modo.
    /// </summary>
    private void Aim(int mode, int argument)
    {
        var reach = _kind == ActionKind.Skill ? _skill(_value)?.Reach ?? Reach.OneFoe : _kind == ActionKind.Attack ? _self.Strike.Reach : Reach.OneAlly;
        if (reach == Reach.Everyone) { _targets = _field.Fighters.Where(f => f.Standing).ToList(); return; }
        bool allies = reach is Reach.OneAlly or Reach.AllAllies;
        var all = _field.Side(allies == _self.Enemy).Where(f => f.Ward is not { Hidden: true }).ToList(); // 0x003C8608
        if (reach is Reach.AllFoes or Reach.RandomFoes or Reach.AllAllies) { _targets = all.Where(f => !f.Guest).ToList(); return; }

        IEnumerable<Fighter> pool = mode switch
        {
            7 or 9 => all.Where(f => f.Has(argument)),
            8 or 10 => all.Where(f => !f.Has(argument)),
            11 => all.Where(f => f.Hero),
            12 => all.Where(f => !f.Hero),
            13 => all.Where(f => f.Demon == argument),
            14 => all.Where(f => f.Demon != argument),
            16 => all.Where(f => f != _self),
            17 => all.Where(f => Takes(f, argument, 3)),
            18 => all.Where(f => Takes(f, argument, 4)),
            19 => all.Where(f => Takes(f, argument, 1)),
            20 => all.Where(f => Takes(f, argument, 2)),
            21 => all.Where(f => !Takes(f, argument, 3)),
            22 => all.Where(f => !Takes(f, argument, 4)),
            23 => all.Where(f => !Takes(f, argument, 1)),
            24 => all.Where(f => !Takes(f, argument, 2)),
            25 => all.Where(f => BoostOf(f, argument) >= 1),
            26 => all.Where(f => BoostOf(f, argument) <= -1),
            27 => all.Where(f => !Takes(f, argument, 3) && !Takes(f, argument, 4) && !Takes(f, argument, 1)),
            _ => all,
        };
        var from = pool.ToList();
        // Nel gioco un elenco vuoto legge memoria a caso. Qui si torna a tutti: succede solo se lo script non ha controllato.
        if (from.Count == 0) from = all;
        if (from.Count == 0) { _targets = new List<Fighter>(); return; }
        Fighter one = mode switch
        {
            1 => Usual(all),
            // a parità vince l'ultimo dell'elenco, come nel gioco
            3 => from.Aggregate((a, b) => b.Hp <= a.Hp ? b : a),
            4 => Healthiest(from),
            5 => from.MinBy(f => f.Mp)!, // qui invece vince il primo
            6 => from.MaxBy(f => f.Mp)!,
            15 => _self,
            _ => from[_field.Random.UpTo(from.Count - 1)],
        };
        _targets = new List<Fighter> { one };
    }

    /// <summary>
    /// La mira di quasi tutti (modo 1). Con tre bersagli o più: 35% quello con più PV, 35% il secondo, 30% il terzo.
    /// Con due: 60 e 40. Il giocatore ha l'impressione che mirino a caso, ma i più deboli sono al riparo.
    /// </summary>
    private Fighter Usual(List<Fighter> all)
    {
        int roll = _field.Random.UpTo(99);
        var sorted = all.OrderByDescending(f => f.Hp).ToList();
        if (all.Count >= 3) return roll < 30 ? sorted[2] : roll < 65 ? sorted[1] : Healthiest(all);
        // il gioco qui guarda quanti sono nella squadra del giocatore, non quanti sono i bersagli
        if (_field.Team(false).Count() != 2) return all[_field.Random.UpTo(all.Count - 1)];
        return roll < 40 ? sorted[^1] : Healthiest(all);
    }

    private static Fighter Healthiest(List<Fighter> from) => from.Aggregate((a, b) => b.Hp >= a.Hp ? b : a);
}
