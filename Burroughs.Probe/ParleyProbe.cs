using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;

namespace Burroughs.Probe;

/// <summary>
/// Le trattative: copia script e battute per il visore, poi parla con ogni demone che si lascia reclutare rispondendo a caso, per vedere
/// se qualche comando manca e come va a finire. La prima conversazione resta scritta accanto agli altri file.
/// </summary>
internal static class ParleyProbe
{
    private const int Times = 20;
    /// <summary>Ogni discorso ha la sua App, 46 più il suo numero; con tutte le altre si provano anche i loro effetti.</summary>
    private static readonly HashSet<int> TalkApps = Enumerable.Range(46, 27).ToHashSet();

    public static void Run(Report report, (string Full, string Name)[] files, string root, string to)
    {
        string folder = Path.Combine(to, "battaglia", "trattative");
        Directory.CreateDirectory(folder);
        var talk = files.Where(f => f.Name.StartsWith("battle/talk/", StringComparison.OrdinalIgnoreCase)).ToArray();
        foreach (var f in talk) File.Copy(f.Full, Path.Combine(folder, Path.GetFileName(f.Name)), true);
        report.Line($"File delle trattative: {talk.Length}");
        if (files.FirstOrDefault(f => f.Name.Equals("battle/NKMBaseTable.tbb", StringComparison.OrdinalIgnoreCase)).Full is not { } kin || TableProbe.Executable(root) is not { } code) return;
        byte[]? Of(string name) => Path.Combine(folder, name) is var path && File.Exists(path) ? File.ReadAllBytes(path) : null;
        if (Of("TalkBaseData.tbb") is not { } numbers || Of("talk.bf") is not { } program) return;

        var sheets = ParleySheet.ReadAll(TbcrFile.Parse(File.ReadAllBytes(kin)));
        var script = Flw0File.Parse(program);
        var takes = CommandTable.Read(File.ReadAllBytes(code));
        var unknown = new SortedSet<int>();
        var ends = new SortedDictionary<string, int>();
        int talks = 0, joined = 0, stuck = 0;
        long steps = 0;
        using var transcript = new StreamWriter(Path.Combine(folder, "conversazione.txt"));
        for (int demon = 1; demon < sheets.Length; demon++)
        {
            if (!sheets[demon].Bit(5) || sheets[demon].Level is < 1 or > 99) continue;
            for (int i = 0; i < Times; i++)
            {
                // metà delle volte si recluta senza App; l'altra metà si fa il giro degli altri discorsi, con e senza
                var kind = i < Times / 2 ? ParleyKind.Scout : (ParleyKind)(i % 6);
                var parley = new Negotiation(ParleyTables.Read(TbcrFile.Parse(numbers)), sheets, Of) { Apps = i < Times * 3 / 4 ? new() : TalkApps };
                var world = new Practice(demon, sheets[demon].Level, (uint)(demon * 1000 + i));
                var stage = new EventStage { Parley = parley, Battle = new BattleCues() };
                parley.Begin(kind, world);
                var run = new Script(script, Negotiation.Procedure, stage, new Shared(), takes);
                StageMessage? seen = null;
                int n = 0;
                for (; n < 20000 && run.Step(); n++)
                {
                    stage.Tick();
                    if (talks < 3 && stage.Message is { Written: true } m && m != seen) transcript.WriteLine($"{(seen = m).Page.Speaker}: {m.Page.Text.Replace('\n', ' ')}");
                    if (stage.Choice is { Chosen: 0 } choice) stage.Move(world.UpTo(choice.Options.Count - 1));
                    stage.Press();
                }
                if (n == 20000) stuck++;
                steps += n;
                unknown.UnionWith(stage.Unknown);
                if (talks++ < 3) transcript.WriteLine($"-- {parley.End}, soldi {world.Macca}, compagni {world.Friends.Count}\n");
                if (parley.End.Joined) joined++;
                string how = $"{kind}: {(parley.End.Joined ? "si unisce" : "no")}, {parley.End.Cost}, {parley.End.Mood}";
                ends[how] = ends.GetValueOrDefault(how) + 1;
            }
        }
        report.Line($"Trattative provate a caso: {talks}, bloccate {stuck}, reclutati {joined}, in media {steps / Math.Max(1, talks)} passi");
        foreach (var (how, many) in ends) report.Line($"  {how}: {many}");
        report.Line(unknown.Count == 0 ? "Comandi sconosciuti: nessuno" : $"Comandi sconosciuti: {string.Join(" ", unknown.Select(u => $"{u:X3}"))}");
    }

    /// <summary>Un incontro finto: Flynn allo stesso livello del demone, con soldi e oggetti, e posto in squadra.</summary>
    private sealed class Practice : IParley
    {
        private readonly int _demon;
        private readonly GameRandom _dice;
        public readonly List<int> Friends = new();
        public Practice(int demon, int level, uint seed) => (_demon, _dice, Hero, Macca) = (demon, new GameRandom(seed), new(level, 200, 200, 100, 100), 5000);
        public int Target => 0;
        public ParleyHero Hero { get; private set; }
        public int Macca { get; private set; }
        public int UpTo(int last) => _dice.UpTo(last);
        public int Between(int a, int b) => _dice.Between(a, b);
        public int DemonOf(int foe) => foe == 0 ? _demon : -1;
        public int Crowd(int foe) => 0;
        public bool Ails(int foe, int ailment) => false;
        public void Ail(int foe, int ailment, bool on) { }
        public void Leaves(int foe) { }
        public void AllLeave() { }
        public void Distract(int foe, int turns) { }
        public int Summon(int demon) => -1;
        public int Companion(int foe) => -1;
        public void Pay(int macca) => Macca += macca;
        public int Count(int item) => 2;
        public void Give(int item, int many) { }
        public void Lose(int hp, int mp) => Hero = Hero with { Hp = Hero.Hp - hp, Mp = Hero.Mp - mp };
        public void Heal(int hpPercent, int mpPercent, bool all, bool cures) { }
        public void Cure() { }
        public bool Room(int many) => true;
        public int Member(int demon) => Friends.IndexOf(demon);
        public int DemonAt(int member) => Friends[member];
        public int Recruit(int demon) { Friends.Add(demon); return Friends.Count - 1; }
        public void Enter(int member) { }
        public int Tribute(int but) => Friends.FindIndex(f => f != but);
        public void Slay(int member) => Friends.RemoveAt(member);
        public void Grow(int member, int points) { }
        public void Earn(int experience) { }
    }
}
