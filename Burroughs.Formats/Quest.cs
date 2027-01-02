using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// How a quest is completed: the seventh byte of the row (0x00251100). A delivery wants the items, a hunt the prey; a transport and an escort want the companion
/// alive; challenges are won; the others end when the script says so.
/// </summary>
public enum QuestKind { Delivery = 0, Hunt = 1, Errand = 2, Meeting = 3, Transport = 4, Escort = 5, Challenge = 6, Added = 9 }

/// <summary>
/// When a quest can be taken and when no longer (0x00240B9C, 0x0028F460): after the flags and the quests that come before it.
/// </summary>
/// <param name="Side">Which way Flynn must lean: 1 Chaos, 2 Law, 3 neither, 4 and 5 all the way to one side (`+0x1A6`; answered by 0x00247344 and
/// 0x0024DE30).</param>
/// <param name="Rivals">If one of these is already done, this one is gone (`+0x1AA`, `+0x1AC`).</param>
/// <param name="Road">0 until the story splits, 1 and 2 only on one of the two roads (`+0x1AE`).</param>
/// <param name="Shut">The flag that closes it, and the one that reopens it (`+0x1B0`, `+0x1B2`).</param>
/// <param name="Shared">It wants one of the flags from 0x674 to 0x67B (bit 2 of byte 7). What raises them is unknown.</param>
public sealed record QuestTerms(int Side, int[] Rivals, int Road, int Shut, int Reopens, bool Shared)
{
    private const int Split = 0x223, Other = 0x224, Joined = 0x295, Numbered = 350;
    public static readonly QuestTerms None = new(0, Array.Empty<int>(), 0, 0, 0, false);

    public bool Leans(int leaning) => Side switch { 1 => leaning <= -9, 2 => leaning >= 9, 3 => leaning is > -9 and < 9, 4 => leaning <= -800, 5 => leaning >= 800, _ => true };
    public bool Offered(Func<int, bool> flag) => !Shared || Enumerable.Range(0x674, 8).Any(flag);
    /// <summary>Whether the road taken by the story still keeps it open. Those from 350 up do not look at it.</summary>
    public bool Open(int number, Func<int, bool> flag) =>
        (number >= Numbered || Road switch { 0 => !flag(Split) && !flag(Other) && !flag(Joined), 1 => flag(Split), 2 => flag(Other), _ => true })
        && (Shut == 0 || !flag(Shut) || Reopens != 0 && flag(Reopens));
}

/// <summary>
/// What one of the six conditions asks for (0x00251100): an item to bring, or a demon; in a hunt one to beat, and how many, otherwise one to have in the party.
/// </summary>
public enum QuestNeed { Nothing = 0, Item = 1, Foe = 2 }

/// <summary>What a reward consists of (0x00333DF8).</summary>
public enum PayKind { Nothing = 0, Item = 1, Money = 3, Lot = 4 }

/// <summary>
/// A reward, 12 bytes (0x00333DA8).
/// </summary>
/// <param name="What">The item, or the row of the draw.</param>
/// <param name="Many">How many items, or how much money. It says nothing about a draw: the game decides the number of draws.</param>
/// <param name="Percent">Experience, in hundredths of what it takes to level up from Flynn's current level.</param>
/// <param name="Flat">Experience if the percentage is 0 (0x00333F8C).</param>
public readonly record struct QuestPay(PayKind Kind, int What, int Many, int Percent, int Flat = 0)
{
    public int Macca => Kind == PayKind.Money ? Many : 0;

    /// <summary>Quanta esperienza vale, sapendo quanta ne serve al prossimo livello.</summary>
    public int Worth(long step) => Percent == 0 ? Flat : (int)(step * Percent / 100);

    /// <summary>
    /// The items that come out of it. A draw can give equal ones, each on its own.
    /// </summary>
    /// <param name="upTo">A random number from 0 to the given one, included.</param>
    public (int Item, int Many)[] Goods(IReadOnlyList<QuestLot> lots, Func<int, int> upTo) => Kind switch
    {
        PayKind.Item when What > 0 => new[] { (What, Many) },
        PayKind.Lot when What < lots.Count => lots[What].Draw(upTo).Select(i => (i, 1)).ToArray(),
        _ => Array.Empty<(int, int)>(),
    };
}

/// <summary>A draw of items: an 80-byte row of the second part of SubQuestData.tbb, with the name shown on the sheet.</summary>
public sealed record QuestLot(string Name, (int Item, int Weight)[] Entries)
{
    private const int Places = 8, Most = 6;

