using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>Stock, Equip e Status: chi è con noi, che cosa ha indosso Flynn, com'è fatto ognuno.</summary>
public partial class CampMenu
{
    /// <summary>I pezzi di equipaggiamento nell'ordine del gioco (0x11..0x17). Pistola e proiettili ci sono solo con la bandiera 0x410 (0x001AE434).</summary>
    private static readonly GearKind[] Kinds = { GearKind.Sword, GearKind.Gun, GearKind.Bullets, GearKind.Head, GearKind.Body, GearKind.Legs, GearKind.Accessory };
    private const int Armed = 0x410, FirstLook = 11, FirstHelp = 15, GearShown = 9, FirstGearRow = 2, WornSign = 84;
    private static readonly int[] Titles = { 550, 551, 552, 553, 554, 555, 556 };
    /// <summary>Le scritte del foglio dei tasti per L e R: Sword, Gun, Ammo, Head, Body, Legs, Acc.</summary>
    private static readonly int[] KeyWords = { 42, 43, 44, 45, 46, 47, 48 };
    private const int CurrentWord = 49;
    private static readonly Color Better = new(0x008400FF), LitBetter = new(0x72E027FF), Worse = new(0xDC0F14FF);
    private static readonly string[] Sorts = { "Slash", "Pierce", "Fire", "Ice", "Elec", "Force", "Light", "Dark" };
    /// <summary>Il segno di ogni stato alterato nel foglio delle icone (0x002889F8).</summary>
    internal static readonly int[] Ails = { 0, 5, 6, 34, 8, 2, 1, 0, 3, 4, 19 };

    private readonly StatusPages _pages;
    private const int StockWord = 137;
    /// <summary>Le pagine di Status, col numero del gioco (0x00293E4C): la squadra, le abilità, ciò che Flynn ha indosso, le fusioni da cui viene un demone, che cosa se ne racconta.</summary>
    private const int All = 0, Lore = 1, Kit = 2, Past = 4, Tale = 5;
    private static readonly int[] OfHero = { All, Lore, Kit }, OfDemon = { All, Lore, Past, Tale }, OfList = { All, Lore };
    /// <summary>"Have": dall'elenco Skill, le abilità di chi ha quella scelta, nell'ordine dei suoi posti (0x001902C4, tasti alla riga 0x32 di ButtonHelpTable).</summary>
    private const int HaveWord = 134;
    /// <summary>Dove stava il cursore in Have: torna lì finché nell'elenco non si passa a un altro (misurato in Pocky).</summary>
    private (Fighter Who, int Line) _had;
    private void Forget() { if (_page == Page.Skills && _leafed == All && Faced != _had.Who) _had = default; }
    private static int WordOf(int page) => page switch { All => 58, Lore => 51, Kit => 52, Past => 54, _ => 55 };
    private static int[] LeavesOf(Fighter who) => who.Hero ? OfHero : OfDemon;
    /// <summary>La pagina di Status, dove sta il cursore (nel racconto e nelle fusioni, <see cref="_over"/> è la prima riga in vista).</summary>
    private int _leafed, _line, _over;

    private int Turned(int by) => Leaves is var all ? all[Turn(Array.IndexOf(all, _leafed), by, all.Length)] : All;

    /// <summary>R avanti e L indietro, in tondo (0x00293D64).</summary>
    private void Turn(int by)
    {
        if (_page == Page.Skills && _leafed != All) _had = (Faced, _line);
        (_leafed, _line, _over) = (Turned(by), 0, 0);
        if (_page == Page.Skills && _leafed != All && _had.Who == Faced) _line = _had.Line;
        _heard(BattleMenu.Tabs);
    }

    /// <summary>
    /// Destra e sinistra passano a un altro, in tondo: fra chi è in campo se si è partiti da lì, se no fra tutti i demoni. Chi non ha la pagina che si guarda si apre sulle
    /// abilità (misurato in Pocky; 0x001CB928 per i bordi della griglia).
    /// </summary>
    private bool Pass(int by)
    {
        if (_page is not (Page.Status or Page.Summon or Page.Target)) return Neighbour(by);
        int first = _seat < 4 ? 0 : 4, many = _seat < 4 ? 4 : Demons.Length, seat = first + Rolling.Next(_seat - first, by, many, s => At(first + s) != null);
        if (seat == _seat) return false;
        (_seat, _line, _over) = (seat, 0, 0);
        if (!LeavesOf(At(seat)).Contains(_leafed)) _leafed = Lore;
        return true;
    }

