using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>
/// In che ordine stanno abilità, oggetti ed equipaggiamento nel menu (0x002831F0). L'elenco si rifà nell'ordine scelto l'ultima volta; prima di ogni scelta vale il primo criterio
/// (0x002CF308). Di ogni confronto il gioco ha le due versioni, una lo specchio dell'altra: all'indietro si rovescia tutto, anche i pari merito.
/// </summary>
public static class Shelving
{
    /// <summary>Gli elenchi, col numero di chi si ricorda la scelta. Le reliquie non si ordinano (0x003315FC).</summary>
    public const int Skills = 1, Expendables = 3, Valuables = 4, Apps = 13;
    /// <summary>L'equipaggiamento ha un elenco per genere (0x0018914C): spade, pistole, proiettili, testa, busto, gambe, accessori.</summary>
    public static int SlotOf(GearKind kind) => kind switch { GearKind.Sword => 5, GearKind.Gun => 6, GearKind.Bullets => 7, GearKind.Head => 8, GearKind.Body => 9, GearKind.Legs => 10, _ => 11 };

    private static readonly SortKey[] Arms = { SortKey.Attack, SortKey.Range, SortKey.Hits, SortKey.Name }, Shots = { SortKey.Attack, SortKey.Kind, SortKey.Added, SortKey.Name },
        Clothes = { SortKey.Hp, SortKey.Strength, SortKey.Dexterity, SortKey.Magic, SortKey.Agility, SortKey.Luck, SortKey.Name }, Mail = { SortKey.Hp, SortKey.Resists, SortKey.Name },
        Trinkets = { SortKey.Trinket, SortKey.Name }, Known = { SortKey.Skill, SortKey.Owner, SortKey.Cost, SortKey.Effect, SortKey.Range, SortKey.Name },
        Goods = { SortKey.Type, SortKey.Owned, SortKey.Name }, Keys = { SortKey.Sort, SortKey.Owned, SortKey.Name },
        Shop = { SortKey.Sort, SortKey.Points, SortKey.Obtained, SortKey.Name };

    /// <summary>I criteri di un elenco, dall'alto (0x0018A2E0, 0x0033138C, 0x0018844C).</summary>
    public static SortKey[] KeysOf(int slot) => slot switch { Skills => Known, Expendables => Goods, Valuables => Keys, 5 or 6 => Arms, 7 => Shots, 9 => Mail, 11 => Trinkets, Apps => Shop, _ => Clothes };

    private static (SortKey By, bool Falls) Last(IDictionary<int, int> last, int slot) => last.TryGetValue(slot, out int was) ? ((SortKey)(was & 0x7F), was >= 0x80) : (KeysOf(slot)[0], false);
    private static T[] Turned<T>(IEnumerable<T> all, bool falls) => falls ? all.Reverse().ToArray() : all.ToArray();

    /// <summary>Un'abilità di qualcuno: quella vera se non è passiva, il posto in ordine alfabetico, quanto gli costa, e che demone è: il numero della specie (+0x46 della scheda, 0x0021910C), non da quanto sta in squadra. Flynn è lo zero.</summary>
    public readonly record struct Spell(int Id, Skill? Active, int Letter, int Cost, int Owner);

    private const int Last99 = 99;
    // 0x0024C7B4: prima le cure, poi gli stati, gli attacchi, il sostegno.
    private static int GenreOf(Skill? s) => s == null ? Last99 : s.Kind switch { <= 2 => 2, 4 => 1, 7 or 8 or 9 => 3, 5 or 6 or 10 => 4, _ => 0 };
    // 0x0024C740: prima gli attacchi.
    private static int EffectOf(Skill? s) => s == null ? Last99 : s.Kind switch { 3 => 1, 4 => 2, 7 or 8 or 9 => 3, 5 or 6 or 10 => 4, _ => 0 };
    // 0x00250614: prima chi prende tutti, poi uno solo, poi a caso.
    private static int RangeOf(Skill? s) => s == null ? Last99 : s.Aim switch { 0 or 2 or 7 => 1, 6 => 2, 4 => 3, _ => 0 };

    /// <summary>
    /// Le abilità: per genere (0x0025779C), per proprietario (0x0021910C), dalla più cara (0x001F5E38), per effetto e poi dalla più forte (0x002C6CA4), per bersaglio (0x00218FE8), per
    /// nome e poi proprietario (0x0021904C). Chi è pari sta nell'ordine per genere: bersaglio, forza, numero, proprietario.
    /// </summary>
    public static T[] Order<T>(IEnumerable<T> all, Func<T, Spell> of, IDictionary<int, int> last)
    {
        var (by, falls) = Last(last, Skills);
        var rows = all.Select(x => (X: x, S: of(x)));
        var first = by switch
        {
            SortKey.Owner => rows.OrderBy(r => r.S.Owner),
            SortKey.Cost => rows.OrderByDescending(r => r.S.Cost),
            SortKey.Effect => rows.OrderBy(r => EffectOf(r.S.Active)).ThenByDescending(r => r.S.Active?.Power ?? 0),
            SortKey.Range => rows.OrderBy(r => RangeOf(r.S.Active)),
            SortKey.Name => rows.OrderBy(r => r.S.Letter).ThenBy(r => r.S.Owner),
            _ => rows.OrderBy(_ => 0),
        };
        return Turned(first.ThenBy(r => GenreOf(r.S.Active)).ThenBy(r => RangeOf(r.S.Active)).ThenByDescending(r => r.S.Active?.Power ?? 0).ThenBy(r => r.S.Id).ThenBy(r => r.S.Owner).Select(r => r.X), falls);
    }

