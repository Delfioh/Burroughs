using System;

namespace Burroughs.Events;

/// <summary>
/// La griglia che copre la scena dietro il menu del campo (0x00108840): il fondo scurisce, poi ventiquattro caselle crescono dal loro centro, da in basso a sinistra a in alto a destra.
/// Chiudendo spariscono nello stesso ordine, di colpo, e per ultimo il fondo (0x00275E58). Dopo l'ultima casella passerebbe una luce azzurra (gruppo 10, moti a 0x00104378), ma i suoi
/// ritagli hanno opacità zero e in Pocky non cambia un pixel: non la disegniamo.
/// </summary>
public sealed class Curtain
{
    /// <summary>A che passo comincia ogni casella (0x00108A78), e quale dei due disegni usa (0x0027601C).</summary>
    public static readonly int[] Turns = { 1, 2, 2, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 6, 6, 6, 6, 7, 7, 7, 8, 8, 9 }, Looks = { 0, 1, 1, 0, 0, 0, 1, 1, 1, 1, 0, 0, 0, 0, 1, 1, 1, 1, 0, 0, 0, 1, 1, 0 };
    /// <summary>In quanti passi il fondo si accende, e in quanti cresce una casella (le due tabelle di 0x00104378).</summary>
    private const int Darkens = 4, Grows = 8;
    private int _step, _grown;

    public bool Open { get; private set; }
    /// <summary>Se c'è ancora qualcosa da disegnare.</summary>
    public bool Drawn => Open || _step < Turns[^1] + Darkens - 1;
    /// <summary>Il passo in cui parte la prima casella: lì suona (0x00108A0C).</summary>
    public bool Rings => Open && _step == Darkens + 1;
    /// <summary>Se tutte le caselle sono cresciute.</summary>
    public bool Settled => Open && _step >= Darkens + Turns[^1] + Grows - 1;

    public Curtain() => _step = int.MaxValue / 2;

    public void Rise() => (Open, _step) = (true, 0);

    public void Fall() => (Open, _step, _grown) = (false, 0, _step);

    public void Step() { if (_step < int.MaxValue / 2) _step++; }

    public float Shade => Open ? Math.Min(1, _step / (float)Darkens) : Math.Clamp(1 - (_step - Turns[^1] + 1) / (float)Darkens, 0, 1);

    /// <summary>Quanto è cresciuta una casella: 0 non si vede.</summary>
    public float Tile(int index) => Open ? Size(index, _step) : _step >= Turns[index] ? 0 : Size(index, _grown);

    private static float Size(int index, int step) => Math.Clamp((step - Darkens - Turns[index] + 1) / (float)Grows, 0, 1);
}

/// <summary>Il riquadro del denaro sopra il menu: entra da destra coi tempi delle finestre, ed esce sfumando in quattro passi (misurato in Pocky, aprendo, chiudendo e cambiando pagina).</summary>
public sealed class PurseSlide
{
    private const int Fades = 4;
    private int _step;
    private bool _in;

    /// <param name="late">Dopo quanti passi comincia: tre aprendo il menu, nessuno tornando da una pagina.</param>
    public void Step(bool wanted, int late = 0)
    {
        if (wanted != _in) (_in, _step) = (wanted, wanted ? -late : 0);
        else if (_step < 99) _step++;
    }

    public PurseSlide() => _step = Fades;
    /// <summary>Quanto manca al suo posto.</summary>
    public int Away => _in ? StageChoice.Comes[Math.Clamp(_step, 0, StageChoice.Opens)] : 0;
    /// <summary>La finestrella di chi si accompagna viaggia col denaro, ma scivola dritta, quaranta punti a passo, e già tutta accesa (moti a 0x00403A08 e 0x00403A20).</summary>
    public int GuestAway => _in ? Math.Max(0, 320 - 40 * Math.Max(0, _step)) : 0;
    public float GuestSeen => _in ? 1 : Seen;
    public float Seen => _in ? Math.Clamp(_step / (float)StageChoice.Clears, 0, 1) : Math.Clamp(1 - _step / (float)Fades, 0, 1);
}
