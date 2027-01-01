using System;
using System.Linq;
using System.Numerics;
using Burroughs.Field;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class IslesTests
{
    private static Isle At(float z, params int[] cells) => new(22, 1, false, new Vector3(0, 0, z), 0, cells);
    private static Isles Of(params Isle[] all) => new(all, 22, 1);
    private static void Run(Isles isles, int steps, int cell, Vector3 body = default) { for (int i = 0; i < steps; i++) isles.Step(cell, body); }

    [Fact]
    public void Entering_somewhere_finds_its_blocks_already_there()
    {
        var isles = Of(At(-500, 1), At(-1000, 2));
        isles.Step(0, default); // the area is set up before the arrival point is known
        Assert.All(isles.All, b => Assert.Equal(IsleState.Away, b.State));
        isles.Enter(2, default);
        Assert.Equal(new[] { IsleState.Away, IsleState.Standing }, isles.All.Select(b => b.State));
        isles.Enter(1, default);
        Assert.Equal((IsleState.Standing, 0, IsleState.Away, -1), (isles.All[0].State, isles.All[0].Model, isles.All[1].State, isles.All[1].Model));
    }

    /// <summary>0x001E2C94: the one next to you appears after one step per hundred of distance, in fifteen steps and one; once left, it disappears in as many.</summary>
    [Fact]
    public void Blocks_rise_ahead_and_sink_behind()
    {
        var isles = Of(At(-500, 1, 2), At(-1000, 2, 3));
        isles.Step(1, default);
        Assert.Equal(new[] { IsleState.Standing, IsleState.Away }, isles.All.Select(b => b.State)); // on entering, the one next to you is already there
        Assert.Equal(new[] { 0, -1 }, isles.All.Select(b => b.Model));
        Assert.Empty(isles.Step(2, default));
        Assert.Equal(IsleState.Coming, isles.All[1].State);
        Run(isles, 9, 2);
        Assert.Equal((IsleState.Coming, -1), (isles.All[1].State, isles.All[1].Model));
        Assert.Same(isles.All[1], Assert.Single(isles.Step(2, default)));
        Assert.Equal((IsleState.Rising, 0, 1), (isles.All[1].State, isles.All[1].Clip, isles.All[1].Model));
        Run(isles, 16, 2);
        Assert.Equal((IsleState.Standing, 1), (isles.All[1].State, isles.All[1].Clip));
        Run(isles, 1, 3);
        Assert.Equal((IsleState.Sinking, 2, 0), (isles.All[0].State, isles.All[0].Clip, isles.All[0].Model));
        Run(isles, 16, 3);
        Assert.Equal((IsleState.Away, -1), (isles.All[0].State, isles.All[0].Model));
        Run(isles, 1, 0);
        Assert.Equal(IsleState.Sinking, isles.All[1].State); // outside the panels they all go away
    }

    [Fact]
    public void A_close_block_is_there_at_once()
    {
        var isles = Of(At(-299, 2));
        isles.Step(1, default);
        isles.Step(2, default);
        Assert.Equal(IsleState.Standing, isles.All[0].State);
    }

    [Fact]
    public void Models_are_few_and_the_tenth_waits()
    {
        var isles = Of(Enumerable.Range(0, 10).Select(i => At(-i, i == 0 ? new[] { 1 } : new[] { 1, 2 })).ToArray());
        isles.Step(1, default);
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, -1 }, isles.All.Select(b => b.Model));
        Run(isles, 17, 2);
        Assert.Equal((-1, 0), (isles.All[0].Model, isles.All[9].Model));
    }

    [Fact]
    public void Rows_name_the_cells_they_are_seen_from()
    {
        var r = new byte[20];
        void S(int at, int v) => BitConverter.GetBytes((short)v).CopyTo(r, at);
        (r[0], r[1]) = (22, 3); S(2, 2); S(4, -250); S(6, 250); S(8, -750); S(0xA, 90); (r[0xC], r[0xD], r[0xF]) = (7, 9, 8);
        var isle = Assert.Single(Isle.ReadAll(TbcrFile.Parse(Fake.Tbcr((20, new byte[20]), (20, r)))));
        Assert.Equal((22, 3, true, new Vector3(-250, 250, -750), 90f), (isle.Map, isle.Part, isle.Stairs, isle.At, isle.Facing));
        Assert.Equal(new[] { 7, 9, 8 }, isle.Cells);
    }
}
