using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>Musica e suoni della battaglia. Quali e quando li dice la regia di ogni azione (<see cref="StagingBook"/>); il resto è misurato in Pocky.</summary>
public partial class Battle
{
    // Numeri dell'archivio, visti passare in Pocky.
    private const int Encounters = 0x3A, Victory = 0x3C, Opens = 0x1D4, Stands = 0x17B, FoeFalls = 0x188, FoeComes = 0x1D0, SeatShakes = 20;
    /// <summary>Passi dal contatto alla musica, dalla musica al primo suono e ai nemici che arrivano, uno per volta; dall'ultimo arrivo al menu.</summary>
    private const int TuneAfter = 8, OpensAfter = 17, ComesAfter = 24, ComesEvery = 5, ReadyAfter = 12, SeenAfter = 2, AsksAfter = 24;
    /// <summary>Senza regia, i tempi del colpo semplice.</summary>
    private static readonly Staging Ours = new(14, System.Array.Empty<StagedEffect>(), System.Array.Empty<CameraMove>()), Theirs = new(23, System.Array.Empty<StagedEffect>(), System.Array.Empty<CameraMove>());

    private Sounds _sounds;
    private StagingBook _book;
    /// <summary>Si è già passati alla musica dello scontro.</summary>
    private bool _marching;
    private int _tune;

    private static GuestVoices _company;
    private int _guestNumber;
    // come per i versi dei demoni: una voce non deve cambiare una battaglia
    private readonly GameRandom _breath = new(Viewer.Luck);
    /// <summary>Quanti passi dopo l'apertura parla l'ospite (0x0019BEC0; misurato in Pocky).</summary>
    private const int GreetsAfter = 24;

    /// <summary>La voce di chi accompagna Flynn: vedi <see cref="GuestVoices"/>.</summary>
    private void Company(int kind)
    {
        if (_guest is not { } guest) return;
        string file = Path.Combine(_all, "battaglia", "tabelle", "btlGuestVoceTable.tbb");
        _company ??= File.Exists(file) ? GuestVoices.Read(TbcrFile.Parse(File.ReadAllBytes(file))) : new GuestVoices();
        if (_company.Pick(guest.Ward != null ? guest.Demon : _guestNumber, guest.Ward != null, kind, _breath.UpTo) is not (> 0 and var voice)) return;
        Traced.Note($"voce {voice:D6}");
        _sounds.Say(voice);
    }

    /// <summary>
    /// I nemici ci sono già, e si sente un suono solo, se lo dice l'incontro (bandiera 5) o se cominciano loro: il bit 2 di +0x44A0 lo accende la funzione che decide
    /// chi comincia (0x00338F38; guardato da 0x0023F794 e 0x0023FD78). Che la battaglia cominci con una scena non c'entra: visti in Pocky gli incontri 3, 101 e 393.
    /// </summary>
    private bool Posed => _battle?.EnemiesFirst == true || _group < _formations.Count && _formations[_group].Posed; // se la battaglia non si è potuta aprire la mappa torna lo stesso

    /// <summary>
    /// Passi dal contatto a quando la mappa comincia a sciogliersi. Se i nemici sono già in campo si aspetta che siano pronti: due dopo il suono. Se devono arrivare si scioglie subito, e il suono
    /// viene dopo: sei passi, nove negli incontri della storia (0x0023F78C; misurato in Pocky sullo stesso contatto nei due modi, e negli incontri 2 e 5).
    /// </summary>
    public int ReadyAt => TuneAfter + OpensAfter + (Posed ? 1 : _call is { Event: true } ? -9 : -6);

    /// <summary>Passi dal contatto ai riquadri della squadra, se cominciamo noi: tre dopo il suono, o quando la mappa è quasi sparita se i nemici ci sono già (0x0019E034; misurato in Pocky).</summary>
    private int SeatsCome => Posed ? ReadyAt + 11 : TuneAfter + OpensAfter + 2;

    private void Hearken(string tables)
    {
        _sounds = Sounds.Of(this, Path.Combine(_all, "suoni"));
        string book = Path.Combine(tables, "regia.txt");
        if (File.Exists(book)) using (var file = new StreamReader(book)) _book = StagingBook.Load(file);
    }

