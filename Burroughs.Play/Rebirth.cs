using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Play;

/// <summary>Come si ricomincia dopo un finale: le prime due risposte di clearSaveProc. La terza ripete la spiegazione.</summary>
public enum Rebirth { Reincarnation, NewLife }

public sealed partial class Playthrough
{
    /// <summary>Alzate da un finale: i titoli di coda visti una volta si possono saltare, e la difficoltà si sceglie dall'inizio (0x001C35D8, 0x001B0FE0).</summary>
    public const int CreditsSeen = 0x565, Expert = 0x555, Cleared = 0x556;
    /// <summary>Con la reincarnazione il menu mostra subito ciò che la storia sblocca più avanti.</summary>
    private static readonly int[] Awake = { 0x410, 0x466 };

    /// <summary>L'ultimo oggetto dell'elenco che passa: dopo ci sono quelli importanti e le reliquie (0x003951F4).</summary>
    public const int LastCarried = 830;

    /// <summary>Skill Expansion e Demon Skill+: di queste App i livelli restano.</summary>
    public static bool Endures(int app) => app is >= 0x77 and <= 0x7E;

    /// <summary>I finali visti, nell'ordine in cui il posto di salvataggio ne accende le stelle (0x001A1954).</summary>
    public static readonly int[] Endings = { 0x67A, 0x67B, 0x679, 0x678 };

    /// <summary>Le bandiere che un finale non abbassa: fusioni permesse, finali visti, difficoltà (0x001C35D8).</summary>
    public static bool Outlives(int flag) => flag switch
    {
        0x452 or 0x453 or 0x454 or 0x46F => false,
        >= 0x426 and < 0x45C or 0x464 or >= 0x467 and < 0x475 => true,
        Expert or Cleared or 0x557 => true,
        >= 0x674 and <= 0x67B => true,
        >= 0x800 and < 0xA20 => true,
        _ => false,
    };

    /// <summary>
    /// La partita da cui si ricomincia: senza un posto, perché comincia dal prologo. Passano sempre compendio, analisi, Play Log, tempo, fusioni permesse e
    /// alcune App; reincarnandosi anche il livello di Flynn con ciò che sa e indossa, Macca, punti App, oggetti e l'affetto dei demoni (0x001C3B90 lo azzera, 0x001C3B74 no). I demoni no, in nessuno dei due casi:
    /// l'originale riporta solo quello affidato al servizio in rete, che qui non c'è.
    /// </summary>
    public SavedGame Reborn(Rebirth how)
    {
        Gather();
        Hero?.Rest(); // 0x00334110
        var was = Record(null);
        bool same = how == Rebirth.Reincarnation;
        var flags = was.Flags.Where(Outlives).Concat(new[] { CreditsSeen, Expert, Cleared }).Concat(same ? Awake : Array.Empty<int>()).Distinct().ToArray();
        return was with
        {
            Flags = flags,
            Squad = same ? was.Squad.Where(f => f.Hero).ToArray() : Array.Empty<Burroughs.Battle.FighterRecord>(),
            Macca = same ? was.Macca : 0,
            AppPoints = same ? was.AppPoints : 0,
            Bag = same ? was.Bag.Where(b => b[0] <= LastCarried && b[1] > 0).ToArray() : Array.Empty<int[]>(),
            Apps = (was.Apps ?? Array.Empty<int>()).Where(Endures).ToArray(),
            Ambush = 0, Beside = Array.Empty<int>(), Fondness = same ? was.Fondness : Array.Empty<int[]>(), Skilled = Array.Empty<int>(), Quests = null, Leaning = 0, Debt = 0, Defeats = 0,
            Hoarded = null, Posts = null, Seen = null, Sales = null, Sorts = null, Terminals = null, Charted = null, Surveyed = Array.Empty<int>(), TerminalName = null,
            Spotted = null, Zoom = 0, Sprung = null, Resting = null, Patrols = null, Dens = null, Den = null, Combed = null, Named = null, Heard = null, Warned = null, Broken = null, Noticed = null, Chat = 0, Cleared = true,
        };
    }
}
