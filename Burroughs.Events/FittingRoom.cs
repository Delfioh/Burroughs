using System;

namespace Burroughs.Events;

/// <summary>
/// Il camerino del fabbro: con un elenco di armi o vestiti aperto, sullo schermo di sopra c'è la scheda di Flynn come diventerebbe, e lui con addosso ciò che si guarda
/// (0x002303C8 lo apre, 0x003A1720 aspetta che sia caricato, 0x0022F9C8 cambia i pezzi). I tempi sono misurati in Pocky, un passo ogni due fotogrammi; là il
/// caricamento ne aggiunge una decina prima della scheda, che qui non servono.
/// </summary>
public sealed class FittingRoom
{
    /// <summary>In quanti passi il denaro va da destra a sinistra, le fasce nere si posano, la stanza si schiarisce.</summary>
    private const int Purses = 6, Bars = 8, Bleaches = 6;
    /// <summary>La stanza torna mentre il denaro è ancora in viaggio: al quarto passo chi sta al banco riprende a parlare, al settimo è finita.</summary>
    internal const int Speaks = 3;
    private const int Ends = 7, Away = -120;
    /// <summary>Un passo per togliere la figura, uno per rimetterla vestita (0x0022F9C8).</summary>
    private const int Swaps = 2;
    /// <summary>La figura compare di colpo, sei passi dopo che la scheda ha cominciato a entrare.</summary>
    private const int Appears = 6;
    private int _steps, _out = -1, _still, _beside;
    private int? _item;

    public bool Leaves => _out >= 0;
    public bool Gone => _out >= Ends;
    internal int Out => _out;
    /// <summary>Quanto il denaro è andato verso sinistra: a uno ha preso il posto del nome del locale.</summary>
    public float Purse => Leaves ? 1 - Math.Clamp((_out - 1) / (float)Purses, 0, 1) : Math.Min(1, _steps / (float)Purses);
    /// <summary>Le due fasce nere: quanto si vedono, e quanto sono ancora verso il centro (lo stesso passo di 0x0029538C).</summary>
    public float Bar => Math.Min(1, _steps / (float)Bars);
    public int Apart => Math.Max(0, Bars - _steps) is var left ? left * (left + 7) / 2 : 0;
    /// <summary>Il velo bianco sulla stanza.</summary>
    public float Veil => Math.Clamp((_steps - Purses) / (float)Bleaches, 0, 1);
    /// <summary>Uscendo va via tutto insieme verso sinistra.</summary>
    public int Slide => Leaves ? Away * _out : 0;
    /// <summary>I pezzi della scheda entrano da sinistra uno dopo l'altro: livello e PV, poi una statistica a passo, per ultima la potenza.</summary>
    public int Enters(int piece) => -StageChoice.Comes[Math.Clamp(_steps - Purses - Bleaches - piece, 0, StageChoice.Opens)];
    public bool Figure => !Leaves && _steps >= Purses + Bleaches + Appears && _still >= Swaps;

    /// <summary>
    /// Y, "Current": ciò che si ha indosso, in un riquadro che entra da destra in tre passi e sparisce di colpo. Resta cambiando riga o tipo; uscendo si chiude.
    /// Misurato: chi legge il tasto non l'ho trovato (cercato fra chi chiama 0x0024C48C, e in 0x003A1ABC e 0x003A5984).
    /// </summary>
    public bool Worn { get; private set; }
    public int Beside => Math.Max(0, 240 - 80 * _beside);
    internal void Toggle() => (Worn, _beside) = (!Worn, 0);

    internal void Leave() { if (!Leaves) (_out, Worn) = (0, false); }

    /// <param name="item">La cosa scelta nell'elenco.</param>
    internal void Step(int? item)
    {
        if (Leaves) { _out++; return; }
        _steps++;
        if (Worn) _beside++;
        if (item == _item) _still++; else (_item, _still) = (item, 0);
    }
}
