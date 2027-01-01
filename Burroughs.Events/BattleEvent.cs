using System;
using System.Collections.Generic;
using System.Buffers.Binary;
using System.Text;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>When a story battle calls its script.</summary>
/// <remarks>
/// 0x0027E668 dispatches them. 3 and 7 (before an action, before an enemy flees) are used by no script. <c>AfterAction</c> can apply to one demon only,
/// like <c>Fallen</c>: then what counts is who acted. <c>Prelude</c> comes before everything, with the enemies who have not arrived yet (0x00334C58).
/// </remarks>
public enum BattleMoment { Start = 0, OurTurn = 1, TheirTurn = 2, AfterAction = 4, Fallen = 5, Fled = 6, Won = 8, Prelude = 9 }

/// <summary>A row of ProTable_BtlEventNNN.tbb (36 bytes): at which moment, which procedure. Other moments exist, here they stay numbers.</summary>
/// <param name="Demon">Only for this one: the enemy that falls.</param>
public sealed record BattleHook(BattleMoment When, string Procedure, int? Demon = null)
{
    public static IEnumerable<BattleHook> ReadAll(TbcrFile file)
    {
        var rows = file.Tables[0];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i);
            string name = Encoding.ASCII.GetString(r.Slice(4, r.Length - 4)).Split('\0')[0];
            if (name.Length > 0) yield return new((BattleMoment)r[0], name, r[1] != 0 && BinaryPrimitives.ReadUInt16LittleEndian(r[2..]) is > 0 and var demon ? demon : null);
        }
    }
}

/// <summary>The 3D death of a boss, as seen by the script that asks for it: see <see cref="BossDying"/>.</summary>
public interface IDeathbed
{
    /// <summary>Starts it, if it has not started already. True when the script can go on.</summary>
    bool Dies(int demon, int boss);
    /// <summary>It must not wait any longer: finishes the turn and shatters.</summary>
    void Lets();
    bool Over { get; }
}

/// <summary>
/// Who is fighting, as seen by the story scripts. The seats are those of <see cref="BattleCues.SeatOf"/>; <see cref="Flynn"/> and <see cref="Ours"/> stand for Flynn
/// and for the whole party on the field.
/// </summary>
public interface IArena
{
    const int Flynn = -1, Ours = -2;
    ParleyHero Hero { get; }
    int Hp(int seat);
    /// <summary>How many times they have been hit, not counting weaknesses or criticals.</summary>
    int Struck(int seat);
    /// <summary>HP never goes below one.</summary>
    void Lose(int hp, int mp);
    /// <summary>The same to the whole party, working out for each one how much.</summary>
    void Drain(Func<ParleyHero, (int Hp, int Mp)> much);
    /// <param name="cures">Poison, panic, sleep, bind and sickness are cured too (0x002F1330, mask 0x3E0).</param>
    void Heal(int hpPercent, int mpPercent, bool cures);
    void Boost(int seat, int which, int by);
    /// <summary>The effect of a buff on whoever receives it: <c>commonUp</c> if it goes up, <c>commonDw</c> if it goes down (0x0030B840).</summary>
    void Glows(int seat, bool up);
    /// <param name="fair">Whoever resists can escape it.</param>
    void Ail(int seat, int ailment, bool on, bool fair);
    /// <summary>An enemy that cannot fall: one HP is left, and the script takes care of finishing.</summary>
    void Spare(int demon);
    /// <summary>Leaves without anyone having beaten them: whoever is at that seat, which the script has asked for beforehand (0x22E), not that demon.</summary>
    void Leaves(int seat);
}

