using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>What the story scripts do to those who are fighting.</summary>
public partial class Battle
{
    private sealed class Arena : IArena
    {
        private readonly Battle _b;
        public Arena(Battle b) => _b = b;

        private static ParleyHero Look(Fighter f) => new(f.Level, f.Hp, f.MaxHp, f.Mp, f.MaxMp);
        private Fighter At(int seat) => seat >= 0 && seat < _b._battle.Fighters.Count ? _b._battle.Fighters[seat] : null;
        private static Fighter Flynn => Party.Squad.First(f => f.Hero);
        private IEnumerable<Fighter> Those(int seat) => (seat switch { IArena.Flynn => new[] { Flynn }, IArena.Ours => _b._party, _ => new[] { At(seat) } }).Where(f => f is { Standing: true });

        private const int BlockWord = 469;
        public ParleyHero Hero => Look(Flynn);
        public int Hp(int seat) => At(seat)?.Hp ?? 0;
        public int Struck(int seat) => At(seat)?.Struck ?? 0;
        public void Lose(int hp, int mp)
        {
            if (!Flynn.Standing) return;
            _b.Takes(Flynn, hp, mp);
            _b._sounds?.Play(hp > 0 ? TakesHp : TakesMp); // 0x002F7948, 0x002F7A90
        }
        /// <summary>One after the other, every eight steps; the sound is a single one (0x00300668, 0x003006E4).</summary>
        private const int DrainEvery = 8, Blocks = 0x1EA, Sticks = 0x1BD;
        public void Drain(Func<ParleyHero, (int Hp, int Mp)> much) 
        {
            bool blood = false, spirit = false;
            foreach (var f in Those(IArena.Ours))
            {
                var (hp, mp) = much(Look(f));
                (blood, spirit) = (blood || hp > 0, spirit || mp > 0);
                _b.Takes(f, hp, mp, DrainEvery * Array.IndexOf(_b._party, f));
            }
            if (blood) _b._sounds?.Play(TakesHp);
            if (spirit) _b._sounds?.Play(TakesMp);
        }
        public void Heal(int hpPercent, int mpPercent, bool cures) => _b.Restores(Those(IArena.Flynn), hpPercent, mpPercent, cures);
        public void Glows(int seat, bool up)
        {
            var on = Those(seat).ToArray();
            if (on.Length == 0 || _b._book?.Of(up ? "commonUp" : "commonDw", !on[0].Enemy) is not { } staging) return;
            var line = on.Select(f => new Queued(f, false)).ToArray(); // here too one at a time (0x001B1944, 0x003128C8)
            _b.Sing(staging, 0, line);
            _b.Open(staging.Effects, 0, on[0], line, InScene, staging.Every);
        }
        public void Boost(int seat, int which, int by) { foreach (var f in Those(seat)) f.Boosts[which] = Skill.Shifted(f.Boosts[which], by); }
        public void Ail(int seat, int ailment, bool on, bool fair)
        {
            foreach (var f in Those(seat))
                if (!on) f.Ailments &= ~(1 << ailment);
                else if (fair && BattleRules.Shrugs(f, ailment)) { _b._menu?.Says(f, BlockWord); _b._sounds?.Play(Blocks); } // 0x003003F4
                else { f.Ailments |= 1 << ailment; _b._sounds?.Play(Sticks); } // 0x00300460
        }
        public void Spare(int demon) { foreach (var f in _b._foes.Where(f => f.Demon == demon)) f.Spared = true; }
        public void Leaves(int seat) { if (At(seat) is { Enemy: true, Standing: true } f) f.Gone = true; }
    }
}
