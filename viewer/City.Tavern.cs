using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>K's tavern and the hunters' associations: the establishment and whoever drinks there in 3D, with the camera going to whoever is chosen or to the board. The state is in <see cref="Tavern"/>.</summary>
public partial class City
{
    /// <summary>The camera shots, the same in every establishment: 0 the room, 1 to 6 each patron, 7 the board.</summary>
    private const int Wide = 0, Slate = 7, Slides = 10;
    /// <summary>Which of the four establishments is set up (<see cref="Tavern.Scenes"/>).</summary>
    private string _built;

    private Tavern _tavern;
    private BoardView _board;
    private FilmedScene _pub;
    private Drinkers _drinkers;
    private (Vector3 From, Vector3 Turn) _look, _looked;
    private int _shot, _turned;
    private float _aside;

    /// <summary>The last establishment visited: a script only has to say -1 to return there (0x002FEB44, `e270_02`).</summary>
    private static int _latest = Tavern.Pub;

    private static readonly Slates _slates = new();
    /// <summary>The counters of the four subjects: encounters, fusions, demons recruited, relics (0x0029C0FC).</summary>
    private static readonly int[] Sung = { 0x02, 0x26, 0x09, 0x13 };

    private void Visit(int hall, bool back)
    {
        hall = _latest = hall < 0 ? _latest : hall;
        if (!back) Story.Now.Deeds.Add(Deed.Facilities); // 0x0038460C
        string folder = Path.Combine(_folder, "..", "taverna");
        TbcrFile Table(string name) => TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(folder, name + ".tbb")));
        _director.Stage.Leave();
        _director.Stage.Cover(false);
        Build(folder, hall);
        var random = new Random(int.TryParse(Viewer.Argument("seme"), out int seed) ? seed : System.Environment.TickCount);
        _tavern = new Tavern(hall, back, _director.Stage, Story.Flags, Patron.ReadAll(Table("npchaichitable")), new Rankings(Table("rankingtable")), random.Next, _slates)
        {
            Play = _director.StartInTavern, Talks = () => _director.Running, Owned = n => Story.Bag.GetValueOrDefault(n),
            Take = (item, many) => Story.Give(item, -many), Named = _director.ThingName,
            Feats = n => Story.Now.Deeds[Sung[n]], Hero = Story.HeroName, Seconds = Story.Seconds,
        };
        (_shot, _turned) = (Wide, Slides);
        _look = _looked = Sight(Wide);
        _drinkers.Cast(_tavern.People, random.Next);
        (_board.Tavern, _board.Hall) = (_tavern, HallName(folder, hall));
        GD.Print($"taverna {hall}{(back ? ", di nuovo" : "")}: {string.Join(", ", _tavern.People.Select(p => p.Name))}; incarichi {Known()}");
    }

    private static string HallName(string folder, int hall)
    {
        string file = Path.Combine(folder, "qcname.tbb");
        return GameFiles.Exists(file) ? Patron.HallName(TbcrFile.Parse(GameFiles.ReadAllBytes(file)), hall) : "";
    }

    private void Build(string folder, int hall)
    {
        string name = Tavern.SceneOf(hall);
        if (_built == name) return;
        if (!GameFiles.Exists(Path.Combine(folder, name + ".glb"))) { GD.Print($"scene {name} is missing: run the probe again"); name = Tavern.SceneOf(Tavern.Pub); if (_built == name) return; }
        if (_pub != null) { _pub.Model.QueueFree(); _drinkers.Free(); }
        _built = name;
        _pub = new FilmedScene(this, folder, name, Enumerable.Range(0, Slate + 1).Select(i => $"{name}_{i}").ToArray());
        _drinkers = new Drinkers(this, folder, name, _pub);
    }

    private string Known() => string.Join(", ", _director.Stage.Quests.Values.Where(q => !q.Main && Story.Quests.Is(q.Number, 0)).Select(q => $"{q.Number} {(Story.Quests.Is(q.Number, 3) ? "fatto" : "in corso")}"));

    private (Vector3 From, Vector3 Turn) Sight(int shot)
    {
        var (from, to, up) = _pub.Eye(0, shot);
        return (from, Basis.LookingAt(to - from, up).GetEuler());
    }

    private void StepTavern()
    {
        var stage = _director.Stage;
        if (_bound != null) { Muster(); return; }
        var next = _tavern.Step();
        if (_tavern.Phase == Tavern.Phases.Reading && !Camps) _camp.Challenges(Chosen);
        if (_tavern.Phase == Tavern.Phases.Listing && !Camps)
            if (_camp != null) _camp.Deliver(_tavern.Ready, _tavern.Pick); else _tavern.Pick(_tavern.Ready[0]);
        int shot = _tavern.AtBoard ? Slate
            : _tavern.Phase == Tavern.Phases.Picking && stage.Choice is { } c && c.Chosen < _tavern.People.Length ? _tavern.People[c.Chosen].Number
            : _tavern.Phase is Tavern.Phases.Approaching or Tavern.Phases.Talking or Tavern.Phases.Shutting or Tavern.Phases.Asking or Tavern.Phases.Picking ? _shot : Wide; // one does not move away from whoever has spoken (seen in the original)
        if (shot != _shot) (_shot, _turned, _looked) = (shot, 0, _look);
        _drinkers.Step(_tavern.Phase is Tavern.Phases.Approaching or Tavern.Phases.Talking ? shot : 0);
        if (_turned < Slides) _turned++;
        if (_tavern.Phase != Tavern.Phases.Gone) return;
        _tavern = _board.Tavern = null;
        stage.Settle();
        if (next != null) { stage.Cover(true); _director.Start(next); }
        else Arrive(_town.Map == null ? Story.Town ?? 3 : null);
    }

    /// <summary>Once a Challenge Quest is accepted at the counter there is no going back to it: the fight begins (0x003837E0).</summary>
    private void Chosen(Quest quest)
    {
        if (quest != null || Story.Quests.Tried(_director.Stage.Quests) == null) { _tavern.Pick(quest); return; }
        (_bound, _binds) = (Story.Quests.Tried(_director.Stage.Quests), 0);
    }

    /// <summary>The challenge accepted at the counter: seven steps with the room in front, the sound of an encounter, and the fight starts from there (0x0038379C; in the original the room dissolves into the battle).</summary>
    private Quest _bound;
    private int _binds;
    private const int Musters = 7, Caught = 0x184;
    private void Muster()
    {
        if (++_binds < Musters) return;
        _director.Play(Caught);
        var quest = _bound;
        _bound = null;
        Drill(quest);
    }

    /// <summary>The establishment is over: under the battle one goes back to the city, already open, or to the place one came in from.</summary>
    private void Desert()
    {
        if (_tavern == null) return;
        _tavern = _board.Tavern = null;
        _director.Stage.Settle();
        if (_annex != null) return;
        _director.Stage.Leave();
        _director.Stage.Cover(false);
        _town.Enter(_town.Map == null ? Story.Town ?? 3 : null);
        while (_town.Phase == Town.Phases.Rising) _town.Step();
    }

    private bool ShowTavern()
    {
        bool inside = _tavern == null && _director.Stage.Inside is > 0, open = _tavern != null || inside;
        if (inside) Build(Path.Combine(_folder, "..", "taverna"), _director.Stage.Inside.Value);
        if (inside && (_shot != Wide || _turned == 0)) (_shot, _turned) = (Wide, Slides);
        if (_pub != null) { _pub.Model.Visible = open; _drinkers.Show(open); }
        if (!open) return false;
        double now = _steps + _time / Tick;
        _pub.Pose(now % _pub.Steps);
        _drinkers.Pose(now, _tavern?.Aimed ?? 0);
        var still = Sight(_shot);
        float share = Math.Min(1, (_turned + (float)(_time / Tick)) / Slides);
        // Ten equal steps, the position and the three angles each on its own (0x00234E70, 0x00341C74).
        float Turned(int i) => Mathf.LerpAngle(_looked.Turn[i], still.Turn[i], share);
        _look = (_looked.From.Lerp(still.From, share), new Vector3(Turned(0), Turned(1), Turned(2)));
        var (fov, near, far) = _pub.Lens(_shot);
        // As in the city: the view frustum is shifted to make room for the list.
        _aside = Mathf.MoveToward(_aside, _tavern?.Phase is Tavern.Phases.Choosing or Tavern.Phases.Picking ? Over * 2 : 0, 4);
        float high = 2 * near * MathF.Tan(fov / 2);
        _camera.SetFrustum(high, new Vector2(-_aside / 240 * high, 0), near, far);
        _camera.GlobalTransform = new Transform3D(Basis.FromEuler(_look.Turn), _look.From);
        return true;
    }
}