/// <summary>
/// What the scripts of a battle ask and command in addition (battle/event/BtlEventNNN): the turn, the icons, the enemies' health, the
/// marks left from one call to the next, the demon that steps forward to talk.
/// </summary>
public sealed class BattleCues
{
    /// <summary>
    /// Steps to darken the scene (measured), to hide or show the enemies (20, 0x00312794), and for the speaker: waits three, appears in
    /// eight and leaves in four (the eight are in motion 0 of moti.bin, and are seen in the original on e124_01 and e663_06; 0x00295798 sets it, in battle as in scenes).
    /// </summary>
    public const int Dims = 7, Hides = 20, Entry = 23, Waits = 3, Shows = 8, Leaves = 4;
    private int _here;
    private ulong _marks;

    /// <summary>One of the companions joins the battle now.</summary>
    public Action? Joins { get; set; }
    /// <summary>Removes the mark from whoever is acting.</summary>
    public Action? Unmarks { get; set; }
    /// <summary>The turn, from one.</summary>
    public Func<int> Turn { get; set; } = () => 1;
    /// <summary>How many icons are left, solid or blinking.</summary>
    public Func<int> Icons { get; set; } = () => 0;
    /// <summary>The HP and maximum of whoever is still standing with that number; nothing if there is none.</summary>
    public Func<int, (int Hp, int Most)?> Health { get; set; } = _ => null;

    /// <summary>The other questions about the battle, those asked also by whoever moves the enemies (`EnemyMind.Answer`); nothing if the command is not a question.</summary>
    public Func<int, Func<int, int>, int?> Asks { get; set; } = (_, _) => null;

    /// <summary>The seat number of an enemy; -1 if there is none.</summary>
    public Func<int, int> SeatOf { get; set; } = _ => -1;
    public IArena? Arena { get; set; }
    public IDeathbed? Deathbed { get; set; }
    /// <summary>The strip and the turn icons are visible. The portraits are always there (seen in the original with the Minotaur).</summary>
    public bool Panels { get; private set; } = true;
    /// <summary>What happens when an enemy that cannot fall reaches the bottom.</summary>
    public (int Demon, string Procedure)? AtTheEnd { get; private set; }
    /// <summary>Who has already gone that way: it happens only once.</summary>
    public string? TakeTheEnd() { var said = AtTheEnd?.Procedure; AtTheEnd = null; return said; }
    /// <summary>Icons given to whoever is playing, blinking ones; or taken away, if the number is negative.</summary>
    public Action<int>? Grants { get; set; }
    /// <summary>An effect that opens in the middle of the scene.</summary>
    public Action<string>? Bursts { get; set; }

    /// <summary>The scene opens (24F): it is seen from the front, not from the side of whoever is acting.</summary>
    public Action? Fronts { get; set; }
    /// <summary>The enemies give up: whoever is acting passes and all their icons go (cost 15 of 0x0026C120). It is read only once.</summary>
    public bool TakeRefusal() { bool said = _refuses; _refuses = false; return said; }
    /// <summary>The script has closed the battle: neither won nor lost, back to the story.</summary>
    public bool Closed { get; private set; }
    /// <summary>The veil over the scene: what color, and how much it covers.</summary>
    public (byte R, byte G, byte B) VeilTint { get; private set; }
    public float Veil { get; private set; }
    private float _veilTo, _veilBy;
    private bool _refuses, _blinks;
    private string? _burst;

    /// <summary>A demon makes its cry: which one, and of which group (see DemonVoices).</summary>
    public Action<int, int>? Cry { get; set; }
    /// <summary>The Horde on the field, and what it says on each occasion (<see cref="HordeTalk"/>).</summary>
    public int Horde { get; set; }
    /// <summary>The barrier protecting the enemies goes up or falls.</summary>
    public Action<bool>? Wards { get; set; }
    /// <summary>The current turn starts again, with all its icons.</summary>
    public Action? Renews { get; set; }
    /// <summary>How many of the Horde are left, in hundredths: the fewer they are, the fewer voices the choir has.</summary>
    public Func<int>? Standing { get; set; }
    public HordeTalk? Words { get; set; }
    /// <summary>Who makes themselves heard at the start of a story encounter; 0 if the enemies began, since they have already spoken.</summary>
    public int Herald { get; set; }
    /// <summary>The demon that is growing, for the results scripts.</summary>
    public int Grown { get; set; }

