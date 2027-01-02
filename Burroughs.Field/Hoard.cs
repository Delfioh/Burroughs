using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>What has already been taken, and which crystals glint: it stays even after leaving the dungeon, and goes into the save.</summary>
public sealed class HoardMemory
{
    public HashSet<int> Opened { get; } = new();
    public HashSet<int> Lit { get; } = new();
    /// <summary>How many steps are left, map by map, before the crystals can be drawn again.</summary>
    public Dictionary<int, int> Clocks { get; } = new();
    /// <summary>So many steps go by, for all the maps you have been to: not only while walking, also in town, in battle and in menus (0x001053E4).</summary>
    public void Pass(int steps)
    {
        foreach (int map in Clocks.Keys.ToArray()) Clocks[map] = Math.Max(0, Clocks[map] - steps);
    }

    /// <summary>The snares already sprung. The game saves them with the playthrough (0x002D29AC).</summary>
    public HashSet<int> Sprung { get; } = new();
    /// <summary>The relic spots already emptied, by SearchPointTable row: they come back with the crystals of their map (0x002F36BC).</summary>
    public HashSet<int> Combed { get; } = new();
    /// <summary>The spots searched at least once, by ms_search_Table row: their name is known (0x00316F2C).</summary>
    public HashSet<int> Named { get; } = new();
    private const int First = 10;

    /// <summary>As numbers: time left in Naraku, how many opened, the opened ones, the crystals; then the other maps, with the number sign-flipped and the time left.</summary>
    public int[] Record() => new[] { Clocks.GetValueOrDefault(First), Opened.Count }.Concat(Opened).Concat(Lit).Concat(Clocks.Where(c => c.Key != First).SelectMany(c => new[] { -c.Key, c.Value })).ToArray();

    public void Restore(int[]? from)
    {
        Opened.Clear();
        Lit.Clear();
        Clocks.Clear();
        if (from == null) return;
        Clocks[First] = from[0];
        Opened.UnionWith(from.Skip(2).Take(from[1]));
        for (int i = 2 + from[1]; i < from.Length; i++)
            if (from[i] < 0 && i + 1 < from.Length) Clocks[-from[i]] = from[++i]; else Lit.Add(from[i]);
    }
}

/// <summary>
/// What you pick up around, and what you have already picked up: it holds for the whole map, not for one area. Chests open once;
/// crystals grow back, but in each area only one glints, drawn at random on entering the map, if enough time has passed since the last time
/// (0x002F364C).
/// </summary>
public sealed class Hoard
{
    /// <summary>Twenty minutes in Naraku (MapSystemTable 2, column 0x26, one row per map), counted in steps: see <see cref="HoardMemory.Pass"/>.</summary>
    public const int Regrows = 20 * Minute;
    private const int Minute = 1800, Worlds = 100;
    private const float Reach = 100, High = 100, Before = 100;

    private readonly Treasure[] _all;
    private readonly TreasureLot[] _lots;
    private readonly Func<int, int> _upTo;
    private readonly HashSet<int> _opened, _lit;
    private readonly ISet<int> _flags;
    private readonly HoardMemory _memory;

    /// <summary>What is in the bag, and how many.</summary>
    public Dictionary<int, int> Bag { get; init; } = new();
    /// <summary>How it goes into the bag: the game also looks at the quests waiting for it (0x00295CBC). Without it, it is just added.</summary>
    public Action<int, int>? Gives { get; init; }
    /// <summary>How many of the same one can be carried (0x0028FDE4).</summary>
    public const int Most = 99;
    /// <summary>The last thing found was one too many: there were already ninety-nine, and it stayed there (0x0021E888).</summary>
    public bool Spilled { get; private set; }

    private void Give(int item, int many)
    {
        if (Gives != null) Gives(item, many);
        else Bag[item] = Math.Min(Most, Bag.GetValueOrDefault(item) + many);
    }

    /// <summary>Changes every time something appears or disappears.</summary>
    public int Version { get; private set; }

