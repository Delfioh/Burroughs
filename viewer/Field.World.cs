using Burroughs.Play;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Field;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>
/// La mappa del mondo. Il gioco le dà un ciclo tutto suo (0x001D3D40); qui è la stessa scena dei sotterranei, perché storia, menu, battaglie, salvataggi e
/// sconfitte sono gli stessi: cambiano il passo, l'inquadratura, i nemici e i punti che si toccano. Le regole stanno in Walker, FieldCamera, Token e
/// Wanderers.
/// </summary>
public partial class Field
{
    private WorldTokens _tokens;
    private Token _token = new();
    private Terrain _terrain;
    private Passerby _greeted;
    private const int PoolPercent = 3, PoolPoisons = 15; // 0x00264F60
    private Wanderers _wanderers;
    private Func<Wanderers> _wander;

    private bool Wide => WorldRegion.Has(_map);

    /// <summary>Quanto si aspetta prima del buio entrando in un luogo: la pedina sta rimpicciolendo (0x001D8750).</summary>
    private const int ShrinksFirst = 16;

    private void Raise(string folder, Action<Node3D> dress, string[] without)
    {
        if (!Wide) return;
        string walls = Path.Combine(folder, $"a{_map:000}_{WorldRegion.EyeWalls:00}.col");
        if (_map == WorldRegion.Tokyo && GameFiles.Exists(walls)) _ground.Screen(Map4File.Parse(GameFiles.ReadAllBytes(walls)));
        var moving = new List<Node3D>();
        for (int i = 0; i < 9; i++) // acqua, nuvole, lampioni: hanno un'animazione ciascuno, e un file
        {
            string file = Path.Combine(folder, $"m{_map:000}_vivo{i}.glb");
            if (!GameFiles.Exists(file) || without.Contains($"vivo{i}") || GlbScene.Load(file, out _) is not { } alive) continue;
            dress(alive);
            moving.Add(alive);
        }
        GlbScene.Together(Enumerable.Reverse(moving).Append(_place)); // il gioco li crea dall'ultimo al primo, e il terreno dopo (i numeri dei materiali, +0x2D4, letti nella memoria di Pocky)
        foreach (var alive in moving) _place.AddChild(alive);
        AddChild(_tokens = new WorldTokens());
        _tokens.Prepare(folder, dress);
        _token = new Token();
        string floors = Path.Combine(folder, "MapYukaTable.tbb");
        var land = GameFiles.Exists(floors) ? TbcrFile.Parse(GameFiles.ReadAllBytes(floors)) : null;
        (_terrain, _quarters) = land != null ? (Terrain.Of(land, _map), Quarters.Of(land, _map)) : (null, null);
    }

    private void RoamWorld(TbcrFile encounters, IReadOnlyList<System.Numerics.Vector3> places, ProwlerKinds kinds, IReadOnlyList<EnemySheet> enemies)
    {
        var areas = EncounterArea.ReadAll(encounters);
        var chance = new GameRandom(uint.TryParse(Viewer.Argument("seme"), out uint seed) ? seed : (uint)System.Environment.TickCount);
        EncounterArea Here() => _area = EncounterArea.Choose(areas, _map, _zone, Raised) ?? _area;
        if (Here() == null) return;
        _levelOf = group => enemies.ElementAtOrDefault(ProwlerKinds.Head(Formation.Read(group, encounters.Tables[2].Row(group)), enemies))?.Level ?? int.MaxValue;
        _wander = () =>
        {
            var all = new Wanderers(places, random =>
            {
                int group = int.TryParse(Viewer.Argument("gruppo"), out int fixedTo) ? fixedTo : Prowlers.Draw(Here(), random);
                return (group, kinds.Of(Formation.Read(group, encounters.Tables[2].Row(group)), enemies));
            }, chance, _walker.Shown);
            if (Viewer.Argument("nemici") is { } posed)
            {
                all.All.Clear();
                foreach (var p in posed.Split(';').Select(p => p.Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray())) all.Pose(new(p[0], p[1], p[2]));
            }
            all.Weak = Slight;
            all.Banished += who => Hit(who.At, true);
            all.Stirs += (who, chases) => Cry(who.Kind, chases ? 1 : 0, who.At);
            if (Story.Underway) foreach (var s in _sentries.Where(s => s.Map == _map && s.Part == _zone && s.Holds(Raised, Hunting))) all.Post(s, _walker.Shown);
            return all;
        };
    }

