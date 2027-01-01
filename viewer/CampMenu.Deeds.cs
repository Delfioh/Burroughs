using System;
using System.IO;
using System.Linq;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;
using Godot;

namespace Burroughs.Viewer;

/// <summary>The Play Log: the game's tallies, five at a time, the name above and the value below on the right (0x00194A08). Those still at zero are not there.</summary>
public partial class CampMenu
{
    private const int LogCommand = 41, DeedsShown = 5;

    private SpriteSheet _deedSheet;
    private PlayLogLine[] _logged = Array.Empty<PlayLogLine>();
    private (string Name, string Value)[] _deeds = Array.Empty<(string, string)>();

    private void LoadDeeds(string folder)
    {
        if (Directory.Exists(Path.Combine(folder, "playlog"))) _deedSheet = new SpriteSheet(Path.Combine(folder, "playlog"));
        string file = Path.Combine(folder, "PlayLogTable.tbb");
        if (File.Exists(file)) _logged = PlayLogLine.ReadAll(TbcrFile.Parse(File.ReadAllBytes(file))).ToArray();
    }

    private void OpenDeeds()
    {
        _deeds = PlayLogLine.Shown(_logged, Story.Now.Deeds, Story.Seconds).Select(l => (l.Line.Name, l.Value)).ToArray();
        (_page, _row, _top, _entered, _left) = (Page.Deeds, 0, 0, Now, -1);
    }

    /// <returns>Whether the list moved.</returns>
    private bool MoveDeeds(int by)
    {
        return by != 0 && Rolling.Roll(ref _row, ref _top, by, _deeds.Length, DeedsShown);
    }

    // The rows come in from the right one after the other, one step apart, and input counts once the last has arrived; with B they leave together to the left (0x00195044)
    private int _entered, _left = -1;
    private bool Settled => _page != Page.Deeds || _left < 0 && Now - _entered >= DeedsShown - 1 + StageChoice.Opens;
    private int Off(int i) => _left >= 0 ? -80 * (Now - _left) : Now - _entered < i ? StageChoice.Comes[0] : StageChoice.Comes[Math.Min(Now - _entered - i, StageChoice.Opens)];
    private void StepDeeds() { if (_page == Page.Deeds && _left >= 0 && Now - _left >= 4) _page = Page.Burroughs; }

    // Clips of "playlog": the title with its backgrounds (group 0), the frame of a row (group 1), the name and value places, and the five rows; on the right the rod and arrows
    private const int NameSpot = 19, ValueSpot = 20, FirstDeed = 21, RodBack = 7, Rod = 8;
    private static readonly Color DeedName = new(0xE09800FF);

    /// <summary>All with the game's clips (0x00194A08); the rod and arrows arrive with the last row, and only if there is something to scroll.</summary>
    private void DrawDeeds()
    {
        if (_deedSheet == null) return;
        foreach (int k in new[] { 0, 1, 2 }) _deedSheet.Draw(this, k, Vector2.Zero);
        for (int i = 0; i < DeedsShown && _top + i < _deeds.Length; i++)
        {
            var (name, value) = _deeds[_top + i];
            var at = _deedSheet.Place(FirstDeed + i).Position + new Vector2(Off(i), 0);
            for (int k = 10; k <= 18; k++) _deedSheet.Draw(this, k, at);
            _small.Draw(this, name, at + _deedSheet.Place(NameSpot).Position, DeedName);
            var spot = _deedSheet.Place(ValueSpot);
            _small.Draw(this, value, at + spot.Position + new Vector2(spot.Size.X - _small.Width(value), 0), Colors.Black);
        }
        if (_deeds.Length <= DeedsShown || !Settled) return;
        _deedSheet.Draw(this, RodBack, Vector2.Zero);
        var rod = _deedSheet.Place(Rod);
        float part = rod.Size.Y * DeedsShown / _deeds.Length;
        _deedSheet.Draw(this, Rod, new Rect2(rod.Position + new Vector2(0, (rod.Size.Y - part) * _top / (_deeds.Length - DeedsShown)), rod.Size.X, part));
        foreach (int k in new[] { 3, 4 }) _deedSheet.Draw(this, k, Vector2.Zero);
    }
}
