# Terminali

Da un terminale si va a un altro già visto. Regole in `Burroughs.Events/Terminal.cs` (prove in `TerminalTests.cs`), scena in `viewer/TerminalScene.cs`.
Nel gioco è la scena 0x15: avvio `0x001DAFBC`, tutto il resto `0x001D98C4`.

## Da dove ci si arriva

- **Dalla città**: la voce "Terminal" della piazza, quando c'è la bandiera 89. È sempre il numero 0, Mikado (`0x001F5E18`).
- **Da una mappa**: un punto di tipo 8 di `MapHaichiTable`, con A. Il numero del terminale sta dove gli altri punti hanno la mappa d'arrivo. Quasi tutti aspettano una bandiera
  (`DoorwayRule`); quello di Sky, in fondo a Naraku (mappa 10, zona 8), no.

I venti terminali non stanno in un file ma nel programma, a `0x00432CF8`, 36 byte l'uno: mappa (oltre 200 è una schermata della città), zona, posto d'arrivo, mondo, modello
della sala, nome, saluto. La sonda li scrive in `uscita/terminali/terminali.txt`.

## Regole lette

- **Visti**: aprirne uno lo segna (`0x00263734`), ed è ciò che finisce nel salvataggio. Il 10 e il 12 sono aperti da sempre, l'11 dalla bandiera 631.
- **Dove si va** (`0x002FBFCC`): stesso mondo (0 Mikado e Tokyo, 1 Blasted, 2 Infernal), già visto, non quello in cui si è. Mikado non chiede di essere stato visto.
- **Quando non si va** (`0x001D9D9C`): la voce resta, in grigio, e Burroughs dice che c'è un errore.

  | Verso | Chiuso se |
  |---|---|
  | Mikado | 1640 senza 471; oppure 611; oppure una fra 315, 416, 442, senza 396 né 472 |
  | Lucifer Palace | 500 o 481 |
  | Purgatorium | 499 o 472 |

- **Le frasi** sono procedure di `tmnl_scr.bf`, chiamate per posto: da 1 a 20 il saluto di ognuno, 23 si parte, 24 si è arrivati, 25 l'errore, 26 non c'è dove andare.
- **Il viaggio**: 383 passi, che si possono saltare dopo i primi 6 con X, B o giù (`0x001DA5E4`; con A no); poi buio in 20 e l'arrivo, 135 passi. Chi salta ha il buio in 10 e trova la sala ferma, con Flynn che si posa.
- **Flynn** (`0x001D9A3C`): in piedi sulla pedana, vestito com'è. Animazione 0 da fermo, 0x13 partendo (dal passo 20), 0x1A arrivando; sparisce al passo 324. Suoni dell'arrivo: 1FC al passo 90, 0A9 al 123.
- **L'elenco** si apre dopo il saluto (`0x001DA268`) e si chiude solo al buio in fondo al viaggio (`0x001DA7C0`): la voce scelta resta, verde, con la sua guida sotto. In fondo Exit e OK scegliendo, Skip in viaggio (righe `A6` e `57` di `ButtonHelpTable`). Dopo un rifiuto è ancora lo stesso, non si riapre. Mentre Burroughs parla la guida lascia il posto alla sua finestra (nostro).
- **La sala** ha tre animazioni, una per telecamera: viaggio, arrivo, ferma (`0x00263BB4`). Ossa e materiali cambiano insieme.
- **La luce**: arrivando la sala è al 60%, e fra i passi 60 e 100 sale al pieno (`0x001DABE4`, `0x0026389C`; `Terminal.Light`). Il gioco alza insieme anche la luce di fondo, ma la prende solo Flynn, che lì non c'è ancora. Chi ha saltato il viaggio la trova già alta.
- **Arrivati** si può ripartire subito. Uscendo si rientra dove sta l'ultimo raggiunto, anche se è quello di partenza.

## Provare

- `--terminale=N --visti=1,4,5` su `Terminal.tscn`, coi soliti `--tasti`, `--passo` e `--foto`.
- Pilota: `viaggia N`, dalla città o da una mappa. Fatto il 29/12 in una partita ripresa: Mikado → Sky → a piedi al terminale → Mikado, zero errori.
- **Confrontato con Pocky** il 30/12, tasto per tasto: suoni, tempi, inclinazione della telecamera, Flynn, colori della sala.

## Nostro, o che manca

| Che cosa | Perché |
|---|---|
| il posto dell'elenco | nel gioco sta sullo schermo basso, da noi a sinistra sotto alla barra del nome, per non coprire Flynn. Aspetto, righe e tempi sono i suoi (`0x0029E63C`, terzo modo: `0x001A2704`); manca la barretta di scorrimento, che serve oltre dieci luoghi |
| il colore del buio | nero, dedotto: la funzione non dice il colore, non è stata seguita |
| luoghi non estratti | si trattano come chiusi, così non si parte verso una mappa che non c'è. Oggi vale per tutta Tokyo |
| i gesti di Burroughs durante viaggio e arrivo, e le voci dei menu | non fatti: si vede solo quando parla |
| chiudere il gioco mentre si esce dal terminale | una volta su cinque il motore ha segnalato materiali non liberati, a gioco già spento |
| la bandiera 1125 | all'apertura il gioco la spegne; da noi no, non si sa chi la guardi |

## Com'è fatto un EPL