    private Doorway Touching(System.Numerics.Vector3 before) => _doors.Touched(_walker.Body, before, _walker.Facing);

    private void Show(Doorway touched = null)
    {
        float turned = MathF.Atan2(_eye.Eye.X - _eye.Look.X, _eye.Eye.Z - _eye.Look.Z);
        _tokens?.Follow(To(_token.Flying ? _token.At : _walker.Shown + _token.Shake), _token, Raised(363) ? 1 : Raised(374) ? 2 : 0, (IEnumerable<Wanderer>)_wanderers?.All ?? Array.Empty<Wanderer>(), touched,
            turned, Wanderers.Lean(_eye.Eye, _eye.Look), Ring);
        _tokens?.Hail(_greeted?.At, turned);
    }

    /// <summary>Qualcuno l'ha raggiunta: si guarda per ultimo, nello stesso passo (0x001D59C0).</summary>
    private bool Overtaken()
    {
        if (_wanderers?.Touch(_walker.Shown) is not { } foe) return false;
        Meet(new Prowler { Encounter = foe.Encounter, Staged = foe.Staged, Post = foe.Post }, Opening.Drawn);
        return true;
    }

    /// <summary>Un passo sulla mappa del mondo.</summary>
    private void Travel(System.Numerics.Vector2 stick, int turn, Press press)
    {
        if (Overtaken()) return;
        bool trembles = _token.Now == Token.Mood.Hurt;
        if (trembles) (stick, press) = (System.Numerics.Vector2.Zero, Press.None); // e non si gira nemmeno la telecamera (rigiocato contro Pocky)
        else { _eye.Glide = _steer == null ? Options.Glide() : default; _eye.Rotate(_ground, _walker, turn, _grip, press.HasFlag(Press.Back)); }
        if (press.HasFlag(Press.Act) && Listen()) return;
        var body = _walker.Body;
        _walker.Step(_ground, stick, _eye.Angle);
        Throb((_walker.Body - body).Length()); // qui la distanza è intera (0x002FBD84)
        Story.Now.Stroll((_walker.Body - body).Length() / 2);
        Story.Now.Deeds.Walk((_walker.Body - body).Length());
        Chart();
        _eye.Place(_ground, _walker);
        // Qualcuno a cui parlare si annuncia, una volta sola finché non ci si allontana (0x001FA75C, 0x002671D8).
        var near = Passerby.Heard(_crowd.Here, _walker.Body, _walker.Heading, true);
        if (near != _greeted && (_greeted = near) != null) Ring(Beacon.Studied, To(near.At));
        // Il veleno di Tokyo: come i pavimenti che scottano, ogni 1500 (0x002FBE00). La pedina trema dal passo dopo, e per diciassette non si cammina: uno per cominciare, quindici di tremore, uno per finire.
        bool scalded = _terrain != null && _token.Now == Token.Mood.Walking && Story.Now.Scorch.Step(_terrain.Hurts(_zone, _walker.Body), (_walker.Body - body).Length(), slow: true);
        if (scalded)
        {
            _token.Be(Token.Mood.Hurt);
            Ring(Scalds, To(_walker.Shown));
            int lost = Party.Hero == null ? 0 : Story.Now.Scald(PoolPercent, PoolPoisons, _harms);
            GD.Print($"pozza di veleno a {_walker.Body}: {lost} PV in tutto");
        }
        if (!scalded) _token.Step();
        _wanderers?.Advance(_walker.Shown, _walker.Moving, trembles);
        var touched = Touching(body);
        Show(touched);
        if (Trigger(body, press)) { Show(); Remember(); return; }
        if (!press.HasFlag(Press.Act)) { Overtaken(); return; }
        if (touched?.Kind == DoorwayKind.Place && DoorwayRule.Bars(touched, Story.Quests.Active, Raised)) Halt(touched, null);
        else if (touched?.Kind == DoorwayKind.Place) Depart(touched);
        else if (touched != null && Den(touched) != null) { Ask(touched); Show(); Remember(); }
        else if (touched != null && _hoard?.Untouched(touched) is { } spot) Rummage(spot);
        else if (touched != null && _hoard?.Emptied(touched) == true) Barren();
        else if (_hoard?.At(_zone, _walker.Shown, _walker.Facing) is { } chest) Take(chest);
    }

