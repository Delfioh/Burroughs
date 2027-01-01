using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using Burroughs.Battle;
using Burroughs.Field;
using Burroughs.Formats;
using Burroughs.Models;
using Xunit;

namespace Burroughs.Tests;

/// <summary>The world map: the step, the framing, the token, the enemies, the panels. The tables are made up.</summary>
public class WorldTests
{
    /// <summary>0x002FB94C: 35 per step where the stick says, still as soon as it is released, and the figure is always on the body.</summary>
    [Fact]
    public void On_the_world_map_one_walks_where_the_stick_says()
    {
        var ground = FieldTests.Room();
        var walker = new Walker(Vector3.Zero, 0, true);
        walker.Step(ground, new(0, 1), 180);
        Assert.Equal(-35, walker.Body.Z, 0.1f); // with the camera at 180, forward is toward −Z
        Assert.Equal(walker.Body, walker.Shown);
        Assert.Equal(walker.Heading, walker.Facing);
        var there = walker.Body;
        walker.Step(ground, new(0.4f, 0.4f), 180);
        Assert.Equal((there, false), (walker.Body, walker.Moving));
        // No thirty-two directions: one goes at exactly twenty degrees.
        walker.Step(ground, new(MathF.Sin(20 * Turn.Radians), MathF.Cos(20 * Turn.Radians)), 0);
        var way = walker.Body - there;
        Assert.Equal(-20, MathF.Atan2(way.X, way.Z) / Turn.Radians, 0.1f);
        for (int i = 0; i < 200; i++) walker.Step(ground, new(0, 1), 0);
        Assert.InRange(walker.Body.Z, 1900, 1950); // the wall is here too
    }

    /// <summary>0x001D480C, 0x0026617C: very high up and with an opening of its own, and the walls of the area do not bring it closer.</summary>
    [Fact]
    public void The_world_camera_looks_down_from_far()
    {
        var ground = FieldTests.Room(1000);
        var walker = new Walker(new(0, 0, 900), 0, true);
        var eye = new FieldCamera(ground, walker, 180);
        Assert.Equal((new Vector3(0, 150, 900), 40f), (eye.Look, eye.Opening));
        Assert.Equal(2800, eye.Eye.Y, 0.1f);
        Assert.Equal(2900, eye.Eye.Z, 0.1f);
        // Three degrees per step, and in the first four it does not listen.
        for (int i = 0; i < 3; i++) eye.Rotate(ground, walker, 1);
        Assert.Equal(180, eye.Angle);
        eye.Rotate(ground, walker, 1);
        Assert.Equal(177, eye.Angle);
        for (int i = 0; i < 60; i++) eye.Rotate(ground, walker, 1);
        Assert.Equal(357, eye.Angle);
        // B brings it back north, fifteen per step, whatever direction one walks.
        eye.Rotate(ground, walker, 0, back: true);
        Assert.Equal(342, eye.Angle);
        for (int i = 0; i < 9; i++) eye.Rotate(ground, walker, 1);
        Assert.Equal(207, eye.Angle);
        for (int i = 0; i < 3; i++) eye.Rotate(ground, walker, 0);
        Assert.Equal(180, eye.Angle);
        // L and R held together do the same, but not until they are released.
        for (int i = 0; i < 12; i++) eye.Rotate(ground, walker, -1);
        float turned = eye.Angle;
        Assert.True(turned > 200);
        for (int i = 0; i < 2; i++) eye.Rotate(ground, walker, -1, grip: true);
        Assert.True(eye.Angle < turned + 3);
        // An underground stays as it was.
        Assert.Equal(FieldView.Dungeon, new FieldCamera(ground, new Walker(Vector3.Zero, 0), 0).View);
    }