    /// <param name="upTo">A random number from 0 to the given one, included.</param>
    /// <param name="flags">The story flags, which hold for chests too.</param>
    public Hoard(IEnumerable<Treasure> all, TreasureLot[] lots, Func<int, int> upTo, ISet<int>? flags = null, HoardMemory? memory = null)
    {
        (_all, _lots, _upTo, _flags) = (all.ToArray(), lots, upTo, flags ?? new HashSet<int>());
        _memory = memory ?? new();
        (_opened, _lit) = (_memory.Opened, _memory.Lit);
    }

    /// <summary>What the story has put in an area and is still waiting to be taken.</summary>
    public IEnumerable<Treasure> Told(int part) => In(part).Where(t => t.Script != "" && !(t.Once && Opened(t)));

    /// <summary>The map you are in.</summary>
    public int Map { get; private set; } = -1;

    /// <summary>The snares of a map, to rearm when the crystals grow back.</summary>
    public Func<int, IEnumerable<int>> SnaresOf { get; init; } = _ => Array.Empty<int>();

    /// <summary>The relic spots, what they give, and the sacks to choose from. Empty with data converted by an older version.</summary>
    public RummageSpot[] Spots { get; init; } = Array.Empty<RummageSpot>();
    public RummageYield[] Yields { get; init; } = Array.Empty<RummageYield>();
    public Sack[] Sacks { get; init; } = Array.Empty<Sack>();

    /// <summary>The spot behind that point, if there is still something.</summary>
    public RummageSpot? Untouched(Doorway door) => Site(door) is { } spot && !_memory.Combed.Contains(spot.Yield) ? spot : null;

    /// <summary>A spot that has been searched at least once.</summary>
    public bool Known(Doorway door) => Site(door) is { } spot && _memory.Named.Contains(spot.Row);
    /// <summary>Already searched: the mark stays, and Burroughs says it detects nothing (0x0027BEA8, type 5).</summary>
    public bool Emptied(Doorway door) => Site(door) is { } spot && _memory.Combed.Contains(spot.Yield);

    private RummageSpot? Site(Doorway door) => door.Kind is DoorwayKind.Rummage or DoorwayKind.Digging
        && Spots.FirstOrDefault(s => s.Door == door.Id) is { } spot && (uint)spot.Yield < (uint)Yields.Length ? spot : null;

    /// <summary>Search it: what and how many, identical ones together.</summary>
    public (int Item, int Many)[] Rummage(RummageSpot spot)
    {
        _memory.Combed.Add(spot.Yield);
        _memory.Named.Add(spot.Row);
        Version++;
        var found = Yields[spot.Yield].Draw(Sacks, _upTo).GroupBy(i => i).Select(g => (g.Key, g.Count())).ToArray();
        foreach (var (item, many) in found) Give(item, many);
        return found;
    }

    /// <summary>You enter a map: if its time has passed, the crystals are drawn at random again.</summary>
    /// <param name="minutes">How often, here.</param>
    public Hoard Enter(int map, int minutes = 20)
    {
        Map = map;
        if (_memory.Clocks.GetValueOrDefault(map) > 0) return this;
        _memory.Clocks[map] = minutes * Minute;
        _memory.Sprung.ExceptWith(SnaresOf(map));
        _memory.Combed.ExceptWith(Spots.Where(s => s.Map == map).Select(s => s.Yield));
        Regrow();
        return this;
    }

    public bool Flag(int flag) => _flags.Contains(flag);
    public bool Opened(Treasure t) => _opened.Contains(t.Row);

    private Treasure? _loose;

    /// <summary>A chest that is not in the tables, because the spot was born at random; or none.</summary>
    /// <param name="again">It is the same as before: if it was open, it stays open.</param>
    public void Leave(Treasure? loose, bool again = false)
    {
        if (_loose != null) _opened.Remove(_loose.Row);
        if (loose != null && !again) _opened.Remove(loose.Row);
        _loose = loose;
        Version++;
    }

    /// <summary>What is visible in an area, already opened chests included.</summary>
    public IEnumerable<Treasure> In(int part) => (_loose == null ? _all : _all.Append(_loose)).Where(t => t.Part == part && t.Map == Map && t.Holds(Flag) && (!t.IsCrystal || _lit.Contains(t.Row)) && !(t.Kind == TreasureKind.Body && Opened(t)));

