using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Play;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>
/// Ciò che si guadagna, mostrato: la squadra coi suoi punti, poi, se Flynn è salito, la sua scheda e i punti App. È la stessa sequenza dopo una
/// battaglia e dopo un incarico, come nel gioco (0x0018CE7C).
/// </summary>
public sealed class Rewards
{
    private readonly BattleResult _page;
    private readonly Func<BattleTale> _tale;
    private readonly Func<bool> _gone;
    private readonly string _script, _all;
    private readonly string[] _races;

    /// <param name="tale">Chi fa parlare gli script della schermata.</param>
    /// <param name="gone">Chi guardava se n'è andato: si smette.</param>
    public Rewards(string all, BattleResult page, Func<BattleTale> tale, Func<bool> gone)
    {
        (_page, _tale, _gone, _all) = (page, tale, gone, all);
        _script = Path.Combine(all, "battaglia", "risultati", "Result");
        string index = Path.Combine(all, "battaglia", "tabelle", "NKMSortIndex.tbb");
        _races = GameFiles.Exists(index) ? GameTables.Races(TbcrFile.Parse(GameFiles.ReadAllBytes(index))) : Array.Empty<string>();
    }

    /// <summary>Un oggetto come lo mostra la schermata.</summary>
    /// <param name="fresh">Non se ne era mai avuto uno.</param>
    public static BattleResult.Found Of(int item, Thing thing, int many, bool fresh) => new(thing?.Name ?? $"{item}", thing == null ? 0 : LootPanel.IconOf(thing), many, fresh);

    public static bool Ready(string all) => GameFiles.Exists(Path.Combine(all, "battaglia", "risultati", "Result.bf"));

    /// <summary>Com'è la squadra adesso: da prendere prima di dare i punti.</summary>
    public static Dictionary<Fighter, Before> Standing() => Before.Of(Party.Squad);

    /// <param name="before">Com'era la squadra prima.</param>
    /// <param name="purse">Il denaro di prima.</param>
    /// <returns>Falso se si è smesso a metà.</returns>
    public async Task<bool> Show(Fighter[] party, IReadOnlyDictionary<Fighter, Before> before, IReadOnlyList<Gain> gains,
        BattleResult.Found[] items, int purse, int won, BattleResult.Of of = BattleResult.Of.Battle)
    {
        var growth = Party.Growth;
        Story.Now.Cherish(gains);
        BattleResult.Member Of(Fighter f)
        {
            var was = before[f];
            return new(f.Name, Risen(f), f.Hero ? "st_bu_pc001" : $"st_bu_en{Party.PictureOf(f.Demon):000}",
                new ResultCard(was.Level, was.Experience, gains.FirstOrDefault(g => g.Who == f)?.Experience ?? 0, growth?.Price(was.Level, f.Sheet?.Level) ?? (_ => 0)), f, f.Hero ? 0 : Party.PictureOf(f.Demon));
        }
        // Ognuno nel posto che ha in squadra: uno vuoto resta vuoto (visto in Pocky).
        var seats = new BattleResult.Member[Playthrough.Fielded];
        var posts = Story.Now.Posts;
        foreach (var f in party.OrderByDescending(f => f.Hero || posts.Contains(f)))
        {
            int seat = f.Hero ? 0 : 1 + Array.IndexOf(posts.ToArray(), f);
            if (seat == 0 && !f.Hero || seats[seat] != null) seat = Array.IndexOf(seats, null);
            if (seat >= 0) seats[seat] = Of(f);
        }
        var fielded = seats.OfType<BattleResult.Member>().ToArray();
        var reserve = Party.Squad.Where(f => !f.Hero && before.ContainsKey(f) && fielded.All(m => m.Who != f)).Select(Of).ToArray();
        var order = Party.Squad.Where(before.ContainsKey).Select(f => fielded.Concat(reserve).FirstOrDefault(m => m.Who == f)).OfType<BattleResult.Member>().OrderByDescending(m => m.Who.Hero).ToArray();
        await _page.Tally(seats, reserve, order, items, purse, won, of);
        if (_gone()) return false;
        if (growth == null) return await Settle();
        // Prima Flynn, poi i demoni nell'ordine della squadra (0x00217590). Che cosa gli succede è già deciso.
        var grown = _page.Demon == null ? Array.Empty<(Gain, Omens)>() : gains.Where(g => !g.Who.Hero && g.Levels > 0).Select(g => (g, Story.Now.Foresee(g)))
            .Select(g => of == BattleResult.Of.Fusion ? (g.g, g.Item2 with { Change = Change.None }) : g).ToArray(); // dopo una fusione nessuno si trasforma (0x0018DD84)
        if (gains.FirstOrDefault(g => g.Who.Hero && g.Levels > 0) is { } risen && !await Rise(risen, before[risen.Who], growth)) return false;
        foreach (var (gain, omens) in grown)
            if (!await new Ripening(_all, _page.Demon, _tale, _gone).Show(gain, Party.Roster.Again(before[gain.Who].Sheet), omens)) return false;
        // Chi aspettava già da prima (un salvataggio, una fusione senza questa pagina) decide adesso.
        if (_page.Demon != null)
            foreach (var late in Party.Squad.Where(f => !f.Hero && f.Waiting.Count > 0).ToArray())
                if (!await new Ripening(_all, _page.Demon, _tale, _gone).Choose(late)) return false;
        return await Settle();
    }

    /// <summary>Per ultimo Caronte, se gli si deve qualcosa e adesso ce n'è abbastanza (0x0018F0CC).</summary>
    private async Task<bool> Settle()
    {
        if (Charon.Settles(Story.Debt, Story.Macca) is not { } asks) return true;
        await _tale().Tell(_script, asks);
        await _tale().Purse();
        _tale().Hush();
        return !_gone();
    }

    private async Task<bool> Rise(Gain risen, Before had, Growth growth)
    {

        var spread = await _page.Rise(risen.Who, (had.MaxHp, had.MaxMp), (int)Party.Lacks(risen.Who), risen.Levels, (name, value) => _tale().Tell(_script, name, value, name == "ParamCheck"));
        if (_gone()) return false;
        for (int stat = 0; stat < spread.Length; stat++) for (int i = 0; i < spread[stat]; i++) risen.Who.Spend(stat);
        await _page.Points(Story.AppPoints, risen.Levels * BattleResult.AppPointsPerLevel, (name, value) => _tale().Tell(_script, name, value, true));
        if (_gone()) return false;
        Story.AppPoints += risen.Levels * BattleResult.AppPointsPerLevel;
        Godot.GD.Print($"livello {risen.Who.Level}: caratteristiche {string.Join(" ", risen.Who.Stats)}, punti App {Story.AppPoints}");
        return true;
    }

    /// <summary>Sono di Result.bf ma le mostra il programma: la 200 per il protagonista, la 201 per un demone con la sua razza.</summary>
    private string Risen(Fighter f) => Dialogue.Parse(GameFiles.ReadAllBytes(_script + ".mbm"), (code, _) => code switch { 0x43 or 0x73 => f.Name, 0x75 => f.Race >= 0 && f.Race < _races.Length ? _races[f.Race] : "", _ => "" })
        .TryGetValue(f.Hero ? 200 : 201, out var pages) && pages.Length > 0 ? pages[0].Text.Trim() : "";
}
