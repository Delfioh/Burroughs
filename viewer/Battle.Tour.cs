using System;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Godot;

namespace Burroughs.Viewer;

/// <summary>Prova di resistenza: gioca un incontro dopo l'altro come il pilota e scrive com'è finito. Non è del gioco.</summary>
public partial class Battle
{
    /// <summary>A che livello si fa la squadra di prova, al posto di --livello.</summary>
    private int? _lift;

    /// <summary>Nella storia contano gli script, vittoria compresa: i nostri reggono, e dal terzo turno basta un colpo.</summary>
    private void Prop(int least)
    {
        if (_battle == null || _over) return;
        foreach (var f in _party.Where(f => f.Hp > 0)) f.Hp = Math.Max(f.MaxHp, least);
        if (_battle.Turn >= 3) foreach (var f in _foes.Where(f => f.Hp > 1)) f.Hp = 1;
    }

    /// <summary>Il tasto di prova "regge": lo stesso sostegno finché la battaglia dura, con chi decide lasciato libero (il pilota, o chi gioca).</summary>
    private async System.Threading.Tasks.Task Hold()
    {
        for (var battle = _battle; battle == _battle && !_over && IsInsideTree(); await Wait(0.1)) Prop(9999);
    }

    /// <summary>Sei istanti di un'abilità in fila, in piccolo, con --foto: per guardarle tutte a fogli.</summary>
    private async System.Threading.Tasks.Task Strip(int id)
    {
        if (Viewer.Argument("foto") is not { } to) return;
        var strip = Image.CreateEmpty(6 * 200, 120, false, Image.Format.Rgb8);
        for (int i = 0; i < 6; i++)
        {
            await Frames(i == 0 ? 20 : 13);
            var shot = GetViewport().GetTexture().GetImage();
            shot.Convert(Image.Format.Rgb8);
            shot.Resize(200, 120, Image.Interpolation.Bilinear);
            strip.BlitRect(shot, new Rect2I(0, 0, 200, 120), new Vector2I(i * 200, 0));
        }
        strip.SavePng($"{to.Replace(".png", "")}-{id:000}.png");
    }

    /// <summary>Ogni abilità lanciata una volta da noi e una da un nemico, ognuna in una battaglia fresca: effetti, suoni, scritte e quello che viene dopo.</summary>
    /// <param name="range">Da che numero a quale, compresi: "1-99".</param>
    private async System.Threading.Tasks.Task Showcase(string range)
    {
        var ends = range.Split('-').Select(int.Parse).ToArray();
        _lift = 99;
        for (int id = ends[0]; id <= Math.Min(ends[^1], _skills.Length - 1); id++)
        {
            if (_skills[id] is not { } skill) continue;
            foreach (bool theirs in new[] { false, true })
            {
                (Party.Squad, _over) = (Array.Empty<Fighter>(), false);
                string how = "";
                int steps = 0;
                try
                {
                    ShowGroup(_group);
                    async System.Threading.Tasks.Task<bool> Rests() // il comando torna a chi gioca, o la battaglia è finita
                    {
                        for (; steps < 5 * 120; steps++)
                        {
                            await Wait(0.2);
                            if (_result is { Open: true }) _result.Hear(_result.Guess());
                            else if (_tale is { Running: true }) _tale.Hear("ui_accept");
                            else if (_over && !_celebrates) return true;
                            else if (Asking is { } one) Decide(one.Hero ? 1 : 0);
                            else if (_menu is { Playing: true }) _menu.Play();
                            else if (_menu is { Now: BattleMenu.Page.Commands or BattleMenu.Page.Skills, Ready: true }) return true;
                        }
                        return false;
                    }
                    if (!await Rests()) how = "BLOCCATO prima";
                    else
                    {
                        foreach (var f in _foes) f.Hp = Math.Max(1, f.MaxHp / 2);
                        foreach (var f in _party.Where(f => f != null)) (f.Hp, f.Mp) = (Math.Max(1, f.MaxHp / 2), f.MaxMp);
                        var who = theirs ? _battle.Side(true).First() : _menu.Actor;
                        _menu.Open(BattleMenu.Page.Quiet);
                        var on = _rounds.Anyone(who, skill, _battle);
                        if (on.Count == 0) how = "nessun bersaglio";
                        else if (!theirs) { Trouble.Watch(Strip(id)); Act(who, new BattleMenu.Order(skill), on); how = await Rests() ? "" : "BLOCCATO dopo"; } // vale come il suo turno: poi tocca agli altri
                        else if (await System.Threading.Tasks.Task.WhenAny(Resolve(who, skill, on), Wait(60)) is { } first) { await first; how = _menu.Now == BattleMenu.Page.Quiet ? "" : "BLOCCATO dopo"; }
                    }
                }
                catch (Exception e) { how = "guasto"; Trouble.Tell(e); }
                GD.Print($"[abilità] {id} {skill.Name} {(theirs ? "loro" : "noi")}: {(how == "" ? _over ? "finita" : "bene" : how)}, {steps / 5} s");
            }
        }
        GD.Print("[abilità] FINE");
        Viewer.Close(GetTree());
    }