    /// <summary>
    /// La musica della mappa si ferma e aspetta. Chi si è toccato camminando ne sente prima una d'attesa, e quella della battaglia alla
    /// prima azione; negli incontri della storia c'è questa da subito (0x001FCA58).
    /// </summary>
    /// <param name="staged">C'è già stata una scena davanti al fondale vuoto: la mappa è sfumata da un pezzo e non si aspetta più niente (0x00334C58, stato 2).</param>
    private void Overture(bool staged = false)
    {
        _marching = false;
        if (_call != null) _sounds.Pause();
        int waits = staged ? -OpensAfter : _call != null ? TuneAfter : 0;
        if (_call is { Event: false }) Later(waits, () => { if (!_marching) _sounds.Music(Encounters); });
        else if (waits > 0) Later(waits, March);
        else March();
        if (staged && Posed) foreach (var one in _field) _arrivals[Comer(one)] = 0;
        bool summoned = Tale().Cues.Enemies == 0; // li farà entrare lo script (Enter): fino ad allora non si apre niente e tace (visto in Pocky, incontro 0)
        if (Posed || !summoned) Later(waits + OpensAfter, Posed ? Stands : Opens);
        // Non se torna uno smarrito, contro una schiera, o se la battaglia comincia con una scena (0x0028DE4C, 0x00338E6C).
        Later(waits + OpensAfter + GreetsAfter, () =>
        {
            if (_strayed == null && !_field.Any(e => e.Of > 0) && !Tale().Has(BattleMoment.Start)) Company(GuestVoices.Greets);
        });
        if (Posed || summoned) return;
        for (int i = 0; i < _formations[_group].Demons.Length; i++) Later(waits + ComesAfter + i * ComesEvery, FoeComes);
        if (_call != null) Arrive(waits + ComesAfter + (staged ? 0 : SeenAfter)); // il vortice si vede due passi dopo che si è sentito (misurato in Pocky)
    }

    /// <summary>Chi arriva dopo un'altra ondata viene sempre uno alla volta, anche con la bandiera 5 e anche se cominciano loro (0x0023FD5C). Tempi della prima, senza la mappa da sfumare.</summary>
    private void Relieve()
    {
        Later(WaveLoads, Opens);
        for (int i = 0; i < _formations[_group].Demons.Length; i++) Later(WaveLoads + ComesAfter - OpensAfter + i * ComesEvery, FoeComes);
        Arrive(WaveLoads + ComesAfter - OpensAfter);
    }
    /// <summary>Fra l'avviso dei rinforzi e il buco che si apre: tanti passi in Pocky (incontri 2 e 3), il gioco intanto li carica.</summary>
    private const int WaveLoads = 10;

    /// <summary>Lo script fa entrare i nemici (comando 241): il suono dopo nove passi, il vortice due dopo (visto in Pocky, incontro 0).</summary>
    private int Enter()
    {
        for (int i = 0; i < _field.Count(e => e.Of == 0); i++) Later(EntersAfter + i * ArrivesEvery, FoeComes);
        Arrive(EntersAfter + SeenAfter);
        return Queue();
    }
    private const int EntersAfter = 9;
    private bool _tours;

    /// <summary>Quanti passi dopo il primo comincia ad arrivare l'ultimo: uno ogni quattro, le figure di una schiera a una a una (0x0023FD38, 0x00439A20).</summary>
    private int Queue() => System.Math.Max((_field.Count(e => e.Of == 0) - 1) * ArrivesEvery, _field.Any(e => e.Of > 0) ? SwarmTakes : 0);
    /// <summary>Con una schiera si aspetta sempre lo stesso, di otto figure come di venticinque (misurato in Pocky con 8, 10, 12, 19 e 25; quale lavoro in coda sia non l'ho trovato).</summary>
    private const int SwarmTakes = 16;

    /// <summary>Il tema della battaglia (0x00246E5C): si confronta con l'ultimo chiesto da qui, non con quello che suona, e la musica messa da uno script resta.</summary>
    private void March()
    {
        int tune = _formations[_group].Music;
        if (_marching && _tune == tune) return;
        (_marching, _tune) = (true, tune);
        _sounds.Music(tune);
    }

    private Staging StagingOf(Fighter who, Skill skill, BattleMenu.Order order, bool theirs)
    {
        var plain = theirs ? Theirs : Ours;
        if (_book == null || order?.Item != null && skill == null) return plain;
        return (skill != null ? _book.Of(skill.Name, theirs) : _book.Of(order?.Gun == true && who.Gun != null ? who.Gun : who.Strike, theirs)) ?? plain;
    }