    /// <summary>Da qui in su non sono mappe ma schermate della città: la 201 è la 1 (0x001BEC58).</summary>
    private const int City = 200;

    /// <summary>Si entra in un luogo, o si esce sulla mappa del mondo.</summary>
    private void Depart(Doorway door)
    {
        if (door.ToMap < City && !Prepared(door.ToMap, door.ToPart))
        {
            GD.PrintErr($"Map {door.ToMap}, area {door.ToPart}, is not prepared yet: the probe does it.");
            return;
        }
        _outBy = door.Id;
        if (door.ToMap < City) GlbAhead.Begin(Path.Combine(_folder, $"m{door.ToMap:000}_{door.ToPart:00}.glb"));
        Learned(door);
        (_leaving, _left) = (door, Wide ? -ShrinksFirst : 0);
        GD.Print($"{(Wide ? "si entra" : "si esce")} da {door.Id:x8} verso {door.ToMap}/{door.ToPart}, Flynn a {_walker.Body}");
        if (Wide) _token.Be(Token.Mood.Shrinking);
    }

    /// <summary>Arrivati da un'altra mappa: nome del posto, nemici, e la pedina che ricresce.</summary>
    private void Emerge(int map, int part, int place)
    {
        Move(map, part);
        if (Spot(map, part, place) is { } spot) Settle(spot);
        Grow();
        Populate();
        if (!Behold() && !Study()) Greet();
    }

    private void Grow()
    {
        if (!Wide) return;
        _token.Be(Token.Mood.Growing);
        _token.Step();
        _tokens.Arrive(To(_walker.Shown));
        Show();
        _tokens.Cut();
    }

    /// <summary>Quello che uno script può chiedere alla pedina.</summary>
    private void Lend(EventStage stage)
    {
        System.Numerics.Vector3 Of((int Part, int Place) at) => at.Part == 0 ? _walker.Shown : Spot(_map, at.Part, at.Place)?.At ?? _walker.Shown;
        stage.Surveys = Known;
        stage.Straightens = Straighten;
        stage.Quake = (steps, by) => _tremor.Shake(steps, by);
        stage.Weaves = whole => Trouble.Watch(Weave(whole));
        stage.Charts = (floor, number) => { _mapper?.Pass(floor, number); _navi?.Renew(Drawn.Map, Raised); };
        stage.Token = mood => _token.Be((Token.Mood)mood);
        stage.Flying = () => _token.Flying;
        stage.Fly = (from, to) =>
        {
            _token.Fly(Of(from), Of(to));
            GlbAhead.Begin(Path.Combine(_folder, $"m{_map:000}_{to.Part:00}.glb"));
        };
        stage.Land = (part, place) =>
        {
            if (!Prepared(_map, part)) return;
            Move(_map, part);
            if (Spot(_map, part, place) is { } spot) Settle(spot.At, 180);
            Grow();
            Populate();
            Remember();
        };
    }

    /// <summary>Mentre uno script comanda, la pedina va avanti per conto suo; in volo la telecamera la segue.</summary>
    private void Drift()
    {
        if (!Wide) return;
        bool flew = _token.Flying;
        _token.Step();
        if (flew)
        {
            _walker = new Walker(_token.At, _walker.Facing, true);
            _eye.Place(_ground, _walker);
        }
        Show();
    }
}
