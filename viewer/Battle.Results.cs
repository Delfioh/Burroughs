using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Play;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>After the victory: the results screen, Flynn's level and points.</summary>
public partial class Battle
{
    internal const int MostMacca = 9_999_999;
    private BattleResult _result;
    private (Spoils Spoils, IReadOnlyList<Gain> Gains)? _booty;
    /// <summary>Which of the things found had never been owned before.</summary>
    private HashSet<int> _fresh = new();
    /// <summary>The results are on screen: no return to the map yet.</summary>
    private bool _celebrates;

    /// <summary>The Domain lords, Omoikane and Michizane, once beaten, leave the field in white smoke, and the map surfaces from it (0x001B652C).</summary>
    /// <returns>False if the battle is gone in the meantime.</returns>
    private async System.Threading.Tasks.Task<bool> Dissolves()
    {
        string script = Path.Combine(_all, "battaglia", "risultati", "btlfade");
        if (_ending != Ending.Won || _formations[_group].Parts != Parting.Smoke || !GameFiles.Exists(script + ".bf")) return true;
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
        // whoever was left standing disappears at once, as soon as the field is left (seen in the original)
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