    [Fact]
    public void Only_the_tall_walls_bring_the_eye_closer()
    {
        var ground = FieldTests.Room(3000);
        var at = new Vector3(0, 0, 0);
        float free = (new FieldCamera(ground, new Walker(at, 0, true), 180).Eye - new Vector3(0, 150, 0)).Length();
        // The building is looked for on the plane at the height of the eye, 2800: a lower one does not count, a higher one brings it closer without lowering it.
        Map4File Wall(float high) => Map4File.Of(new Vector3[] { new(-500, 0, 1000), new(500, 0, 1000), new(500, high, 1000), new(-500, high, 1000) }, new Vector3[] { new(0, 0, -1) },
            Array.Empty<Map4Face>(), new[] { new Map4Face(0, 1, 2, 3, 0, 0) });
        ground.Screen(Wall(2700));
        Assert.Equal(free, (new FieldCamera(ground, new Walker(at, 0, true), 180).Eye - new Vector3(0, 150, 0)).Length(), 1);
        ground.Screen(Wall(3000));
        var eye = new FieldCamera(ground, new Walker(at, 0, true), 180).Eye;
        Assert.Equal(2800, eye.Y, 0.1f);
        Assert.InRange(eye.Z, 900, 1010);
    }

    [Fact]
    public void The_token_shrinks_flies_and_grows_back()
    {
        var token = new Token();
        token.Be(Token.Mood.Shrinking);
        int steps = 0;
        while (token.Now == Token.Mood.Shrinking) { token.Step(); steps++; }
        Assert.Equal(31, steps); // the first one sets it up, then one thirtieth at a time
        Assert.Equal(Token.Mood.Gone, token.Now);
        token.Fly(Vector3.Zero, new(0, 0, 100));
        for (steps = 0; token.Flying; steps++) token.Step();
        Assert.Equal((3, new Vector3(0, 0, 100), Token.Mood.Landed), (steps, token.At, token.Now)); // three of thirty, and the last one lands on the point
        token.Be(Token.Mood.Growing);
        for (steps = 0; token.Now == Token.Mood.Growing; steps++) token.Step();
        Assert.Equal((true, 1f), (steps is 16 or 17, token.Size));
    }

    private static Vector3[] Ring(float away) => Enumerable.Range(0, 8).Select(i => Turn.Forward(i * 45) * away).ToArray();

    [Fact]
    public void Four_to_begin_with_then_more_and_never_on_top_of_you()
    {
        var all = new Wanderers(Ring(500).Concat(Ring(1500)).Concat(Ring(5000)).ToArray(), _ => (7, 0), new GameRandom(3), Vector3.Zero);
        Assert.Equal(4, all.All.Count);
        Assert.All(all.All, w => Assert.Equal((1500, 7, 0f), ((int)MathF.Round(w.At.Length()), w.Encounter, w.Depth)));
        Assert.Equal(4, all.All.Select(w => w.At).Distinct().Count());
        // The game writes a limit of four and then does not count (0x00232C64): in the original the fifth is born.
        int most = 0;
        for (int i = 0; i < 3000; i++)
        {
            all.Advance(new(0, 3000, 0), false); // far away: they are born and die by themselves, and none arrives
            most = Math.Max(most, all.All.Count);
        }
        Assert.InRange(most, 5, Wanderers.Most);
    }

    [Fact]
    public void The_nearest_one_in_reach_is_the_one_you_fight()
    {
        // 0x0039658C: whoever beats those scanned before it goes away too; whoever is farther than the best stays.
        var all = new Wanderers(Array.Empty<Vector3>(), _ => (1, 0), new GameRandom(1), Vector3.Zero);
        foreach (float x in new[] { 140f, 60, 100, 151 }) all.Pose(new(x, 0, 0));
        Assert.Equal(60, all.Touch(Vector3.Zero)!.At.X);
        Assert.Equal(new[] { 100f, 151 }, all.All.Select(w => w.At.X));
    }

    [Fact]
    public void A_guard_met_at_your_feet_hides_until_you_leave()
    {
        // Measured in the original (quest 142): hidden at 118, pops up at 315, rises in ten steps and dashes at 148.
        var all = new Wanderers(Array.Empty<Vector3>(), _ => (1, 0), new GameRandom(1), Vector3.Zero);
        all.Post(new Sentry(101, 1, new(118, 0, 0), 0, 0, 142, 142, 0, 0, false), Vector3.Zero);
        var guard = Assert.Single(all.All);
        Assert.Null(all.Touch(Vector3.Zero));
        all.Advance(new(-180, 0, 0), true);
        Assert.True(guard.Hidden);
        all.Advance(new(-197, 0, 0), true);
        int climbs = 0;
        while (guard.Depth < 0 || climbs == 0) { all.Advance(new(-197, 0, 0), false); climbs++; }
        Assert.Equal((9, 0f, false), (climbs, guard.Depth, guard.Hidden)); // and the first one above: ten
        Assert.Null(all.Touch(new(-30, 0, 0))); // still rising: it cannot be touched
        all.Advance(new(-197, 0, 0), false);
        Assert.Null(all.Touch(new(-33, 0, 0)));
        Assert.Same(guard, all.Touch(new(-30, 0, 0)));
    }

