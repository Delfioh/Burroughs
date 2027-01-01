using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;

namespace Burroughs.Play;

/// <summary>
/// Che cosa succede nella schermata dei risultati, passo per passo (0x0018BFEC): il pannello entra, gli oggetti arrivano uno dopo l'altro, il denaro corre, si conta l'esperienza, chi sale lo si
/// annuncia. Il primo passo è quello in cui il pannello è ancora tutto fuori. Tempi letti nella funzione e nei suoi moti (0x003B7D78), e riscontrati in Pocky fotogramma per fotogramma.
/// </summary>
public sealed class ResultCourse
{
    /// <summary>Un oggetto è arrivato; i numeri corrono, finché non si finisce; qualcuno sale; si va avanti.</summary>
    public const int Arrives = 0x174, Counts = 0x17D, Rises = 0x17E, Accepts = 0x16D;
    /// <summary>Quanti oggetti ci stanno.</summary>
    public const int Rows = 6;
    private const int Wide = 400, Leaves = 4, Away = 100, Pours = 40, FirstRow = 16, RowLasts = 10, RowStep = 40, FlashRises = 2, FlashFalls = 18, NewsAt = 17, Blink = 16, Reads = 90, PurseFades = 8;
    /// <summary>Il pannello entra come le finestre della taverna (0x00296528).</summary>
    private static readonly int[] Enters = { Wide, Wide, 245, 175, 110, 50, 0 };

    private readonly ResultCard[] _cards;
    private readonly bool[] _fresh;
    private readonly int _won;
    private readonly List<int> _queue = new(), _heard = new();
    private int _announced;
    private bool _rang;

    /// <param name="cards">Tutta la squadra nell'ordine in cui la si annuncia: Flynn, poi i demoni in lista, riserva compresa.</param>
    /// <param name="fresh">Gli oggetti, e se è la prima volta che se ne ha uno.</param>
    public ResultCourse(IEnumerable<ResultCard> cards, IEnumerable<bool> fresh, int macca, int won)
    {
        (_cards, _fresh, _won) = (cards.ToArray(), fresh.Take(Rows).ToArray(), won);
        Purse = new SideTag(null, macca, won);
    }

    /// <summary>I soldi che si hanno e quelli che devono ancora arrivare.</summary>
    public SideTag Purse { get; }
    public InfoStrip Strip { get; } = new();
    /// <summary>Di chi parla la striscia.</summary>
    public int Told { get; private set; } = -1;
    public int Passed { get; private set; }
    /// <summary>Passi da quando si è chiusa; −1 se è aperta.</summary>
    public int Left { get; private set; } = -1;
    public bool Gone => Left > Leaves;
    /// <summary>I numeri corrono: il loro suono gira finché dura.</summary>
    public bool Counting { get; private set; }

    /// <returns>I suoni di questo passo.</returns>
    public IReadOnlyList<int> Step()
    {
        _heard.Clear();
        if (Left >= 0) { Left++; Strip.Step(); return _heard; }
        Passed++;
        if (Passed == Pours) Purse.Run(_won);
        if (Purse.Tick() is > 0 and var coins) _heard.Add(coins);
        for (int i = 0; i < _fresh.Length; i++) if (Passed == Landed(i)) _heard.Add(Arrives);
        Counting = Passed >= ResultCard.CountFrom && _cards.Any(c => !c.Done);
        bool lit = _cards.Any(c => c.Flashing); // finché c'è un lampo, chi sale non suona
        for (int i = 0; i < _cards.Length; i++)
        {
            if (!_cards[i].Step()) continue;
            if (!lit) { _heard.Add(Rises); (lit, _rang) = (true, true); }
            if (!_queue.Contains(i)) _queue.Add(i);
        }
        Strip.Step();
        Announce();
        return _heard;
    }

    /// <summary>Il tasto. Prima che cominci il conto non fa niente; poi lo finisce, e alla fine chiude.</summary>
    /// <returns>I suoni.</returns>
    public IReadOnlyList<int> Press()
    {
        _heard.Clear();
        if (Left >= 0 || Passed < ResultCard.CountFrom) return _heard;
        if (_cards.All(c => c.Done))
        {
            Left = 0;
            Strip.Close();
            Purse.Leave();
            _heard.Add(Accepts);
            return _heard;
        }
        bool rose = false;
        foreach (var card in _cards) rose |= card.Hurry();
        Counting = false;
        if (rose && !_rang) { _rang = true; _heard.Add(Rises); }
        return _heard;
    }

    /// <summary>Un nome alla volta (0x002961F8): il prossimo dopo novanta passi, e l'ultimo resta. Chi affretta il conto non ne aggiunge.</summary>
    private void Announce()
    {
        if (!Strip.Open)
        {
            if (_announced >= _queue.Count) return;
            Told = _queue[_announced++];
            Strip.Show(_announced < _queue.Count ? Reads : InfoStrip.Stays);
        }
        else if (Strip.Lasts == InfoStrip.Stays && Strip.Held > Reads && _announced < _queue.Count) Strip.Close();
    }

    private static int Landed(int row) => FirstRow + RowLasts * row + RowLasts + 1;

    /// <summary>Dov'è il pannello, su uno schermo largo 400.</summary>
    public int Shift => Left >= 0 ? -Away * Math.Min(Left, Leaves) : Enters[Math.Min(Passed, Enters.Length - 1)];
    /// <summary>La riserva sta nello schermo basso, largo 320: ogni riga di carte entra un passo dopo quella sopra.</summary>
    public int ReserveShift(int row = 0) => Left >= 0 ? -Away * Math.Min(Left, Leaves) : StageChoice.Comes[Math.Clamp(Passed - 1 - row, 0, StageChoice.Opens)];
    /// <summary>La cassa: dov'è e quanto si vede. Esce svanendo dov'è.</summary>
    public (int Shift, float Seen) PurseAt => (StageChoice.Comes[Math.Clamp(Passed - 1, 0, StageChoice.Opens)], Left >= 0 ? 1 - Math.Min(Left, Leaves) / (float)Leaves : Math.Clamp((Passed - 1) / (float)PurseFades, 0, 1));

    /// <summary>La riga di un oggetto (0x00296390): i posti si riempiono uno dopo l'altro, dieci passi l'uno.</summary>
    public (int Shift, float Seen) Row(int row) => Passed - FirstRow - RowLasts * row is > 0 and var t ? (Math.Max(0, Wide - RowStep * t), Math.Min(1, 0.5f + 0.05f * t)) : (Wide, 0);

    /// <summary>Il lampo sulla riga appena arrivata: quanto è alto e quanto si vede.</summary>
    public (float Height, float Seen) Flash(int row)
    {
        int t = Passed - Landed(row) + 1, falls = t - FlashRises - 1;
        return t <= 0 || falls >= FlashFalls ? (1, 0) : falls <= 0 ? (1 + 0.5f * Math.Min(t, FlashRises) / FlashRises, Math.Min(1, t / (float)FlashRises)) : (1.5f - 0.5f * falls / FlashFalls, 1 - falls / (float)FlashFalls);
    }

    /// <summary>NEW, su ciò che non si era mai avuto: va e viene in trentadue passi.</summary>
    public float New(int row)
    {
        int t = Passed - Landed(row) - NewsAt + 2;
        if (Left >= 0 || t <= 0 || row >= _fresh.Length || !_fresh[row]) return 0;
        t %= 2 * Blink;
        return t <= Blink ? t / (float)Blink : (2 * Blink - t) / (float)Blink;
    }
}
