# Il visore

Progetto Godot 4.7.2 .NET in `viewer`, motore **GL Compatibility**: è l'unico che mescola le trasparenze sui colori così come sono scritti,
come fa il 3DS. Le scene `.tscn` contengono solo il nodo con lo script: tutto il resto lo costruisce il codice.

## Le scene

| Scena | Che cosa |
|---|---|
| `Title.tscn` | avviso, titolo, menu. **Da qui si gioca**, ed è la scena che si apre senza dirne una |
| `Event.tscn` | la storia dall'inizio, dalla caduta fra le nuvole |
| `Field.tscn` | una mappa a piedi, con le battaglie dentro |
| `City.tscn` | Mikado, la taverna, i negozi |
| `Battle.tscn` | una battaglia da sola, con una squadra di prova |
| `Growing.tscn` | la crescita di un demone da sola, per le prove: vedi [crescita.md](crescita.md) |
| `Viewer.tscn` | i modelli convertiti; B va alla battaglia |

```
godot --path viewer Field.tscn -- --zona=4 --seme=1
```

Con `--seme=N` ogni dado parte da lì (`Viewer.Luck`): due giri del pilota con lo stesso seme e lo stesso salvataggio sono uguali riga per riga, quindi un guasto si può rifare. Un dado nuovo si prende da `Viewer.Luck`, mai dall'orologio.

## I tasti

| Dove | Tasti |
|---|---|
| storia e menu | frecce, Invio conferma, Esc annulla e salta il filmato |
| nei negozi | frecce: su e giù, destra e sinistra di pagina; Q ed E (L e R) l'altro reparto; X ordina; Y, dal fabbro, ciò che si ha indosso (anche in Equip); Invio (A); Esc (B) |
| a piedi | frecce, WASD o levetta; Q ed E (L e R) girano la telecamera, insieme o con Esc (B) la rimettono alle spalle; Pag su e Pag giù (croce a sinistra e a destra) cambiano la distanza; spazio (Y) spada; Invio (A); Esc (B); R e F croce su e giù |
| [mappina](mappina.md) | Tab (levetta sinistra premuta) la fa grande, e di nuovo piccola; da grande, croce su e giù (R e F) cambiano piano; ci vuole l'App Mapper |
| menu del campo | M (X) lo apre sulla mappa; magie di cura e oggetti; Esc (B) torna indietro |
| sulla mappa e in città | M, o il tasto a sinistra del joypad: menu del campo. In città solo mentre si sceglie dove andare; mai prima del Guanto (bandiera 1028) |
| sulla mappa e in città | F5 salva, F6 cambia difficoltà quando si può |
| battaglia da sola | in più: Pag su e giù gruppo, Inizio e Fine fondale, C inquadratura, F ferisce un nemico, N squadra nuova |

**La figura di Flynn** (Equip, Save, Load, fabbro): la levetta, o W e S, la avvicina e la allontana; A e D la girano; Start, o V, la fa correre, camminare, stare ferma. Uscendo torna com'era. Sulle altre schede Start scambia il ritratto con la figurina di battaglia, finché il menu è aperto. Dove c'è la figura l'elenco si scorre solo con la croce o le frecce.

Fra parentesi i tasti del controller, con i nomi di Godot. In più: Start vale F5, Select vale F6 (al rilascio, e solo da soli: insieme accendono il contatore e basta), X accelera i conti dei risultati. Di suo Godot non lega A e B a
conferma e annulla: lo fa `Fingers.cs`. Dopo un livello, il punto da assegnare e l'abilità da dimenticare si scelgono con destra e sinistra e A, oltre che coi numeri.

`--tastiera=W:30:10,V:60:2` preme tasti veri: quale, da che fotogramma, per quanti. In città `--fotogrammi=N` dice quando fare la foto.
`--tocchi=0.5:0.7:90:4` mette un dito: dove nella finestra (da 0 a 1), da che fotogramma, per quanti. Con `--touch-mostra=1` si vedono anche i tasti a schermo, che i loro tocchi se li prendono per primi.

