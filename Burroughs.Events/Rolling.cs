using System;

namespace Burroughs.Events;

/// <summary>
/// Come si muove il cursore in un elenco: una regola sola per tutto il gioco (0x001FF3C4, preparata da 0x0029FAE8). L'elenco scorre quando il cursore sta per toccare l'ultima riga in vista,
/// non quando ne esce: finché c'è altro, una riga oltre si vede sempre. Misurato in Pocky sulle abilità e sul Play Log.
/// </summary>
public static class Rolling
{
    private const int Margin = 1;

    /// <summary>
    /// Un tasto tenuto si ripete dopo otto passi e poi ogni due (0x002B902C, con 7 e 2 scritti da 0x00104DCC e 0x00103EF8; letto: in Pocky quel contatore resta fermo).
    /// </summary>
    public const int Waits = 8, Every = 2;

    /// <summary>Il tasto che si sta leggendo è una ripetizione: ai due capi ci si ferma invece di girare.</summary>
    public static bool Held { get => _held; set => _held = value; }
    [ThreadStatic] private static bool _held;

    /// <summary>Se dopo questo passo tocca una ripetizione.</summary>
    /// <param name="steps">Da quanti passi il tasto è giù; quello in cui si preme è lo zero.</param>
    public static bool Repeats(int steps) => steps >= Waits && (steps - Waits) % Every == 0;

    /// <summary>In un elenco che si vede tutto.</summary>
    public static int Turn(int now, int by, int many) => Held ? Math.Clamp(now + by, 0, Math.Max(0, many - 1)) : (now + by + many) % many;

    /// <summary>Il prossimo posto occupato, saltando i vuoti; se di là non c'è nessuno si resta. Tenendo premuto ai capi ci si ferma, e il capo può essere vuoto.</summary>
    public static int Next(int now, int by, int many, Func<int, bool> taken)
    {
        for (int at = now, i = 0; i < many; i++) if (taken(at = Turn(at, by, many))) return at;
        return now;
    }

    /// <summary>Una riga in su o in giù.</summary>
    /// <param name="row">Quale voce, contando dalla prima dell'elenco.</param>
    /// <param name="top">La prima in vista.</param>
    public static (int Row, int Top) Step(int row, int top, int by, int many, int shown)
    {
        if (many <= 0) return (0, 0);
        int next = row + by, last = Math.Max(0, many - shown);
        if (next < 0 || next >= many) return Held ? (row, top) : next < 0 ? (many - 1, last) : (0, 0);
        int at = next - top;
        if (by > 0 && at >= Math.Max(1, shown - Margin) && top < last) top++;
        if (by < 0 && at < Margin && top > 0) top--;
        return (next, top);
    }

    /// <summary>Il Play Log non mostra il cursore, ma ce l'ha: si preme finché l'elenco non si muove o il cursore non è a un capo (0x00195260). Per questo in fondo un colpo va a vuoto.</summary>
    /// <returns>Se l'elenco si è mosso.</returns>
    public static bool Roll(ref int row, ref int top, int by, int many, int shown)
    {
        int before = top;
        do (row, top) = Step(row, top, by, many, shown);
        while (many > shown && top == before && row != 0 && row != many - 1);
        return top != before;
    }

    /// <summary>
    /// Destra e sinistra in un elenco: scorre di una pagina e il cursore resta alla stessa altezza; se da quella parte non c'è più niente da scorrere, va in fondo o in
    /// cima (0x001FF3C4). Misurato in Pocky sulle abilità (dodici voci, undici in vista) e sugli incarichi (ventidue, dieci in vista: 0, 10, 12 e poi l'ultima riga).
    /// </summary>
    public static (int Row, int Top) Leaf(int row, int top, int across, int many, int shown)
    {
        int last = Math.Max(0, many - shown), to = Math.Clamp(top + across * shown, 0, last);
        return to != top ? (row + to - top, to) : (across > 0 ? many - 1 : 0, top);
    }
}