    /// <summary>I tasti di direzione nelle pagine di Status.</summary>
    private bool Browse(int across, int down)
    {
        var who = Faced;
        switch (_leafed)
        {
            case Tale when down != 0:
                if (Veiled) return false;
                int over = Math.Clamp(_over + down, 0, _pages.Under(who));
                if (over == _over) return false;
                _over = over;
                return true;
            case Past:
                int many = who.Lineage.Count, x = _line % StatusPages.Across, y = _line / StatusPages.Across, rows = (many + StatusPages.Across - 1) / StatusPages.Across;
                if (across < 0 && x == 0 || across > 0 && (x == StatusPages.Across - 1 || _line >= many - 1)) return Pass(across);
                if (down != 0 && rows < 2) return false;
                _line = across != 0 ? _line + across : Math.Min(Turn(y, down, rows) * StatusPages.Across + x, many - 1);
                _over = Math.Clamp(_over, Math.Max(0, _line / StatusPages.Across - StatusPages.Down + 1), _line / StatusPages.Across);
                return true;
            case Lore or Kit when down != 0:
                int lines = _leafed == Kit ? Worn.Length : who.Skills.Length;
                if (lines < 2) return false;
                _line = Turn(_line, down, lines);
                return true;
        }
        return across != 0 && Pass(across);
    }

    /// <summary>Sotto alla pagina: che cosa fa la voce su cui si sta; nelle fusioni, razza e nome (0x001CC784).</summary>
    private string LeafHelp => Faced is not { } who ? null : _leafed switch
    {
        Lore when Veiled => "???",
        _ when _sorting == null && Veiled => SkillBook.Stranger,
        Lore => _line < who.Skills.Length ? _pages.Look(who.Skills[_line]).Help : null,
        Kit => On(Worn[_line]) is { } g ? _book.HelpOf(g) : null,
        _ when _sorting != null => _sort.HelpOf(_sorting),
        Past => Story.Now.Ancestors(who).Select(p => p.Key).Skip(_line).Take(1).Select(d => $"{Party.Roster?.RaceOf(d)}  {Party.NameOf(d)}").FirstOrDefault(),
        _ => SkillBook.StateOf(who),
    };

    private void DrawLeaf(Fighter who)
    {
        if (_leafed == Lore) _pages.DrawSkills(this, who, _line, Now, Handed, Veiled, Foe?.Look.Listed ?? true);
        else if (_leafed == Kit) _pages.DrawKit(this, who, Worn, _line, Now, SignOf);
        else if (_leafed == Past) _pages.DrawPast(this, who, _over);
        else _pages.DrawTale(this, who, _over, Veiled);
        if (_page is not (Page.Newborn or Page.Skills)) _pages.DrawNeighbours(this);
    }

    /// <summary>Il segno di un tipo di pezzo: quello del primo della tabella.</summary>
    private int SignOf(GearKind kind) => LootPanel.IconOf(_things[_gear.Values.Where(g => g.Kind == kind).Min(g => g.Id)]);

    /// <summary>I tre fogli delle caselle di History, e sopra la finestra Sort.</summary>
    private readonly Node2D[] _cells = new Node2D[4];
    /// <summary>La pagina History aperta: X la mette in ordine, e risponde anche se è vuota (misurato in Pocky).</summary>
    private bool Traced => (_page == Page.Status || Paged) && _leafed == Past && Faced != null;
    private void AddCells()
    {
        for (int i = 0; i < _cells.Length; i++)
        {
            int layer = i;
            AddChild(_cells[i] = new Node2D { TextureFilter = i == 3 ? TextureFilterEnum.Linear : TextureFilterEnum.Nearest });
            if (i is 0 or 2) _cells[i].Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
            _cells[i].Draw += () =>
            {
                if (_page != Page.Status && !Paged || _leafed != Past || _lectures || Faced is not { } who) return;
                float pixel = GetViewportRect().Size.Y / 240;
                _cells[layer].DrawSetTransform(new Vector2(4, 79.5f) * pixel, 0, new Vector2(pixel, pixel) * 0.625f);
                if (layer == 3) { if (_sorting != null) _sort.Draw(_cells[3], _sorting, _keys.Place(0).Position.Y); return; } // la finestra Sort sta sopra alle caselle
                _pages.DrawPast(_cells[layer], who, layer, _line, _over, Now);
            };
        }
    }

    private GearKind _kind;
    /// <summary>Il posto scelto per primo in Summon, -1 se non se n'è ancora scelto nessuno.</summary>
    private int _first = -1;

    // I posti del pannello: Flynn, i tre accanto a lui, poi tutti i demoni, in ordine d'arrivo o in quello scelto con X, compresi quelli in campo (misurato in Pocky).

    private static Fighter[] Arrived => Party.Squad.Where(f => !f.Hero).ToArray();
    private static Fighter[] Demons => Story.Now.Stocked(Arrived);
    /// <summary>
    /// Dove X ordina la riserva: fra i comandi, in Status, in Delete e in Summon, anche dopo aver scelto il primo, ma non sui posti vuoti (misurato in Pocky). Le voci che si aprono da Item e Stock no.
    /// </summary>
    private bool Stacked => _page switch { Page.Commands => true, Page.Status => _leafed == All, Page.Target => !Paged && _raises == null, Page.Summon => _blend is not { Count: 2 } && !Paged && At(_seat) != null, _ => false };

