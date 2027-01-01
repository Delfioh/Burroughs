using System;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Godot;

namespace Burroughs.Viewer;

/// <summary>Stress test: plays one encounter after another as the pilot does and writes how it ended. Not part of the game.</summary>
public partial class Battle
{
    /// <summary>What level the test party is made, in place of --livello.</summary>
    private int? _lift;

    /// <summary>In story encounters the scripts matter, victory included: ours hold out, and from the third turn one hit is enough.</summary>
    private void Prop(int least)
    {
        if (_battle == null || _over) return;
        foreach (var f in _party.Where(f => f.Hp > 0)) f.Hp = Math.Max(f.MaxHp, least);
        if (_battle.Turn >= 3) foreach (var f in _foes.Where(f => f.Hp > 1)) f.Hp = 1;
    }

    /// <summary>The "regge" (holds out) test key: the same support for as long as the battle lasts, with the deciding left free (to the pilot, or to whoever is playing).</summary>
    private async System.Threading.Tasks.Task Hold()
    {
        for (var battle = _battle; battle == _battle && !_over && IsInsideTree(); await Wait(0.1)) Prop(9999);
    }

    /// <summary>Six instants of a skill in a row, small, with --foto: to look at them all in sheets.</summary>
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

    /// <summary>Every skill cast once by us and once by an enemy, each in a fresh battle: effects, sounds, captions and what comes after.</summary>
    /// <param name="range">From which number to which, inclusive: "1-99".</param>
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
                    async System.Threading.Tasks.Task<bool> Rests() // the command returns to the player, or the battle is over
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
                        else if (!theirs) { Trouble.Watch(Strip(id)); Act(who, new BattleMenu.Order(skill), on); how = await Rests() ? "" : "BLOCCATO dopo"; } // it counts as their turn: then the others go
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

    /// <param name="range">From which position in the list to which, inclusive: "0-99".</param>
    private async System.Threading.Tasks.Task Tour(string range)
    {
        var ends = range.Split('-').Select(int.Parse).ToArray();
        for (int at = ends[0]; at <= Math.Min(ends[^1], _formations.Count - 1); at++)
        {
            var group = _formations[at];
            // a party just above the enemies: neither finished at the first hit, nor lost
            _lift = Math.Clamp(group.Demons.Select(d => d > 0 && d < _sheets.Length ? _sheets[d].Level : 1).DefaultIfEmpty(1).Max() + 4, 5, 99);
            (Party.Squad, _over) = (Array.Empty<Fighter>(), false);
            string how = "";
            _tours = true; // here too, where nobody has called us, the scene in front of the empty backdrop is played
            try { ShowGroup(at); if (_prelude is { } later) { _prelude = null; Trouble.Watch(Preface(later)); } } catch (Exception e) { how = $"non si apre: {e.Message}"; }
            const int Most = 5 * 300;
            int steps = 0; // in fifths of a second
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
                    // one that repels physical hits would never fall: nobody repels this one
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
