using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Burroughs.Events;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Shops: what is on the shelf, how much it costs, and how a purchase or sale is made. Goods and prices are made up.</summary>
public class ShopTests
{
    private const int Potion = 1, Herb = 2, Blade = 61, Axe = 62, Cap = 301, Relic = Worth.Relic, Sack = Worth.Sack, Coat = 990;

    private static byte[] Row(int size, string name, params (int At, int Value, int Bytes)[] put)
    {
        var r = new byte[size];
        Encoding.ASCII.GetBytes(name).CopyTo(r, 0);
        foreach (var (at, value, bytes) in put) BitConverter.GetBytes(value).AsSpan(0, bytes).CopyTo(r.AsSpan(at));
        return r;
    }

    private static byte[] Wares(params (int Item, int From, int Until, int Quest)[] all) =>
        all.SelectMany(w => new[] { w.Item, w.From, w.Until, w.Quest }).SelectMany(v => BitConverter.GetBytes((ushort)v)).ToArray();

    private static TbcrFile Table() => TbcrFile.Parse(Fake.Tbcr(
        (128, new[] { "Armi", "Vesti", "Cose", "Vendi", "Spade", "Pistole", "Colpi", "Teste", "Busti", "Gambe", "Fronzoli" }.SelectMany(n => Row(128, n)).ToArray()),
        (104, Row(104, "Ferramenta", (0x20, 8, 2), (0x24, 0, 2), (0x26, 0, 2)).Concat(Row(104, "Spezieria", (0x20, 9, 2), (0x24, 1, 2), (0x26, 1, 2))).ToArray()),
        (8, Wares((Blade, 0, 0, 0), (Axe, 0, 0, 0), (Cap, 0, 0, 0), (Coat, 600, 0, 0))),
        (8, Wares((Potion, 0, 0, 0), (Herb, 500, 501, 0), (0, 0, 0, 0)))));

    private static IReadOnlyDictionary<int, Worth> Prices() => new[]
    {
        new Worth(Potion, "Pozione", 1, 50, 25, 10), new Worth(Herb, "Erba", 1, 10, 5, 50), new Worth(Blade, "Lama", 2, 100, 40, Worth.Plenty),
        new Worth(Axe, "Ascia", 2, 300, 150, Worth.Plenty), new Worth(Cap, "Berretto", 4, 70, 35, Worth.Plenty), new Worth(Coat, "Giubba", 5, 90, 45, Worth.Plenty), new Worth(Relic, "Coccio", Worth.Relics, 0, 30, Worth.Plenty), new Worth(Relic + 1, "Anello", Worth.Relics, 0, 500, Worth.Plenty),
    }.ToDictionary(w => w.Id);

    private sealed class Buyer : ICustomer
    {
        public readonly SortedDictionary<int, int> Bag = new();
        public readonly HashSet<int> On = new();
        public int Macca { get; set; } = 220;
        public int Have(int item) => Bag.GetValueOrDefault(item) + (On.Contains(item) ? 1 : 0);
        public bool Wears(int item) => On.Contains(item);
        public void Give(int item, int many) { if ((Bag[item] = Bag.GetValueOrDefault(item) + many) == 0) Bag.Remove(item); }
        public void Wear(int item) { Give(item, -1); On.Add(item); }
        public ISet<int> Seen { get; } = new HashSet<int>();
        public IDictionary<int, int> Sorts { get; } = new Dictionary<int, int>();
        public IEnumerable<int> Owned => Bag.Keys.Concat(On).Distinct().OrderBy(i => i);
    }

    private sealed class Visit
    {
        public readonly Buyer Who = new();
        public readonly EventStage Stage;
        public readonly Counter Counter;

        public Visit(bool goods, int difficulty = 0, Action<Buyer>? first = null, params int[] flags) : this(goods, null, difficulty, first, flags) { }