    /// <param name="range">Da che posto dell'elenco a quale, compresi: "0-99".</param>
    private async System.Threading.Tasks.Task Tour(string range)
    {
        var ends = range.Split('-').Select(int.Parse).ToArray();
        for (int at = ends[0]; at <= Math.Min(ends[^1], _formations.Count - 1); at++)
        {
            var group = _formations[at];
            // una squadra appena sopra i nemici: né finita al primo colpo, né persa
            _lift = Math.Clamp(group.Demons.Select(d => d > 0 && d < _sheets.Length ? _sheets[d].Level : 1).DefaultIfEmpty(1).Max() + 4, 5, 99);
            (Party.Squad, _over) = (Array.Empty<Fighter>(), false);
            string how = "";
            _tours = true; // anche qui, dove nessuno ci ha chiamati, la scena davanti al fondale vuoto si gioca
            try { ShowGroup(at); if (_prelude is { } later) { _prelude = null; Trouble.Watch(Preface(later)); } } catch (Exception e) { how = $"non si apre: {e.Message}"; }
            const int Most = 5 * 300;
            int steps = 0; // da un quinto di secondo
            for (; how == "" && steps < Most; steps++)
            {
                await Wait(0.2);
                if (group.Event) Prop(0);
                if (_result is { Open: true }) _result.Hear(_result.Guess());
                else if (_over && !_celebrates) how = _ending.ToString();
                else if (_tale is { Running: true }) _tale.Hear("ui_accept");
                else if (Asking is { } who) Decide(who.Hero ? 1 : 0);
                else if (_battle.Turn >= 12 && _menu is { Now: BattleMenu.Page.Commands or BattleMenu.Page.Skills, Ready: true } && _skills.FirstOrDefault(s => s?.Name == "megidolon") is { } sure)
                {
                    // chi respinge i colpi fisici non cadrebbe mai: questa non la respinge nessuno
                    _menu.Open(BattleMenu.Page.Quiet);
                    Act(_menu.Actor, new BattleMenu.Order(sure), _rounds.Anyone(_menu.Actor, sure, _battle));
                }
                else if (_menu is { Playing: true }) _menu.Play();
                else if (_menu is { Now: BattleMenu.Page.Commands or BattleMenu.Page.Skills, Ready: true }) _menu.Decide(false);
            }
            if (how == "") how = $"BLOCCATO, pagina {_menu?.Now}, script {_tale?.Running}, finita {_over}, icone {_icons.Total}, PV {string.Join(' ', _battle.Fighters.Select(f => $"{f.Name}:{f.Hp}"))}";
            GD.Print($"[giro] {at} {(group.Event ? "storia" : "gruppo")} {group.Id} ({string.Join(' ', group.Demons)}) liv {_lift}: {how}, turno {_battle?.Turn}, {steps / 5} s");
        }
        GD.Print($"[giro] FINE, l'elenco ne ha {_formations.Count}");
        Viewer.Close(GetTree());
    }
}