**I menu che si toccano** (`Taps`, `Tapping`; anche col mouse). Chi disegna una voce segna dov'è, `Taps.Put(trasformazione, rettangolo, genere, numero)`, nello stesso momento: il posto resta giusto comunque sia messa la schermata.
Le regole sono del gioco ([battaglia](battaglia.md)): appoggiando il dito il cursore va lì, e solo un tocco breve decide. Ci sono battaglia, strisce di comandi, elenchi, squadra, salvataggi e tasti in fondo del menu del campo,
posti della città, risposte dei dialoghi. Nostro: toccare la finestra di chi parla vale come A, ma non quando c'è una domanda aperta, e in Status toccando qualcuno lo si guarda e basta.
Anche titolo, negozi (quantità compresa), taverna, incarichi e tutte le pagine di Mido. Mancano: trascinare le barre, e le freccette di pagina.

**Options** (`Options`, `TitleMenu.Tweaks`, nostro): nel titolo, ciò che sul 3DS non si poteva scegliere. Regola per tutte: si accendono e si spengono, spente lasciano il gioco com'era, e non toccano mai passi, dadi e tempi.
Stanno in `user://opzioni.cfg`; pilota e confronti con Pocky non le usano.

**Seconda levetta** (`FieldCamera.Glide`, nostro): gira la telecamera quanto la si inclina, fino a 150 gradi al secondo (105 sulla mappa del mondo), e la alza e abbassa fra 20 gradi sotto e 45 sopra; parte e si ferma con gradualità, e per due secondi dopo
non torna da sola alle spalle. L e R insieme (o B) la rimettono alle spalle e la raddrizzano. Nelle quattro arene gira e basta. Misure e verso sono quelli provati in Pocky sul telefono (`overrides/camera.c`, ramo `android-port`). "Camera: Classic (L / R)" torna allo
schema del gioco; ferma, la telecamera è in tutto quella del gioco. A schermo è `PadPart.Look`, col centro dove si posa il dito. `--levetta=0` la spegne, `--sguardo=0.5,-1` la tiene inclinata, per i video di prova.

**Smooth Animation** (`Options.Fluid`, nostro): vale da 60 fotogrammi in su. I nemici (`NkdwFile.Tween`): i pezzi del corpo hanno il numero di strato uguale in tutte le pose; chi tiene il disegno si sposta, cresce e sfuma a poco a poco, chi è ridisegnato si scambia
nell'ultima metà dell'attesa, e in mezzo uno dei due è sempre intero. Gli effetti vanno già a sessanta passi al secondo, come nel gioco: a scatti c'erano solo i disegni in fila di 185 strati su 6421, che ora si sciolgono uno nell'altro
(`EffectPlay.Dissolves`). Menu e battaglia: le curve di `Beats` si leggono anche fra un passo e l'altro (`Fluent`): cursori, luci, tasti che entrano, riquadri, icone. Le lettere dei testi escono ancora una per passo. `--fluido=1 --animazioni-fluide=0` o `1` nei video di prova.

**Nemici fluidi** (`Morph`, `NkdwFile.Study`, `Pair`, `Tween`, nostro, con Smooth Animation): il gioco ridisegna un'ala o un braccio in un'altra posizione e lo scambia di colpo, in media ogni cinque
sessantesimi. All'apertura del disegno, in sottofondo, si cerca quale pezzo di una posa diventa quale della prossima (per somiglianza: il numero dello strato a volte è solo l'ordine) e dov'è finito ogni suo punto; poi
`EnemySprite.Fold` disegna i due ritagli su una griglia di triangoli, piegati uno verso l'altro, e li sfuma. Ciò che non si somiglia (fulmini, fiamme) si scambia come prima. Prova su 120 disegni: 1424 pezzi
piegati, 6224 col loro disegno, 362 scambiati, 495 che entrano o escono; in media 0,13 secondi di studio, 3,6 il peggiore (en335). Si muovono fra un passo e l'altro anche fascia del turno, etichetta, avvisi, numeri dei danni, barre e icone.
Per trovare chi va ancora a trenta: un video a 60 con `--fluido=1`, e si contano i cambiamenti nei fotogrammi pari e nei dispari.

