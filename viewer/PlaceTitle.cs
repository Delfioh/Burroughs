using System;
using Godot;
using Burroughs.Battle;

namespace Burroughs.Viewer;

/// <summary>
/// Il nome del luogo in alto a sinistra (0x0021EE14): la barra nera con la riga arancione entra in dieci passi, resta mentre si carica, e cinquanta passi dopo che la luce ha cominciato a tornare
/// se ne va in altri dieci da dov'è entrata.
/// </summary>
public partial class PlaceTitle : Control
{
    private const int Slides = 10, Stride = 40, Stays = 50;
    private readonly GameText _text;
    private string _name;
    private float _time, _dismissed, _after, _stays;

    public PlaceTitle() { }
    public PlaceTitle(GameText text) => (_text, MouseFilter) = (text, MouseFilterEnum.Ignore);

    /// <param name="after">Quanti passi di luce passano prima che il gioco lo congedi.</param>
    /// <param name="stays">Per quanti passi resta fermo dopo il congedo.</param>
    /// <param name="there">Entrato mentre era ancora tutto nero: si vede già al suo posto.</param>
    public void Announce(string name, int after = 0, int stays = Stays, bool there = false)
    {
        // Senza nome non si annuncia niente: resterebbe la barra da sola.
        (_name, _time, _dismissed, _after, _stays) = (string.IsNullOrWhiteSpace(name) ? null : name, there ? Slides : 0, 0, after, stays);
        QueueRedraw();
    }

    /// <param name="lit">La luce sta tornando, o c'è già.</param>
    public void Advance(double steps, bool lit)
    {
        if (_name == null) return;
        _time += (float)steps;
        if (lit) _dismissed += (float)steps;
        if (_dismissed > _after + _stays + Slides) _name = null;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_name == null || _text == null) return;
        float zoom = GetViewportRect().Size.Y / 240, x = Math.Min(0, Math.Min(_time - Slides, _after + _stays - _dismissed) * Stride);
        DrawSetTransform(Vector2.Zero, 0, new Vector2(zoom, zoom));
        TitleStrip.Draw(this, _text, _name, x, 1, 1);
    }
}
