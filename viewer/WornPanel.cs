using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Ciò che Flynn ha indosso, "Weapon" e "Armor": ritagli 148-168 di tex/status. Dal fabbro e in Equip sta dov'è nel foglio e lo apre Y; è verde il pezzo che
/// si sta cambiando, ma dal fabbro sempre la spada, qualunque elenco si guardi (visto in Pocky). Nel menu sta anche sopra la striscia dei pezzi.
/// </summary>
public sealed class WornPanel
{
    /// <summary>Da quando si hanno pistola e proiettili.</summary>
    private const int Armed = 0x410;
    private static readonly int[] Plain = { 154, 155, 156 }, Green = { 157, 158, 159 };
    private static readonly Color Ink = new(0x161111FF);
    private readonly SpriteSheet _status, _icons;
    private readonly GameText _small;
    private readonly IReadOnlyDictionary<int, Thing> _things;

    public WornPanel(SpriteSheet status, SpriteSheet icons, GameText small, IReadOnlyDictionary<int, Thing> things) => (_status, _icons, _small, _things) = (status, icons, small, things);

    public void Draw(CanvasItem on, Fighter who, Vector2 by, GearKind? green = null)
    {
        void Part(int id, Vector2 at) => _status.Draw(on, id, new Rect2(at + _status.Laid(id).Position, _status.Laid(id).Size));
        void Piece(GearKind kind, int place)
        {
            var at = _status.Place(place).Position + by;
            foreach (int id in kind == green ? Green : Plain) Part(id, at);
            if (who?.Worn.FirstOrDefault(g => g.Kind == kind) is not { } g) return;
            _icons.Draw(on, LootPanel.IconOf(_things[g.Id]), at + _status.Place(160).Position);
            _small.Draw(on, g.Name, at + _status.Place(161).Position, Ink);
        }
        foreach (int id in new[] { 150, 149, 148 }) Part(id, by);
        Piece(GearKind.Sword, 162);
        if (Story.Flags.Contains(Armed)) { Piece(GearKind.Gun, 163); Piece(GearKind.Bullets, 164); }
        foreach (int id in new[] { 153, 152, 151 }) Part(id, by);
        foreach (var (kind, place) in new[] { (GearKind.Head, 165), (GearKind.Body, 166), (GearKind.Legs, 167), (GearKind.Accessory, 168) }) Piece(kind, place);
    }
}