    /// <summary>Ordinando a primo scelto, la voce "Party" di chi è sotto il cursore si accende di verde e così resta finché il primo non è lasciato (misurato in Pocky).</summary>
    private int _echo = -1;
    private Fighter _echoes;

    /// <summary>Cambia l'ordine: il cursore resta al suo posto, chiunque ci finisca, e così quello che Status ricorda; chi è già stato scelto porta con sé il suo segno (0x001C7894; visto in Pocky in Summon e in Status).</summary>
    private void Restack(Action sort)
    {
        var (first, acts) = (_first >= 4 ? At(_first) : null, _page == Page.Target && _acts >= 4 ? At(_acts) : null);
        sort();
        if (acts != null) _acts = 4 + Array.IndexOf(Demons, acts); // il bordo segue chi lancia (misurato in Pocky)
        if (first != null) _first = 4 + Array.IndexOf(Demons, first);
        (_echo, _echoes) = (_first >= 4 && _seat is > 0 and < 4 && At(_seat) is { } under ? 4 + Array.IndexOf(Demons, under) : -1, first);
    }
    private static Fighter At(int seat) => seat == 0 ? Party.Hero : seat is > 0 and < 4 ? Party.Posts[seat - 1] : seat >= 4 && Demons is var all && seat - 4 < all.Length ? all[seat - 4] : null;
    private static int SeatOf(Fighter f)
    {
        if (f.Hero) return 0;
        int post = Party.Posts.ToList().IndexOf(f);
        return post >= 0 ? post + 1 : 4 + Array.IndexOf(Demons, f);
    }
    /// <summary>La voce dello Stock di chi è già in campo: spenta, con scritto "Party".</summary>
    private static bool Doubled(int seat) => seat >= 4 && At(seat) is { } f && Party.Posts.Contains(f);
    /// <summary>La voce "Party" di chi si è appena scelto: accesa, perché sceglierla lo rimanda in riserva.</summary>
    private bool Returns(int seat) => _page == Page.Summon && _first is > 0 and < 4 && seat >= 4 && At(seat) is { } f && f == At(_first);

    /// <summary>
    /// Dove può andare il cursore: dappertutto, posti vuoti compresi. In Summon, scelto il primo, solo dall'altra parte (misurato in Pocky; funzione non trovata).
    /// </summary>
    private bool Reachable(int seat) => _page != Page.Summon || _dropping || _first < 0 || _first < 4 == seat >= 4;

    // Equip

    private static GearKind[] Worn => Kinds.Where(k => k is not (GearKind.Gun or GearKind.Bullets) || Story.Flags.Contains(Armed)).ToArray();
    private Entry[] Pieces => Worn.Select(k => Array.IndexOf(Kinds, k)).Select(i => new Entry(0, FirstLook + i, _helps.ElementAtOrDefault(FirstHelp + i), true)).ToArray();
    private static Gear On(GearKind kind) => Party.Hero?.Worn.FirstOrDefault(g => g.Kind == kind);

    /// <summary>Tutto ciò che si possiede di quel tipo, compreso quello che si ha indosso (0x0029A03C), nell'ordine scelto.</summary>
    private Line[] Closet(GearKind kind) => Shelving.Order(Story.Bag.Where(b => b.Value > 0).Select(b => b.Key).Concat(Party.Hero?.Worn.Select(g => g.Id) ?? Array.Empty<int>()).Distinct().OrderBy(i => i)
        .Where(i => _gear.TryGetValue(i, out var g) && g.Kind == kind).Select(i => _gear[i]), g => (g, _things[g.Id]), kind, Story.Now.Sorts)
        .Select(g => new Line(g.Name, LootPanel.IconOf(_things[g.Id]), Party.Have(g.Id), !g.Suits(Story.Now.Leaning), _book.HelpOf(g), Gear: g)).ToArray();

    private void OpenCloset(GearKind kind)
    {
        _kind = kind;
        Fill(Page.Gear, Closet(kind));
        _row = Math.Max(0, Array.FindIndex(_lines, l => l.Gear.Id == On(kind)?.Id));
        _top = Math.Clamp(_row, 0, Math.Max(0, _lines.Length - GearShown)); // chi si ha indosso è la prima riga che si vede (visto in Pocky)
    }

    /// <summary>L e R: il tipo prima o dopo, saltando quelli di cui non si ha niente (0x001AE434).</summary>
    private GearKind Beside(int by)
    {
        var kinds = Worn;
        int at = Array.IndexOf(kinds, _kind);
        for (int i = 1; i < kinds.Length; i++) if (kinds[((at + by * i) % kinds.Length + kinds.Length) % kinds.Length] is var k && Closet(k).Length > 0) return k;
        return _kind;
    }

