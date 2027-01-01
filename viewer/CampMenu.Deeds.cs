using System;
using System.IO;
using System.Linq;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;
using Godot;

namespace Burroughs.Viewer;

/// <summary>Il Play Log: i conti della partita, cinque alla volta, il nome sopra e il valore sotto a destra (0x00194A08). Quelli ancora a zero non ci sono.</summary>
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

    /// <returns>Se l'elenco si è mosso.</returns>
    private bool MoveDeeds(int by)
    {
        return by != 0 && Rolling.Roll(ref _row, ref _top, by, _deeds.Length, DeedsShown);
    }

    // Le righe entrano da destra una dopo l'altra, un passo di distanza, e i tasti contano quando è arrivata l'ultima; con B escono insieme a sinistra (0x00195044)
    private int _entered, _left = -1;
    private bool Settled => _page != Page.Deeds || _left < 0 && Now - _entered >= DeedsShown - 1 + StageChoice.Opens;
    private int Off(int i) => _left >= 0 ? -80 * (Now - _left) : Now - _entered < i ? StageChoice.Comes[0] : StageChoice.Comes[Math.Min(Now - _entered - i, StageChoice.Opens)];
    private void StepDeeds() { if (_page == Page.Deeds && _left >= 0 && Now - _left >= 4) _page = Page.Burroughs; }

    // Ritagli di "playlog": il titolo coi suoi fondi (gruppo 0), la cornice di una riga (gruppo 1), i posti di nome e valore, e le cinque righe; a destra asta e frecce
    private const int NameSpot = 19, ValueSpot = 20, FirstDeed = 21, RodBack = 7, Rod = 8;
    private static readonly Color DeedName = new(0xE09800FF);

    /// <summary>Tutto coi ritagli del gioco (0x00194A08); asta e frecce arrivano con l'ultima riga, e solo se c'è da scorrere.</summary>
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
