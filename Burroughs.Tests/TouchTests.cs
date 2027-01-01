using System;
using System.Linq;
using Touch;
using Xunit;

namespace Burroughs.Tests;

/// <summary>The on-screen controller, without a screen: fingers, zones, releases.</summary>
public class TouchTests
{
    private static readonly PadPiece[] Pieces =
    {
        new(PadPart.Stick, false, 0.2f, 0.2f, 0.1f), new(PadPart.Cross, false, 0.2f, 0.6f, 0.1f),
        new(PadPart.A, true, 0.2f, 0.2f, 0.05f), new(PadPart.B, true, 0.1f, 0.3f, 0.05f), new(PadPart.R, true, 0.1f, 0.9f, 0.05f),
    };

    private static TouchBoard Board(float width = 2000, PadInsets insets = default, float scale = 1)
    {
        var board = new TouchBoard();
        board.Use(Pieces);
        board.Arrange(width, 1000, insets, scale);
        return board;
    }

    private static PadPlace At(TouchBoard board, PadPart part) => board.Places.Single(p => p.Part == part);
    private static bool Press(TouchBoard board, int finger, PadPart part, float x = 0, float y = 0) =>
        At(board, part) is var p && board.Down(finger, p.X + x * p.Radius, p.Y + y * p.Radius);

    /// <summary>The right stick has its center where the finger lands, and does not move the left one.</summary>
    [Fact]
    public void The_look_stick_starts_from_where_the_finger_lands()
    {
        var board = new TouchBoard();
        board.Use(new PadPiece[] { new(PadPart.Stick, false, 0.24f, 0.24f, 0.15f), new(PadPart.Look, true, 0.24f, 0.24f, 0.15f) });
        board.Arrange(2000, 1000);
        var place = board.Places.Single(p => p.Part == PadPart.Look);
        Assert.True(board.Down(3, place.X + 90, place.Y));
        Assert.Equal((0f, 0f), board.Look);
        board.Move(3, place.X + 90 - 150, place.Y);
        Assert.Equal(-1, board.Look.X, 3);
        Assert.Equal((0f, 0f), board.Stick);
        Assert.True(board.Changes().Leans);
        board.Up(3);
        Assert.Equal((0f, 0f), board.Look);
    }

    [Fact]
    public void Two_buttons_together_do_only_what_they_do_together()
    {
        var pair = new PadPair();
        PadPair.Acts[] Play(params (bool Second, bool Down)[] keys) => keys.Select(k => pair.Feed(k.Second, k.Down)).ToArray();
        var (no, one, two, both) = (PadPair.Acts.None, PadPair.Acts.First, PadPair.Acts.Second, PadPair.Acts.Both);

        Assert.Equal(new[] { no, one }, Play((false, true), (false, false)));                                   // by itself, on release
        Assert.Equal(new[] { no, two }, Play((true, true), (true, false)));
        Assert.Equal(new[] { no, both, no, no }, Play((false, true), (true, true), (false, false), (true, false))); // together, and nothing else
        Assert.Equal(new[] { no, both, no, no, no, no }, Play((true, true), (false, true), (true, false), (true, true), (true, false), (false, false)));
        Assert.Equal(new[] { no, one }, Play((false, true), (false, false)));                                   // and then it starts over
    }

    [Fact]
    public void A_piece_keeps_its_distance_from_its_side_however_long_the_screen_is()
    {
        Assert.Equal((1800f, 800f, 50f), (At(Board(), PadPart.A).X, At(Board(), PadPart.A).Y, At(Board(), PadPart.A).Radius));
        Assert.Equal(2200, At(Board(2400), PadPart.A).X);
        Assert.Equal(At(Board(), PadPart.Stick), At(Board(2400), PadPart.Stick));
    }

    [Fact]
    public void Nothing_lies_under_the_notch_or_off_the_screen()
    {
        foreach (float scale in new[] { 0.6f, 1, 2.5f })
            foreach (var p in Board(2000, new(120, 10, 40, 30), scale).Places)
                Assert.True(p.X - p.Radius >= 119.9f && p.X + p.Radius <= 1960.1f && p.Y - p.Radius >= 9.9f && p.Y + p.Radius <= 970.1f, $"{p} a {scale}");
    }

    [Fact]
    public void A_touch_near_a_button_presses_it_and_one_on_nothing_is_not_ours()
    {
        var board = Board();
        Assert.True(Press(board, 0, PadPart.A, 1.2f));
        Assert.Equal(new[] { PadKey.A }, board.Held);
        Assert.False(board.Down(1, 1000, 500));
        Assert.False(board.Move(1, 1000, 510));
        Assert.False(board.Up(1));
        Assert.Equal(new[] { PadKey.A }, board.Held);
    }

    [Fact]
    public void Walking_and_turning_the_camera_go_together()
    {
        var board = Board();
        Press(board, 0, PadPart.Stick, 0, -1);
        Press(board, 5, PadPart.R);
        Assert.Equal((0f, -1f), board.Stick);
        Assert.Equal(new[] { PadKey.R }, board.Held);
        board.Up(0);
        Assert.Equal((0f, 0f), board.Stick);
        Assert.Equal(new[] { PadKey.R }, board.Held);
    }

    [Fact]
    public void The_stick_has_a_dead_centre_grows_evenly_and_never_passes_one()
    {
        var board = Board();
        var p = At(board, PadPart.Stick);
        Press(board, 0, PadPart.Stick, 0.1f);
        Assert.Equal((0f, 0f), board.Stick);
        board.Move(0, p.X + p.Radius * 0.59f, p.Y);
        Assert.Equal(0.5f, board.Stick.X, 0.01f);
        board.Move(0, p.X + 900, p.Y + 900); // the thumb slides far away: it stays its own
        Assert.Equal(1, MathF.Sqrt(board.Stick.X * board.Stick.X + board.Stick.Y * board.Stick.Y), 0.001f);
    }

    [Fact]
    public void On_the_cross_a_finger_slides_from_one_way_to_the_other()
    {
        var board = Board();
        var p = At(board, PadPart.Cross);
        Press(board, 0, PadPart.Cross, 0, -0.7f);
        Assert.Equal(new[] { PadKey.Up }, board.Held);
        board.Changes();
        board.Move(0, p.X + p.Radius * 0.7f, p.Y);
        Assert.Equal(new[] { (PadKey.Up, false), (PadKey.Right, true) }, board.Changes().Keys);
        board.Move(0, p.X, p.Y);
        Assert.Empty(board.Held);
    }

    [Fact]
    public void Two_fingers_on_a_button_let_it_go_only_when_both_leave()
    {
        var board = Board();
        Press(board, 0, PadPart.A);
        Press(board, 1, PadPart.A);
        Assert.Equal(new[] { (PadKey.A, true) }, board.Changes().Keys);
        board.Up(0);
        Assert.Empty(board.Changes().Keys);
        board.Up(1);
        Assert.Equal(new[] { (PadKey.A, false) }, board.Changes().Keys);
    }

    [Fact]
    public void When_the_pieces_change_or_all_goes_away_nothing_stays_pressed()
    {
        var board = Board();
        Press(board, 0, PadPart.Stick, 1);
        Press(board, 1, PadPart.A);
        board.Changes();
        board.Use(Pieces.Where(p => p.Part != PadPart.Stick).ToArray());
        var (keys, leans) = board.Changes();
        Assert.Empty(keys);            // A is still there, and so is the finger
        Assert.True(leans);
        Assert.Equal((0f, 0f), board.Stick);
        board.Clear();
        Assert.Equal(new[] { (PadKey.A, false) }, board.Changes().Keys);
    }
}
