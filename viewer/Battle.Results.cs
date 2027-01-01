using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Play;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>Dopo la vittoria: la schermata dei risultati, il livello di Flynn e i suoi punti.</summary>
public partial class Battle
{
    internal const int MostMacca = 9_999_999;
    private BattleResult _result;
    private (Spoils Spoils, IReadOnlyList<Gain> Gains)? _booty;
    /// <summary>Che cosa, di ciò che si è trovato, non si era mai avuto.</summary>
    private HashSet<int> _fresh = new();
    /// <summary>Si stanno guardando i risultati: ancora non si torna sulla mappa.</summary>
    private bool _celebrates;

    /// <summary>I signori dei Domini, Omoikane e Michizane, vinti, lasciano il campo nel fumo bianco, e la mappa ne riaffiora (0x001B652C).</summary>
    /// <returns>Falso se intanto la battaglia non c'è più.</returns>
    private async System.Threading.Tasks.Task<bool> Dissolves()
    {
        string script = Path.Combine(_all, "battaglia", "risultati", "btlfade");
        if (_ending != Ending.Won || _formations[_group].Parts != Parting.Smoke || !File.Exists(script + ".bf")) return true;
        var battle = _battle;
        _menu.Visible = _label.Visible = false;
        await Tale().Tell(script, "test_proc");
        if (battle != _battle || !IsInsideTree()) return false;
        Story.Blanched = true;
        return true;
    }

    private void Celebrate(Dictionary<Fighter, Before> before) => Trouble.Watch(CelebrateNow(before));
    private async System.Threading.Tasks.Task CelebrateNow(Dictionary<Fighter, Before> before)
    {
        var battle = _battle;
        var (spoils, gains) = _booty!.Value;
        bool Gone() => battle != _battle || !IsInsideTree();
        _celebrates = true;
        // chi era rimasto in piedi sparisce di colpo, appena si lascia il campo (visto in Pocky)
        foreach (var one in _field.Where(e => _awaits.Contains(e.Who))) one.There = 0;
        _awaits.Clear();
        _choices.Text = "";
        await Wait(2 / 30.0);
        if (Gone()) return;
        _sounds.Music(Victory);
        await Wait(2 / 30.0);
        if (Gone()) return;
        _menu.Visible = false;
        _label.Visible = false;

        var items = spoils.Items.Select(i => Rewards.Of(i.Key, _things.GetValueOrDefault(i.Key), i.Value, _fresh.Contains(i.Key))).ToArray();
        if (!await new Rewards(_all, _result, Tale, Gone).Show(_party, before, gains, items, Story.Macca - spoils.Macca, spoils.Macca)) return;
        _celebrates = false;
        _menu.Visible = true;
        _label.Visible = true;
        if (_call != null && Asking == null) { if (await Dissolves()) Leave(); }
        else Ask();
    }
}
