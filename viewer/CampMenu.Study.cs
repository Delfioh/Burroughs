using System;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Burroughs.Play;
using Godot;

namespace Burroughs.Viewer;

/// <summary>Le due voci di Status: la squadra, e Analyze, che con l'App Demon Analyze fa rileggere i nemici che si conoscono.</summary>
/// <remarks>Le funzioni del gioco: 0x003A9200 l'apertura, 0x003A8CC0 chi c'è, 0x003A9660 e 0x003AA014 il disegno, 0x003A9AD8 i tasti. Provato in Pocky.</remarks>
public partial class CampMenu
{
    private const int AnalyzeCommand = 25;
    // Ritagli di "commandmenu": il titolo, le scritte e le colonne; poi i posti della riga normale e di quella scelta
    private const int StudyTitle = 433, StudyMark = 443, LitStudyMark = 457;
    private static readonly Color LitHp = new(0xFBEB39FF), LitMp = new(0x6BBB2CFF);

    private int _view;
    private Fighter[] _studied = Array.Empty<Fighter>();

    private void OpenStatus() => (_page, _seat, _visiting, _leafed, _shows) = (Page.Status, Reachable(_watched) ? _watched : 0, false, 0, Now + Shows);

    private void OpenStudy()
    {
        _studied = Story.Now.Analyzed();
        (_page, _row, _top, _leafed, _line, _over) = (Page.Study, 0, 0, All, 0, 0);
    }

    private static StatusSheet.Foe Studied(Fighter who) => new(Party.PortraitOf(who), true, Measured: true);

    private void DrawStudied(Vector2 view, float pixel)
    {
        if (Faced is { } who) _card.Draw(this, pixel, view.X / pixel, who, Foe?.Race ?? Party.RaceOf(who), 0, foe: Foe?.Look ?? Studied(who));
        else _card.Frame(this, pixel, view.X / pixel);
    }

    /// <summary>La razza sta in mezzo alla sua colonna, e sulla riga scelta è col carattere grande (0x0022DD28).</summary>
    private void DrawRace(int demon, int place, Vector2 at, bool lit, Color ink)
    {
        var (font, race, box) = (lit ? _text : _small, Party.RaceNamed(demon), _menu.Laid(place));
        font.Draw(this, race, at + _menu.Place(place).Position + new Vector2((int)box.Size.X / 2 - (int)font.Width(race) / 2, 0), ink);
    }

    private void DrawStudy()
    {
        ListPaper();
        Headed(_studied.Length);
        for (int k = StudyTitle + 6; k < StudyMark; k++) _menu.Draw(this, k, Vector2.Zero);
        for (int k = StudyTitle; k < StudyTitle + 6; k++) _menu.Draw(this, k, Vector2.Zero);
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < RowsShown && _top + i < _studied.Length; i++)
            {
                bool lit = _top + i == _row && _sorting == null;
                if (lit != (pass == 1)) continue;
                Tappable(Touchable.Line, _top + i, _menu.Place(Rows + 1 + i));
                var at = _menu.Place((lit ? LitRows : Rows) + 1 + i).Position;
                if (lit) DrawLit(at);
                var f = _studied[_top + i];
                int first = lit ? LitStudyMark : StudyMark;
                var ink = lit ? Colors.White : Ink;
                DrawFace(false, f.Demon, true, at + _menu.Place(first + 1).Position);
                Count(f.Level, first + 2, 2, at);
                DrawRace(f.Demon, first + 4, at, lit, lit ? ink : Earth);
                (lit ? _text : _small).Draw(this, f.Name, at + _menu.Place(first + 5).Position, ink);
                Count(f.MaxHp, first + 6, 4, at, lit ? LitHp : null);
                Count(f.MaxMp, first + 10, 4, at, lit ? LitMp : null);
                if (Mine(f.Demon) != null) _menu.Draw(this, first, at); // è con noi
            }
        if (_sorting != null) _sort.Draw(this, _sorting, _keys.Place(0).Position.Y);
    }
}
