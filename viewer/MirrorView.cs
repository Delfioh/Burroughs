using System.IO;
using System.Linq;
using Burroughs.Events;
using Burroughs.Formats;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// La scheda di Flynn dal fabbro (<see cref="FittingRoom"/>), fra la stanza e i messaggi: il velo e le due fasce, i numeri come diventerebbero con ciò che si guarda,
/// lui in piedi col pezzo addosso, e a richiesta ciò che ha indosso adesso. I pezzi della scheda stanno dove Pocky li mette su uno schermo solo (`equip`).
/// </summary>
public partial class MirrorView : Control
{
    private readonly ShopView _shop;
    private readonly StatusSheet _card;
    private readonly WornPanel _worn;
    private readonly Mannequin _figure;

    public MirrorView() { }

    public MirrorView(string all, ShopView shop)
    {
        string folder = Path.Combine(all, "interfaccia");
        (_shop, _card, MouseFilter, TextureFilter) = (shop, new StatusSheet(folder), MouseFilterEnum.Ignore, TextureFilterEnum.Nearest);
        var things = Thing.ReadAll(TbcrFile.Parse(File.ReadAllBytes(Path.Combine(all, "battaglia", "tabelle", "ItemTable.tbb"))));
        _worn = new WornPanel(new SpriteSheet(Path.Combine(folder, "status")), new SpriteSheet(Path.Combine(folder, "icon")), new GameText(Path.Combine(folder, "caratteri", "rodin_12_12.bcfnt")), things);
        if (Mannequin.Has(all)) AddChild(_figure = new Mannequin(all));
    }

    public override void _Process(double delta) => QueueRedraw();

    /// <summary>Start: cambia posa, qui senza suono (0x002978D4).</summary>
    public void Strike() { if (Mannequin.Poses) _figure?.Next(); }

    public override void _Draw()
    {
        if (_shop?.Counter is not { Room: { } room } c || Party.Hero is not { } hero) return;
        var view = GetViewportRect().Size;
        float pixel = view.Y / 240, wide = view.X / pixel;
        _card.Frame(this, pixel, wide, room);
        var trial = (c.Picked is { } p ? Party.Trying(p.What.Id) : null) ?? hero;
        if (room.Figure && _figure != null)
        {
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            _figure.Wear(trial.Worn.Select(g => g.Id));
            _figure.Draw(this, view);
        }
        _card.Draw(this, pixel, wide, trial, Party.RaceOf(trial), Party.Lacks(trial), hero, room);
        if (!room.Worn) return;
        DrawSetTransform(new Vector2(wide - 400, 0) * pixel, 0, new Vector2(pixel, pixel));
        _worn.Draw(this, hero, new Vector2(room.Beside, 0), GearKind.Sword);
    }
}
