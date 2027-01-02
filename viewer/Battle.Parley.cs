using Burroughs.Play;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>Talking to an enemy: what the negotiation can ask of the battle, and how much it costs.</summary>
public partial class Battle
{
    /// <summary>On the field are Flynn and three demons.</summary>
    private const int Fielded = Burroughs.Play.Playthrough.Fielded;
    /// <summary>How many demons can be owned: eight at the start, then the Apps.</summary>
    internal static int Followers => Story.Now.StockSize;
    private Negotiation _parley;
    private int _pot;

    private string Talks => Path.Combine(_all, "battaglia", "trattative");

    private bool CanTalk => _parley != null || GameFiles.Exists(Path.Combine(Talks, "talk.bf")) && GameFiles.Exists(Path.Combine(_all, "eventi", "comandi.txt"));

    private Negotiation Parley()
    {
        if (_parley != null) return _parley;
        byte[] Of(string name) => Path.Combine(Talks, name) is var path && GameFiles.Exists(path) ? GameFiles.ReadAllBytes(path) : null;
        return _parley = new Negotiation(ParleyTables.Read(TbcrFile.Parse(Of("TalkBaseData.tbb"))), _talkers, Of)
        {
            Fondness = Story.Fondness, Registered = Story.Registered, Apps = Story.Now.Apps,
            DemonName = d => d >= 0 && d < _names.Length ? _names[d].Name : "",
            RaceName = r => r >= 0 && r < _races.Length ? _races[r] : "",
            ItemName = i => _items.TryGetValue(i, out var item) ? item.Name : "",
            SkillName = s => SkillOf(s)?.Name ?? "",
            HeroName = () => Story.HeroName,
            Trials = Viewer.Argument("variabili")?.Split(',').Select(v => v.Split('=')).ToDictionary(v => int.Parse(v[0]), v => int.Parse(v[1])),
        };
    }

    /// <summary>The script runs everything; at the end it says how much it cost (0x003CFB78).</summary>
    private async System.Threading.Tasks.Task Bargain(Fighter who, Fighter foe, ParleyKind kind)
    {
        var battle = _battle;
        var talk = Parley();
        talk.Begin(kind, new Table(this, Array.IndexOf(_foes.ToArray(), foe)));
        _menu.Talking = true;
        await Tale().Talk(talk, Talks);
        _menu.Talking = false;
        if (battle != _battle || !IsInsideTree()) return;
        Bury();
        var end = talk.End;
        GD.Print($"trattativa con {foe.Name}: {end}, squadra {string.Join(", ", Party.Squad.Select(f => f.Name))}, soldi {Story.Macca}");
        _wits = Math.Max(_wits, foe.Level);
        if (end.Mood == ParleyEnd.AllLeave) { _quits = true; foreach (var f in _foes) f.Gone = true; }
        if (end.Mood == ParleyEnd.Truce) { Away(truce: true); return; }
        if (end.Cost == ParleyCost.Nothing) { _again = true; _menu.Deaf.Add(foe); return; }
        Spend(end.Cost switch { ParleyCost.TwoIcons => Outcome.Missed, ParleyCost.HalfIcon => Outcome.Weak, ParleyCost.All => Outcome.Reflected, _ => Outcome.Normal });
        _rules.Acted(who);
    }

    /// <summary>One of ours had gone astray and has found us again: they talk, rejoin us, and there is no fight (`stray_Main` of talk.bf).</summary>
    private async System.Threading.Tasks.Task Welcome()
    {
        var battle = _battle;
        if (_call != null) Later(SeatsCome, () => { if (battle == _battle) _menu.Seats(true); });
        if (_call != null) await Wait((TuneAfter + ComesAfter + ReadyAfter) / 30.0);
        if (battle != _battle || !IsInsideTree()) return;
        var talk = Parley();
        talk.Begin(ParleyKind.Stray, new Table(this, 0));
        _menu.Talking = true;
        await Tale().Talk(talk, Talks, Negotiation.StrayProcedure);
        _menu.Talking = false;
        if (battle != _battle || !IsInsideTree()) return;
        GD.Print($"tornato: {_strayed.Name}, squadra {string.Join(", ", Party.Squad.Select(f => f.Name))}");
        (_strayed, _over, _ending) = (null, true, Ending.Fled);
        if (_call != null) Leave(); else _choices.Text = Ends("Back.\nEnter: again with the same party.");
    }

    /// <summary>Who turned up in place of the enemies.</summary>
    private Fighter _strayed;