**Quanto costa un fotogramma** (31/12, dal telefono: 28 al secondo in battaglia col filtro spento, 20 con 2D + 3D; col 3D a metà 33, quindi il mondo costa 8 ms su 36). Il grosso era il bagliore (`StageGlow`): 82 letture dello
schermo per ogni punto, poi 18 da livelli ridotti (0,9 su 255 di differenza media in battaglia, 0,2 a piedi), ora al più 7: 1,1-1,8 rispetto a prima, stessa luce media, a occhio uguale. Il contatore divide il fotogramma in nostro codice, motore e attesa. Altri tre rimedi, uguali su ogni piattaforma. La disposizione a schermo singolo è fatta di una decina di
riquadri ritagliati dallo stesso foglio, e ognuno lo disegnava tutto: 722 disegni contro i 15 del mondo in 3D. Ora `SpriteSheet.Frame` salta ciò che il riquadro non fa vedere, e i ritagli di una tinta sola sono rettangoli e
non poligoni (il motore li mette insieme): 95 disegni, stessa immagine. Chi disegna un foglio in un ritaglio deve mettere `Frame`. **3D Resolution** (`Relief`, conti in `Burroughs.Field.Sharpness`): in automatico, se non si
arriva a sessanta, scende all'85, 70, 60, 50% dei punti del solo mondo in 3D; arrivato in fondo prova una volta il pieno, e se dura uguale resta lì; se si sta comodi risale. Quanto reggeva ogni posto si ricorda in `opzioni.cfg` (`misurati`) e la volta dopo si parte da lì: fino alla 0.1.12 ogni scena ripartiva dal 100%, e i primi secondi andavano a quaranta. Mentre `BattleMenu` disegna, elenchi e comandi si fanno una
volta per fotogramma (`Paints`), e un nemico è un disegno solo (`EnemySprite.Paint`): il nostro tempo cala di circa il 40%. Il filtro 3D legge 5 o 9 volte la prima texture, non 39. Per contare: `--misure`, "disegni".
I fogli a parte della mappa (segni di chi è in posa, segni da soli, ombre) sono viste di Godot che si ridisegnavano sempre, anche per tutta la battaglia: ora solo quando c'è qualcosa sopra (`Field.Runs`).
**Le lettere** col filtro si ricostruiscono dalla loro forma (`Upscale.Letters`), e con Smooth Animation prendono corpo in tre passi (`EventView.Soak`).
**Meno punti e bordi levigati insieme, su Android e sul web, no**: Godot 4.7.2 (`render_scene_buffers_gles3.cpp`, `_check_render_buffers`) a ogni fotogramma crea un framebuffer nuovo e non lo libera, perché
guarda `msaa3d.color`, che su quella strada resta zero; nel ramo principale guarda `msaa3d.fbo`. Quando la scheda video non ne dà più manca il foglio intermedio, e il mondo esce piccolo in un angolo con sopra l'immagine
di prima (visto il 01/01 su un telefono, 0.1.18, dopo molto gioco; la causa è letta nel sorgente del motore, non riprodotta: sul computer quella strada non c'è). Lì sotto il 100% la levigatura è spenta. Se il
foglio viene rifiutato lo stesso, `Watch.Cramped` riporta a punti interi e il contatore lo dice. Da rivedere quando si passa a un Godot più nuovo.

**Nel sogno niente levigatura, su Android, nemmeno a punti interi** (`Relief.Marked`): lo stencil di `Crowd.Shield` obbliga Godot al passaggio di profondità, che sulle Adreno di suo evita, e la scheda ricarica
la profondità dell'ultimo cambio di misura: Flynn di tre secondi prima restava lì, nero (01/01, 0.1.20). Dedotto dal sorgente e dalla foto, non riprodotto.

**Schermi più larghi del 3DS.** Il gioco non disegna chi sta a più di 40 gradi di lato, perché ne inquadra 36; su un telefono lì si vede ancora. Nemici e segni vanno quindi oltre (`Herd`, `Signs`). Il
plastico di Mikado finisce prima: oltre 2,04 altezze di larghezza ci si avvicina (`City.Widest`).

**Upscaling Filter** (`Options.Redraws`, `Upscale`, nostro): Off, 2D, 2D + 3D; di partenza 2D. È uno shader che lavora mentre si disegna: niente immagini ingrandite in memoria, niente caricamenti. Per ogni punto dello schermo legge i nove punti vicini dell'immagine e, se sono
uguali, finisce lì; se no i colori scorrono fra vicini che si somigliano, e dove passa un bordo in diagonale lo ricostruisce a 45, 30 o 60 gradi (metodo pubblico degli xBR, codice nostro). Lo prendono ritagli e testi (`Upscale.Take`, da `SpriteSheet.Draw` e
`GameText.Draw`), nemici e busti. Per i modelli `Upscale.Staged` riscrive gli shader al caricamento: lì, dove una texture è vista da più vicino di quanto è fitta, la curva di Catmull-Rom (`Upscale.Curve`, cinque letture, senza aloni) sta al posto dell'ammorbidita della scheda video; da molto vicino i salti piccoli, che sono quadretti di compressione, si stendono con una B-spline e i bordi grandi restano netti. I bordi non si ricostruiscono: su roccia e muri, da vicino, pareva pittura a olio (scartato il 31/12 con l'utente). Pilota, foto e confronti lo tengono spento; `--ingrandisci=0`, `1` o `2` lo impone. Non ancora misurato sul telefono.