        public Visit(bool goods, Func<int, int>? percent, int difficulty = 0, Action<Buyer>? first = null, params int[] flags)
        {
            first?.Invoke(Who);
            var draws = new Queue<int>(new[] { 0, 70, 71 });
            var words = Enumerable.Range(Counter.Admires, 12).Append(Counter.YesNo)
                .ToDictionary(n => n, n => new[] { new DialoguePage("Oste", n == Counter.YesNo ? "Sì\nNo\n" : $"{n}: {{item}} {{many}} {{price}}", 0) });
            Stage = new EventStage();
            var table = Table();
            Counter = new Counter(Shop.ReadAll(table).First(s => s.Goods == goods), Stage, Prices(), words, Shop.Labels(table), Who, flags.Contains, _ => false, difficulty,
                new Dictionary<int, TreasureLot> { [Sack] = new(new[] { (Relic, 70, 0), (Relic + 1, 30, 0) }) }, last => last == 99 ? draws.Dequeue() : throw new InvalidOperationException($"{last}"), percent);
            Run();
        }

        /// <summary>Enough steps for everything to be written and for one to be able to answer.</summary>
        public Visit Run(int steps = 60) { for (int i = 0; i < steps; i++) { Stage.Tick(); Counter.Step(); } return this; }
        public Visit Press() { Counter.Press(); return Run(); }
        public Visit Back() { Counter.Back(); return Run(); }
        public Visit Move(int by) { Counter.Move(by); return this; }
        public string Says => Stage.Message?.Page.Text ?? "";
    }

    [Fact]
    public void WaresComeAndGoWithTheStory()
    {
        var herb = new Ware(Herb, 500, 501, 0);
        Assert.False(herb.Offered(_ => false, _ => false));
        Assert.True(herb.Offered(f => f == 500, _ => false));
        Assert.False(herb.Offered(_ => true, _ => false));
        Assert.False(new Ware(Herb, 0, 0, 7).Offered(_ => true, q => q != 7));
        Assert.True(new Ware(Herb, 0, 0, 7).Offered(_ => false, q => q == 7));
        Assert.False(new Ware(0, 0, 0, 0).Offered(_ => true, _ => true));
        Assert.Equal(new[] { Potion, Herb, 0 }, Shop.ReadAll(Table())[1].Wares.Select(w => w.Item));
    }

    [Fact]
    public void PricesAndRoomAreReadFromTheThings()
    {
        byte[] potion = Row(128, "p", (0x71, 10, 1), (0x78, 50, 4), (0x7C, 25, 4)), blade = Row(168, "b", (0x52, 2, 1), (0x9A, 3 << 2, 2), (0x9C, 70000, 4), (0xA0, 35000, 4));
        var all = Worth.ReadAll(TbcrFile.Parse(Fake.Tbcr((4, new byte[4]), (128, potion), (168, blade.Concat(Row(168, "c", (0x52, 4, 1))).ToArray()), (60, Row(60, "s", (0x28, Relic, 2), (0x2A, 70, 2), (0x2C, Relic + 1, 2), (0x2E, 30, 2))), (48, Row(48, "r", (0x2C, 30, 4))))));
        Assert.Equal(new Worth(Potion, "p", 1, 50, 25, 10), all[Potion]);
        Assert.Equal(new Worth(Blade, "b", 2, 70000, 35000, 3), all[Blade]);
        Assert.Equal(Worth.Plenty, all[Axe].Most);
        Assert.Equal(new Worth(Relic, "r", Worth.Relics, 0, 30, Worth.Plenty), all[Relic]);
        Assert.False(all.ContainsKey(Sack)); // closed, it has no price
    }

    [Fact]
    public void YesAndNoWaitForTheWordsAndTheKeeperForTheAnswer()
    {
        var v = new Visit(goods: true).Press().Press();
        v.Counter.Press();
        while (v.Stage.Message!.Written == false) { Assert.Equal(320, v.Stage.Choice!.Slide); Assert.False(v.Counter.Press()); v.Run(1); }
        v.Run(StageChoice.Opens + 1);
        int had = v.Who.Macca;
        Assert.True(v.Counter.Press());
        v.Run(StageChoice.Shuts - 1);
        Assert.Equal((had, true), (v.Who.Macca, v.Counter.Answered));
        Assert.False(v.Counter.Back());
        v.Run(2);
        Assert.Equal(Counter.Phases.Thanking, v.Counter.Phase);
        Assert.True(v.Who.Macca < had);
    }