    private void Regrow()
    {
        _lit.ExceptWith(_all.Where(t => t.Map == Map).Select(t => t.Row));
        foreach (var zone in _all.Where(t => t.IsCrystal && t.Map == Map).GroupBy(t => t.Part).OrderBy(z => z.Key))
        {
            var here = zone.OrderBy(t => t.Row).ToArray();
            _lit.Add(here[here.Length == 1 ? 0 : _upTo(here.Length - 1)].Row);
        }
        Version++;
    }

    /// <summary>
    /// What you would pick up by pressing A (0x0027079C). Less than a meter away, and in height too; in front of a chest you must stand
    /// within 30 degrees, and look at it. A crystal can be taken from any side, even with your back to it.
    /// </summary>
    public Treasure? At(int part, Vector3 shown, float facing)
    {
        foreach (var t in In(part))
        {
            if (t.Once && Opened(t) || MathF.Abs(shown.Y - t.At.Y) > High) continue;
            var (x, z) = (shown.X - t.At.X, shown.Z - t.At.Z);
            if (x * x + z * z > Reach * Reach) continue;
            if (t.IsChest && Map < Worlds) // on the world map from any side (0x00270914)
            {
                float side = MathF.Atan2(x, z) * Turn.Degrees;
                if (MathF.Abs(Turn.Between(t.Facing, side)) >= 30 || MathF.Abs(Turn.Between(t.Facing, facing)) <= 150) continue;
            }
            return t;
        }
        return null;
    }

    /// <summary>Takes it.</summary>
    /// <returns>The item number; 0 if it was empty.</returns>
    public int Take(Treasure t)
    {
        if (t.Raises != 0) _flags.Add(t.Raises);
        int item = t.Fixed != 0 ? t.Fixed : (uint)t.Lot < (uint)_lots.Length ? _lots[t.Lot].Draw(_upTo, Flag) : 0;
        Spilled = item != 0 && t.Fixed == 0 && Bag.GetValueOrDefault(item) >= Most;
        if (item != 0 && !Spilled) Give(item, 1);
        if (t.Once) _opened.Add(t.Row); else _lit.Remove(t.Row);
        Version++;
        return item;
    }

    /// <summary>Where whoever opens a chest stands: one meter in front.</summary>
    public static Vector3 Stand(Treasure t, Vector3 now) => t.IsChest && t.Map < Worlds ? t.At + Turn.Forward(t.Facing) * Before : now;
}

/// <summary>
/// The gesture of picking up, step by step, measured in the original: two steps and you stoop, the camera takes two seconds to come down
/// from over the shoulder, at the twenty-fifth the chest opens and the panel comes in, then it waits for A.
/// </summary>
public sealed class Finding
{
    /// <summary>
    /// The checkered rug under whoever is picking up (0x0020DC34): four identical squares, one above the other. They widen in four steps, then rise, each faster than the one below; after fifteen
    /// steps they fade, and every thirty-one they start again.
    /// </summary>
    /// <param name="age">The steps since it was lit, starting from the first.</param>
    /// <param name="wide">On the world map: larger, and paler.</param>
    /// <returns>Half the side, how high the first one is, how much higher each next one is, and how visible it is.</returns>
    public static (float Half, float Low, float Apart, float Light) Carpet(int age, bool wide)
    {
        int risen = age < Spreads ? 0 : (age - Spreads) % Round;
        float full = wide ? 64 : 160, light = risen <= Whole ? full : Math.Max(0, (int)((1 - MathF.Sin((risen - Whole) / 15f * 1.57f)) * full));
        float half = (age, wide) switch { (1, false) => 10, (2, false) => 20, (3, false) => 90, (_, false) => 100, (1, _) => 150, (2, _) => 160, (3, _) => 170, _ => 180 };
        return (half, wide ? 50 : 20, risen * (wide ? 4 : 1.5f), light / 255);
    }
    private const int Spreads = 6, Whole = 15, Round = 31;
    public const int Layers = 4;