**Fotogrammi al secondo** (`Pace`, nostro): in Options "Frame Rate" passa da 60 a 30 a quanti ne fa lo schermo. I passi del gioco restano trenta al secondo; fra un passo e l'altro si disegna la via di mezzo (`Field.Draw`, `Between`, `StageMotion`).
Con pilota, foto e giri no: lì si vedono i passi e basta (`--fluido=1` la accende). La scelta sta in `user://fotogrammi.txt`.

**Quinte** (`Wings`, nostre): oltre 16:9 i lati delle illustrazioni si riempiono con la stessa immagine sfocata e in ombra, una trama a rombi e una filettatura. I file sono larghi 512, ma il disegno vero va dalla colonna 37 alla 475: il resto
sono bordi ricopiati dal gioco per il 3D, e prima si vedevano.
Dal 31/12 sera stanno anche attorno ai filmati (larghi 400, quindi già dai 16:9) e al titolo: lì i colori vengono dal fotogramma in corso (`LiveMist`, 48 punti per 24). Una scritta sul nero non si sfoca: resterebbero gli aloni.

**Le nuvole della caduta** (`Event.Stretch`, nostro, solo su schermi più larghi di quello del 3DS): le strisce lontane finiscono dentro l'inquadratura, e fra due fini si vedeva il buio, un riquadro scuro che cresceva scappando di lato. Una copia per parte le continua.

`F3`, o Start e Select insieme, mostra i fotogrammi al secondo; `--fps=1` lo fa da subito. `--misure=file` scrive ogni fotogramma sopra i 20 ms, senza contare il tempo
del pilota: lo lancia `attrezzi/lentezze.sh`.

I modelli che serviranno a breve si leggono in sottofondo (`GlbAhead`): il fondale appena entrati in una zona, la zona vicina quando la porta è a meno di 1200 unità.
Si comincia anche quando si sa dove si va e lo schermo si sta ancora spegnendo (`Field.Expect`: scelta in città, viaggio da un terminale), e le sagome dei nemici di una zona si leggono tutte insieme (`Herd.Warm`).
I modelli piccoli che tornano ovunque (Flynn, armi, forzieri, segni, arredi, persone, cieli) si aprono una volta sola: `GlbScene.Copy` tiene gli ultimi 64 e dà a chi chiede una copia coi materiali suoi, `StageMotion` e `StageBoards` compresi. Forme e
animazioni sono in comune: non si cambiano. Dopo un caricamento le dissolvenze ripartono da dov'erano (`Pace.Lived`). Entrando in una mappa, su PC: da 412 a circa 165 ms; stesse immagini, punto per punto, in cinque luoghi (31/12).
Di là si leggono solo il file e le immagini: **materiali, texture e nodi si creano sempre sul filo principale**, se no gli identificativi del motore si confondono.

## Dove stanno i dati

Lo sa solo `Where.cs`: `uscita` accanto a `viewer`, o accanto all'eseguibile, o in Documenti/smt4, o nella cartella dell'app; `--dati=cartella` per dirlo a mano. Dove non c'è una riga di
comando gli argomenti si scrivono in `argomenti.txt`, accanto a `uscita`.

## Il controller a schermo

