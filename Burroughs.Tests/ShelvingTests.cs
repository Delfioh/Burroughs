using System.Collections.Generic;
using System.Linq;
using Burroughs.Events;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class ShelvingTests
{
    private static Skill Known(int id, int kind, int aim, int power, int cost, int letter) => new(id, $"s{id}", cost, kind, Reach.OneFoe, 0, power, 100, 0, 0) { Aim = aim, Letter = letter };
    private static readonly Skill Dia = Known(1, 3, 2, 20, 5, 30), Bufu = Known(2, 0, 0, 40, 5, 20), Fist = Known(3, 0, 0, 60, 9, 40), Mabufu = Known(4, 0, 1, 30, 12, 50), Lull = Known(5, 4, 0, 0, 4, 10);
    private static Shelving.Spell Row(Skill s, int owner) => new(s.Id, s, s.Letter, s.MpCost, owner);
    private static readonly Shelving.Spell[] Mine = { Row(Bufu, 0), Row(Dia, 2), Row(Dia, 0), new(410, null, 25, 0, 1), Row(Fist, 1), Row(Mabufu, 1), Row(Lull, 2) };
    private static (int, int)[] Spells(params (int, int)[] last) => Shelving.Order(Mine, s => s, last.ToDictionary(l => l.Item1, l => l.Item2)).Select(s => (s.Id, s.Owner)).ToArray();

    [Fact]
    public void LeAbilitàStannoPerGenerePoiBersaglioPoiForza()
    {
        var so = new[] { (1, 0), (1, 2), (5, 2), (4, 1), (3, 1), (2, 0), (410, 1) };
        Assert.Equal(so, Spells());
        Assert.Equal(so, Spells((Shelving.Skills, 11)));
        Assert.Equal(so.Reverse(), Spells((Shelving.Skills, 11 | 0x80)));
    }

    [Fact]
    public void OgniCriterioDelleAbilitàHaIlSuoPariMerito()
    {
        Assert.Equal(new[] { (1, 0), (2, 0), (4, 1), (3, 1), (410, 1), (1, 2), (5, 2) }, Spells((Shelving.Skills, 32)));
        Assert.Equal(new[] { (4, 1), (3, 1), (1, 0), (1, 2), (2, 0), (5, 2), (410, 1) }, Spells((Shelving.Skills, 13)));
        Assert.Equal(new[] { (3, 1), (2, 0), (4, 1), (1, 0), (1, 2), (5, 2), (410, 1) }, Spells((Shelving.Skills, 15)));
        Assert.Equal(new[] { (4, 1), (1, 0), (1, 2), (5, 2), (3, 1), (2, 0), (410, 1) }, Spells((Shelving.Skills, 17)));
        Assert.Equal(new[] { (5, 2), (2, 0), (410, 1), (1, 0), (1, 2), (3, 1), (4, 1) }, Spells((Shelving.Skills, 3)));
    }

    private static int[] Bag(int slot, int by) => Shelving.Order(new[] { (1, 5, 3, 2), (2, 9, 1, 7), (3, 2, 2, 7) }, t => (new Thing(t.Item1, "", 1) { Rank = t.Item2, Letter = t.Item3 }, t.Item4), slot, new Dictionary<int, int> { [slot] = by }).Select(t => t.Item1).ToArray();

    [Fact]
    public void GliOggettiPerGenereQuantitàENome()
    {
        Assert.Equal(new[] { 3, 1, 2 }, Bag(Shelving.Expendables, 12));
        Assert.Equal(new[] { 3, 2, 1 }, Bag(Shelving.Expendables, 16));
        Assert.Equal(new[] { 1, 2, 3 }, Bag(Shelving.Expendables, 16 | 0x80));
        Assert.Equal(new[] { 2, 3, 1 }, Bag(Shelving.Valuables, 3));
        Assert.Equal(new[] { 3, 1, 2 }, Bag(Shelving.Valuables, 33));
    }

    /// <summary>0x00241EB4.</summary>
    [Fact]
    public void LeAppPerNumeroFinchéNonSiSceglie()
    {
        (GauntletApp, AppState) App(int id, int kind, int order, int cost, int letter, AppState state) => (new GauntletApp(id, "", kind, order, cost, 0, new int[0], new int[0]) { Letter = letter }, state);
        var shop = new[] { App(12, 1, 35, 20, 74, AppState.Dear), App(46, 4, 50, 1, 64, AppState.Owned), App(24, 3, 77, 2, 10, AppState.Ready), App(118, 2, 14, 1, 55, AppState.Hidden), App(47, 4, 60, 20, 58, AppState.Dear) };
        int[] Rows(int? by = null) => Shelving.Order(shop, a => a, by is { } b ? new Dictionary<int, int> { [Shelving.Apps] = b } : new()).Select(a => a.Item1.Id).ToArray();
        Assert.Equal(new[] { 12, 24, 46, 47, 118 }, Rows());
        Assert.Equal(new[] { 118, 12, 46, 47, 24 }, Rows(33));
        Assert.Equal(new[] { 24, 47, 46, 12, 118 }, Rows(33 | 0x80));
        Assert.Equal(new[] { 46, 24, 12, 47, 118 }, Rows(21));
        Assert.Equal(new[] { 47, 12, 24, 46, 118 }, Rows(21 | 0x80)); // the hidden ones stay at the bottom
        Assert.Equal(new[] { 46, 118, 12, 47, 24 }, Rows(22));
        Assert.Equal(new[] { 24, 118, 47, 46, 12 }, Rows(3));
        Assert.Equal(4, Shelving.KeysOf(Shelving.Apps).Length);
    }

    private static Gear Piece(int id, GearKind kind, int power = 0, int hits = 1, int hp = 0, int luck = 0, params (int At, int Kind)[] shields)
    {
        var resists = new Resistance[Resistance.Count];
        foreach (var (at, what) in shields) resists[at] = new Resistance(what, 0);
        return new Gear(id, "", kind, new[] { 0, 0, 0, 0, luck }, hp, 0, 0, new Strike(0, 1, hits, 0, 100, power), resists, 0);
    }
    private static int[] Rack(int by, params Gear[] all) => Shelving.Order(all, g => (g, new Thing(g.Id, "", (int)g.Kind) { Rank = 1000 - g.Id, Letter = g.Id }), all[0].Kind, new Dictionary<int, int> { [Shelving.SlotOf(all[0].Kind)] = by }).Select(g => g.Id).ToArray();

    [Fact]
    public void LEquipaggiamentoHaICriteriDelSuoGenere()
    {
        var swords = new[] { Piece(61, GearKind.Sword, 50, 2), Piece(62, GearKind.Sword, 30), Piece(63, GearKind.Sword, 50, 3) };
        Assert.Equal(new[] { 62, 63, 61 }, Rack(6, swords));
        Assert.Equal(new[] { 63, 61, 62 }, Rack(18, swords));
        var hats = new[] { Piece(71, GearKind.Head, hp: 5), Piece(72, GearKind.Head, hp: 9), Piece(73, GearKind.Head, hp: 9, luck: 1) };
        Assert.Equal(new[] { 73, 72, 71 }, Rack(4, hats));
        Assert.Equal(new[] { 73, 71, 72 }, Rack(40, hats));
        // The bust: the slot where it resists best, and between two equal ones whoever resists more. Whoever resists nothing is at the bottom, even if weak.
        var mail = new[] { Piece(81, GearKind.Body, shields: (3, 2)), Piece(82, GearKind.Body, shields: new[] { (2, 5), (4, 1) }), Piece(83, GearKind.Body, shields: (2, 5)), Piece(84, GearKind.Body, shields: (2, 4)) };
        Assert.Equal(new[] { 84, 83, 82, 81 }, Rack(50, mail));
        Assert.Equal(7, Shelving.KeysOf(Shelving.SlotOf(GearKind.Legs)).Length);
        Assert.Equal(new[] { SortKey.Hp, SortKey.Resists, SortKey.Name }, Shelving.KeysOf(Shelving.SlotOf(GearKind.Body)));
    }
}