    /// <summary>Gli oggetti: per genere (0x00219540, 0x002E4968), da quello di cui se ne ha di più (0x00206F30, 0x002E491C), per nome (0x00206F7C, 0x002E4998).</summary>
    public static T[] Order<T>(IEnumerable<T> all, Func<T, (Thing What, int Have)> of, int slot, IDictionary<int, int> last)
    {
        var (by, falls) = Last(last, slot);
        return Turned(all.OrderBy(x => by switch { SortKey.Owned => -of(x).Have, SortKey.Name => of(x).What.Letter, _ => 0 }).ThenBy(x => of(x).What.Rank), falls);
    }

    /// <summary>
    /// L'equipaggiamento: dal meno potente (0x00206DCC), per bersaglio (0x002E4764), da chi colpisce più volte (0x002DCCD0), per elemento (0x00219434), prima chi dà uno stato
    /// (0x00206D38), da chi dà più HP (0x001F6384) o più di una statistica (0x00206EF0 e seguenti), per la resistenza migliore (0x002DCD68), per nome (0x002193E0). Chi è pari sta per
    /// genere, o per numero se si guardava una statistica.
    /// </summary>
    public static T[] Order<T>(IEnumerable<T> all, Func<T, (Gear Piece, Thing What)> of, GearKind kind, IDictionary<int, int> last)
    {
        var (by, falls) = Last(last, SlotOf(kind));
        var rows = all.Select(x => (X: x, G: of(x).Piece, W: of(x).What));
        var first = by switch
        {
            SortKey.Attack => rows.OrderBy(r => r.G.Strike.Power),
            SortKey.Range => rows.OrderBy(r => r.G.Aim),
            SortKey.Hits => rows.OrderByDescending(r => r.G.Strike.MaxHits).ThenByDescending(r => r.G.Strike.MinHits),
            SortKey.Kind => rows.OrderBy(r => r.G.Strike.Element),
            SortKey.Added => rows.OrderByDescending(r => r.G.Strike.Ailment),
            SortKey.Hp => rows.OrderByDescending(r => r.G.Hp),
            >= SortKey.Strength and <= SortKey.Luck => rows.OrderByDescending(r => r.G.Stats[by - SortKey.Strength]).ThenBy(r => r.G.Id),
            SortKey.Resists => rows.OrderBy(r => BestOf(r.G).Where).ThenByDescending(r => BestOf(r.G).Worth),
            SortKey.Name => rows.OrderBy(r => r.W.Letter),
            _ => rows.OrderBy(_ => 0),
        };
        return Turned(first.ThenBy(r => r.W.Rank).Select(r => r.X), falls);
    }

    // 0x001A7FA4: Flynn e la mappa, le trattative, la squadra, i demoni, il resto.
    private static readonly int[] Genres = { 2, 3, 0, 5, 4, 1 };

    /// <summary>
    /// Le App (0x00241EB4): per genere (0x001A7FA4), per costo con le nascoste in fondo anche all'indietro (0x001B1870, 0x00219570), prima le comprate (0x0019D650), per nome (0x001A8104).
    /// Chi è pari sta al suo posto nella tabella. Finché non si sceglie niente vale il numero dell'App (0x00248954), non il primo criterio come negli altri elenchi.
    /// </summary>
    public static T[] Order<T>(IEnumerable<T> all, Func<T, (GauntletApp App, AppState State)> of, IDictionary<int, int> last)
    {
        if (!last.ContainsKey(Apps)) return all.OrderBy(x => of(x).App.Id).ToArray();
        var (by, falls) = Last(last, Apps);
        var sorted = Turned(all.OrderBy(x => of(x) is var a && by switch
        {
            SortKey.Points => a.App.Cost, SortKey.Obtained => a.State == AppState.Owned ? 0 : 1, SortKey.Name => a.App.Letter, _ => Genres.ElementAtOrDefault(a.App.Kind),
        } is var key ? key : 0).ThenBy(x => of(x).App.Order), falls);
        return by == SortKey.Points ? sorted.OrderBy(x => of(x).State == AppState.Hidden).ToArray() : sorted;
    }

    private const int Elements = 8, Nowhere = 18;
    /// <summary>La resistenza migliore, e di quale elemento è: assorbe, riflette, annulla, resiste (0x00288AD4). Fra due uguali la prima.</summary>
    private static (int Where, int Worth) BestOf(Gear g)
    {
        var (where, worth) = (Nowhere, 0);
        for (int i = 0; i < Elements; i++) if (g.Resistances[i].Kind switch { 1 => 2, 2 => -1, 3 => 3, 4 => 4, 5 => 1, _ => 0 } is var w && w > worth) (where, worth) = (i, w);
        return (where, worth);
    }
}
