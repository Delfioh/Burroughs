using System;
using System.IO;
using System.Linq;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>Come si chiamano i luoghi: il nome della mappa e quello della zona.</summary>
internal sealed class PlaceTitles
{
    /// <summary>La città di Mikado: le sue schermate vanno da 200 a 299 e il gioco le chiama tutte così (0x00214E24).</summary>
    private const int Mikado = 203;

    private readonly ZoneName[] _zones = Array.Empty<ZoneName>();
    private readonly TbcrFile _maps;

    /// <param name="folder">La cartella "luoghi".</param>
    public PlaceTitles(string folder)
    {
        string zones = Path.Combine(folder, "zone.txt"), maps = Path.Combine(folder, "MapSystemTable.tbb");
        if (GameFiles.Exists(zones)) using (var file = new StreamReader(GameFiles.At(zones))) _zones = ZoneName.Load(file).ToArray();
        string domains = Path.Combine(folder, "dominii.txt");
        if (GameFiles.Exists(domains)) using (var file = new StreamReader(GameFiles.At(domains))) _domains = DomainNames.Load(file);
        if (GameFiles.Exists(maps)) _maps = TbcrFile.Parse(GameFiles.ReadAllBytes(maps));
    }

    public ZoneName Zone(int map, int part) => _zones.FirstOrDefault(n => n.Map == map && n.Part == part);
    /// <summary>Un mondo intero non ha zone: vale solo il nome della mappa. "???" solo nei mondi in rovina: un posto che il Guanto non ha esaminato il suo nome ce l'ha (0x00250B4C).</summary>
    public string Of(int map, int part) =>
        Story.Underway && Survey.Nameless(map, Story.Flags.Contains) ? Survey.Hidden
        : map == ZoneName.Domains || Inside.ContainsKey((map, part)) ? Numbered(map == ZoneName.Domains ? part : Inside[(map, part)]) : Known(map, part);

    /// <summary>Le zone che si chiamano come il Dominio che ci sta dentro, o con un nome loro (0x00250D00).</summary>
    private static readonly System.Collections.Generic.Dictionary<(int, int), int> Inside = new()
    {
        [(10, 11)] = 1, [(4, 6)] = 2, [(1, 15)] = 3, [(4, 7)] = 4, [(19, 14)] = 5, [(27, 3)] = 6, [(28, 3)] = 7, [(32, 4)] = 8, [(33, 4)] = 9, [(34, 3)] = 10,
    };
    private readonly DomainNames _domains;
    private string Numbered(int maze) => _domains?.Numbered.ElementAtOrDefault(maze) ?? Known(ZoneName.Domains, 1);
    public string Stray(int name) => _domains?.Stray.ElementAtOrDefault(name) ?? Known(ZoneName.Domains, 1);

    private string Known(int map, int part) => map is > WorldRegion.Tokyo and <= WorldRegion.Last ? _maps == null ? "" : PlaceNames.Of(_maps, map) : $"{(_maps == null ? null : PlaceNames.Of(_maps, map))} {Zone(map, part)?.Name}".Trim();
    /// <summary>Si arriva su una mappa: il gioco ne alza le bandiere (0x0021BB08).</summary>
    public void Reach(int map, int maze) => Story.Now.Reach(map, maze, _maps);
    /// <summary>Ogni quanti minuti i luoghi della mappa si riempiono di nuovo.</summary>
    public int Minutes(int map) => _maps == null ? 20 : PlaceNames.Minutes(_maps, map);
    /// <summary>Come si chiama il posto di un salvataggio (0x00250B4C, terzo argomento 2): i Dominii col loro nome.</summary>
    public string Of(SavedGame game) => game.Place is not { } place ? "" : place.Town != null ? Known(Mikado, 0)
        : place.Map != ZoneName.Domains ? Known(place.Map, place.Part) : place.Part == 0 && game.Den is { } den ? Stray(den.Name) : Numbered(place.Part);
}