    /// <summary>I suoni degli effetti di un'azione, contati dall'etichetta.</summary>
    /// <param name="line">I bersagli: un effetto che si apre su di loro suona una volta a testa, col suo turno (misurato in Pocky), e tace su chi rimanda o assorbe.</param>
    private void Sing(Staging staging, int from, IReadOnlyList<Queued> line)
    {
        if (_book == null) return;
        foreach (var effect in staging.Effects)
        {
            var s = _book.SoundsOf(effect.File);
            for (int i = 0; i < (OnTarget(effect.Place) ? line.Count : 1); i++)
            {
                if (OnTarget(effect.Place) && line[i].Spared) continue;
                Later(from + effect.Step + i * staging.Every + s.FirstWaits, s.First);
                Later(from + effect.Step + i * staging.Every + s.SecondWaits, s.Second);
            }
        }
    }

    /// <summary>Il colpo arriva: il suo suono, e quello di chi cade dei nostri. I nemici cadono dopo: vedi <see cref="Bury"/>.</summary>
    /// <param name="after">Quanti passi dopo il primo arriva ogni colpo.</param>
    private void Lands(Staging staging, ActionResult result, IEnumerable<Fighter> stood, int[] after)
    {
        Bounce(result, after);
        var hits = result.Hits.Select((h, i) => (Hit: h, After: after[i])).Where(h => h.Hit.Hp < 0 && !h.Hit.Back).ToArray();
        if (_book != null)
            foreach (int step in hits.Where(h => h.Hit.Outcome != Outcome.Reflected).GroupBy(h => h.Hit.Target).Select(g => g.Min(h => h.After)).Distinct())
                foreach (int hit in staging.Effects.Select(e => _book.SoundsOf(e.File).Hit).Distinct()) Soon(step, () => _sounds.Play(hit));
        foreach (int step in stood.Where(f => !f.Enemy && !f.Hero && !f.Standing).Select(f => hits.Where(h => h.Hit.On == f).Select(h => h.After).DefaultIfEmpty(0).Max()).Distinct())
            Later(step + SeatShakes, FoeFalls); // finito di tremare il riquadro; per Flynn niente (0x0019CDD8)
        foreach (int step in hits.Where(h => !h.Hit.On.Enemy).GroupBy(h => h.Hit.On).Select(g => g.Min(h => h.After)).Distinct()) Soon(step, () => Shake(StruckBy, StruckFor));
    }

    /// <summary>Con la battaglia automatica ogni colpo ha lo stesso suono, qualunque arma sia (0x00255A54), e prima il suo chi riflette, assorbe o annulla (0x003CD770, 0x003CD7A0, 0x003CD878); chi manca non si sente. La scossa arriva tre passi dopo (misurato in Pocky).</summary>
    private void LandsBriefly(ActionResult result, IEnumerable<Fighter> stood)
    {
        if (result.Hits.Any(h => h.Hp < 0)) _sounds.Play(BriefHit);
        if (result.Hits.Any(h => h.Outcome == Outcome.Reflected)) _sounds.Play(BriefReflect);
        if (result.Hits.Any(h => h.Outcome == Outcome.Absorbed)) { _sounds.Play(BriefAbsorb); _sounds.Play(Mends); }
        if (result.Hits.Any(h => h.Outcome == Outcome.Blocked)) _sounds.Play(BriefBlock);
        if (stood.Any(f => !f.Enemy && !f.Hero && !f.Standing)) Later(SeatShakes, FoeFalls);
        if (result.Hits.Any(h => h.Hp < 0 && !h.On.Enemy)) Later(3, () => Shake(StruckBy, StruckFor));
    }
    private const int BriefHit = 0x1A0, BriefReflect = 0x1CD, BriefAbsorb = 0x1CE, BriefBlock = 0x1EA, Costly = 0x175;

    private void Later(int steps, int sound)
    {
        if (sound != 0) Later(steps, () => _sounds.Play(sound));
    }

    private void Later(int steps, System.Action what)
    {
        var battle = _battle;
        GetTree().CreateTimer(steps / 30.0).Timeout += () => { if (battle == _battle && IsInsideTree() && Visible) what(); };
    }
}