    [Fact]
    public void They_live_their_time_and_sink()
    {
        var all = new Wanderers(Ring(1500), _ => (1, 0), new GameRandom(5), Vector3.Zero);
        var one = all.All[0];
        int lived = 0;
        while (all.All.Contains(one) && lived < 1000) { all.Advance(new(0, 3000, 0), false); lived++; }
        Assert.InRange(lived, 150, 450);
        Assert.InRange(one.Depth, -500, -400);
    }

    /// <summary>0x003955FC: only with the eye almost straight down.</summary>
    [Fact]
    public void They_lean_toward_an_eye_right_above()
    {
        var look = new Vector3(0, 150, 0);
        Assert.Equal(0, Wanderers.Lean(new(0, 2800, 2000), look));
        Assert.InRange(Wanderers.Lean(new(0, 2800, 1000), look), 0.3f, 0.4f);
        Assert.Equal(1, Wanderers.Lean(new(0, 2800, 0.1f), look));
    }

    /// <summary>0x002FB94C: the sight grows by one when walking and by 0.2 when standing still, not by both; on poison it does not grow. At 625 it sees whoever has walked, not whoever stayed still.</summary>
    [Fact]
    public void Walking_makes_them_see_farther()
    {
        int Hunted(bool walks, bool stuck)
        {
            int hunts = 0;
            for (uint seed = 0; seed < 40; seed++)
            {
                var all = new Wanderers(new Vector3[] { new(0, 0, 950) }, _ => (1, 0), new GameRandom(seed), Vector3.Zero);
                all.Stirs += (_, chases) => hunts += chases ? 1 : 0;
                var hero = new Vector3(0, 0, 950 - 625);
                for (int i = 0; i < 110; i++) all.Advance(hero, walks, stuck);
            }
            return hunts;
        }
        Assert.InRange(Hunted(true, false), 10, 40);
        Assert.Equal(0, Hunted(false, false)); // 600 + 22
        Assert.Equal(0, Hunted(true, true));
    }

    /// <summary>0x003958A8: for the first two seconds they are blind, then whoever sees you runs at you, and at 150 the fight starts.</summary>
    [Fact]
    public void They_chase_and_touch()
    {
        var all = new Wanderers(Ring(950), _ => (42, 0), new GameRandom(9), Vector3.Zero);
        var stirred = new List<bool>();
        all.Stirs += (_, chases) => stirred.Add(chases);
        for (int i = 0; i < 59; i++) all.Advance(Vector3.Zero, true);
        Assert.DoesNotContain(true, stirred);
        Wanderer? met = null;
        for (int i = 0; i < 20000 && met == null; i++) { all.Advance(Vector3.Zero, true); met = all.Touch(Vector3.Zero); }
        Assert.Equal(42, met?.Encounter);
        Assert.Contains(true, stirred);
        Assert.DoesNotContain(met, all.All);
    }

    [Fact]
    public void A_foe_of_the_story_waits_for_you_to_step_away()
    {
        var all = new Wanderers(Array.Empty<Vector3>(), _ => (1, 0), new GameRandom(1), Vector3.Zero);
        all.Post(new Sentry(101, 1, new(100, 0, 0), 0, 0, 77, 0, 0, 0, false), Vector3.Zero);
        Assert.Null(all.Touch(new(100, 0, 0)));
        all.Advance(new(500, 0, 0), true);
        for (int i = 0; i < 12; i++) all.Advance(new(500, 0, 0), true);
        Assert.Equal((77, true), (all.Touch(new(100, 0, 0)) is { } foe ? (foe.Encounter, foe.Staged) : default));
    }

