using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>
/// Un demone è salito di livello: si presenta com'è diventato, impara, forse un'abilità muta, forse insegna a Flynn, si trasforma o porta un dono. L'ordine è
/// quello di 0x0018BFEC; ciò che dice viene da DevilLvUp.bf, coi testi del suo modo di parlare.
/// </summary>
public sealed class Ripening
{
    private const int WhisperKnown = 1030;

    private readonly DemonPage _page;
    private readonly Func<BattleTale> _tale;
    private readonly Func<bool> _gone;
    private readonly string _result, _script, _voices, _all;
    private readonly ParleySheet[] _kin;
    private readonly SkillBook _book;

    public Ripening(string all, DemonPage page, Func<BattleTale> tale, Func<bool> gone)
    {
        (_all, _page, _tale, _gone) = (all, page, tale, gone);
        string results = Path.Combine(all, "battaglia", "risultati"), kin = Path.Combine(all, "battaglia", "tabelle", "NKMBaseTable.tbb");
        (_result, _script, _voices) = (Path.Combine(results, "Result"), Path.Combine(results, "DevilLvUp"), Path.Combine(results, "demoni"));
        _kin = GameFiles.Exists(kin) ? ParleySheet.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(kin))) : Array.Empty<ParleySheet>();
        _book = SkillBook.Of(Path.Combine(all, "interfaccia"));
    }

    public static bool Ready(string all) => GameFiles.Exists(Path.Combine(all, "battaglia", "risultati", "DevilLvUp.bf")) && Directory.Exists(Path.Combine(all, "battaglia", "risultati", "demoni"));

    // Di chi e di che cosa si parla: i testi hanno i segnaposto, e questi li riempiono.
    private Fighter _who;
    private int _first, _second, _thing;

    private string Fill(int code, int what) => code switch
    {
        0x71 => _who.Name, 0x72 => Item(_thing), 0x73 => _who.Name, 0x75 => Party.RaceOf(_who), 0x77 => NameOf(what == 2 ? _second : _first), 0x43 => Story.HeroName, _ => null,
    };

    private string NameOf(int skill) => _book.Look(skill, Party.Roster?.SkillOf(skill)).Name;
    private string Item(int thing) => _tale().ThingName(thing);

    private string Voice()
    {
        int tone = _who.Demon < _kin.Length ? _kin[_who.Demon].Tone : 0;
        string file = Path.Combine(_voices, "dMsg_" + Negotiation.ToneName(tone));
        return GameFiles.Exists(file + ".mbm") ? file : Path.Combine(_voices, "dMsg_Unknown");
    }

    /// <summary>Lo dice il demone.</summary>
    private Task<int> Says(string procedure, bool aside = true)
    {
        _tale().Cues.Grown = _who.Demon;
        return _tale().Tell(_script, procedure, 0, aside, Voice(), Fill);
    }
    /// <summary>Lo dice il gioco.</summary>
    private Task<int> Told(string procedure, int number = 0) => _tale().Tell(_result, procedure, number, true, _result, Fill);

    /// <summary>Chi è appena nato da una fusione si presenta; se è andata storta prima si scusa Mido, senza nessuno davanti (procedure 16 e 17, visto in Pocky). Sta davanti come nelle trattative.</summary>
    /// <param name="dims">Fa buio, col ritratto ancora lì.</param>
    public async Task Greet(Fighter who, bool stray, Func<Task> dims = null)
    {
        _who = who;
        if (stray)
        {
            await Says("ProcUniteAccident", aside: false);
            if (_gone()) return;
        }
        _tale().Steps(who.Demon);
        await Says("ProcNkmResult", aside: false);
        if (_gone()) return;
        if (dims != null) await dims();
        if (_gone()) return;
        _tale().Steps(null);
        _tale().Hush();
    }

    /// <returns>Falso se si è smesso a metà.</returns>
    public async Task<bool> Show(Gain gain, Fighter was, Omens omens)
    {
        _who = gain.Who;
        GD.Print($"{_who.Name} al livello {_who.Level}: imparate {gain.Learned.Count}, in attesa {_who.Waiting.Count}{(omens.Mutates ? ", muta" : "")}{(omens.Whispers ? ", sussurra" : "")}{(omens.Gives ? ", dono" : "")}, trasformazione {omens.Change}");
        _page.Level(_who, was);
        await Told("ProcNkmLevelup", gain.Levels);
        if (_gone()) return false;
        if (gain.Learned.Count > 0) Fronts();
        // Le impara una per volta: chi non trova posto arriva come le altre, poi si sceglie (visto in Pocky).
        for (int i = 0; i < gain.Learned.Count; i++)
        {
            var later = gain.Learned.Skip(i).ToArray();
            _page.Learn(_who, _who.Skills.Where(s => !later.Contains(s)).ToArray(), later.Concat(_who.Waiting).Concat(Ahead()).ToArray());
            await Says("ProcNkmSkillGet");
            if (_gone()) return false;
            await _page.Arrive(gain.Learned[i]);
            if (_gone()) return false;
        }
        if (!await Settle(announced: true)) return false;
        if (omens.Mutates && !await Mutate()) return false;
        if (omens.Whispers && !await Whisper()) return false;
        if (omens.Change != Change.None && !await Evolve(omens.Change)) return false;
        if (omens.Gives && !await Give()) return false;
        _tale().Hush();
        _page.Close();
        _tale().Steps(null);
        return true;
    }

    private System.Collections.Generic.IEnumerable<int> Ahead() => _who.Sheet?.Learned(_who.Level, 999, _who.Skills) ?? Array.Empty<int>();

    /// <summary>Solo le abilità che aspettano un posto.</summary>
    public async Task<bool> Choose(Fighter who)
    {
        _who = who;
        if (!await Settle()) return false;
        _tale().Hush();
        _page.Close();
        _tale().Steps(null);
        return true;
    }

    /// <summary>
    /// Le abilità senza posto: per ognuna si sceglie a che cosa rinunciare (0x0018DDA0). Il cursore parte dalla prima di quelle che sa; alla nuova si rinuncia con Y (visto in Pocky).
    /// </summary>
    private async Task<bool> Settle(bool announced = false)
    {
        if (_who.Waiting.Count > 0) Fronts();
        while (_who.Waiting.Count > 0)
        {
            int skill = _who.Waiting[0], row = 0;
            if (announced)
            {
                _page.Learn(_who, _who.Skills.ToArray(), _who.Waiting.Concat(Ahead()).ToArray());
                await Says("ProcNkmSkillGet");
                if (_gone()) return false;
            }
            _page.List(_who, offered: skill);
            await Says("ProcNkmSkillSel");
            while (true)
            {
                if (_gone()) return false;
                int chosen = await _page.Pick(_who.Skills.Length, _ => true, row, ends: DemonPage.EndWord);
                if (_gone()) return false;
                _first = chosen < 0 ? skill : _who.Skills[row = chosen];
                if (await Told("SkillSelectCheck") != 0) continue;
                if (_gone()) return false;
                var rest = _who.Waiting.Skip(1).Concat(Ahead()).ToArray();
                if (chosen >= 0) await _page.Arrive(skill, chosen, () => _tale().Cry(_who.Demon, DemonVoices.Speaks), rest); // 0x001CB158
                else await _page.Refuse(skill, row, rest, () => _tale().Cry(_who.Demon, DemonVoices.Glad)); // 0x001CAFBC, col segno che 0x0018E75C accende al sì
                if (_gone()) return false;
                _who.Learn(skill, chosen);
                _who.Waiting.Remove(skill);
                break;
            }
        }
        return true;
    }

    private async Task<bool> Mutate()
    {
        var (slot, skill) = Story.Now.Mutation(_who);
        if (skill == 0) return true;
        (_first, _second) = (_who.Skills[slot], skill);
        Fronts();
        _page.List(_who, offered: skill, lost: slot);
        await Says("ProcNkmSkillChange");
        while (true)
        {
            if (_gone()) return false;
            int row = await _page.Pick(_who.Skills.Length + 1, r => r == slot || r == _who.Skills.Length, _who.Skills.Length, ends: DemonPage.CancelWord);
            if (_gone()) return false;
            if (row >= 0 && await Told("SkillChangeCheck") == 0) break;
            if (row >= 0 || await Told("SkillChangeCanselCheck") != 0) continue;
            _page.List(_who);
            _tale().Cry(_who.Demon, DemonVoices.Glad); // 0x0018EB4C
            await Says("ProcSkillChangeCancel");
            return !_gone();
        }
        _page.List(_who, offered: skill, lost: slot);
        _tale().Cry(_who.Demon, DemonVoices.Speaks); // 0x0018EA74
        await Says("ProcSkillChangeSelect");
        if (_gone()) return false;
        await _page.Arrive(skill, slot);
        Maturing.Mutate(_who, slot, skill);
        GD.Print($"{_who.Name}: {NameOf(_first)} muta in {NameOf(skill)}");
        return !_gone();
    }

    /// <summary>Insegna a Flynn finché chi gioca non è contento: solo allora vale (0x001CE98C). Le regole sono di <see cref="Burroughs.Play.Whispering"/>.</summary>
    private async Task<bool> Whisper()
    {
        _who.Whispered = true;
        if (Party.Hero is not { } hero || Story.Now.Lessons(_who) is not { } lesson) return true;
        _tale().Hush();
        _tale().Whispers(true);
        _page.Hums?.Invoke(Murmurs + (_who.Sheet?.Voice ?? 0));
        await _page.Teach(_who, lesson);
        if (_gone()) return false;
        Fronts();
        if (!Story.Flags.Contains(WhisperKnown)) await _tale().Tell(_result, "ProcWhisperTutorial", 0, false, _result, Fill);
        if (_gone()) return false;
        if (Enumerable.Range(0, lesson.Shown.Count).Any(lesson.Grows))
        {
            await _page.Strengthen(Said(PoweredUp));
            if (_gone()) return false;
        }
        do
        {
            await Says("ProcWhisper");
            if (_gone()) return false;
            await _page.Whispers();
            if (_gone()) return false;
        }
        while (await Says("ProcWhisperEndCheck") != 0 && !_gone());
        if (_gone()) return false;
        Story.Now.Whisper(lesson);
        GD.Print($"{_who.Name} insegna a {hero.Name}: {string.Join(", ", hero.Skills.Select(s => $"{NameOf(s)} {hero.RankOf(s)}"))}");
        _page.Close();
        _tale().Whispers(false);
        _tale().Hush();
        _page.Hums?.Invoke(0);
        while (_tale().Whispering && !_gone()) await _page.ToSignal(_page.GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_gone()) return false;
        _page.Hums?.Invoke(Victory);
        return true;
    }
    private const int PoweredUp = 202;
    /// <summary>Il brano dei sussurri, uno per specie di voce (0x002F6734); finiti, e svanito il vortice, torna quello della vittoria (0x001CFEC0).</summary>
    private const int Murmurs = 0x8A, Victory = 0x3C;

    /// <summary>Una frase di ResultMsg che mostra il programma, non uno script.</summary>
    private string Said(int number) => Dialogue.Parse(GameFiles.ReadAllBytes(_result + ".mbm"), (code, what) => Fill(code, what) ?? "").TryGetValue(number, out var pages) && pages.Length > 0 ? pages[0].Text.Trim() : "";

    /// <summary>Se vuole trasformarsi, o se gli manca poco (stati 12 e 13): sta davanti a mezzo busto, senza schede.</summary>
    private async Task<bool> Evolve(Change change)
    {
        Alone();
        if (change == Change.Near) await Says("ProcNkmChangeFiled", aside: false);
        else if (await Says("ProcNkmChangePre", aside: false) != 0) { if (!_gone()) await Says("ProcNkmChangeCancel", aside: false); }
        else
        {
            if (_gone()) return false;
            await Says("ProcNkmChange", aside: false);
            if (_gone() || Story.Now.Evolve(_who) is not { } born) return !_gone();
            GD.Print($"{_who.Name} si trasforma in {born.Name}");
            _who = born;
            _tale().Hush();
            _page.Heard?.Invoke(Transforms);
            await _tale().Transforms(born.Demon);
            if (_gone()) return false;
            await Says("ProcNkmChangeAfter", aside: false);
        }
        return !_gone() && await Settle();
    }
    private const int Transforms = 0x115;

    /// <summary>Sta davanti a mezzo busto da quando la scheda se ne va, sussurri e doni compresi (visto in Pocky); accanto c'è il suo elenco.</summary>
    private void Fronts() => _tale().Steps(_who.Demon, aside: true);
    private void Alone() { _page.Close(); _tale().Hush(); _tale().Steps(_who.Demon); }

    /// <summary>Porta un oggetto: lo dice da vicino, e basta (stato 16, 0x0018ED0C).</summary>
    private async Task<bool> Give()
    {
        _thing = Story.Now.Present(_who);
        if (_thing == 0) return true;
        GD.Print($"{_who.Name} porta {Item(_thing)}");
        _tale().Present = _thing;
        Alone();
        await Says("ProcNkmGiftEvent", aside: false);
        return !_gone();
    }
}
