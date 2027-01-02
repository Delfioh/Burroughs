using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>Battle music and sounds. Which ones and when is said by the staging of each action (<see cref="StagingBook"/>); the rest is measured in the original.</summary>
public partial class Battle
{
    // Archive numbers, seen going by in the original.
    private const int Encounters = 0x3A, Victory = 0x3C, Opens = 0x1D4, Stands = 0x17B, FoeFalls = 0x188, FoeComes = 0x1D0, SeatShakes = 20;
    /// <summary>Steps from contact to the music, from the music to the first sound and to the enemies arriving, one at a time; from the last arrival to the menu.</summary>
    private const int TuneAfter = 8, OpensAfter = 17, ComesAfter = 24, ComesEvery = 5, ReadyAfter = 12, SeenAfter = 2, AsksAfter = 24;
    /// <summary>Without staging, the timings of the plain hit.</summary>
    private static readonly Staging Ours = new(14, System.Array.Empty<StagedEffect>(), System.Array.Empty<CameraMove>()), Theirs = new(23, System.Array.Empty<StagedEffect>(), System.Array.Empty<CameraMove>());

    private Sounds _sounds;
    private StagingBook _book;
    /// <summary>The switch to the encounter music has already happened.</summary>
    private bool _marching;
    private int _tune;

    private static GuestVoices _company;
    private int _guestNumber;
    // as for the demons' cries: a voice must not change a battle
    private readonly GameRandom _breath = new(Viewer.Luck);
    /// <summary>How many steps after the opening the partner speaks (0x0019BEC0; measured in the original).</summary>
    private const int GreetsAfter = 24;

    /// <summary>The voice of whoever accompanies Flynn: see <see cref="GuestVoices"/>.</summary>
    private void Company(int kind)
    {
        if (_guest is not { } guest) return;
        string file = Path.Combine(_all, "battaglia", "tabelle", "btlGuestVoceTable.tbb");
        _company ??= GameFiles.Exists(file) ? GuestVoices.Read(TbcrFile.Parse(GameFiles.ReadAllBytes(file))) : new GuestVoices();
        if (_company.Pick(guest.Ward != null ? guest.Demon : _guestNumber, guest.Ward != null, kind, _breath.UpTo) is not (> 0 and var voice)) return;
        Traced.Note($"voce {voice:D6}");
        _sounds.Say(voice);
    }

    /// <summary>
    /// The enemies are already there, and a single sound is heard, if the encounter says so (flag 5) or if they go first: bit 2 of +0x44A0 is set by the function that decides
    /// who goes first (0x00338F38; checked by 0x0023F794 and 0x0023FD78). That the battle starts with a scene makes no difference: encounters 3, 101 and 393 seen in the original.
    /// </summary>
    private bool Posed => _battle?.EnemiesFirst == true || _group < _formations.Count && _formations[_group].Posed; // if the battle could not be opened the map comes back anyway

    /// <summary>
    /// Steps from contact to when the map starts to dissolve. If the enemies are already on the field it waits for them to be ready: two after the sound. If they have to arrive it dissolves at once, and the sound
    /// comes later: six steps, nine in story encounters (0x0023F78C; measured in the original on the same contact in both ways, and in encounters 2 and 5).
    /// </summary>
    public int ReadyAt => TuneAfter + OpensAfter + (Posed ? 1 : _call is { Event: true } ? -9 : -6);

    /// <summary>Steps from contact to the party panels, if we go first: three after the sound, or when the map is almost gone if the enemies are already there (0x0019E034; measured in the original).</summary>
    private int SeatsCome => Posed ? ReadyAt + 11 : TuneAfter + OpensAfter + 2;

    private void Hearken(string tables)
    {
        _sounds = Sounds.Of(this, Path.Combine(_all, "suoni"));
        string book = Path.Combine(tables, "regia.txt");
        if (GameFiles.Exists(book)) using (var file = new StreamReader(GameFiles.At(book))) _book = StagingBook.Load(file);
    }