    /// <summary>In this step the character stoops, or the lid opens.</summary>
    public bool Bends => Time == Stoops;
    /// <summary>The panel announces itself, twenty-seven steps before its first line: sound 200, 30 above whoever is picking up (0x001E5884).</summary>
    public bool Announces => Time == Opens + Waits - 27 && Items.Length > 0;
    public const int Found = 0x200;
    public bool Unlocks => Time == Opens && (Treasure.IsChest || Treasure.Kind == TreasureKind.Locker);

    private const int Stoops = 2, Descends = 60, Drifts = 450, Reaches = 20, Closes = 3, Frees = 5;
    /// <summary>On map 22 the treasures are in mid-air: you do not stoop, after twenty steps you reach out, and the view is from higher up (0x00271930, 0x002719CC).</summary>
    private bool Aloft => Treasure.Map == 22;
    public const int Opens = 25, Glows = 21;
    /// <summary>The lines of the panel (0x001E5448): the first after twenty steps, then one every thirteen; thirteen steps after the last you can press A.</summary>
    private const int Waits = 21, Every = 13;
    /// <summary>How many lines are visible, and whether they are all there.</summary>
    public int Listed => Time - Opens < Waits ? 0 : Math.Min(Items.Length, (Time - Opens - Waits) / Every + 1);
    public bool Ready => Time - Opens >= Waits + Every * Items.Length;
    /// <summary>The name of the spot searched, null for what is picked up.</summary>
    public string? Name { get; init; }

    public Treasure Treasure { get; }
    public int Item => Items.Length > 0 ? Items[0].Item : 0;
    public (int Item, int Many)[] Items { get; }
    public int Time { get; private set; }
    public Vector3 At { get; private set; }
    public float Facing { get; }
    public Gesture Gesture { get; private set; } = Gesture.Stand;
    public Vector3 Eye { get; private set; }
    public Vector3 Look { get; private set; }
    /// <summary>A was pressed: the rug goes out at once.</summary>
    public bool Quits => _closing >= 0;
    /// <summary>The panel is leaving the scene: whoever is picking up has pressed A.</summary>
    public bool Closed => _closing >= Closes;
    public bool Over => _closing >= Frees;

    /// <summary>On the world map there is a token: it does not stoop, and the camera stays where it is.</summary>
    public bool Still { get; init; }

    private readonly Vector3 _goal, _eyeFrom, _lookFrom;
    private int _closing = -1;

    public Finding(Treasure treasure, int item, Walker walker, FieldCamera camera) : this(treasure, item == 0 ? Array.Empty<(int, int)>() : new[] { (item, 1) }, walker, camera) { }

    public Finding(Treasure treasure, (int Item, int Many)[] items, Walker walker, FieldCamera camera)
    {
        (Treasure, Items, At, Facing) = (treasure, items, walker.Shown, walker.Facing);
        (Eye, Look, _eyeFrom, _lookFrom) = (camera.Eye, camera.Look, camera.Eye, camera.Look);
        _goal = Hoard.Stand(treasure, walker.Shown);
    }

    public void Step(Press press)
    {
        Time++;
        if (_closing >= 0) _closing++;
        else if (Ready && press.HasFlag(Press.Act)) _closing = 0;
        if (Time < Stoops || Still) return;
        Gesture = !Aloft ? Gesture.Crawl : Time < Stoops + Reaches ? Gesture.Stand : Gesture.Reach;
        At += (_goal - At) * 0.1f;
        // The arrival framing: from behind, a bit to the left and from above, toward the feet.
        var way = Turn.Forward(Facing);
        Vector3 From(float round, float up) => At + Turn.Forward(Facing - round) * 180 + new Vector3(0, up + (Aloft ? 80 : 0), 0);
        var (eye, look) = (From(160, 220), At + way * 40 + new Vector3(0, Aloft ? 40 : 20, 0));
        float share = MathF.Min(1, (Time - Stoops) / (float)Descends), drift = Math.Clamp((Time - Stoops - Descends) / (float)Drifts, 0, 1);
        (Eye, Look) = (Vector3.Lerp(Vector3.Lerp(_eyeFrom, eye, share), From(170, 221), drift), Vector3.Lerp(_lookFrom, look, share)); // 0x003082EC: once there, it keeps turning very slightly
    }
}