    /// <summary>It cost nothing: it is still the turn of the one who talked.</summary>
    private bool _again;

    private const int TakesHp = 0x185, TakesMp = 0x1B5, Mends = 0x1C1, Struckly = 1, Healed = 9, HealEvery = 5, Curable = 0x3E0;

    /// <summary>An enemy's words take away HP or MP: the number comes out on the portrait as for a hit (0x002553EC).</summary>
    private void Takes(Fighter f, int hp, int mp, int after = 0)
    {
        var was = (f.Hp, f.Mp);
        (f.Hp, f.Mp) = (Math.Max(1, f.Hp - Math.Max(0, hp)), Math.Max(0, f.Mp - Math.Max(0, mp)));
        _menu?.Counts(f, f.Hp - was.Hp, f.Mp - was.Mp, Struckly, after);
    }

    /// <summary>An enemy's words give back HP and MP, in hundredths of the maximum (0x0027E1A0). With <paramref name="cures"/> the ailments go away too.</summary>
    private void Restores(IEnumerable<Fighter> who, int hpPercent, int mpPercent, bool cures)
    {
        int nth = 0;
        foreach (var f in who.Where(f => f.Standing))
        {
            // One who is marked gets back only one, as in battle (0x002F1358, 0x002F7FBC); one after the other, every five steps.
            int Of(int most, int percent) => f.Has((int)Ailment.Third) ? Math.Min(1, most * percent / 100) : most * percent / 100;
            var was = (f.Hp, f.Mp);
            (f.Hp, f.Mp) = (Math.Min(f.MaxHp, f.Hp + Of(f.MaxHp, hpPercent)), Math.Min(f.MaxMp, f.Mp + Of(f.MaxMp, mpPercent)));
            if (cures) f.Ailments &= ~Curable;
            int late = HealEvery * nth++;
            _menu?.Counts(f, f.Hp - was.Hp, f.Mp - was.Mp, Healed, late);
            Later(late, Mends);
        }
    }

    /// <summary>The field, as seen by the one negotiating. Enemies are counted in the order they entered.</summary>
    private sealed class Table : IParley
    {
        private readonly Battle _b;
        public Table(Battle b, int target) => (_b, Target) = (b, target);

        private Fighter Foe(int i) => i >= 0 && i < _b._foes.Count ? _b._foes[i] : null;
        private Fighter Mine(int i) => i >= 0 && i < Party.Squad.Length ? Party.Squad[i] : null;
        private Fighter Flynn => Party.Squad.First(f => f.Hero);

        public int Target { get; }
        public ParleyHero Hero => Flynn is var f ? new(f.Level, f.Hp, f.MaxHp, f.Mp, f.MaxMp) : default;
        public int Macca => Story.Macca;
        public int UpTo(int last) => _b._battle.Random.UpTo(last);
        public int Between(int a, int b) => _b._battle.Random.Between(a, b);
        public int DemonOf(int foe) => Foe(foe)?.Demon ?? -1;
        /// <summary>
        /// A Horde talks all together, and the script (begin_ChkTalkNg) closes the negotiation at once. The game reads a byte (0x0030B5F8) that we have not found again in
        /// memory; that Hordes answer yes is measured in the original with the Grudge Horde, and in the script it only matters whether it is zero.
        /// </summary>
        public int Crowd(int foe) => DemonOf(foe) is >= 0 and var d && d < _b._hordes.Length && _b._hordes[d] != null ? 1 : 0;
        public bool Ails(int foe, int ailment) => Foe(foe)?.Has(ailment) ?? false;
        public void Ail(int foe, int ailment, bool on) { if (Foe(foe) is { } f) f.Ailments = on ? f.Ailments | 1 << ailment : f.Ailments & ~(1 << ailment); }
        public void Distract(int foe, int turns) { if (Foe(foe) is { } f) (f.Distracted, f.Chatting) = (turns, turns); }
        public void Leaves(int foe) { if (Foe(foe) is { } f) f.Gone = true; }
        public void AllLeave() { foreach (var f in _b._foes) f.Gone = true; }

        public int Summon(int demon)
        {
            return _b.Enters(demon, _ => _b._field.FirstOrDefault(e => e.Who == Foe(Target))?.At ?? Vector3.Zero) == null ? -1 : _b._foes.Count - 1;
        }