    [Fact]
    public void Each_region_lights_its_own_squares()
    {
        // Three panels that exist (0 or 1) and one that is not in the model (9), in the grid of the first area.
        var code = new byte[0x447088 - 0x100000 + 9 * 80];
        code.AsSpan(0x447088 - 0x100000, 80).Fill(9);
        int grid = 0x447088 - 0x100000;
        (code[grid + 1 * 8 + 0], code[grid + 0 * 8 + 1], code[grid + 5 * 8 + 1]) = (1, 0, 1); // column 0 row 1, column 1 rows 0 and 5
        Assert.Equal(new[] { true, false, true }, WorldRegion.Lit(code, 101, 1, 3));
        Assert.Equal(new[] { true, true }, WorldRegion.Lit(code, 102, 1, 2));
        code[0x447078 - 0x100000 + 4] = 5;
        Assert.Equal(new[] { 0, 1, 2, 4 }, WorldRegion.Moving(code, 101));
        Assert.Equal((3, 7), WorldRegion.Cell("L001_3_07"));
        Assert.Null(WorldRegion.Cell("kumo"));
        Assert.Equal((true, false, false), (WorldRegion.Has(103), WorldRegion.Has(10), WorldRegion.Has(203)));
    }

    [Fact]
    public void Two_models_become_one_and_share_what_is_equal()
    {
        byte[] arm = GlbWriter.Write(Fake.Arm(false, false)).Data;
        byte[] both = GlbJoin.Join("due", new[] { arm, arm });
        JsonNode Read(byte[] glb) => JsonNode.Parse(glb.AsSpan(20, BitConverter.ToInt32(glb, 12)))!;
        var (one, two) = (Read(arm), Read(both));
        int Of(JsonNode json, string list) => (json[list] as JsonArray)?.Count ?? 0;
        Assert.Equal(Of(one, "meshes") * 2, Of(two, "meshes"));
        Assert.Equal(Of(one, "nodes") * 2 + 1, Of(two, "nodes"));
        Assert.Equal(Of(one, "materials"), Of(two, "materials"));
        Assert.Equal(both.Length, BitConverter.ToInt32(both, 8));
        // Every reference falls within its list, and every piece of the file is inside the file.
        int bin = (int)two["buffers"]![0]!["byteLength"]!;
        Assert.All(two["bufferViews"]!.AsArray(), v => Assert.InRange((int)v!["byteOffset"]! + (int)v["byteLength"]!, 0, bin));
        Assert.All(two["accessors"]!.AsArray(), a => Assert.InRange((int)a!["bufferView"]!, 0, Of(two, "bufferViews") - 1));
        foreach (var mesh in two["meshes"]!.AsArray())
            foreach (var p in mesh!["primitives"]!.AsArray())
                Assert.All(p!["attributes"]!.AsObject().Select(x => (int)x.Value!).Append((int)p["indices"]!), i => Assert.InRange(i, 0, Of(two, "accessors") - 1));
        var children = two["nodes"]!.AsArray().SelectMany(n => (n!["children"] as JsonArray)?.Select(c => (int)c!) ?? Array.Empty<int>()).ToArray();
        Assert.Equal(children.Length, children.Distinct().Count());
        Assert.Equal(Of(two, "nodes") - 1, children.Length); // all children of someone, except the root
    }

    /// <summary>0x001C2240: in Ueno nine quadrilaterals lie flat among the walls. If kept, they held Flynn in mid-air all over the square and outside it too.</summary>
    [Fact]
    public void MuriSdraiati()
    {
        Vector3[] foot = { new(0, 14, 0), new(0, 14, 50), new(50, 14, 50), new(50, 14, 0) };
        var ground = new Ground(Map4File.Of(foot, new Vector3[] { new(0, 1, 0), new(0, 0.8f, 0.6f) }, Array.Empty<Map4Face>(), new[] { new Map4Face(0, 1, 2, 3, 0, 0), new Map4Face(0, 1, 2, 3, 1, 0) }));
        Assert.Single(ground.Walls);
        Vector3 far = new(-8000, 0, 9000);
        Assert.False(ground.Push(ref far, Vector3.Zero));
    }
}