    /// <summary>
    /// The map music stops and waits. One who was touched while walking first hears a waiting track, and the battle one at the
    /// first action; in story encounters the latter plays from the start (0x001FCA58).
    /// </summary>
    /// <param name="staged">There has already been a scene in front of the empty backdrop: the map faded long ago and there is nothing more to wait for (0x00334C58, state 2).</param>
    private void Overture(bool staged = false)
    {
        _marching = false;
        if (_call != null) _sounds.Pause();
        int waits = staged ? -OpensAfter : _call != null ? TuneAfter : 0;
        if (_call is { Event: false }) Later(waits, () => { if (!_marching) _sounds.Music(Encounters); });
        else if (waits > 0) Later(waits, March);
        else March();
        if (staged && Posed) foreach (var one in _field) _arrivals[Comer(one)] = 0;
        bool summoned = Tale().Cues.Enemies == 0; // the script will bring them in (Enter): until then nothing opens and there is silence (seen in the original, encounter 0)
        if (Posed || !summoned) Later(waits + OpensAfter, Posed ? Stands : Opens);
        // Not if a stray one returns, against a horde, or if the battle starts with a scene (0x0028DE4C, 0x00338E6C).
        Later(waits + OpensAfter + GreetsAfter, () =>
        {
            if (_strayed == null && !_field.Any(e => e.Of > 0) && !Tale().Has(BattleMoment.Start)) Company(GuestVoices.Greets);
        });
        if (Posed || summoned) return;
        for (int i = 0; i < _formations[_group].Demons.Length; i++) Later(waits + ComesAfter + i * ComesEvery, FoeComes);
        if (_call != null) Arrive(waits + ComesAfter + (staged ? 0 : SeenAfter)); // the vortex is seen two steps after it has been heard (measured in the original)
    }

    /// <summary>One who arrives after another wave always comes one at a time, even with flag 5 and even if they go first (0x0023FD5C). Timings of the first, without the map to fade.</summary>
    private void Relieve()
    {
        Later(WaveLoads, Opens);
        for (int i = 0; i < _formations[_group].Demons.Length; i++) Later(WaveLoads + ComesAfter - OpensAfter + i * ComesEvery, FoeComes);
        Arrive(WaveLoads + ComesAfter - OpensAfter);
    }
    /// <summary>Between the reinforcement notice and the hole that opens: this many steps in the original (encounters 2 and 3), the game loads them meanwhile.</summary>
    private const int WaveLoads = 10;

    /// <summary>The script brings the enemies in (command 241): the sound after nine steps, the vortex two after that (seen in the original, encounter 0).</summary>
    private int Enter()
    {
        for (int i = 0; i < _field.Count(e => e.Of == 0); i++) Later(EntersAfter + i * ArrivesEvery, FoeComes);
        Arrive(EntersAfter + SeenAfter);
        return Queue();
    }
    private const int EntersAfter = 9;
    private bool _tours;

    /// <summary>How many steps after the first the last one starts to arrive: one every four, the figures of a horde one by one (0x0023FD38, 0x00439A20).</summary>
    private int Queue() => System.Math.Max((_field.Count(e => e.Of == 0) - 1) * ArrivesEvery, _field.Any(e => e.Of > 0) ? SwarmTakes : 0);
    /// <summary>With a horde the wait is always the same, for eight figures as for twenty-five (measured in the original with 8, 10, 12, 19 and 25; I have not found which queued job it is).</summary>
    private const int SwarmTakes = 16;

    /// <summary>The battle theme (0x00246E5C): it is compared with the last one requested from here, not with the one playing, and music set by a script stays.</summary>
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

    /// <summary>The sounds of an action's effects, counted from the label.</summary>
    /// <param name="line">The targets: an effect that opens on them sounds once each, on its turn (measured in the original), and is silent on those that repel or drain.</param>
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

    /// <summary>The hit lands: its sound, and that of those of ours who fall. Enemies fall later: see <see cref="Bury"/>.</summary>
    /// <param name="after">How many steps after the first each hit arrives.</param>
    private void Lands(Staging staging, ActionResult result, IEnumerable<Fighter> stood, int[] after)
    {
        Bounce(result, after);
        var hits = result.Hits.Select((h, i) => (Hit: h, After: after[i])).Where(h => h.Hit.Hp < 0 && !h.Hit.Back).ToArray();
        if (_book != null)
            foreach (int step in hits.Where(h => h.Hit.Outcome != Outcome.Reflected).GroupBy(h => h.Hit.Target).Select(g => g.Min(h => h.After)).Distinct())
                foreach (int hit in staging.Effects.Select(e => _book.SoundsOf(e.File).Hit).Distinct()) Soon(step, () => _sounds.Play(hit));
        foreach (int step in stood.Where(f => !f.Enemy && !f.Hero && !f.Standing).Select(f => hits.Where(h => h.Hit.On == f).Select(h => h.After).DefaultIfEmpty(0).Max()).Distinct())
            Later(step + SeatShakes, FoeFalls); // once the panel has stopped shaking; nothing for Flynn (0x0019CDD8)
        foreach (int step in hits.Where(h => !h.Hit.On.Enemy).GroupBy(h => h.Hit.On).Select(g => g.Min(h => h.After)).Distinct()) Soon(step, () => Shake(StruckBy, StruckFor));
    }

    /// <summary>With auto-battle every hit has the same sound, whatever the weapon (0x00255A54), and before it the sound of whoever repels, drains or blocks (0x003CD770, 0x003CD7A0, 0x003CD878); a miss is not heard. The shake arrives three steps later (measured in the original).</summary>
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