        public int Companion(int foe)
        {
            if (Foe(foe) is not { } first) return -1;
            var all = Enumerable.Range(0, _b._foes.Count).Where(i => Foe(i) is { Standing: true } f && f.Demon != first.Demon && f.Level <= first.Level && Member(f.Demon) < 0 && _b._talkers[f.Demon].Bit(9)).ToArray();
            return all.Length == 0 ? -1 : all[UpTo(all.Length - 1)];
        }

        public bool Joins => !_b._formations[_b._group].Spurns;
        public int Stray() => _b._strayed is { Astray: true } back ? Array.FindIndex(_b._foes.ToArray(), f => f.Demon == back.Demon) : -1;
        public void Mark(int member, int ailment, bool on)
        {
            if (Mine(member) is not { } f) return;
            if (!on && ailment == (int)Ailment.Lost) Straying.Return(f);
            else f.Ailments = on ? f.Ailments | 1 << ailment : f.Ailments & ~(1 << ailment);
        }
        public void Tally(int what, int by, bool most) { if (most) Story.Now.Deeds.Peak(what, by); else Story.Now.Deeds.Add(what, by); }
        public void Pay(int macca) => Story.Macca = Math.Max(0, Story.Macca + macca);
        public int Count(int item) => _b._items.TryGetValue(item, out var i) ? _b._bag.GetValueOrDefault(i) : 0;
        public void Give(int item, int many) { if (_b._items.TryGetValue(item, out var i)) _b._bag[i] = Math.Clamp(_b._bag.GetValueOrDefault(i) + many, 0, i.Most); }
        /// <summary>The HP and MP that the one negotiating takes from Flynn are seen and heard like a hit (0x002F7948, 0x002F7A90; measured in the original).</summary>
        public void Lose(int hp, int mp)
        {
            _b.Takes(Flynn, hp, mp);
            _b._sounds?.Play(hp > 0 ? TakesHp : TakesMp);
        }

        public void Heal(int hpPercent, int mpPercent, bool all, bool cures) => _b.Restores(all ? _b._party : new[] { Flynn }, hpPercent, mpPercent, cures);

        public void Cure() => Flynn.Ailments = 0;
        public bool Room(int many) => Followers - Party.Squad.Count(f => !f.Hero) >= many;
        public int Member(int demon) => Array.FindIndex(Party.Squad, f => !f.Hero && f.Demon == demon);
        public int DemonAt(int member) => Mine(member)?.Demon ?? -1;
        public int Recruit(int demon) { Story.Now.Enroll(Party.Follower(demon)); return Party.Squad.Length - 1; }

        public void Enter(int member)
        {
            if (Mine(member) is not { } f || _b._party.Contains(f) || _b._party.Length >= Fielded) return;
            _b._battle.Join(new[] { f });
            _b._menu.Party = _b._party = _b._party.Append(f).ToArray();
        }

        private const int Snatches = 0x178, SnatchShakes = 10, StockShakes = 15;
        public int Tribute(int but) => Burroughs.Battle.Tribute.Pick(Party.Squad, _b._party, but, UpTo);
        public void Credit(int app, int steps) { if (Party.Apps.FirstOrDefault(a => a.Id == app) is { } help) _b._banner?.Credit(help.Name, help.Kind, steps); }
        public int Teach(int member) => Mine(member) is { } f ? Story.Now.Lesson(f) : 0;
        public int Struck(int foe) => Foe(foe)?.Struck ?? 0;
        public void Owe(int foe, int item, int macca)
        {
            if (Foe(foe) is not { } f) return;
            if (item > 0) f.Accept(item);
            f.Purse += macca;
        }
        public void Slay(int member)
        {
            if (Mine(member) is not { } f) return;
            // At once, with the line that says so; the cross arrives after 25 steps, then the panel empties (0x002176EC, 0x002508C0; measured in the original).
            f.Hp = 0;
            GD.Print($"il nemico si prende la vita di {f.Name}");
            _b._sounds?.Play(Snatches);
            _b._menu?.Reddens();
            if (!_b._party.Contains(f)) { _b.Shake(StruckBy, StockShakes); return; } // from the stock it only shakes, for longer (0x002177D4)
            _b._menu?.Lights(f, Struckly);
            _b.Shake(StruckBy, SnatchShakes);
            _b.Mourn(Beats.CrossSoon);
        }
        public void Grow(int member, int points)
        {
            if (Mine(member) is not { } f) return;
            f.Strengthen(points);
            (f.Hp, f.Mp) = (f.MaxHp, f.MaxMp);
        }
        public void Earn(int experience) => _b._pot += experience;
    }
}