    [Fact]
    public void BuyingTakesTheMoneyOnlyAfterYes()
    {
        var v = new Visit(goods: true);
        Assert.Equal(new[] { "Cose", "Vendi" }, v.Stage.Choice!.Options);
        v.Press();
        Assert.Equal(new[] { Potion }, v.Counter.Rows.Select(r => r.What.Id));
        Assert.Equal(4, v.Counter.Picked!.Most); // 220 divided by 50
        v.Press().Move(-1).Move(-1);
        Assert.Equal((3, -150), (v.Counter.Count, v.Counter.Total));
        v.Press();
        Assert.Equal($"{Counter.BuyAsks}: Pozione 3 150", v.Says);
        Assert.Equal(220, v.Who.Macca);
        v.Press();
        Assert.Equal((70, 3), (v.Who.Macca, v.Who.Have(Potion)));
        v.Press();
        Assert.Equal((Counter.Phases.Browsing, 3), (v.Counter.Phase, v.Counter.Picked!.Have));
    }

    [Fact]
    public void TheNumberGoesRoundAndNoChangesNothing()
    {
        var v = new Visit(goods: true).Press().Press().Move(1);
        Assert.Equal(0, v.Counter.Count);
        Assert.False(v.Counter.Press()); // zero cannot be bought
        v.Move(1);
        Assert.Equal(4, v.Counter.Count);
        v.Press().Move(1).Press();
        Assert.Equal((Counter.Phases.Browsing, 220, 0), (v.Counter.Phase, v.Who.Macca, v.Who.Have(Potion)));
    }

    [Fact]
    public void ThereIsALimitToWhatOneCarriesAndTheHardestWayCostsThrice()
    {
        Assert.Equal(1, new Visit(goods: true, first: b => (b.Macca, b.Bag[Potion]) = (9999, 9)).Press().Counter.Picked!.Most);
        var dear = new Visit(goods: true, difficulty: 2).Press().Counter.Picked!;
        Assert.Equal((150, 1), (dear.Price, dear.Most));
    }

    [Fact]
    public void ArmsAreBoughtByKindAndCanBeWornAtOnce()
    {
        var v = new Visit(goods: false);
        Assert.Equal(new[] { "Armi", "Vesti", "Vendi" }, v.Stage.Choice!.Options);
        v.Press(); // of weapons there are only swords: it goes straight to the list
        Assert.Equal((GearKind.Sword, 2), (v.Counter.Kind, v.Counter.Rows.Length));
        Assert.Equal(0, v.Counter.Rows[1].Most); // the axe costs too much
        v.Press().Press().Press();
        Assert.Equal((Counter.Phases.Thanking, false), (v.Counter.Phase, v.Who.Wears(Blade))); // first it thanks, then it asks
        v.Press();
        Assert.Equal((Counter.Phases.Fitting, $"{Counter.WearAsks}: Lama 1 0"), (v.Counter.Phase, v.Says));
        v.Press();
        Assert.True(v.Who.Wears(Blade));
        Assert.Equal((Counter.Phases.Browsing, "", 120), (v.Counter.Phase, v.Says, v.Who.Macca));
        Assert.True(v.Counter.Picked!.Worn);
    }

    /// <summary>When paying, the total passes into the money one tenth per step, and how many one has changes only afterwards.</summary>
    [Fact]
    public void TheTotalPoursIntoTheMoney()
    {
        var v = new Visit(goods: true).Press().Press().Move(-1).Press(); // two potions, 100
        v.Counter.Press();
        while (v.Counter.Phase != Counter.Phases.Thanking) v.Run(1);
        Assert.Equal((220, -100, 120, 0), (v.Counter.Macca, v.Counter.Total, v.Who.Macca, v.Counter.Picked!.Have));
        v.Run(1);
        Assert.Equal((210, -90), (v.Counter.Macca, v.Counter.Total));
        v.Run(9);
        Assert.Equal((120, 0, 0), (v.Counter.Macca, v.Counter.Total, v.Counter.Picked!.Have));
        v.Run(20);
        Assert.Equal((Counter.Phases.Thanking, 2), (v.Counter.Phase, v.Counter.Picked!.Have));
    }