    /// <summary>Il secondo suono di chi si cambia (0x00188BA4).</summary>
    private const int Dresses = 0x25F;
    /// <summary>
    /// Si cambia e si resta nell'elenco, con la E che si sposta (misurato). Ciò che è dell'altra parte (0x00299874) ha il nome grigio, e A suona come per tornare indietro;
    /// su ciò che si ha già indosso A tace (0x00188A7C).
    /// </summary>
    private bool Wear()
    {
        if (Picked?.Gear is not { } g) return false;
        if (!g.Suits(Story.Now.Leaning)) { _heard(BattleMenu.Leaves); return false; }
        if (!Party.Wear(g.Id)) return false;
        GD.Print($"[menu] indosso {g.Name}: PV {Party.Hero.Hp}/{Party.Hero.MaxHp}, potenza {Party.Hero.Strike.Power}");
        _lines = Closet(_kind);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Flynn si è cambiato: sul campo la figura va rivestita.</summary>
    public Action Changed { get; set; }

    // Summon

    private const int DeleteCommand = 16, Dropped = 8; // PartyPanelHelp: si legge sui posti vuoti (misurato in Pocky)
    /// <summary>Delete: nello stesso pannello si sceglie chi lasciare.</summary>
    private bool _dropping;
    private IReadOnlyDictionary<int, DialoguePage[]> _partings;

    private void ReadPartings(string folder)
    {
        string file = Path.Combine(folder, "partypanel.mbm");
        if (File.Exists(file)) _partings = Dialogue.Parse(File.ReadAllBytes(file), (code, _) => code == 0x73 ? "{demon}" : null);
    }

    /// <summary>
    /// Si chiede, e il demone se ne va: domanda e risposte sono di partypanel (NkmDelete). Quali posti il gioco lasci scegliere non è letto fino in fondo (0x001C46EC): qui
    /// tutti i demoni, in campo e in riserva.
    /// </summary>
    private bool Drop()
    {
        if (_seat == 0 || Doubled(_seat) || At(_seat) is not { } who) return false;
        Ask(new[] { _partings[0][0].Put("{demon}", who.Name) }, _partings[1][0].Text.Split('\n'), 0, answer =>
        {
            if (answer != 0 || !Story.Now.Dismiss(who)) return;
            GD.Print($"[menu] se ne va {who.Name}, restano {Demons.Length} demoni");
            if (Demons.Length == 0) { _page = Page.Stock; return; }
        }, waits: true); // la frase aspetta A, si parte da "Delete", e dopo il cursore resta dov'era, anche se il posto è vuoto (misurato in Pocky)
        return true;
    }

    /// <summary>Il primo della riserva che non è in campo.</summary>
    private static int Spare => Enumerable.Range(4, Demons.Length).FirstOrDefault(s => !Doubled(s), Demons.Length > 0 ? 4 : 0);

    /// <summary>In Status il tasto A porta a Stock, e Summon e Delete partono da chi si stava guardando (<see cref="OpenSummon"/>). Da Mido no.</summary>
    private bool CanStock => !_visiting && !_watches && _leafed == 0 && Menu(CampCommand.Main).Any(c => c is { Id: 3, Ready: true }) && Menu(CampCommand.Stock).Length > 0;
    /// <summary>Aprendo il pannello il riquadro del cursore arriva due passi dopo l'ultimo tasto della striscia (misurato in Pocky).</summary>
    private const int Shows = 12;
    private int _shows;

    /// <summary>
    /// Il cursore è uno solo per Status, Summon e Delete, e resta dov'era anche uscendo. Se lì non si può scegliere, Summon cerca nella riserva, dalla pagina in vista, e poi fra i posti in
    /// campo; Delete il contrario (0x0028AB8C, modi 4 e 15; provato in Pocky).
    /// </summary>
    private void OpenSummon(bool dropping = false)
    {
        (_page, _first, _dropping, _leafed) = (Page.Summon, -1, dropping, All);
        var (posts, stock) = (Enumerable.Range(1, 3), Enumerable.Range(4, Demons.Length));
        if (!Opens(_seat = _watched)) _seat = (dropping ? posts.Concat(stock) : stock.Where(s => s >= Grid.First(Sheet)).Concat(posts)).FirstOrDefault(Opens, 1);
        _shows = Now + Shows;

        bool Opens(int seat) => seat > 0 && (seat < 4 ? !dropping || At(seat) != null : At(seat) != null && !Doubled(seat) && (dropping || !Lies(seat)));
    }

    /// <summary>
    /// Si sceglie un demone della riserva e un posto accanto a Flynn, nell'ordine che si vuole: lo scambio è immediato. Chi è in campo e la sua voce nello
    /// Stock: torna in riserva e il posto resta vuoto. Il resto non risponde. Scelto il primo il cursore salta dall'altra parte: sulla voce di chi si è
    /// scelto, sul primo della riserva se il posto è vuoto, sul primo posto se si è partiti dalla riserva (tutto misurato in Pocky, sul campo e in battaglia).
    /// </summary>
    private bool Exchange()
    {
        if (_dropping) return Drop();
        if (_blend != null) return Blend();
        if (_first < 0)
        {
            if (_seat == 0 || Doubled(_seat) || _seat >= 4 && At(_seat) == null || Lies(_seat) || Calls(_seat)) return false;
            (_first, _echo) = (_seat, -1);
            _seat = Opposite;
            return true;
        }
        if (_first < 4 == _seat < 4 || Doubled(_seat) && !Returns(_seat) || Calls(_seat)) return false;
        int post = Math.Min(_first, _seat);
        if (post == 0 || At(Math.Max(_first, _seat)) is not { } who || Lies(Math.Max(_first, _seat))) return false;
        if (_defers) Called = (who, post - 1);
        else if (!Party.Post(who, post - 1)) return false;
        GD.Print($"[menu] in campo: {string.Join(", ", Party.Posts.Select(p => p?.Name ?? "vuoto"))}");
        (_first, _seat) = (-1, _first < 4 ? post : Spare); // partiti dalla riserva si torna al primo libero di là (misurato)
        if (_relief != null) Relieved(true);
        return true;
    }

    private const int Trades = 0x171, GoesBack = 0x172; // chi entra, chi torna in riserva (misurato)

    /// <summary>Dove salta il cursore quando si è scelto il primo.</summary>
    private int Opposite => _first >= 4 ? Calls(1) ? 2 : 1 : At(_first) is { } f ? 4 + Array.IndexOf(Demons, f) : Math.Max(4, Spare);

    /// <summary>B col primo già scelto: si torna a scegliere, col cursore su di lui; se è un demone che cambia sé stesso, si esce.</summary>
    private void Unchoose()
    {
        if (_himself) { Relieved(false); return; }
        (_seat, _first) = (_first, -1);
    }

    /// <summary>Swap l'ha chiesto un demone: può cambiare solo sé stesso, ed è già scelto.</summary>
    private bool _himself;
    /// <summary>Il posto di chi ha il turno, in Swap e in Fusion: ha una cornice ferma (0x0021308C); -1 fuori dalla battaglia.</summary>
    private int _acts = -1;

    private Action<bool> _relief;
    /// <summary>L'ha chiesto Invitation: si sceglie anche chi è caduto, che si rialza entrando.</summary>
    private bool _rouses;
    /// <summary>L'ha chiesto un'abilità: chi si è scelto entra quando parte il colpo, non subito.</summary>
    private bool _defers;
    /// <summary>Un demone che lancia Sabbatma o Invitation non può scegliere sé stesso: è spento, e A suona il no (misurato in Pocky).</summary>
    private bool Calls(int seat) => _defers && _acts > 0 && At(_acts) is { } who && At(seat) == who;
    /// <summary>Chi si è scelto con Sabbatma o Invitation, e il suo posto: se è già il suo, torna in riserva.</summary>
    public (Fighter Who, int Seat) Called { get; private set; }
    /// <summary>Chi è a terra in riserva non si schiera, né dal menu né con Swap o Sabbatma: è spento, e A non fa niente (misurato in Pocky).</summary>
    private bool Lies(int seat) => _page == Page.Summon && !_dropping && _blend == null && !_rouses && seat >= 4 && At(seat) is { Standing: false };

    /// <summary>Lo stesso pannello in battaglia, per il comando Swap: un cambio solo, poi si chiude. Dice se il cambio c'è stato.</summary>
    /// <param name="who">Chi ha chiesto Swap. Con Flynn il cursore parte dal primo dei suoi, non dalla riserva come nel menu del campo (misurato in Pocky).</param>
    /// <param name="call">Sabbatma o Invitation (che vale anche per chi è caduto): chi è scelto resta in <see cref="Called"/>.</param>
    public void Relieve(Fighter who, Action<bool> done, Skill call = null)
    {
        Open(false);
        (_relief, _defers, _rouses, Called) = (done, call != null, call is { Heal: > 0 }, default);
        OpenSummon();
        _acts = SeatOf(who);
        _seat = Calls(1) ? 2 : 1;
        if (_himself = !who.Hero && call == null) { _first = SeatOf(who); _seat = Opposite; }
    }

    private Action<Fighter> _raises;

    /// <summary>
    /// Lo stesso pannello per chi rialza un caduto in battaglia: si sceglie fra Flynn e tutti i demoni, e chi non ne ha bisogno è spento. Il demone si rialza in riserva,
    /// e per rimetterlo in campo ci vuole Swap (misurato in Pocky col Revival Bead).
    /// </summary>
    /// <param name="done">Chi si è scelto, o null se si è tornati indietro.</param>
    public void Raise(string name, Item item, Skill skill, Fighter who, Action<Fighter> done)
    {
        Open(false);
        _raises = done;
        Fill(Page.Target, new[] { new Line(name, 0, 0, false, null, item == null ? who : null, skill, item) });
        (_leafed, _had, _acts) = (All, default, SeatOf(who));
        _seat = Neediest ?? 0;
    }

    private void Raised(Fighter on)
    {
        var done = _raises;
        (_raises, _acts) = (null, -1);
        Close();
        done(on);
    }

    // Fusione a metà battaglia

    private const int FirstOfTwo = 3; // PartyPanelHelp: il primo demone, il secondo, il posto
    private List<Fighter> _blend;
    private Fighter _promised;

    /// <summary>Le frasi di Mido, in partypanel (0x001C3ED4): il posto dove mettere il figlio, chi è troppo forte, chi si ha già, chi non fa nascere niente.</summary>
    private const int WhereTo = 2, NotYet = 3, OneAlready = 4, NoMatch = 5;
    private void Tell(int text) => Ask(_partings[text], Array.Empty<string>(), 0, _ => { });

    /// <summary>Con i due scelti e la scheda confermata si sceglie il posto: i genitori portano scritto "Fuse".</summary>
    private bool _lodging;
    /// <summary>Mentre si sceglie il posto Mido spiega senza fermare nessuno. Sul 3DS sta sull'altro schermo; qui copre il pannello, e se ne va al primo tasto: è nostro.</summary>
    private bool _tells;
    /// <summary>Da quando i due si stanno fondendo; -1 se no.</summary>
    private int _melting = -1;
    private int _cradle;

    private bool Hushes()
    {
        if (!_tells) return false;
        _tells = false;
        _inquiry.Hush();
        return true;
    }

    /// <summary>
    /// Lo stesso pannello per Fusion (0x001C5A58, 0x0026CC2C): due demoni, dei suoi o della riserva, la scheda di chi nasce, poi il posto dove metterlo. B torna indietro di
    /// una scelta. Quando il posto è scelto il pannello resta finché non lo si chiude con <see cref="Fulfil"/> (misurato in Pocky).
    /// </summary>
    public void Merge(Action<bool> done)
    {
        Open(false);
        (_relief, _blend, _promised, _rouses, _defers, _lodging, _tells, _melting, _ready) = (done, new(), null, false, false, false, false, -1, false);
        (_page, _first, _seat, _dropping, _acts, _leafed, _face, _line, _over) = (Page.Summon, -1, 1, false, 0, All, 0, 0, 0);
    }

    private bool Merges => _blend != null;
    private bool Weds(int seat) => At(seat) is { } f && _blend?.Contains(f) == true;

    private bool Blend()
    {
        if (_lodging)
        {
            // Uno dei tre posti, o la voce di un genitore nello Stock: lì il figlio resta in riserva, e i posti dei due restano vuoti.
            if (_seat == 0 || _seat >= 4 && !Weds(_seat)) return false;
            (_cradle, _melting) = (_seat < 4 ? _seat - 1 : -1, Now);
            var done = _relief;
            _relief = null;
            done(true);
            return true;
        }
        if (_seat == 0 || At(_seat) is not { } who || _blend.Any(b => b.Demon == who.Demon)) return false; // la stessa razza no: suona il no
        if (_blend.Count == 1 && (_promised = Story.Now.Foretell(_blend[0], who)) == null)
        {
            GD.Print($"[menu] {_blend[0].Name} e {who.Name}: {Party.Cathedral.Judge(Party.Cathedral.Child(_blend[0].Demon, who.Demon), Story.Now.Progress)}");
            Tell(NoMatch);
            return true;
        }
        _blend.Add(who);
        if (_blend.Count == 2) Present();
        return true;
    }

    /// <summary>La scheda di chi nascerebbe, aperta sulle abilità; destra e sinistra passano ai due, L e R alle altre pagine.</summary>
    private void Present()
    {
        (_draft, _child, _lodging) = (_promised, _promised.Demon, false);
        (_page, _leafed, _face, _line, _over) = (Page.Newborn, Lore, 0, 0, 0);
    }

    /// <summary>A sulla scheda: qui il gioco dice se non si può (0x001C7078), se no si passa al posto. Il cursore resta sul secondo.</summary>
    private bool Lodge()
    {
        switch (Party.Cathedral.Judge(_child, Story.Now.Progress))
        {
            case Burroughs.Play.Refusal.TooStrong: Tell(NotYet); return true;
            case Burroughs.Play.Refusal.Owned: Tell(OneAlready); return true;
        }
        (_page, _leafed, _line, _over, _lodging) = (Page.Summon, All, 0, 0, true);
        Tell(WhereTo);
        _tells = true;
        return true;
    }

    /// <summary>I due si fondono e il pannello si chiude: chi nasce è in riserva, finché la battaglia non lo chiama.</summary>
    public (Fighter[] Parents, Fighter Child, int Seat)? Fulfil()
    {
        var (parents, seat) = (_blend.ToArray(), _cradle);
        Hushes();
        var birth = Story.Now.Merge(parents[0], parents[1], -1);
        (_blend, _promised, _lodging, _melting, _first, _acts) = (null, null, false, -1, -1, -1);
        Close();
        if (birth == null) { GD.PrintErr("[menu] fusione non riuscita"); return null; }
        GD.Print($"[menu] fusione: {parents[0].Name} + {parents[1].Name} = {birth.Child.Name} liv {birth.Child.Level}, abilità {string.Join(",", birth.Child.Skills)}");
        return (parents, birth.Child, seat);
    }

    /// <summary>B: si toglie l'ultima scelta, o si esce.</summary>
    private void Unblend()
    {
        if (_blend.Count == 0) { Relieved(false); return; }
        if (_lodging) { Present(); return; }
        _promised = null;
        _blend.RemoveAt(_blend.Count - 1);
    }

    private bool Marked(int seat) => _page == Page.Summon && (seat == _first || !_lodging && Weds(seat) || seat == _echo && _first >= 4 && At(_first) == _echoes);

    private void Relieved(bool swapped)
    {
        var done = _relief;
        (_relief, _blend, _promised, _himself, _first, _acts, _rouses, _defers) = (null, null, null, false, -1, -1, false, false);
        _lodging = false;
        Close();
        done(swapped);
    }

    // Disegno

    private void DrawCard()
    {
        var view = GetViewportRect().Size;
        float pixel = view.Y / 240;
        var hero = Party.Hero;
        var trial = _page == Page.Gear && Picked?.Gear is { } g ? Party.Trying(g.Id) : null;
        var who = _page == Page.Gear ? trial ?? hero : _page == Page.Saves ? _penned[_slot] : _promised ?? At(_seat);
        bool stands = _page is Page.Gear or Page.Saves && _figure != null;
        if (_leaving is { Gone: true }) return;
        _card.Away = _leaving?.Away ?? 0;
        if (who != null) _card.Draw(this, pixel, view.X / pixel, who, Party.RaceOf(who), Party.Lacks(who), _page == Page.Gear ? hero : null, stands: stands, kept: _page == Page.Saves, heals: Forecast(who, true).Gain);
        else _card.Frame(this, pixel, view.X / pixel);
        if (Merges && _page == Page.Summon) _card.Turn(this, pixel, view.X / pixel, _lodging ? 0 : 1 + _blend.Count, false);
        if (_page == Page.Saves && who == null) DrawNothing(view, pixel);
        if (_page is not (Page.Gear or Page.Saves)) return;
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        if (stands && who != null && _leaving is not { Stands: false }) { _figure.Wear(who.Worn.Select(g => g.Id)); _figure.Draw(this, view); }
        if (_compared < 0 || _page != Page.Gear) return;
        DrawSetTransform(new Vector2(view.X / pixel - 400, 0) * pixel, 0, new Vector2(pixel, pixel));
        _worn.Draw(this, hero, new Vector2(Math.Max(0, 160 - 80 * (int)((_time - _compared) * 30)), 0), _kind);
    }

    /// <summary>Da quando, con Y, si vede ciò che si ha indosso; negativo se non si vede. Entra da destra in tre passi e sparisce di colpo, come dal fabbro.</summary>
    private double _compared = -1;

    /// <summary>Y. Il suono è a occhio.</summary>
    public void Compare()
    {
        if (_page != Page.Gear) return;
        _compared = _compared < 0 ? _time : -1;
        _heard(BattleMenu.Shifts);
    }

    /// <summary>Ciò che si ha indosso, sopra la striscia: gli stessi ritagli della scheda, spostati (misurato).</summary>
    private void DrawWorn() => _worn.Draw(this, Party.Hero, new Vector2(-146, -70));

    /// <summary>L'elenco di Equip: in testa ciò che si ha indosso, poi nove righe (0x001AE434, 0x002841F0, 0x002DAF8C).</summary>
    private void DrawCloset()
    {
        void Part(int id, Vector2 at) => _menu.Draw(this, id, new Rect2(at + _menu.Laid(id).Position, _menu.Laid(id).Size));
        int kind = Array.IndexOf(Kinds, _kind);
        bool blade = _kind is GearKind.Sword or GearKind.Bullets, gun = _kind == GearKind.Gun, cloth = !blade && !gun;
        // Gruppi 4 e 5: fondo, testata arancione, righe.
        foreach (int k in new[] { 285, 286, 313 }) Part(k, Vector2.Zero);
        if (cloth) { Part(582, Vector2.Zero); Part(583, Vector2.Zero); }
        for (int k = 289; k <= 296; k++) Part(k, Vector2.Zero);
        for (int k = 299; k <= 308; k++) Part(k, Vector2.Zero);
        foreach (int k in new[] { 309, 314, 315, Titles[kind], 573, 581 }) Part(k, Vector2.Zero);
        foreach (int k in blade ? new[] { 574, 576 } : gun ? new[] { 575, 577, 578 } : new[] { 579, 580 }) Part(k, Vector2.Zero);
        if (Beside(-1) is var before && before != _kind) { Part(557, Vector2.Zero); Part(559 + Array.IndexOf(Kinds, before), Vector2.Zero); }
        if (Beside(1) is var after && after != _kind) { Part(558, Vector2.Zero); Part(566 + Array.IndexOf(Kinds, after), Vector2.Zero); }
        if (_lines.Length > GearShown)
        {
            Part(344, Vector2.Zero);
            var rod = _menu.Laid(346);
            _menu.Draw(this, 345, new Rect2(rod.Position + new Vector2(0, rod.Size.Y * _top / _lines.Length), new Vector2(rod.Size.X, rod.Size.Y * GearShown / _lines.Length)));
            Part(340, Vector2.Zero);
            Part(341, Vector2.Zero);
        }
        var on = On(_kind);
        if (on != null && _lines.FirstOrDefault(l => l.Gear.Id == on.Id) is { } worn) Row(worn, _menu.Place(Rows).Position, lit: false);
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < GearShown && _top + i < _lines.Length; i++)
            {
                bool lit = _top + i == _row && _sorting == null;
                if (pass == 0) Tappable(Touchable.Line, _top + i, _menu.Place(Rows + FirstGearRow + i));
                if (lit == (pass == 1)) Row(_lines[_top + i], _menu.Place((lit ? LitRows : Rows) + FirstGearRow + i).Position, lit);
            }

        void Row(Line line, Vector2 at, bool lit)
        {
            var g = line.Gear;
            if (lit) DrawLit(at);
            var ink = lit ? Colors.White : Ink;
            // I posti di spade, pistole e vestiti: tre serie uguali, riga normale e riga scelta.
            int first = (blade, gun, lit) switch { (true, _, false) => 584, (true, _, true) => 598, (_, true, false) => 613, (_, true, true) => 625, (_, _, false) => 638, _ => 652 };
            if (lit) Part(first++, at);
            var icon = at + _menu.Place(first).Position;
            _icons.Draw(this, line.Sign, icon);
            if (g.Id == on?.Id) _icons.Draw(this, WornSign, icon + new Vector2(0, 1)); // 0x002BE548
            (lit ? _text : _small).Draw(this, line.Name, at + _menu.Place(first + 1).Position, line.Grey ? Grey : ink);
            int next = first + 2;
            if (cloth)
            {
                Digits(g.Hp, next, 5, at, Tone(g.Hp, on?.Hp ?? 0));
                Digits(g.Mp, next + 5, 5, at, Tone(g.Mp, on?.Mp ?? 0));
                Digits(line.Number, next + 10, 2, at, ink);
                return;
            }
            Digits(g.Strike.Power, next, 4, at, Tone(g.Strike.Power, on?.Strike.Power ?? 0));
            string sort = gun ? g.Aim switch { 1 => "All", 6 => "Multi", _ => "Single" } : g.Strike.Element == 17 ? "Almighty" : Sorts.ElementAtOrDefault(g.Strike.Element) ?? "";
            (lit ? _text : _small).Draw(this, sort, at + _menu.Place(next + 4).Position, ink);
            if (gun)
            {
                string shots = g.Strike.MinHits == g.Strike.MaxHits ? $"{g.Strike.MaxHits}" : $"{g.Strike.MinHits}-{g.Strike.MaxHits}";
                (lit ? _text : _small).Draw(this, shots, at + _menu.Place(next + 7).Position, ink);
                Digits(line.Number, next + 8, 2, at, ink);
                return;
            }
            if (g.Strike.Ailment > 0 && g.Strike.Ailment < Ails.Length) _icons.Draw(this, Ails[g.Strike.Ailment], at + _menu.Place(next + 5).Position + new Vector2(24, 0));
            Digits(line.Number, next + 10, 2, at, ink);

            Color Tone(int value, int was) => value == was ? ink : value < was ? Worse : lit ? LitBetter : Better;
        }
        void Digits(int value, int place, int places, Vector2 at, Color ink)
        {
            for (int k = 0; k < places && (k == 0 || value > 0); k++, value /= 10) _numbers.Draw(this, value % 10, at + _menu.Place(place + k).Position, ink);
        }
    }
}