/// <summary>K's board: the subject, the top three with the crown, the others in two lists; and the name of the establishment. Clips and places are from tex/blackboard, the order is 0x0038389C.</summary>
public partial class BoardView : Control
{
    // The places of the texts, from the table at 0x00405968: the subject, the top three, the two columns. The names in the lists have their own place inside the row.
    private const int SubjectPlace = 3, FirstList = 38, FirstName = 37, FirstDigit = 30, SecondList = 70, SecondName = 69, SecondDigit = 59, Arrow = 58, Podium = 3, Long = 10;
    private static readonly int[] Rows = { 10, 17, 24 };
    private static readonly Color Title = new(0x5d2a00ff), Dark = new(0x4b4b4bff), Pale = new(0xe6e6e6ff);
    private static readonly Color[] Inks = { new(0xc87800ff), new(0x53679cff), new(0xf08c4aff) };
    /// <summary>The colors Flynn's name alternates with: the top three places, and the two lists (0x00383B80, 0x00384018).</summary>
    private static readonly Color[] Bright = { new(0x7a4c00ff), new(0x192d86ff), new(0xf8b651ff) };
    private static readonly Color DarkToo = new(0x008400ff), PaleToo = new(0x72e027ff);
    private readonly GameText _large, _small, _tiny;
    private readonly SpriteSheet _sheet;
    private readonly WindowBits _bits;
    private readonly Dictionary<int, int[]> _groups = new();
    public Tavern Tavern { get; set; }
    public string Hall { get; set; } = "";