    public static IReadOnlyList<QuestLot> ReadAll(TbcrFile file) => file.Tables.Count < 2 ? Array.Empty<QuestLot>() : CityTable.Rows(file.Tables[1], 80)
        .Select(r => new QuestLot(CityTable.Text(r, 0, 46), Enumerable.Range(0, Places).Select(i => (CityTable.U16(r, 0x30 + i * 4), CityTable.U16(r, 0x32 + i * 4))).ToArray())).ToArray();

    /// <summary>
    /// Three to eight draws, all on the whole list (0x00333EAC). The place chosen is the first that takes the number below zero; if it is empty, or six are already
    /// owned, that draw is lost.
    /// </summary>
    public int[] Draw(Func<int, int> upTo)
    {
        var drawn = new List<int>();
        int all = Entries.Sum(e => e.Weight);
        for (int left = 3 + upTo(5); left > 0; left--)
        {
            int at = upTo(all - 1);
            foreach (var (item, weight) in Entries.Where(e => e.Weight != 0))
            {
                if ((at -= weight) >= 0) continue;
                if (item != 0 && drawn.Count < Most) drawn.Add(item);
                break;
            }
        }
        return drawn.ToArray();
    }
}

/// <summary>A paid quest: which one, with what reward, and the items that came out of it.</summary>
public sealed record QuestPaid(Quest Quest, QuestPay Pay, (int Item, int Many)[] Goods);

/// <summary>
/// A quest: a 436-byte row of event/quest/QuestData.tbb (the story) or SubQuestData.tbb (all the others).
/// </summary>
/// <param name="Halves">How hard it is, in half stars: from 2 to 16 (`+0x150`, drawn by 0x00197FD8).</param>
/// <param name="First">The reward.</param>
/// <param name="Again">The reward for those who had already done it; if its kind is 0 the first still applies.</param>
public sealed record Quest(int Number, string Name, string Client, string Task, int Halves, bool Main, QuestPay First, QuestPay Again = default)
{
    private const int Size = 436, Most = 6;

    public QuestKind Kind { get; init; }
    /// <summary>Completing it gives hope to the people of Tokyo: it is one of those that fill the chalice on the neutral road (0x002C60EC).</summary>
    public bool Hopes { get; init; }
    /// <summary>Its place in the menu's list.</summary>
    public int Order { get; init; }
    /// <summary>Once done, it can be done again (bit 1 of byte 7, 0x0029909C).</summary>
    public bool Repeats { get; init; }
    /// <summary>The sheet also has "Brief", with what is missing (bit 6 of byte 7, 0x0029025C).</summary>
    public bool Counts { get; init; }
    public QuestTerms Terms { get; init; } = QuestTerms.None;
    /// <summary>
    /// The level below which Burroughs warns that it is dangerous: five for every half star after the first whole one (0x001AFFF0); 0 if it never warns.
    /// </summary>
    public int Fit => Halves > 2 ? (Halves - 2) * 5 : 0;
    /// <summary>The task is written in the row (bit 4 of byte 7); otherwise it is composed from what the quest asks for.</summary>
    public bool Written { get; init; } = true;

    /// <summary>
    /// Which line of QuestSys.mbm states the task, by kind and number of requests (0x00333910); null if it is written in the row. The game has more, for kinds 3
    /// and 7 and for requests 5 and 6: no row uses them.
    /// </summary>
    public int? Phrase => Written || Needs.Length is 0 or > 4 ? null : (Kind, (int)Needs[0].What) switch
    {
        (QuestKind.Delivery, 1 or 7) => 17 + Needs.Length, (QuestKind.Delivery, 2) => 45 + Needs.Length, (QuestKind.Hunt, _) => 21 + Needs.Length, _ => null,
    };

    /// <summary>What to put in the quest's texts in place of a code (0x0028EFE0): 72 the item, 73 the demon, 78 how many; the first request is number 1.</summary>
    public string Word(int code, int at, Func<int, string> item, Func<int, string> foe) => at < 1 || at > Needs.Length ? "" : (code, Needs[at - 1]) switch
    {
        (0x72, { What: QuestNeed.Item } n) => item(n.Number), (0x73, { What: QuestNeed.Foe } n) => foe(n.Number), (0x78, var n) => $"{n.Many}", _ => "",
    };