    /// <summary>In front of weapons there is Flynn's card; in front of items, or when selling, there is not.</summary>
    [Fact]
    public void TheFittingRoomOpensOnlyForWhatCanBeWorn()
    {
        Assert.Null(new Visit(goods: true).Press().Counter.Room);
        var v = new Visit(goods: false);
        v.Counter.Press();
        while (v.Counter.Room == null) v.Run(1);
        var room = v.Counter.Room;
        v.Run(6);
        Assert.Equal((1f, 0.75f, 9, 0f), (room.Purse, room.Bar, room.Apart, room.Veil));
        v.Run(6);
        Assert.Equal((0, 1f, -320, false), (room.Apart, room.Veil, room.Enters(0), room.Figure));
        v.Run(6);
        Assert.Equal((-65, -95, true), (room.Enters(0), room.Enters(1), room.Figure));
        v.Run(20);
        v.Counter.Move(1);
        v.Run(1);
        Assert.False(room.Figure); // it is taken off to put it on again
        v.Run(2);
        Assert.True(room.Figure);
    }

    /// <summary>Y opens and closes what is being worn; going back closes everything, and whoever is at the counter speaks again once the room is back.</summary>
    [Fact]
    public void WhatIsWornStandsBesideUntilOneLeaves()
    {
        var v = new Visit(goods: false).Press();
        var room = v.Counter.Room!;
        Assert.Equal("", v.Says);
        Assert.True(v.Counter.Compare());
        v.Run(1);
        Assert.Equal((true, 160), (room.Worn, room.Beside));
        v.Move(1).Run(5);
        Assert.Equal((true, 0), (room.Worn, room.Beside));
        v.Counter.Compare();
        Assert.False(room.Worn);
        v.Counter.Compare();
        v.Counter.Back();
        Assert.False(room.Worn);
        v.Run(1);
        Assert.Equal((-120, 1f, false), (room.Slide, room.Purse, room.Figure));
        v.Run(2);
        Assert.Equal((Counter.Phases.Leaving, ""), (v.Counter.Phase, v.Says));
        v.Run(1);
        Assert.Equal(Counter.Phases.Choosing, v.Counter.Phase);
        Assert.False(v.Counter.Compare());
        v.Run(3);
        Assert.Null(v.Counter.Room);
    }

    /// <summary>Between the entries and the types the speech bubble closes; it reopens only when coming back from a list.</summary>
    [Fact]
    public void TheKeeperFallsSilentBetweenMenus()
    {
        var v = new Visit(goods: false, 0, null, 600).Move(1).Press();
        Assert.Equal((Counter.Phases.Sorting, ""), (v.Counter.Phase, v.Says));
        v.Move(1).Press().Back();
        Assert.Equal((Counter.Phases.Sorting, 1), (v.Counter.Phase, v.Stage.Choice!.Chosen));
        Assert.StartsWith($"{Counter.Returns}:", v.Says);
        v.Back();
        Assert.Equal((Counter.Phases.Choosing, ""), (v.Counter.Phase, v.Says));
    }

    /// <summary>Only what has not been there from the start carries NEW, and on the next visit no more.</summary>
    [Fact]
    public void AWareThatArrivesIsNewForOneVisit()
    {
        var visit = new Visit(goods: true, 0, null, 500).Press();
        Assert.Equal(new[] { (Potion, false), (Herb, true) }, visit.Counter.Rows.Select(r => (r.What.Id, r.New)));
        var next = new Visit(goods: true, 0, who => who.Seen.UnionWith(visit.Who.Seen), 500).Press();
        Assert.Equal(2, next.Counter.Rows.Length);
        Assert.DoesNotContain(next.Counter.Rows, r => r.New);
    }