    /// <summary>The demon talking up close.</summary>
    public int? Speaker { get; private set; }
    public float SpeakerAlpha { get; private set; }
    /// <summary>It is leaving.</summary>
    public bool SpeakerLeaves => _leaves;
    /// <summary>How much the scene is darkened, from 0 to 1, and how visible the enemies are.</summary>
    public float Dim { get; private set; }
    public float Enemies { get; private set; } = 1;
    private bool _dim, _hidden, _leaves;
    /// <summary>The enemies come out of the vortex as at the opening, only when the script says so; returns how many steps after the first the last one starts.</summary>
    public Func<int>? Enters { get; set; }
    private int _came, _queue;

    /// <summary>Someone steps forward without a script asking for it, or leaves: the newborn of a fusion.</summary>
    public void Comes(int? demon)
    {
        if (demon == null) { _leaves = Speaker != null; return; }
        (Speaker, SpeakerAlpha, _here, _leaves) = (demon, 0, 0, false);
    }

    /// <summary>Another one is already in the place of the one in front, without a fade: a transformation.</summary>
    public void Becomes(int demon) { if (Speaker != null) Speaker = demon; }

    /// <summary>Once the script is over the battle resumes, and the turn strip comes back by itself.</summary>
    public void Resume() => Panels = true;

    /// <summary>Another battle begins.</summary>
    /// <param name="absent">The enemies are not there yet: the script brings them in.</param>
    public void Forget(bool absent = false)
    {
        (_marks, Speaker, SpeakerAlpha, Dim, Enemies, _dim, _hidden, _leaves) = (0, null, 0, 0, absent ? 0 : 1, false, absent, false);
        (_blinks, Closed, _refuses, _burst, Veil, _veilTo, Panels, AtTheEnd) = (false, false, false, null, 0, 0, true, null);
    }

    public void Tick()
    {
        Dim = Math.Clamp(Dim + (_dim ? 1f : -1f) / Dims, 0, 1);
        if (Veil != _veilTo) Veil = _veilBy <= 0 ? _veilTo : Veil < _veilTo ? Math.Min(_veilTo, Veil + _veilBy) : Math.Max(_veilTo, Veil - _veilBy);
        if (_blinks && Veil == _veilTo) (_veilTo, _blinks) = (0, false);
        _came++;
        Enemies = Math.Clamp(Enemies + (_hidden ? -1f : 1f) / Hides, 0, 1);
        if (_leaves) SpeakerAlpha = Math.Max(0, SpeakerAlpha - 1f / Leaves);
        else if (Speaker != null) SpeakerAlpha = Math.Clamp((++_here - Waits) / (float)Shows, 0, 1);
        if (_leaves && SpeakerAlpha == 0) (Speaker, _leaves) = (null, false);
    }

    private static readonly (byte, byte, byte)[] Tints =
        { (0, 0, 0), (255, 255, 255), (0, 0, 0), (0xA1, 0x1D, 0x07), (0x91, 0x10, 0x41), (0xFC, 0xFE, 0x04), (0xFC, 0xFE, 0x22), (0x54, 0xFC, 0xE8) };

    private void Boost(int seat, int which, int by)
    {
        for (int i = 0; i < 3; i++) if (which == i || which == 3) Arena?.Boost(seat, i, by);
        if (by != 0) Arena?.Glows(seat, by > 0);
    }

    /// <summary>How much it takes: a percentage of the maximum, of what one has, or exactly that number (0x003005B8).</summary>
    private static int Part(int much, int of, int now, int most) => of switch { 0 => most * much / 100, 1 => now * much / 100, 2 => much, _ => 0 };

    /// <summary>A flash of that veil: that many steps to rise and as many to go away (command 11 of 0x00345194).</summary>
    public void Blink(int steps, float covers)
    {
        VeilTint = (255, 255, 255);
        (_veilTo, _veilBy, _blinks) = (covers, covers / steps, true);
    }