    /// <summary>The reward due: the second if the quest had already been done, bit 3 of its state (0x00333DD0).</summary>
    public QuestPay Pay(bool done) => done && Again.Kind != PayKind.Nothing ? Again : First;
    public (QuestNeed What, int Number, int Many)[] Needs { get; init; } = Array.Empty<(QuestNeed, int, int)>();
    /// <summary>The script that starts when the companion dies, and the one for leaving the quest halfway (0x002904EC); null if there is none.</summary>
    public string? Mourns { get; init; }
    public string? Quits { get; init; }
    /// <summary>The one for leaving starts only after a script has allowed it (`+0x147`): see <c>QuestLog.Quitting</c>.</summary>
    public bool Waits { get; init; }
    /// <summary>For a challenge, the story encounter that tests it (`+0x148`, 0x003837CC): it starts as soon as the menu closes.</summary>
    public int Trial { get; init; }
    /// <summary>Who offers it: 1 is K's tavern.</summary>
    public int Hall { get; init; }
    /// <summary>The flag that must be raised for it to appear on the board, and the one that must not (0x00240B9C); 0 if it does not matter.</summary>
    public int After { get; init; }
    public int Unless { get; init; }
    /// <summary>The quests that must be done first.</summary>
    public int[] Follows { get; init; } = Array.Empty<int>();

    public static IEnumerable<Quest> ReadAll(TbcrFile file) => CityTable.Rows(file.Tables[0], Size).Select(Read).Where(q => q.Number != 0 && q.Name is not ("" or "0"));

    private static Quest Read(byte[] r)
    {
        QuestPay Pays(int at) => new((PayKind)CityTable.U16(r, at), CityTable.U16(r, at + 2), CityTable.U16(r, at + 4), CityTable.U16(r, at + 6), BitConverter.ToInt32(r, at + 8));
        string? Script(int at) => CityTable.Text(r, at, 16) is { Length: > 1 } name ? name : null;
        return new(CityTable.U16(r, 0), CityTable.Text(r, 8, 48), CityTable.Text(r, 0xB8, 48), CityTable.Text(r, 0xE8, 72).TrimEnd(),
            BitConverter.ToInt32(r, 0x150), (r[7] & 1) != 0, Pays(0x154), Pays(0x160))
        {
            Kind = (QuestKind)r[6], Order = CityTable.U16(r, 4), Written = (r[7] & 0x10) != 0, Repeats = (r[7] & 2) != 0, Counts = (r[7] & 0x40) != 0, Hopes = (r[7] & 0x80) != 0,
            Terms = new(CityTable.U16(r, 0x1A6), new[] { 0x1AA, 0x1AC }.Select(at => CityTable.U16(r, at)).Where(q => q != 0).ToArray(), CityTable.U16(r, 0x1AE),
                CityTable.U16(r, 0x1B0), CityTable.U16(r, 0x1B2), (r[7] & 4) != 0),
            Needs = Enumerable.Range(0, Most).Select(i => 0x16C + i * 8).Select(at => ((QuestNeed)CityTable.U16(r, at), CityTable.U16(r, at + 2), BitConverter.ToInt32(r, at + 4)))
                .Where(n => n.Item1 != QuestNeed.Nothing).ToArray(),
            Mourns = Script(0x128), Quits = Script(0x138), Waits = r[0x147] != 0, Trial = CityTable.U16(r, 0x148),
            Hall = CityTable.U16(r, 0x19C), After = CityTable.U16(r, 0x19E), Unless = CityTable.U16(r, 0x1A8),
            Follows = new[] { 0x1A0, 0x1A2, 0x1A4 }.Select(at => CityTable.U16(r, at)).Where(q => q != 0).ToArray(),
        };
    }

    /// <summary>
    /// How much of what it asks for the party has, request by request (0x002990DC).
    /// </summary>
    /// <param name="foes">Of demons, how many: beaten or in the party depending on the kind, and the log knows.</param>
    public int Has(int need, Func<int, int> owned, Func<int, int> foes) => Needs[need].What switch { QuestNeed.Item => owned(Needs[need].Number), QuestNeed.Foe => foes(Needs[need].Number), _ => 0 };

    /// <summary>Whether everything that it asks for is there: a quest that asks for nothing is always fine. A condition not understood yet never is.</summary>
    public bool Met(Func<int, int> owned, Func<int, int> foes) =>
        Needs.All(n => n.What switch { QuestNeed.Item => owned(n.Number) >= n.Many, QuestNeed.Foe => foes(n.Number) >= n.Many, _ => false });
}
