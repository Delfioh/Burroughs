# SPICA

Libreria di https://github.com/gdkchan/SPICA, commit `82acbd6`, solo la cartella `SPICA/` (senza finestre né rendering).
Pubblico dominio (Unlicense, vedi `SPICA/LICENSE.txt`). I sorgenti sono quelli originali, tranne sei punti:
`Formats/CtrGfx/Animation/GfxAnimVector.cs` leggeva le tracce a un valore solo e poi le perdeva (assegnava a una variabile sua);
`Formats/CtrGfx/Animation/GfxAnimation.cs` buttava via l'apertura dell'obiettivo delle telecamere (`ProjectionUpdater.Fovy`);
`Formats/CtrGfx/Animation/GfxAnimBoolean.cs` leggeva un bit di meno, e i pezzi che un'animazione fa sparire o comparire non
cambiavano mai (nei file del gioco il cambio è sempre sull'ultimo bit: 700 tracce su 700);
di nuovo `GfxAnimation.cs` scartava le visibilità scritte per numero di pezzo, `Meshes[12].IsVisible`, che il gioco usa in 847 file;
`Formats/CtrGfx/Gfx.cs` non riportava quale costante usa ogni passo dei colori (`Constant0Assignment`…`Constant5Assignment`);
ancora `Gfx.cs` buttava via i numeri scritti accanto ai materiali (il gioco cerca `shadow`, per le ombre).

Legge i modelli CGFX. Qui le texture passano da `H3DTexture.ToRGBA`, che non usa `System.Drawing` e quindi
funziona anche fuori da Windows.
