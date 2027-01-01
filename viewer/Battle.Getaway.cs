using Burroughs.Events;
using System;
using System.Threading.Tasks;
using Burroughs.Battle;
using Burroughs.Play;
using Godot;

namespace Burroughs.Viewer;

public partial class Battle
{
    /// <summary>Which step the escape is at, and how it went. null: nobody is running away.</summary>
    private (double Step, bool Away)? _flight;

    private void Fly(double delta)
    {
        if (_flight is { } f) _flight = (f.Step + delta * 30, f.Away);
    }

    private (float Back, float Wider) Retreat => _flight is { } f ? Getaway.Camera((float)f.Step, f.Away) : default;

    /// <summary>The escape scene, with Flee or with skill 137: both go through here, and both count in the Play Log (0x003CA838, 0x003CA8B0). False if the battle has changed in the meantime.</summary>
    private async Task<bool> Flee(bool away)
    {
        var battle = _battle;
        Story.Now.Deeds.Add(away ? Deed.Escapes : Deed.FailedEscapes);
        SetIcons(new TurnIcons(0, 0));
        _menu.Leaving = true;
        Notice(Getaway.Escaping);
        _flight = (-Getaway.Leads, away);
        if (!away)
        {
            Later(Getaway.Leads + Getaway.Streaks, () => Start("cam_zoom02", Vector3.Zero, 1));
            Later(Getaway.Leads + Getaway.Tells, () => Notice(Getaway.Caught));
        }
        await Wait((Getaway.Leads + Getaway.Lasts(away)) / 30.0);
        _menu.Leaving = false;
        if (battle != _battle || !IsInsideTree()) return false;
        if (!away) _flight = null;
        return true;
    }

    /// <summary>
    /// No escaping from here (0x003CA704, bit 0x40000 of +0xE0): the menu closes, the notice comes up and the same person chooses again, without
    /// spending anything. In encounters with flag 24 the game does not check, and the attempt fails. Timings measured in the original.
    /// </summary>
    private async Task Barred()
    {
        var battle = _battle;
        _menu.Leaving = true; // the others stay veiled until the choice comes back (seen in the original)
        await Wait(Getaway.Refuses / 30.0);
        if (battle == _battle && IsInsideTree())
        {
            Notice(BattleNotices.Barred);
            await Wait((Getaway.Reopens - Getaway.Refuses) / 30.0);
        }
        _menu.Leaving = false;
        if (battle == _battle && IsInsideTree()) _menu.Begin(true);
    }

    /// <summary>For the tests: the escape with the wanted outcome.</summary>
    private async Task Try(bool away)
    {
        if (await Flee(away) && away && await Tell(BattleMoment.Fled)) Away();
    }
}