Cartella `viewer/touch`, due file senza niente di questo gioco: si copia in un altro progetto Godot C# e si aggiunge `TouchPad` agli autoload. `TouchBoard.cs` è la logica (zone, più
dita, rilasci), non conosce Godot e ha le sue prove; `TouchPad.cs` disegna e manda gli eventi di un joypad 0, quindi il resto del programma non se ne accorge. Il `VirtualJoystick`
di Godot 4.7 non basta: muove azioni, non assi, e i tasti non li ha.

- Compare al primo tocco, che non preme niente; sparisce con la tastiera o un joypad vero. Dove lo schermo non si tocca resta spento.
- `--touch=1` lo accende col mouse, `--touch-mostra=1` lo fa trovare già in vista, `--touch-grande=1.2` e `--touch-chiaro=0.4` cambiano grandezza e trasparenza. Sul telefono,
  che non ha argomenti, le stesse due misure stanno in `user://touch.cfg`: sezione `[touch]`, `size` e `opacity`.
- Quali pezzi mostrare lo dice `Fingers.cs`, schermata per schermata: la levetta solo dove si cammina, in battaglia la croce accanto ai riquadri dei PV e i tasti sopra gli elenchi.
- `--senza-aiuti=1`: il pilota di suo, ogni dieci sconfitte, porta tutti a un livello più alto e lo scrive nel registro. Così non lo fa: è la prova che il gioco si finisce giocando.
- `--dita=1`, con `--touch=1`, fa giocare il pilota con dita finte sul controller invece che chiamando i metodi: è la prova che si arriva ovunque senza tastiera.

## Argomenti per le prove

Vanno dopo `--`, nella forma `--nome=valore`. L'elenco spiegato è in cima a `Battle.cs`, `Field.cs`, `City.cs`, `Event.cs`.

| Scena | Argomenti |
|---|---|
| Battle | `riserva` `app` `gruppo` `evento` `livello` `difficolta` `seme` `ospite` `vesti` `comincia` `demoni` `solo-flynn` `fondale` `senza` `fotogramma` `tasti` `legge` `fermo` `caduto` `foto` `battaglia` `disposizione` |
| Field | `mappa` `zona` `arrivo` `da` `verso` `camera` `percorso` `giri` `nemici` `seme` `vesti` `evento` `senza` `aria` `tasti` `foto` `luoghi` |
| City | `citta` `negozio` `taverna` `scheda` `evento` `tasti` `premi` `passo` `foto` |
| Event | `evento` `passo` `premi` `attesa` `foto` `eventi` |
| Title | `titolo` `passo` `foto`, e `--avvia` che preme A da solo |
| Viewer | `modelli` `foto` |
| a che punto è la storia | `bandiere` `demoni` `compagni` `borsa` `soldi` `incarichi` `fatti` `nome` |

`--foto=file.png` salva un'immagine e chiude: è il modo per confrontare con Pocky. `--seme` rende tutto ripetibile.

