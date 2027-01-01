using System;

namespace Burroughs.Events;

/// <summary>
/// Come si muove il cursore nel pannello di Party e Stock: quattro posti accanto a Flynn compreso, poi tutti quelli dello Stock, anche vuoti. A grandezza normale lo Stock sta in pagine da dodici posti
/// (0x00293A84), e si gira pagina uscendo di lato (0x0026D080), restando alla stessa altezza; rimpicciolito sta tutto insieme. L'ultima fila può essere corta: chi ci arriva da una colonna che non
/// ha si ferma sull'ultimo posto. Misurato in Pocky con ventidue posti.
/// </summary>
/// <param name="Capacity">I posti dello Stock.</param>
/// <param name="Small">Se il pannello è rimpicciolito.</param>
public readonly record struct SquadGrid(int Capacity, bool Small)
{
    public const int Beside = 4, PageSize = 12;
    /// <summary>In quanti passi le caselle vanno al posto nuovo quando il pannello cambia misura (0x002939A4).</summary>
    public const int Slides = 8;

    public int Pages => Small ? 1 : Math.Max(1, (Capacity + PageSize - 1) / PageSize);
    /// <summary>Quanti posti dello Stock si vedono in quella pagina.</summary>
    public int Shown(int page) => Small ? Capacity : Math.Clamp(Capacity - page * PageSize, 0, PageSize);
    /// <summary>Il primo posto dello Stock in quella pagina.</summary>
    public int First(int page) => Beside + (Small ? 0 : page * PageSize);
    /// <summary>In che pagina sta un posto; accanto a Flynn vale quella che si vedeva.</summary>
    public int PageOf(int seat, int now) => Math.Clamp(Small ? 0 : seat < Beside ? now : (seat - Beside) / PageSize, 0, Pages - 1);

    /// <param name="reach">Dove adesso si può andare: gli altri posti si saltano.</param>
    /// <returns>Il posto nuovo e se si è girata pagina; quello di prima se non ci si è mossi.</returns>
    public (int Seat, bool Turned) Step(int seat, int page, int across, int down, Func<int, bool> reach)
    {
        int first = First(page), shown = Shown(page), rows = 1 + (shown + 3) / 4, to = seat;
        int x = seat < Beside ? seat : (seat - first) % 4, y = seat < Beside ? 0 : 1 + (seat - first) / 4;
        int Wide(int row) => row == 0 ? 4 : Math.Min(4, shown - (row - 1) * 4);

        if (across != 0 && y > 0 && Pages > 1 && !Rolling.Held && x == (across < 0 ? 0 : Wide(y) - 1))
        {
            int other = (page + across + Pages) % Pages;
            to = First(other) + Math.Min(seat - first, Shown(other) - 1);
            return reach(to) ? (to, true) : (seat, false);
        }
        for (int i = 0; i < 4 * rows; i++)
        {
            if (across != 0) x = Rolling.Turn(x, across, Wide(y));
            else y = Rolling.Turn(y, down, rows);
            to = y == 0 ? x : first + (y - 1) * 4 + Math.Min(x, Wide(y) - 1);
            if (to == seat || reach(to)) return (to, false);
        }
        return (seat, false);
    }
}
