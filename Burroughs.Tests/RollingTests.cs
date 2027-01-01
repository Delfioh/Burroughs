using System;
using System.Linq;
using Burroughs.Events;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Il cursore negli elenchi, contro quello che si vede in Pocky.</summary>
public class RollingTests : IDisposable
{
    public void Dispose() => Rolling.Held = false;

    [Fact]
    public void The_list_moves_one_row_before_the_edge()
    {
        // Dodici abilità, undici in vista: al decimo giù scorre, e la riga scelta resta la penultima.
        var at = (Row: 0, Top: 0);
        var seen = Enumerable.Range(0, 12).Select(_ => at = Rolling.Step(at.Row, at.Top, 1, 12, 11)).ToArray();
        Assert.Equal((9, 0), seen[8]);
        Assert.Equal((10, 1), seen[9]);
        Assert.Equal((11, 1), seen[10]);
        Assert.Equal((0, 0), seen[11]);
        Assert.Equal((11, 1), Rolling.Step(0, 0, -1, 12, 11));
        Assert.Equal((1, 0), Rolling.Step(2, 1, -1, 12, 11));
    }

    [Fact]
    public void A_held_key_stops_at_the_ends()
    {
        Rolling.Held = true;
        Assert.Equal((11, 1), Rolling.Step(11, 1, 1, 12, 11));
        Assert.Equal((0, 0), Rolling.Step(0, 0, -1, 12, 11));
        Assert.Equal(3, Rolling.Turn(3, 1, 4));
        Assert.Equal(new[] { 8, 10, 12 }, Enumerable.Range(0, 13).Where(Rolling.Repeats));
    }

    [Fact]
    public void Empty_seats_are_skipped_and_never_trap_a_held_key()
    {
        // Flynn e un solo demone accanto, due posti vuoti in fondo: tenendo premuto destra il menu restava a cercare per sempre.
        bool Taken(int seat) => seat < 2;
        Assert.Equal(new[] { 1, 0 }, new[] { Rolling.Next(0, 1, 4, Taken), Rolling.Next(1, 1, 4, Taken) });
        Rolling.Held = true;
        Assert.Equal(new[] { 1, 0, 0 }, new[] { Rolling.Next(1, 1, 4, Taken), Rolling.Next(1, -1, 4, Taken), Rolling.Next(0, -1, 4, Taken) });
        Assert.Equal(3, Rolling.Next(3, 1, 4, _ => false));
        Assert.Equal(0, Rolling.Next(0, 1, 0, _ => false));
    }

    [Fact]
    public void The_play_log_wastes_a_press_at_each_end()
    {
        // Sette righe, cinque in vista: giù quattro volte e su cinque, come in Pocky (0 = nessun suono).
        int row = 0, top = 0;
        var seen = new[] { 1, 1, 1, 1, -1, -1, -1, -1, -1 }.Select(by => (Rolling.Roll(ref row, ref top, by, 7, 5), top)).ToArray();
        Assert.Equal(new[] { (true, 1), (true, 2), (false, 2), (true, 0), (true, 2), (true, 1), (true, 0), (false, 0), (true, 2) }, seen);
    }

    [Fact]
    public void A_short_list_never_moves()
    {
        int row = 0, top = 0;
        Assert.False(Rolling.Roll(ref row, ref top, 1, 3, 5));
        Assert.Equal((2, 0), Rolling.Step(1, 0, 1, 3, 11));
    }

    /// <summary>I ventidue incarichi di Pocky, dieci in vista: destra porta la prima riga a 10, poi a 12, poi il cursore in fondo.</summary>
    [Fact]
    public void Across_turns_a_page_and_then_goes_to_the_end()
    {
        var at = (Row: 0, Top: 0);
        Assert.Equal((10, 10), at = Rolling.Leaf(at.Row, at.Top, 1, 22, 10));
        Assert.Equal((12, 12), at = Rolling.Leaf(at.Row, at.Top, 1, 22, 10));
        Assert.Equal((21, 12), at = Rolling.Leaf(at.Row, at.Top, 1, 22, 10));
        Assert.Equal((11, 2), at = Rolling.Leaf(at.Row, at.Top, -1, 22, 10));
    }
}
