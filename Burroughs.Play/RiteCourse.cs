using System;

namespace Burroughs.Play;

/// <summary>
/// Che cosa succede lungo il rito della fusione, passo per passo (0x00329DA4): i suoni, il lampo, quando si vede chi è nato, dove porta il tasto che lo salta. Le scene
/// sono di Rite, nel visore.
/// </summary>
/// <param name="Demons">Quanti demoni si danno: due, tre o quattro.</param>
/// <param name="Stray">Va storta: il nuovo nato si vede più tardi.</param>
public sealed record RiteCourse(int Demons, bool Stray)
{
    /// <summary>La musica del rito e quella dei risultati; quante ne ha Mido, dalla prima.</summary>
    public const int Music = 0x6B, Results = 0x3C, Hall = 0x67, Halls = 3;
    /// <summary>In quanti passi la musica sale (0x00329E60). Il 60 che le passa insieme il gioco non lo guarda: quella di prima se ne va sempre in 45 (0x0032C94C).</summary>
    public const int Rises = 10;
    /// <summary>I passi in cui lo schermo si schiarisce dal nero, quelli in cui il lampo resta pieno e poi se ne va, e quelli in cui il nuovo nato svanisce alla fine.</summary>
    public const int Opens = 10, Holds = 5, Fades = 30, Leaves = 20;

    private const int Reveal = 0xAD, Goes = 0xAE;

    private int First => Demons <= 2 ? 654 : 785;
    private int Second => Demons <= 2 ? 800 : 885;
    /// <summary>Il passo del lampo: da quello dopo si vede chi è nato.</summary>
    public int Birth => Stray ? Second : First;

    /// <summary>Il suono che comincia col rito.</summary>
    public int Opening => 0xAA + Math.Clamp(Demons, 2, 4) - 2;

    /// <summary>Il suono di quel passo; 0 se non ne ha. Se va storta, quello di due demoni parte un passo dopo.</summary>
    public int SoundAt(int step) => !Stray ? step == First ? Reveal : 0 : step == (Demons <= 2 ? First + 1 : First) ? Goes : 0;

    /// <summary>Dove porta il tasto che salta, da quel passo; niente se non c'è più niente da saltare. Se va storta si salta due volte, e la seconda suona come un rito riuscito.</summary>
    public (int Step, int Sound)? Skip(int step) => step < First ? (First, 0) : Stray && step < Second ? (Second, Reveal) : null;

    public bool Shows(double step) => step >= Birth + 1;

    /// <summary>Quanto copre il bianco.</summary>
    public float Flash(double step) => step < Birth ? 0 : (float)Math.Clamp(1 - (step - Birth - Holds) / Fades, 0, 1);

    /// <summary>La musica della sala dopo una fusione: le tre girano (0x00184858).</summary>
    public static int Next(int hall) => Hall + (hall - Hall + 1) % Halls;
}