    public BoardView() { }
    public BoardView(string folder, GameText large, GameText small, GameText tiny)
    {
        (_large, _small, _tiny, MouseFilter) = (large, small, tiny, MouseFilterEnum.Ignore);
        _bits = new WindowBits(Path.Combine(folder, ".."));
        if (!GameFiles.Exists(Path.Combine(folder, "gruppi.tgd"))) { GD.Print("K's board is missing: run the probe again"); return; }
        _sheet = new SpriteSheet(folder);
        foreach (var g in SpriteGroup.ReadAll(GameFiles.ReadAllBytes(Path.Combine(folder, "gruppi.tgd")))) _groups[g.Id] = g.Items.Select(i => i.Part).ToArray();
    }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        if (Tavern is not { } t) return;
        var size = GetViewportRect().Size;
        float zoom = size.Y / 240, left = (size.X - 400 * zoom) / 2, beyond = left / zoom;
        if (t.Shade > 0) DrawRect(new Rect2(Vector2.Zero, size), new Color(0, 0, 0, t.Shade * 192 / 255)); // 0x003846B0
        DrawSetTransform(new Vector2(left, 0), 0, new Vector2(zoom, zoom));
        if (t.Shown && _sheet != null) Board(t, t.Board!.Value, beyond);
        else TitleStrip.Draw(this, _small, Hall, t.Title, -beyond);
        if (t.Purse.Seen > 0) _bits.Money(this, t.Left, t.Owed, signed: true, t.Owed < 0 ? Colors.Red : new Color(0x787878ff), beyond + t.Purse.Away, t.Purse.Seen);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        if (t.Dark > 0) DrawRect(new Rect2(Vector2.Zero, size), new Color(0, 0, 0, t.Dark));
    }

    private void Board(Tavern t, (string Subject, string[] Names) board, float beyond)
    {
        var tint = new Color(1, 1, 1, t.Shade);
        void Group(int id, Vector2 at)
        {
            foreach (int part in _groups[id])
                if (_sheet.Place(part) is { Size.X: > 400 } band) _sheet.Draw(this, part, new Rect2(at.X + band.Position.X - beyond, at.Y + band.Position.Y, band.Size.X + 2 * beyond, band.Size.Y), tint); // on a wide screen the band reaches the edges
                else _sheet.Draw(this, part, at, tint);
        }
        void Centred(GameText font, string text, int place, Vector2 at, Color ink)
        {
            var where = _sheet.Place(place);
            font.Draw(this, text, at + where.Position + new Vector2((where.Size.X - font.Width(text)) / 2, 0), ink with { A = t.Shade });
        }
        var title = new Vector2(0, t.SubjectDrop);
        Group(0, title);
        Centred(_small, board.Subject, SubjectPlace, title, Title);
        for (int i = Podium - 1; i >= 0; i--) Group(i + 1, new Vector2(t.RowSlide(i), 0));
        for (int i = 0; i < Podium && i < board.Names.Length; i++) Centred(i == 0 ? _large : i == 1 ? _small : _tiny, board.Names[i], Rows[i], new Vector2(t.RowSlide(i), 0), (t.Mine == i && t.Winks ? Bright : Inks)[i]);
        var rise = new Vector2(0, t.ListRise);
        Group(5, rise);
        for (int i = Podium; i < Rankings.Places; i++)
        {
            bool first = i < Long;
            int k = i - (first ? Podium : Long);
            var at = rise + _sheet.Place((first ? FirstList : SecondList) + k).Position;
            if (first) Group(4, at); else _sheet.Draw(this, Arrow, at, tint);
            _sheet.Draw(this, (first ? FirstDigit : SecondDigit) + k, at, tint);
            if (i < board.Names.Length) _tiny.Draw(this, board.Names[i], at + _sheet.Place(first ? FirstName : SecondName).Position, (t.Mine == i && t.Winks ? first ? DarkToo : PaleToo : first ? Dark : Pale) with { A = t.Shade }, null, 1);
        }
    }
}