Letto il 31/12 (`0x002A51DC`); quelli posati sulle mappe stanno in [mappa.md](mappa.md). In testa posto, giro e grandezza della radice; a `+0x80` quanti nodi, a `+0x88` dove cominciano, 192 byte l'uno. Di ogni nodo: grandezza a `+0x20`,
posto a `+0x40`, giro a `+0x50`, ingrandimento a `+0x60`, il passo in cui parte a `+0x80`, i dati a `+0x90` (o, col bit 2 di `+0x98`, i dati suoi e l'immagine del nodo scritto a `+0x94`), il nome a `+0x9C`.
I dati cominciano con versione, **genere** (`+4`) e **variante** (`+0xC`). Per ogni genere il programma ha diciassette funzioni, tabella a `0x00464110`, 68 byte l'uno: la prima lo crea, la seconda conta i passi, la quarta lo disegna.

Nome, tipo e posto di ogni campo li dice l'editor degli effetti di Atlus, rimasto nel programma: una tabella per genere, da `0x0044FEB0` a `0x0045E390`. Colore, grandezza e trasparenza hanno sempre la stessa forma, con al più due tappe in mezzo
(`FlashTint`, `FlashSpan`; `0x002698F4`, `0x00269768`).

## I quattro lampi

`FLASH01` al passo 180 del viaggio, `FLASH02` al 319, `FLASH03` al 90 dell'arrivo e `FLASH04` al 123, tutti a (0, 100, 0) (`0x003FF000`, `Terminal.Strikes`). Li leggono `FlashFile` e `Flash`, li disegna `Flashes`. **Sonda da rilanciare: `--solo terminali`** (`terminali/lampi`).

| Genere | Nome nell'editor | Che cosa fa | Letto a |
|---|---|---|---|
| 1 | `P-SMOKE` (variante 1), `P-SPARK` (2) | particelle: il fumo sale, le scintille scappano da un punto e cadono (`Plume`) | `0x002DD100`, `0x002DDA20` |
| 5 | `F-MULTI` (2) | un disco di colore in mezzo allo schermo, pieno al centro e trasparente all'orlo, che si allarga | `0x002C7090`, `0x001F6704` |
| 7 | `T-BOARD` (1) | un'immagine distesa che cresce e gira | `0x001F72D0` |
| 10 | `S-RADI` (1), `S-RAD_T` (4), `S-SPK_T` (5) | raggi attorno a un centro: senza immagine, con immagine, staccati dal centro | `0x00313AAC`, `0x0031FAB0`, `0x00319BBC` |
| 12 | `R-NOMAL` (1), `R-TRACK` (2) | anelli che si aprono rallentando, o si chiudono; `R-TRACK`, se si apre, con una punta per spicchio che si allunga verso il centro | `0x00303AC8`, `0x002F9914`, `0x0030EFB0` |
| 1 e 15 | `P-SPHRE` (variante 4), `K-SPHRE` (15, 4) | particelle in tondo su una sfera che cresce; le seconde si tirano dietro un nastro di otto anelli con la testa a goccia, e un effetto dentro la testa (`Wake`) | `0x002E5C18`, `0x0030F244` |
| 13 | `D-BUG` (3) | scosse che serpeggiano su cerchi messi a caso | `0x00304164` |
| 16 | `N-SPHRE` (3) | fasce con un'immagine che scorre, su una sfera che si allarga; svaniscono ai bordi e ai due capi | `0x00305AD8`, `0x00326BCC` |

**Confrontati con Pocky il 31/12**, passo per passo, nel viaggio Sky → Mikado: grandezza, colori e tempi coincidono.

- **L'immagine**: raggi e fasce scartano il numero scritto nel file e usano sempre la loro (`0x002D1674`): `be_0019` per `S-RAD_T`, `be_0020` per `S-SPK_T`, `be_0021` per `N-SPHRE`. L'immagine delle fasce si ripete.
- **Chi si volta** (`+0x68` del nodo): col bit `0x20` la figura lascia stare il suo giro e mostra la faccia a chi guarda (`0x0025CB28`); col `0x40` gira solo in tondo, tenendo il suo (nei quattro lampi non c'è, non fatto).
- **L'obiettivo** della telecamera del viaggio cambia (da 0,74-0,99 a 0,265 rad): lo segue `FilmedScene.Opening`. I pannelli della cupola si aprono sui puntini perché l'immagine si **ingrandisce** (`MaterialTexCoordScale`): la sonda la saltava, e in tutto il gioco la usano solo il terminale e `area_next`.

- **Lo spostamento di tutto il lampo** sta nei primi tre numeri del file (0, 4 e 8): nel secondo e nel terzo è (5, 20, −15).
- **La misura dell'immagine conta**: tavole e particelle sono grandi quanto dice il file per il lato dell'immagine diviso 32 (`0x001F7768`, `0x002DE554`, `0x002DE608`); con `be_0003`, larga 64, il doppio.
- **Chi copre chi**: l'ordine è quello del file. Ogni figura ha uno `Z TEST` (nome dell'editor; tavole `+0x94`, raggi `+0x56`, anelli `+0x3C`, scosse `+0x5C`, fasce `+0xB9`, particelle `+0xC0`): acceso, chi le sta davanti la copre; spento, si vede
  attraverso tutto (`0x002C5F7C`, `0x002DF3CC`). Nessuna copre le altre. **Sulle mappe** i fumi l'hanno tutti spento, eppure in Pocky i muri li coprono (misurato in 3/2, spostando la fonte dietro la parete): lì non si guarda, e il perché non è stato trovato.
- **Le scie di `K-SPHRE`** misurate in memoria (fotogrammi 902–904 del viaggio): centro, vertici e colori uguali al millesimo. Resta una differenza minima nel ritmo con cui cresce la testa.
Dedotto: le venticinque immagini del fumo cambiano una per passo (nel file la durata è zero), e i raggi di `S-RADI`, uno sì e uno no, sono più tenui.
