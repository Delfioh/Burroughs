# In che ordine il gioco disegna

Ogni schermata registra i suoi disegni con un numero (`0x002C4C00`, secondo argomento): chi ha il numero più alto sta sopra. I numeri fino a 133 sono dell'occhio sinistro dello schermo alto,
quelli da 204 a 224 dell'occhio destro (gli stessi, più 94 o 95), da 229 in su lo schermo basso. Serve quando due cose si coprono e non si sa chi sta davanti.

| Numero | Che cosa |
|---|---|
| 101 | fondo delle schermate Status, negozi, `clearSave` |
| 107–109 | bagliore e messa a fuoco (`HDRDL`, `ZanDL`, `ZanCL`) |
| 111 | mappa, passaggi in posa (`MIF3DL`), taverna, **primi piani** (`BustupCutAnimDraw`), figure in piedi degli script (`0x0030A0B8`), nemici (`btlUnit`), compendio |
| 112 | effetti di battaglia in 3D (`EffectDrawUp3D`), mappa del mondo |
| 113 | veli delle azioni (`Filter DrawUp`), linee di velocità (`EffectLineDraw`) |
| 115 | battaglia, cartelli della mappa (`SEARCH2D`, `MAPIF U`) |
| 117–118 | effetti degli eventi (`EventEplEffect`), terminale, titolo |
| 119–121 | passaggi sfumati (`XFADE`) |
| 122 | menu, nome, stanze dei personaggi, titoli di coda, interfaccia di battaglia, game over |
| 124 | buio dei menu (`UIFade`) |
| 125 | immagini e figure degli eventi (`EVE_2dTexDraw`), busti (`TalkBustUp`), incarichi, vortice dei sussurri |
| 127 | salvataggio |
| 128 | buio della battaglia, velo sotto ai messaggi (`EventMessUnderFade`), risultati |
| 129 | **messaggi**, palpebre (`BlinkFade`), fumo (`SmokeFade`), strisce, cartello del luogo |
| 132 | effetti di battaglia dentro una scena (`EffectDrawDown2D` col parametro 1) |
| 133 | **sipario** (`DrawUFadeProc`, `MAP FADE`): copre tutto, messaggi compresi |