    /// <summary>The discount is taken off before tripling, and only from the department on offer: swords are department 0, heads 2.</summary>
    [Fact]
    public void ASaleCutsThePriceOfItsShelfAndIsAnnounced()
    {
        var visit = new Visit(goods: false, shelf => shelf == 0 ? 70 : 100, difficulty: 2);
        Assert.StartsWith($"{Counter.SaleGreets}:", visit.Says);
        visit.Press();
        Assert.Equal(new[] { (Blade, 210, true), (Axe, 630, true) }, visit.Counter.Rows.Select(r => (r.What.Id, r.Price, r.Sale)));
        visit.Back().Move(1).Press();
        Assert.Equal((Cap, 210, false), visit.Counter.Rows.Select(r => (r.What.Id, r.Price, r.Sale)).Single());
        Assert.StartsWith($"{Counter.Greets}:", new Visit(goods: false).Says);
    }

    private static readonly Worth[] Three =
    {
        new(1, "B", 1, 50, 25, 99, Rank: 2, Letter: 2), new(2, "C", 1, 10, 5, 99, Rank: 3, Letter: 3), new(3, "A", 1, 50, 90, 99, Rank: 1, Letter: 1),
    };

    private static int[] Ids(Counter c) => c.Rows.Select(r => r.What.Id).ToArray();

    private static (Counter Counter, Buyer Who, Action<int> Run) Stall(Buyer who)
    {
        var stage = new EventStage();
        var words = Enumerable.Range(Counter.Admires, 12).Append(Counter.YesNo).ToDictionary(n => n, n => new[] { new DialoguePage("", n == Counter.YesNo ? "Sì\nNo\n" : "", 0) });
        var counter = new Counter(new Shop(9, true, "", Three.Select(w => new Ware(w.Id, w.Id == 2 ? 500 : 0, 0, 0)).ToArray()), stage, Three.ToDictionary(w => w.Id), words, Shop.Labels(Table()), who, _ => true, _ => false);
        void Run(int steps) { for (int i = 0; i < steps; i++) { stage.Tick(); counter.Step(); } }
        Run(60);
        return (counter, who, Run);
    }

    /// <summary>A sorts and the window stays; another A reverses; equal ones stay in type order in both directions; moving sets the ascending direction again.</summary>
    [Fact]
    public void ConfirmSortsAndConfirmAgainTurnsItRound()
    {
        var (c, who, run) = Stall(new Buyer());
        c.Press(); run(60);
        c.Move(1);
        Assert.True(c.Arrange());
        Assert.False(c.Press()); // it is still opening
        run(8);
        Assert.False(c.Sorting!.Ready);
        run(1);
        Assert.True(c.Press()); // the first of all is descending: the new things on top
        Assert.Equal(new[] { 2, 3, 1 }, Ids(c));
        c.Move(1);
        Assert.Equal(SortKey.Price, c.Sorting.Keys[c.Sorting.Row]);
        c.Press();
        Assert.Equal(new[] { 2, 3, 1 }, Ids(c));
        c.Press();
        Assert.Equal(new[] { 3, 1, 2 }, Ids(c));
        c.Move(1); c.Press();
        Assert.Equal(new[] { 3, 1, 2 }, Ids(c)); // alphabetical
        Assert.Equal(1, c.Row);
        c.Back();
        Assert.Equal((Counter.Phases.Browsing, null), (c.Phase, c.Sorting));
        c.Back(); run(60); c.Press(); run(60);
        Assert.Equal((new[] { 3, 1, 2 }, 1), (Ids(c), c.Row), new Same()); // order and row remain until one leaves
        c.Arrange(); run(9);
        Assert.Equal(SortKey.Name, c.Sorting!.Keys[c.Sorting.Row]);
        c.Press();
        Assert.Equal(new[] { 2, 1, 3 }, Ids(c)); // it was ascending: the other direction's turn
        Assert.Equal(new[] { 1, 2, 3 }, Ids(Entered(who)));
    }

