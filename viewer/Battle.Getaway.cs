using Burroughs.Events;
using System;
using System.Threading.Tasks;
using Burroughs.Battle;
using Burroughs.Play;
using Godot;

namespace Burroughs.Viewer;

public partial class Battle
{
    /// <summary>A che passo della fuga si è, e com'è andata. null: nessuno scappa.</summary>
    private (double Step, bool Away)? _flight;

    private void Fly(double delta)
    {
        if (_flight is { } f) _flight = (f.Step + delta * 30, f.Away);
    }

    private (float Back, float Wider) Retreat => _flight is { } f ? Getaway.Camera((float)f.Step, f.Away) : default;

    /// <summary>La scena della fuga, con Flee o con la 137: passano tutt'e due di qui, e tutt'e due contano nel Play Log (0x003CA838, 0x003CA8B0). False se intanto la battaglia è cambiata.</summary>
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
    /// Da qui non si scappa (0x003CA704, bit 0x40000 di +0xE0): il menu si chiude, esce l'avviso e si torna a scegliere con la stessa persona, senza
    /// spendere niente. Negli incontri con la bandiera 24 il gioco non guarda, e ci si prova a vuoto. Tempi misurati in Pocky.
    /// </summary>
    private async Task Barred()
    {
        var battle = _battle;
        _menu.Leaving = true; // gli altri restano velati fino a quando si torna a scegliere (visto in Pocky)
        await Wait(Getaway.Refuses / 30.0);
        if (battle == _battle && IsInsideTree())
        {
            Notice(BattleNotices.Barred);
            await Wait((Getaway.Reopens - Getaway.Refuses) / 30.0);
        }
        _menu.Leaving = false;
        if (battle == _battle && IsInsideTree()) _menu.Begin(true);
    }

    /// <summary>Per le prove: la fuga con l'esito voluto.</summary>
    private async Task Try(bool away)
    {
        if (await Flee(away) && away && await Tell(BattleMoment.Fled)) Away();
    }
}