In battaglia, sulla striscia dei comandi e negli elenchi (come nel gioco, provato in Pocky): X mostra che cosa hanno addosso tutti, Y apre le schede (serve l'App Demon Analyze), R fa giocare la squadra da
sola, L lo stesso cercando i punti deboli (serve Auto-Pinpoint), B ferma. `--app=16,127` accende le App, `--riserva=78,245` mette demoni in riserva per provare Swap, `--sanno=124,125` dà ai tre demoni abilità in più e i PM per usarle.

Fra i `tasti` della battaglia: `giro:0-99` gioca un incontro dopo l'altro e scrive com'è finito ognuno, `abilita:1-99` lancia ogni abilità da noi e da loro, `regge` tiene in piedi i nostri e dal terzo turno lascia ai nemici un PV, anche partendo dalla mappa (serve a vedere le scene di vittoria), `malconci` ferisce due compagni e dà a tutti Diarama e Media, `vinci` gioca da solo, `schede` e `nemici` aprono le schede, `analisi` la finestra che le fa scegliere, `effetti` il pannello di X, `ghigno` fa sorridere un compagno e un nemico, `auto` e `punta` fanno partire la battaglia automatica, `torna` esce, `ancora` ricomincia, `xN` salva N foto di fila,
`noi:Agi` e `loro:Zan` fanno lanciare un'abilità a chi non ce l'ha.

In più, dovunque: `--guasto=battaglia` provoca un errore apposta. Un errore vero, o quello, compare in rosso in cima allo schermo e nel
registro (`Trouble`).

## I salvataggi

I due posti del gioco, `posto1` e `posto2`, si scrivono e si riaprono dal menu del campo, Burroughs, Save e Load: compaiono con la bandiera 1029, Difficulty con la 1366. Servono i file `saveload*` della sonda: con
`uscita` preparata prima del 29/12 sera va rilanciata, e finché mancano Burroughs resta spento. Caricare non chiede conferma: fra i testi della schermata originale non c'è una domanda per farlo.

In più due file nostri in `uscita/salvataggi`, o dove dice `--salvataggi=cartella`: `automatico`, scritto entrando in ogni posto se la squadra sta in piedi (`Playthrough.Fit`), e `salvataggio`, quello
di F5. Dal titolo Load Game apre la stessa pagina del menu: prima i due posti del gioco, poi scendendo questi due. Un file illeggibile si dice e non si apre. I volumi di Audio Settings stanno nel salvataggio, come nel gioco: aprendone uno tornano i suoi, tranne se li si è appena confermati nel titolo. Nei Domini e durante un evento non si salva.

## Il pilota

`--pilota=file` gioca da solo dal titolo seguendo un copione, una riga per volta: preme i tasti, trova la strada (`Footpaths`), combatte,
tratta, dorme, e riapre il salvataggio se perde. Le righe che capisce sono in cima a `Pilot.cs`. Con `--headless --fixed-fps 30
--disable-vsync` una partita da New Game ad Alraune dura meno di dieci minuti. È la prova che i pezzi stanno insieme.

**Come combatte** (`Burroughs.Battle/Tactician.cs`, nostro: è un giocatore di prova, non una regola del gioco). Di ogni mossa conta i PV che toglie e le icone che lascia; le icone rimaste valgono quello che i prossimi in fila saprebbero farne, fino in fondo
al turno. Da qui viene il resto: passa se il punto debole ce l'ha un altro, non colpisce chi annulla, riflette o assorbe, finisce chi può cadere, cura secondo il rischio di cadere, rianima, potenzia e indebolisce contro chi dura. Le previsioni usano le formule
di un'azione vera senza tirare dadi (`BattleRules.Foresee`).
- **Che cosa sa**: le resistenze di tutti e le abilità dei nemici anche alla prima volta che li vede, come chi gioca con la guida accanto. Non sa che cosa faranno.
- **Che cosa non fa**: cambiare squadra col comando Swap, scegliere i demoni pensando al prossimo boss, usare le abilità che danno Smirk o icone, chiamano o fanno scappare.
- **Quanto vale**: `attrezzi/duello` fa giocare gli stessi scontri al pilota di prima e a questo. Numeri nel diario del 30/12.

Con `--ripresa` e `--write-movie file.ogv` fa tutto con calma, passando dai menu, per farne un filmato. I testi li gira come chi ascolta: A
mezzo secondo dopo la fine della voce, o due secondi e mezzo dopo che il testo è scritto se voce non ce n'è. È la regola di `MIKADO_LEGGE=16,150` in Pocky (ramo `registro`).

**Righe mai girate** (`copre`): su una copia del progetto ogni riga segna quando ci si passa, e sommando giri e partite `mai.py` dice quali non sono mai girate. Un giro dice che non ci sono
guasti in ciò che ha toccato; questo dice che cosa non ha toccato. Le istruzioni sono in cima a `mai.py`.

Con `--persona`, insieme a `--ripresa`, gioca come farebbe qualcuno: tempi irregolari, sguardi in giro, voci scorse prima di scegliere, non sempre la mossa migliore, cure dal menu del campo. A parità di
`--seme` si ripete uguale. `attrezzi/provini.sh 1 2 3` gioca `gameplay.txt` con più semi, in piccolo e insieme, per scegliere quale girare in grande. Righe utili nei copioni: `vinte N`, `aspetta N`, `menu tasti`
(`a` `b` `x` `y` `u` `d` `l` `r`, `f` per una foto). `fondi N` spende i punti nelle App utili, va da Mido e prende
fino a N dei suoi consigli, solo se chi nasce supera i due che si perdono; dopo due sconfitte di fila il pilota lo fa da sé, prima di allenarsi. Fuori dai copioni, `--fugge=N` fa tentare la fuga le prime N volte che si può. `preferisci TESTO` sceglie, da lì in poi, la risposta che comincia con quel testo. `conserva` salva solo dove si può; `salva` invece si ferma. `--salta=1` fa di un copione un elenco di posti da provare: un `luogo`, `evento`, `porta`, `parte` o `viaggia` che non riesce si segna `SALTATO` e si passa oltre (a un `luogo` si prova anche da ogni terminale acceso). `ferisci N` abbassa i PV e insegna un'abilità: solo per le prove, mai in un filmato.

`--traccia=1` scrive ogni comando degli script con i passi che ha preso, le voci e, in battaglia, turni e colpi: le stesse cose del registro di Pocky, così i tempi si
confrontano riga per riga. `--senza=figure` disegna un fondale senza nessuno davanti.

## I giri automatici

Servono ad aprire ciò che il pilota non incontra mai. Finiscono con una riga `FINE` e con codice 1 se qualcosa si è rotto.

- **Le scene** (`SceneTour`): `Event.tscn -- --giro=eventi --volte=40 --seme=3`, poi `luoghi`, `taverna` e `citta`. Fa partire da sola ogni procedura di ogni script, con risposte, bandiere, incarichi e borsa a caso, finché i suoi comandi
  non sono passati tutti. Metà delle volte è in corso uno degli incarichi che lo script guarda: di secondari ne sta in corso uno solo, e fino all'1/1 quei rami non partivano quasi mai. Le scene `e9xx` (prove di chi ha scritto il gioco, con cicli senza fine) si chiedono con `--giro=e9`. Elenca guasti, scene che non finiscono e comandi mai eseguiti. Il 30/12: 92% dei comandi degli eventi, 97% dei luoghi, 95% della taverna, 89% della città, nessun guasto rimasto.
- **Gli inneschi** (`Field.Cues.cs`): `Field.tscn -- --giro-inneschi=tutti`, o i numeri delle mappe. Per ogni riga che lega uno script a un punto accende solo ciò che la fa valere, mette Flynn lì davanti e guarda che
  parta proprio quello; poi rifà con un incarico in corso. Tre minuti. Il 31/12: 689 righe, 572 a posto, 113 senza script (porte che la storia apre e basta), 4 spiegate: una del DLC, il portone di Naraku che parla uscendo,
  due punti uno sull'altro.
- **I luoghi** (`Field.Tour.cs`): `Field.tscn -- --giro-luoghi=tutti --passi=300`, o i numeri delle mappe: `22,23`. Entra in ogni zona da ogni ingresso, tre volte (senza bandiere, con tutte, a caso), cammina a caso, tira colpi e preme A. Dice chi
  cade, che cosa dà errore e quali porte non si raggiungono da nessun ingresso. Il 30/12: 174 zone, 921 ingressi, 1203 porte, nessun guasto e nessuna caduta vera. Senza strada solo i due scavi della zona 9 di Tokyo, dove nel gioco non porta
  nessuna porta e nessuno script: è un avanzo, come la zona 10. L'ingresso 3 della zona 22/5 sta in aria: nessuna porta lo usa.
- **I Domini**: lo stesso giro con `--giro-luoghi=domini`. Tre volte gli undici con un numero, e ventuno piante a caso per ognuno degli undici ingressi a caso; di ogni pianta guarda che si arrivi all'uscita, al forziere e alle caselle segnate.
  Il 30/12: 264 entrate, 508 caselle, nessun guasto e nessuna caduta.

- **Gli incarichi secondari**: riga `compi N` in un copione, da un salvataggio avanti nella storia (`riprendi`, `compi 123`, `fine`). Il pilota prende l'incarico, salta all'ingresso più vicino a ogni sua scena, persona o guardia, combatte e
  riguarda da capo. Finisce quando l'incarico è a posto, o, nelle consegne, quando l'oggetto è in borsa: quelli chiesti si tolgono prima, per vedere se il gioco li dà. Le scene che comincia qualcuno in città partono da qui, tranne
  quelle di chi rinuncia. Una guardia si prende sempre da lontano: con Flynn addosso non compare (`0x001F96A8`). Non prova le strade, che sono
  del giro dei luoghi, né gli oggetti lasciati dai demoni o trovati scavando: per quelli dice `SALTATO`.

`Faces.tscn -- --demoni=50,169,518 --foto-in=CARTELLA --ai-passi=40,140` mostra i demoni che parlano da vicino, uno per uno, ai passi detti.

Le scene che partono camminando il giro dei luoghi le ferma: le prova l'altro. Gli incontri hanno il loro (`laboratorio/attrezzi/incontri.sh`).

## Chi disegna che cosa

| File | Che cosa |
|---|---|
| `GlbScene`, `StageMotion`, `StageBoards` | carica i GLB e usa ciò che sta negli `extras`: shader, luci, texture che scorrono, ossa rivolte alla telecamera |
| `StageGlow` | bagliore e filtro dello schermo |
| `Shade` | le ombre di Flynn e dei passanti ([mappa.md](mappa.md#ombre)) |
| `EnemySprite` | le figure 2D animate |
| `Hero`, `Herd`, `Crowd`, `Fixtures`, `Trove`, `Signs`, `Alarm` | ciò che sta su una mappa |
| `BattleMenu`, `BattleBanner`, `BattleResult` | menu, scritte e schermata dei risultati |
| `CampMenu`, `SkillBook` | menu del campo, con la griglia e il denaro dietro (`CampMenu.Grille.cs`, i passi in `Curtain`), con le domande nella finestra dei messaggi (`Inquiry`); nomi, aiuti e segni delle abilità, comuni con la battaglia |
| `ResultCourse` (in `Burroughs.Play`) | la schermata dei risultati passo per passo, senza disegno |
| `Rewards` | la sequenza dei risultati, dopo una battaglia e dopo un incarico |
| `Battle.Effects.cs`, `Battle.Sounds.cs` | effetti, telecamera, musica e suoni della battaglia |
| `BattleTale`, `Battle.Parley.cs`, `Battle.Results.cs` | script di battaglia, trattative, fine battaglia |
| `EventView`, `QuestView`, `FilmedScene`, `NameEntry`, `PlaceTitle` | ciò che mettono in scena gli eventi |
| `Talkers` | i demoni che parlano da vicino, Caronte compreso: pezzi e moti (`TalkerPose`) |
| `Sounds`, e `Ambience` in `Burroughs.Field` | effetti, voci, musica; i rumori posati sulle mappe e i versi dei nemici |
| `Sprites` | ritagli e caratteri dell'interfaccia |

## Menu a schermo singolo

I menu si disegnano nelle coordinate dello schermo inferiore del 3DS e si spostano leggendo `config/hud_layouts.txt`, lo stesso file di
Pocky (`HudLayout`). Una correzione lì vale per tutti e due.

## Verso una versione "alla Godot"

Intenzione dell'autore, senza scadenza: scene, risorse, animazioni e shader apribili nell'editor, con le regole che restano in C# puro. Il
momento buono è dopo la tappa 6. I file ricavati dal gioco restano comunque in `uscita`.

## Quando cade Godot e non noi

Il 31/12 un giro senza schermo di molte ore è caduto dentro `AudioServer` (lettura del nome di un bus): Godot tiene i volumi vecchi di un suono per un paio di fotogrammi, e senza schermo ne passano migliaia al secondo mentre il filo
dell'audio li sta leggendo. A velocità normale quei fotogrammi durano abbastanza. Nei giri senza schermo adesso i volumi non si muovono (`Sounds.Slide`, `Source.Turn`), e in partita si toccano solo se cambiano davvero.

## Dopo "Load complete."

Misurato in Pocky a ogni fotogramma, dal menu del campo e dal titolo: uguale. `Burroughs.Events/Departure.cs`, in trentesimi di secondo dalla A: 4-8 la finestra si spegne; 9 sparisce la figura; 10-13 la scheda scivola a sinistra di 120 punti
a passo (larga 422, come dal fabbro); 11-19 i tasti in fondo si alzano di 3 e cadono, uno a passo (`Beats.Dropped`); 22-33 tutto si spegne in dodici passi; poi si apre la partita. La fascia d'aiuto resta vuota. Funzione non trovata: in
`0x0028DA74` i moti dei tasti sono animazioni di un file, e si e' letto solo lo 0.