    private static Counter Entered(Buyer who) { var (c, _, run) = Stall(who); c.Press(); run(60); return c; }

    private sealed class Same : IEqualityComparer<(int[], int)>
    {
        public bool Equals((int[], int) a, (int[], int) b) => a.Item1.SequenceEqual(b.Item1) && a.Item2 == b.Item2;
        public int GetHashCode((int[], int) x) => x.Item2;
    }

    [Fact]
    public void SellingForgetsTheOrder()
    {
        var who = new Buyer();
        foreach (var w in Three) who.Give(w.Id, 2);
        var (c, _, run) = Stall(who);
        c.Move(1); c.Press(); run(60);
        Assert.Equal(new[] { 1, 2, 3 }, Ids(c));
        c.Arrange(); run(9);
        Assert.Equal(new[] { SortKey.Type, SortKey.Price, SortKey.Owned, SortKey.Effect }, c.Sorting!.Keys);
        c.Move(1); c.Press(); c.Back();
        Assert.Equal(new[] { 2, 1, 3 }, Ids(c));
        c.Press(); c.Press(); run(60); c.Press(); run(60); c.Press(); run(60);
        Assert.Equal((Counter.Phases.Browsing, 1), (c.Phase, c.Rows.Single(r => r.What.Id == 2).Have));
        Assert.Equal(new[] { 1, 2, 3 }, Ids(c));
    }

    [Fact]
    public void WhatIsWornIsNotForSaleAndRelicsHaveNoShelf()
    {
        var v = new Visit(goods: true, first: b => { b.On.Add(Blade); b.Bag[Potion] = 2; b.Bag[Cap] = 1; });
        v.Move(1).Press();
        Assert.Equal(new[] { Potion, Blade, Cap }, v.Counter.Rows.Select(r => r.What.Id));
        Assert.Equal(new[] { 2, 0, 1 }, v.Counter.Rows.Select(r => r.Most));
        Assert.True(v.Counter.Leaf(1));
        Assert.Equal(new[] { Blade }, v.Counter.Rows.Select(r => r.What.Id));
        v.Counter.Leaf(1);
        Assert.Equal(new[] { Cap }, v.Counter.Rows.Select(r => r.What.Id));
        v.Press();
        Assert.Equal(35, v.Counter.Total);
        v.Press().Press();
        Assert.Equal((255, 0), (v.Who.Macca, v.Who.Have(Cap)));
    }

    [Fact]
    public void RelicsAreAppraisedAtTheDoor()
    {
        // Three sacks with two relics inside: the draws are 0, 70 and 71 out of a hundred, and the first has one more than its weight.
        var v = new Visit(goods: true, first: b => b.Bag[Sack] = 3);
        Assert.StartsWith($"{Counter.Admires}:", v.Says);
        v.Press();
        Assert.Equal((Counter.Phases.Appraising, 2 * 30 + 500), (v.Counter.Phase, v.Counter.Total));
        Assert.Equal(new[] { (Relic, 2), (Relic + 1, 1) }, v.Counter.Rows.Select(r => (r.What.Id, r.Have)));
        v.Press().Press();
        Assert.Equal((Counter.Phases.Choosing, 220 + 560, 0), (v.Counter.Phase, v.Who.Macca, v.Who.Have(Sack)));
    }

    [Fact]
    public void BackLeadsOutOneStepAtATime()
    {
        var v = new Visit(goods: true).Press().Press().Back();
        Assert.Equal(Counter.Phases.Browsing, v.Counter.Phase);
        v.Back();
        Assert.Equal(Counter.Phases.Choosing, v.Counter.Phase);
        v.Back();
        Assert.Equal(Counter.Phases.Parting, v.Counter.Phase);
        v.Press();
        Assert.Equal((Counter.Phases.Gone, 1f), (v.Counter.Phase, v.Counter.Dark));
    }
}
