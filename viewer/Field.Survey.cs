using Burroughs.Field;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>Arrivati in un luogo mai visto, il Guanto lo esamina da sé (stato 0x41 di 0x001B7E78): finché non ha finito il luogo non ha nome e la musica è quella dell'ignoto.</summary>
public partial class Field
{
    private int _survey = -1;
    private bool Studying => _survey >= 0;
    private bool Unknown => Story.Underway && _maze == null && Survey.Unknown(_map, Story.Now.Surveyed);

    private bool Study()
    {
        if (!Story.Underway || _director == null || _maze != null || Wide || !Survey.Due(_map, Story.Now.Surveyed, Raised)) return false;
        if ((Viewer.Argument("senza") ?? "").Contains("esame")) return false; // per i confronti
        _director.Stage.Leave();
        _survey = 0;
        return true;
    }

    private void Research()
    {
        _director.Step();
        bool done = _director.Stage.Examine(_survey++);
        Examine(_director.Stage.Scan);
        if (_director.Stage.Pose is { } pose) _figure.Take(pose.Number, pose.Blend); else _figure.Walk(false);
        if (!done) return;
        _survey = -1;
        _director.Stage.Leave();
        Known();
        if (!Summon()) Trigger(_walker.Body);
        Remember();
    }

    /// <summary>
    /// The point that started the script. On changing area the game empties its points and forgets this one (0x002819F8), so a script that has taken Flynn elsewhere
    /// does not move him back anywhere.
    /// </summary>
    private Doorway? _trodden;

    /// <summary>Chi fa partire l'esame camminando torna sul punto, con la telecamera alle spalle (0x001BD6A8). Solo nei luoghi che aspettano uno script (0x002705F4).</summary>
    private void Straighten()
    {
        if (_trodden is not { } door || Survey.Of(_map) != Survey.How.Told || !Doorways.Astray(door, _map, _walker.Shown, _walker.Facing)) return;
        _walker.Carry(door.At, Doorways.Stance(door));
        _eye = new FieldCamera(_ground, _walker, _walker.Facing, Story.Now.Zoom);
        Godot.GD.Print($"rimesso al suo posto: {_walker.Shown}, girato a {_walker.Facing}");
    }

    /// <summary>Un Dominio esaminato vale per la voce 41, non per la mappa 24 (0x001BD774).</summary>
    private const int FirstDomain = 41;

    private void Known()
    {
        if (Story.Now.Surveyed.Add(_map == ZoneName.Domains ? FirstDomain : _map)) Godot.GD.Print($"luogo esaminato: {_map}");
        Tune();
    }

    /// <summary>Come si chiama qui. I Dominii hanno un nome per ciascuno (0x00250B4C).</summary>
    private string NameHere => _den != null ? _titles.Stray(_den.Name) : _titles.Of(_map, _zone);
}