    private bool Cover(int steps, float to)
    {
        if (Veil == to) return true;
        if (_veilTo != to || _veilBy == 0) (_veilTo, _veilBy) = (to, steps <= 0 ? 1 : Math.Max(Math.Abs(to - Veil), 0.001f) / steps);
        return false;
    }

    /// <returns>Like <see cref="ICommands.Run"/>, or nothing if the command is not one of those.</returns>
    internal bool? Run(int command, Script s)
    {
        switch (command)
        {
            case 0x146: (Speaker, SpeakerAlpha, _here, _leaves) = (s.Int(0), 0, 0, false); return true; // 0x002FFFEC
            case 0x147: _leaves = true; return true; // 0x0030B5D8
            case 0x195: s.Answer(Turn() >= s.Int(0) ? 1 : 0); return true; // 0x002F0FA4
            case 0x1A5: s.Answer(Health(s.Int(0)) is { } h && h.Hp * 100 / Math.Max(1, h.Most) <= s.Int(1) ? 1 : 0); return true; // 0x002F03D0
            case 0x1FE: s.Answer(Icons()); return true; // 0x002E3EB4
            case 0x21A: s.Answer((_marks >> s.Int(0) & 1) != 0 ? 1 : 0); return true; // 0x002F78A0
            case 0x21B: _marks |= 1ul << s.Int(0); return true; // 0x002F123C
            case 0x21C: _marks &= ~(1ul << s.Int(0)); return true; // 0x002F78E8
            case 0x102: s.Answer(Arena?.Hero.Hp ?? 1); return true; // 0x002DC004: nobody speaks to a fallen Flynn
            case 0x103: if (Arena is { } hurt) hurt.Lose(Math.Min(s.Int(0), hurt.Hero.Hp - 1), 0); return true; // 0x002F7948
            case 0x104: s.Answer(Arena?.Hero.Mp ?? 0); return true;
            case 0x106: Arena?.Lose(0, s.Int(0)); return true;
            case 0x21D or 0x21E: Panels = command == 0x21E; return true; // 0x00267F68, 0x0026CA8C
            case 0x220: Arena?.Ail(IArena.Flynn, s.Int(0), s.Int(1) != 0, s.Int(2) != 0); return true; // 0x00300374
            case 0x221: Arena?.Ail(IArena.Ours, s.Int(0), s.Int(1) != 0, s.Int(2) != 0); return true; // 0x0030B9A0
            case 0x223: Boost(IArena.Flynn, s.Int(0), s.Int(1)); return true; // 0x0030B840
            case 0x224: Boost(IArena.Ours, s.Int(0), s.Int(1)); return true; // 0x003128C8
            case 0x225: Boost(s.Int(0), s.Int(1), s.Int(2)); return true; // 0x00312634
            case 0x227: Arena?.Drain(f => (Part(s.Int(0), s.Int(1), f.Hp, f.MostHp), 0)); return true; // 0x00300538
            case 0x228: Arena?.Drain(f => (0, Part(s.Int(0), s.Int(1), f.Mp, f.MostMp))); return true; // 0x00300710
            case 0x229: Arena?.Heal(s.Int(0), s.Int(1), s.Int(2) > 0); return true; // 0x002F12EC
            case 0x22C: s.Answer(Arena?.Hp(s.Int(0)) ?? 0); return true; // 0x002E4058
            case 0x239: Arena?.Spare(s.Int(0)); return true; // 0x0030BB90
            case 0x23C: s.Answer(Arena?.Struck(s.Int(0)) ?? 0); return true; // 0x0031872C, counted at 0x003CDEC4
            case 0x27D: AtTheEnd = (s.Int(0), s.Text(1)); return true; // 0x003237C8
            case 0x139: Arena?.Leaves(s.Int(0)); return true; // 0x00300310
            case 0x252: if (Herald > 0) Cry?.Invoke(Herald, DemonVoices.Glad); return true; // 0x00312B8C
            case 0x255: Cry?.Invoke(s.Int(0), s.Int(1)); return true; // 0x0030BB60
            case 0x25C: s.Answer(Horde); return true; // 0x002F12A8
            case 0x25A: s.Answer(Words?.Line(s.Int(0), s.Int(1)) ?? -1); return true; // 0x00312854
            case 0x271: s.Answer(Grown); return true; // the newborn of a fusion: who it is can be seen in the original, the function has not been read
            case 0x070: s.Answer(Grown); return true; // 0x00324738: who has gone up a level
            case 0x072 or 0x280 or 0x281: s.Answer(0); return true; // 0x003247B0, 0x00328EC4, 0x00328700: the skill being talked about; here its name is filled in by whoever narrates (Ripening.Fill)
            // The close-up of the speaker coming back, the backdrop prepared beforehand: here there is nothing to do.
            case 0x261: Unmarks?.Invoke(); return true; // 0x003253D8
            case 0x256: return true; // 0x002F10DC
            case 0x245: Wards?.Invoke(s.Int(0) > 0); return true; // 0x0031CC6C, read at 0x003CD430
            case 0x25D: Renews?.Invoke(); return true; // 0x00327D24
            case 0x257: return true; // 0x002DBF80: which track to go back to when another one ends
            case 0x21F: Grants?.Invoke(s.Int(0)); return true; // 0x0031F434, 0x0026C120: from -4 to 4
            case 0x22E: s.Answer(SeatOf(s.Int(0))); return true; // 0x0031CD48
            case 0x231: Closed = true; return true; // 0x002CFBA4: with 1 the outcome is 11, which pays the rewards, with 0 it is 12, which does not (0x001FD79C). The game's scripts use only 0
            case 0x240: return true; // 0x00338424: prepares the drawings of a demon
            case 0x241: // 0x00336E20: the enemies come in, with the same numbers as the opening (0x00439A20)
                (_hidden, _came) = (false, 0);
                if (Enters != null) (_queue, Enemies) = (Enters(), 1);
                return true;
            case 0x242: return Enters == null ? Enemies >= 1 : _came >= Entry + _queue; // 0x003369F8; measured in the original: 23 steps with one, 35 with four
            case 0x243: _refuses = true; return true; // 0x00323590, 0x003D35AC
            case 0x246: return Cover(s.Int(0), 0); // 0x003125A4
            case 0x247: // 0x00318658, 0x0024511C: steps, color, how much it covers out of 255. The colors are at 0x00439A3C
                VeilTint = (uint)s.Int(1) < (uint)Tints.Length ? Tints[s.Int(1)] : default;
                return Cover(s.Int(0), s.Int(2) / 255f);
            case 0x249: return Deathbed?.Dies(s.Int(1), s.Int(0)) ?? true; // 0x002FFE9C: starts the 3D death of a boss, and waits until it is well under way
            case 0x24A: Deathbed?.Lets(); return true; // 0x002FFF04
            case 0x24B: return Deathbed?.Over ?? true; // 0x002F1160
            case 0x24C: _burst = s.Text(0); return true; // 0x003DB484: loads the effect
            case 0x24D: return true;
            case 0x24E: if (_burst != null) Bursts?.Invoke(_burst); return true; // 0x002CFBFC
            case 0x236: _dim = s.Int(0) != 0; return _dim ? Dim >= 1 : Dim <= 0; // 0x002F11C4: waits until it has finished
            case 0x238: _hidden = s.Int(0) == 0; return true; // 0x00312794
            case 0x254: Joins?.Invoke(); return true; // 0x002FFF20
            case 0x24F: Fronts?.Invoke(); return true; // 0x002E4008: the scene really opens, and the camera comes back to the front (0x003C7988); it also changes the buttons of the bottom screen (0x002B8B78)
            default:
                if (Asks(command, s.Int) is not { } answer) return null;
                s.Answer(answer);
                return true;
        }
    }
}
