# A piedi

Regole in `Burroughs.Field`, scena `viewer/Field.tscn`. La mappa del mondo è la stessa scena con altre regole: [mappa-del-mondo.md](mappa-del-mondo.md). Unità del gioco: cento sono circa un metro.

| Tipo | Compito |
|---|---|
| `FloorTable` | di che cosa è fatto il pavimento, per il rumore dei passi: la zona (`MapSystemTable`, tabella 3), e i riquadri che fanno eccezione (`MapYukaTable`, tabella 3) |
| `Ground`, `GroundFace` | collisioni: spinge fuori da muri e pavimenti, dice se un muro copre la vista |
| `Walker` | chi cammina, e il colpo di spada |
| `FieldCamera` | la telecamera dei dungeon |
| `Prowlers`, `Prowler` | i nemici in giro |
| `Doorways`, `Passage` | che cosa si sta toccando, e il gesto per passare. Gli eventi scattano da qualunque lato si arrivi, il resto solo se lo si guarda (`0x002E00F0`) |
| `Hoard`, `Finding` | forzieri e cristalli, e il gesto per raccogliere |
| `ScanShot` | la ripresa del Guanto che esamina un posto nuovo |
| `Maze` (in Formats) | le piante dei Domini |

## Passo e telecamera

- Il corpo fa 20 unità a passo, subito e senza inerzia; la figura lo insegue di un terzo per volta, e da lì viene la morbidezza. Le direzioni
  sono trentadue, la levetta a metà corsa non fa camminare piano.
- Gli angoli sono in gradi, 0 verso +Z e 90 verso +X, e `Turn.Between` butta via i decimali: fa così il gioco.
- Fra i muri di una zona ci sono quadrilateri sdraiati, con la normale in su: il gioco li salta quando carica (`0x001C2240`, normale oltre 0,9). Tenerli
  significava un piano senza confini: a Ueno Flynn camminava a mezz'aria. I muri a triangoli non hanno questo scarto.
- Alcune stranezze sono volute, e il commento lo dice: il primo passo che non segna l'angolo, l'ultimo bordo superato che vince sul più stretto.

- **I tasti** (`0x002D1DA0`): L e R girano; B, o L e R insieme, rimettono la telecamera alle spalle, 12 gradi per passo, e da più di 100 si parte già a 45; la croce a destra e a
  sinistra passa fra le tre distanze (`FieldView.Dungeons`), di colpo. Appena arrivati o appena rimessa a posto, per tre passi non ascolta.
- **Sulle scale** l'occhio segue la pendenza: `Ground.Rise` dice quanto il piano inclinato è più alto là dietro, e l'occhio ci arriva di 20 per passo restando lontano uguale (`0x0021AFF4`, `0x002773EC`).
  Se ci si è sopra lo dice il corpo, non la figura che lo segue (`0x0028075C`), e l'altezza si prende alla fine del giro della telecamera, prima del passo (`0x002D27E8`); chi salta un vuoto tiene quella di prima.
  Passo e telecamera rigiocati contro Pocky in **158 zone su 160** (`attrezzi/passi/zone.py`, 31/12): 307 passeggiate a caso su 316 uguali fino in fondo, 101.498 passi. Le altre nove: otto cominciano mentre Flynn alza il Guanto o dentro una scena
  (1/2, 16/1, 20/4, 23/1), una incrocia un passante che il banco non carica (2/7). Fuori restano solo 5/99 e 17/99, senza pavimento. In più le dodici zone della [mappa del mondo](mappa-del-mondo.md).
- **Le inquadrature di un luogo** (`PlaceView`, `0x002D27F8`): quattro arene, 25/3, 26/1, 27/1 e 28/1, ne hanno una sola, da lontano e dall'alto (700 e 50 gradi d'apertura; 550 e 55 l'ultima).
  Lì la croce non cambia niente, i muri non avvicinano l'occhio, e la sua altezza la dà una formula per ciascuna, secondo dove sta Flynn e da che parte si guarda (`0x001F82AC`). A 10/8 la seconda distanza è un po' più bassa.
- **Le scatole attorno alle cose ferme** cominciano dal lato davanti: allo spigolo il primo lato che spinge decide dove si finisce.
  Lo stesso piano lo ferma, con 28 di margine.

## Le zone del pavimento

`FloorZones` legge `MapYukaTable`, tabella 0: riquadri larghi, profondi, inclinati e girati, cinque sopra il pavimento (`0x00277F9C`). Conta il primo che una sfera di 45 attorno ai piedi tocca (`0x0028075C`).

| Tipo | Quanti | Che cosa fa |
|---|---|---|
| 3 | 198 | la pendenza che la telecamera segue |
| 8 | 1324 | quanto è buio per le figure, da −2 a 2: `FigureLights.Under`, un quinto della strada per passo (`0x001E38F8`) |
| 1 | 85 | scotta: vedi sotto |
| 2 | 24 | un laccio: vedi sotto |
| 4 | 294 | numera il pavimento della mappa 22, per i suoi blocchi sospesi: vedi sotto |
| 6, 7 | 180, 229 | solo sulla mappa del mondo |

Misurato in Pocky a Naraku 2: i nove riquadri punto per punto, l'occhio in cima e in fondo alla scala, i colori delle tre luci passo per passo.

### I blocchi sospesi della mappa 22

`Isles` (`MapYukaTable`, tabella 1, 285 righe; `0x001E2C94`, montati da `0x002F3FC4`). Il suolo di quella mappa è invisibile e c'è sempre; ciò che si vede sono i blocchi, che spuntano davanti a
Flynn e spariscono dietro. Ogni blocco dice da quali riquadri numerati lo si vede, al più otto. Quando Flynn ne calpesta uno, quello vicino a meno di 300 c'è subito; gli altri aspettano un passo ogni
cento di distanza, spuntano in 16 con un suono (265) e, lasciati, spariscono in altri 16. Entrando in una zona quelli attorno a dove si arriva ci sono già (fino al 31/12 si guardava prima di aver spostato Flynn, e il pavimento compariva quando si muoveva). I modelli sono due, appoggio e scala (`m022_blk01` e `02`,
animazioni 00, 01, 02), in nove copie e tre: chi non ne trova una libera aspetta. **Serve rilanciare la sonda** (`--solo luoghi`): senza, si cammina sul vuoto come prima e il visore lo dice. Letto e
provato da noi; in Pocky non visto.

### Pavimenti che fanno male

- **Scottare** (`Scorch`, `Ordeal`, `0x001FB03C`, `0x00272A4C`): si paga appena ci si mette piede e poi ogni 500 unità percorse; fuori, il conto si consuma camminando. Flynn e i tre in campo perdono il 3% dei PV
  massimi, almeno uno e mai l'ultimo (`0x0027F40C`), e col 15% restano avvelenati se il veleno non lo annullano, riflettono o assorbono (`0x0027F228`). In 5/9 si paga ogni 1500 unità, il 5%, col 5% di veleno.
  Flynn si ferma 11 passi. I passi lì sopra suonano come il materiale 4. Sono pozze a Naraku 4, nella mappa 12 e nella 4.
- **Lacci** (`0x00272754`): invisibili finché non ci si passa, poi mani rosse (`map/unit/u006`) tengono Flynn per 120 passi. Ogni passo con la leva inclinata ne toglie 2, ogni tasto premuto 3. La leva dritta in su non conta:
  è un errore dell'originale, tenuto. I nemici intanto si muovono e lo raggiungono. Un laccio scattato non scatta più finché nella sua mappa non si riformano i cristalli (`0x001FC270`), e il salvataggio lo ricorda.
  Il gioco lo ricorda per numero e non per mappa, quindi ne può disarmare uno altrove: tenuto anche questo.
- **Veleno** (`Playthrough.Ache`, `0x002565B0`): chi è avvelenato perde il 5% ogni 1000 unità, 3000 sulla mappa del mondo, e non muore. Lo schermo trema per 15 passi.

- **I due conti** partono da 100 (scottature) e 1000 (veleno) ogni volta che si torna sulla mappa da un'altra schermata (`0x001D2B14`, riga 8 della tabella delle modalita' a `0x00446E00`): caricando, a fine battaglia, uscendo da una citta', un terminale, un negozio o una stanza. Cambiando zona, chiudendo il menu e dopo una scena che gira sulla mappa no. Visti in Pocky uno per uno; un bar no (nei nostri stati la porta e' chiusa).
  Da noi `Playthrough.Afoot`. Prima partivano da zero, e il primo passo faceva male subito.
- **Chi si scotta o resta preso torna col corpo dov'è la figura** (`0x00272A78`, `0x002727AC`): se no scivolerebbe avanti di un'altra ventina di unità. `Walker.Halt`.

Confrontati con Pocky passo per passo il 01/01 (`attrezzi/pericoli_pocky.py`): quattro scottature di fila nella 4/2 negli stessi passi e negli stessi punti al centesimo, il laccio della 1/5 con la leva e i tasti; il primo dolore del veleno, dopo 1000 unita', solo contro la regola nelle prove. La pozza lenta della 5/9 (1500) anche: terza scottatura nello stesso punto. Non confrontati: il
veleno che si prende scottandosi, la mappa del mondo. Dei tasti che liberano dal laccio il gioco ne guarda quattro (numeri 0, 1, 9 e 10 di `0x002BFFBC`), noi tutti quelli della mappa.

## Nemici in giro

Ogni punto della zona ha il suo nemico, nascosto finché Flynn non è alla distanza giusta. Sbuca, passeggia, guarda; se vede Flynn lo insegue
in uno di tre modi secondo la sagoma, uno alla volta, con al massimo un cambio. Dopo dodici secondi senza novità rientra.

`Prowlers.Touch` dice contro chi si combatte e chi comincia (`Opening`): di spada la squadra, alle spalle loro, altrimenti si tira. I nemici
messi dalla storia sono `Sentry`: fermi (o a caccia, se `Watches`), con il loro incontro. Li mette `Prowlers.Post` prima degli altri (`0x001F9290`): chi ha Flynn a
meno di 200 comincia nascosto e sbuca quando lui si allontana. Per questo chi perde, paga Caronte e riappare accanto alla guardia non ricomincia subito: la guardia
non c'è, torna appena ci si sposta, e a tornarle a meno di 60 si combatte di nuovo. Letto e visto in Pocky con Orthrus. Chi insegue e rinuncia rientra con lo
stesso incontro e aspetta 240 passi (`0x0020AED8`).

**Rigiocati passo per passo** (31/12, `attrezzi/nemici/angolo.py` e `prova.sh`): 7634 passi di Pocky con un nemico messo in caccia dietro un muro, chi insegue, chi aggira l'angolo, chi taglia la strada, chi carica, chi rinuncia.
Poi 822 passi di agguati (`MODO=99`): 363 di salto, 235 di chi sbuca, 170 di chi è radunato. Tutto uguale tolti i passi in cui la memoria è stata scritta a mano. Cinque cose erano sbagliate da noi e adesso no:
- chi **taglia la strada** mira dove Flynn sarà solo se Flynn si muove (velocità vera, 20 o 0, a `+0x20` del gestore); fermo, gli va addosso;
- in curva rallenta girando da **tutt'e due** le parti (`0x0027F150` è un valore assoluto);
- chi è stato **radunato** da un allarme (`+0x13D`, `Prowler.Rallied`) non rinuncia per la lontananza da casa, con un muro in mezzo non cerca l'angolo, parte già di corsa e va da uno a quattro più svelto (`0x00209E54`);
- chi **salta o sbuca** ha per casa il punto da cui esce (`0x001F9258`, `0x001F90B0`): prima, se la sua era lontana, atterrato rinunciava subito;
- chi è radunato si dispone sull'angolo che la telecamera ha **in quel passo**, non su quello di quando è scattato l'allarme.

Quali gruppi girino in una zona lo decide la storia: `EncounterArea.Choose` prende la prima riga con la sua bandiera alzata e quella che la
spegne ancora giù (`0x002BA9D8`). Dopo la riga vengono 24 liste che il gioco prenderebbe a turno (`0x002C0C74`), ma sono vuote in tutte e 330: niente da rifare.


Le guardie di un incarico (`Sentry.Mission`) hanno ognuna una bandiera sua, da 784, che si alza battendola e si azzera quando l'incarico cambia (`0x001F9880`, `0x002741CC`).
Possono avere uno script che parte al contatto, prima della battaglia, e uno per dopo (`Ahead`, `Afterwards`, `0x002D2B2C`): quello di prima può chiedere un'altra battaglia al
posto della loro. È così che si contano le sette salme di Shinjuku (incarico 210, `e710_01`): all'ultima arriva l'incontro 23, e poi `e094`. L'incarico N ha lo script 500 + N.

**Guardie a turno** (`Sentry.Shifts`, byte 10 = 2: le otto dell'incarico 129, a Naraku). In giro ce n'è una sola, la più vicina a Flynn (`0x00253DE0`); chi è nascosta conta 300 in più. Se un'altra diventa più vicina,
quella fuori svanisce in 15 passi e tocca a lei. Non rientrano dopo dodici secondi, vedono anche se non le si inquadra, inseguono senza fiato e senza limite di distanza. Letto; coperto da una prova, non visto in Pocky.

### Agguati

`Ambush` e `Ambushes` (`MapEnemyTable`, tabelle 2, 3 e 4: 147 righe in 27 mappe). Entrando in una zona si tira a sorte quali ci sono: quasi sempre cento su cento finché la loro bandiera è spenta, poi venti o trenta.

| Tipo | Quando | Che cosa succede |
|---|---|---|
| `Alarm` (tabella 2, `0x002D29F4`) | si mette piede in un riquadro | tutti i nemici qualunque della zona si accorgono di Flynn. Chi è in giro e lo vede parte (`0x0020C56C`); chi è nascosto sbuca se è entro 1500, se no compare attorno a lui, a ventaglio (`0x002DFAD4`) |
| `Burst` (tabella 3, `0x001F9020`) | si oltrepassa una riga, nel verso giusto | uno sbuca in un punto scritto, in venti passi, e resta di guardia (`0x0020CCC8`) |
| `Leap` (tabella 4, `0x001F90E4`) | si mette piede in un riquadro | uno salta giù da un punto a un altro, di solito in venti passi, e insegue (`0x0020C974`). Usa l'animazione 3 dei modelli |

Serve sempre un nemico nascosto da spostare: se non ce n'è, l'agguato va perso. Le guardie non rispondono. Nel gioco gli agguati ancora da fare restano nel salvataggio; da noi, caricando, si tira di nuovo a sorte.
Un richiamato che non trova posto da noi torna nascosto; nel gioco resta fra i fermi senza figura.

**I Fiend** (`Playthrough.Haunt`, `0x0026FD14`). Sette demoni che quasi nessuno incontra: David, Trumpeter, i Cavalieri e gli altri. Aprendo un salvataggio ognuno si tira a sorte da sé,
uno su 256, e la sua bandiera fa comparire in un posto lo script `msNN_majin`, che avverte due volte e poi combatte (incontri 391-397). Che si dica sì o no, dopo non c'è più.
Quello del posto in cui si era salvato non si ritira. Mappe 14, 3-8, 5-6, 7, 8, 12 e 13; l'ultimo vuole la bandiera `0x648`. La bandiera dopo la sua (`0x571`…) lo terrebbe lontano per sempre, ma non abbiamo
trovato chi la alzi. Fatti incontrare dal pilota con la bandiera alzata a mano; in Pocky non visti.

**Zone vuote** (tabella 1, `0x0021BFEC`): fra due bandiere della storia in 26 zone non gira nessun nemico qualunque. Naraku, dalla bandiera 396 in poi, è una di queste.

## Persone

`MapNpcTable`: chi c'è, fra quali bandiere, che cosa dice (`MapPerson`). Chi ha una strada (tabella 1) la percorre a 4 unità per passo e, arrivato in fondo, ricompare
all'inizio (`Passerby`, `0x0021E128`). Flynn non ci passa attraverso: sta a 70 da chi è fermo, a 50 da chi cammina. Con A si parla al più vicino entro 90, se lo si ha davanti
(70 gradi per parte); sulla mappa del mondo basta stare entro 200 (`0x001D3410`, `0x001FA75C`). La procedura sta sempre nello script del posto, anche se si chiama come un
evento: `e094_03` c'è in `m001` e in `e094`, e il gioco usa la prima. Mentre uno parla gli altri spariscono e la telecamera gli sta di fronte, a 400 (`0x002712D4`).
I passi di chi cammina hanno tre coppie di suoni, secondo la distanza (`226`-`22B`, `0x00274FF0`).

**Chi si vede** (`Passerby.Seen`, `0x00274A08`): chi sta entro 50 gradi da dove guarda la telecamera; sulla mappa del mondo solo i tre più vicini a Flynn. Chi le sta addosso (meno di 85 in piano, sotto di lei di meno di 250; 130 per
le figure 5 e 6, più basse) non si disegna, se no coprirebbe tutto. Con la telecamera ferma di uno script (`0D1`, modo 3) restano solo gli arredi 16, 17 e 22. Chi non si disegna cammina e si sente lo stesso. Rifatti da noi 13 giri di passanti
registrati in Pocky (`attrezzi/gente`, 15 persone in sei posti): posizione e verso uguali in tutti i passi tranne uno, di un arrotondamento; chi si vede, uguale in tutto tranne quattro passi con l'angolo sul filo.
Il contatore a `+0x34`, che oltre 15 li fermerebbe, nel programma non lo alza nessuno.

## Passaggi

| Tipo | Come si passa |
|---|---|
| confine fra zone | camminandoci dentro |
| porta | A |
| cunicolo, salto giù | croce giù, poi A |
| bordo da scalare | croce su, poi A |
| portone di Naraku | A, riporta in città |
| uscita di un luogo (`0A`) | camminandoci dentro, si finisce sulla mappa del mondo |
| punto di un evento | camminandoci sopra, o con A se va esaminato |
| varchi e barriera di un Dominio | A, poi una domanda |
| rampa fra due piani (`27`) | camminandoci dentro: cambia solo il piano della [mappina](mappina.md) |
| bordo di un sogno (`29`) | camminandoci dentro: una voce richiama Flynn |

Un confine conta quando lo si oltrepassa nel suo verso, dovunque si guardi (`0x00281248`); per gli altri bisogna anche guardarlo.

**Buio**: cresce e cala di 16 su 255 a ogni passo (`*(0x447A78)+0x34`, acceso da `0x00273A98`). Dal tasto A comincia al passo 2 per una porta, 12 arrampicandosi, 22 in un cunicolo, 54 cadendo in un'altra zona. Dopo una porta o un confine
si è liberi subito, e la luce torna mentre si cammina.

**Chi ne ha già novantanove**: dai forzieri, dagli armadietti e dai caduti che estraggono a sorte esce lo stesso, ma resta lì, e lo si dice (`scr_takara_over`, `0x0021E888`, `0x001BC190`). Il forziere resta aperto. Ciò che si raccoglie passa dalla borsa della partita, che lo segna agli incarichi che lo aspettano (`0x00295CBC`).

**Contenuto tagliato**: quattro porte che dalla Tokyo distrutta e da quella infernale tornavano nei Dominii 6, 7, 9 e 10 (`02702001`, `02802001`, `03303001`, `03402001`) non hanno una riga che le accenda, e quindi non ci sono mai. Con loro tacciono le tre scene scritte nel programma per
quando non servono più (`e522_01`, `e523_05`, `e528_02`: "You have no business here anymore."; `0x001BEB94`, `0x001BDC08`). Anche `scr_fuusa_0` e `scr_fuusa_1` aspettano la tabella 5 di `MapHaichiTable`, che è vuota.

**Suoni di chi passa e di chi raccoglie**: andando a piedi in un'altra zona (porte `Along`, su e giù, e quella di Mikado 13, `0x2A`) il pavimento lasciato suona un'ultima volta a schermo nero, `207` `20C` `211` `216` `225` secondo il materiale (`0x00316E44`).
La barriera di un Dominio suona `0BC` passandola nei due sensi, `184` se dietro c'è chi lo tiene su (`0x001BC6C0`, `0x001BC714`). Chi raccoglie fa sentire `16D` e i panni, poi il coperchio `0A7` se è un forziere o un armadietto
(`0x00270D50`, `0x00270DDC`). `184` lo fa anche chi si tocca essendo di guardia, prima del suo script; uno scontro chiesto da uno script comincia zitto (`0x001BB460`).

**Suoni e polvere**: chi salta o cade fa sentire il pavimento da cui stacca (`21B` + 2 × materiale), quello su cui atterra (`21C` + 2 × materiale), la voce (`23C`–`23F`) e i panni, che dipendono da che cosa ha addosso (`0x0027FF10`,
tabella 1 di `MapSystemTable`). La polvere (`Dust`, disegnata da `Smoke`) è uno sbuffo per piede correndo e nove atterrando (`0x001F9008`, `0x0027FD54`).

**L'arma** (`0x002C8C90`, stato 3 di Flynn; `Swing`): 27 passi per tutte, e dal 17 ci si può muovere. Ce ne sono quattro, e quale tocca lo decide l'arma che si porta. La spada è misurata in Pocky, a raffica; le altre tre sono
lette, con gli stessi scarti.

| Arma | Gesto | Avanza | Taglia | Si ripete dal | Suoni | Trema |
|---|---|---|---|---|---|---|
| 0 spada | 4 | 51 | 8–11 | 24 | `1F0`, `22C`–`22E` | 4 passi, 8 |
| 1 lama di energia | 22 | 46 | 6–9 | 21 | `1F1`, `22F`–`231` | no |
| 2 lancia | 23 | 112 | 9–14 | 26 | `1F2`, `232`–`234` | no |
| 3 mazza | 24 | 0 | 8–12 | 26 | `1F3`, `235`–`237` | 6 passi, 20 |

**Scale a pioli** (tipi `0x23` in su e `0x24` in giù, 24 e 24; stati 21 e 13, `0x002D47C8` e `0x002E9B20`; `Passage.Rungs`). La posa è quella di un bordo. Dopo A, al secondo passo Flynn è attaccato alla scala più vicina
(`Ladder.Near`, `0x002C8B2C`: figure 2 e 10 di `MapObjTable`, o il segno 102 dove la scala è già nel modello; chi sale vuole la cima almeno 20 sopra di sé): salendo 250 sotto la cima e 25 fuori, scendendo 142 sotto e 36. Poi due unità a
passo, animazioni 15 e 16; il buio comincia al trentesimo passo. Suoni: `212` e `240` alla presa, poi `212`-`215` ai passi 11, 28 e 41 (e 1 scendendo), sempre coi panni. In cima ci si rialza come da un cunicolo (stato 25), in fondo si è in piedi e
basta. La telecamera taglia: salendo 200 dietro (`0x001F8C1C`), scendendo 350 sopra (`0x0021B90C`), e poi segue di metà a ogni passo (`0x00282314`). Fino al 31/12 erano trattate come bordi da scalare e salti.
**Confrontate con Pocky** il 31/12 (mappa 1, zona 5, su e giù): posa, inquadrature, buio, suoni e tempi al passo. Il gesto della presa entra di colpo, al taglio (`0x002D4BAC`).

**Quando si arriva** (`0x001BF89C`, `0x001BF0D8`; misurato in Pocky per cunicolo, bordo, scale, salti): chi si rialza rivede la luce dal secondo passo e si muove al diciannovesimo; chi scende da una scala aspetta quattro passi, libero, e la luce sale
intanto. Cambi di posto: cunicolo 59, bordo 30, scale 50, varco 57, colonna 112. **Ogni gesto si mescola a quello di prima** nel numero di passi che lo stato scrive accanto (`+0x58`): 0 per scale, rialzarsi e atterrare, 2 per chinarsi a guardare, 3 per i salti, 5 per il resto (`Hero.Melts`).

**Tesori della mappa 22**: stanno a mezz'aria. Flynn non si china: venti passi in piedi, poi il gesto 14, e la telecamera guarda da 80 più in alto (`0x00271930`, `0x003082EC`), confrontato con Pocky il 31/12. Ovunque, arrivata, lei gira ancora di dieci gradi in 450 passi.

**Colonne di luce** (tipo `0x25`, sette, mappa 29; stato 35, `0x00272ED4`; `Passage.Lift`). A, e Flynn sta in mezzo voltato come la porta; al dodicesimo passo la colonna si accende (`u015_m01`, suono `0C0`, `0x0021DE1C`) e lui sale:
98 numeri a `0x0040482C`, che sono una salita dolce ai due capi di 977 unità in 119 passi. La telecamera sta ferma a 600 e lo segue con lo sguardo (`0x00307AEC`). Buio dal novantacinquesimo passo, e di là si è in piedi. **Confrontata con Pocky** il 31/12 (mappa 29, zona 1): tempi e inquadratura uguali; i muri lì non erano caricati.

**Varchi delle isole** (tipo `0x26`, 29, mappa 22; stato 36, `0x00272FE4`; `Passage.Pull`). Tirano Flynn al centro di un decimo per passo (suono `0C1` dopo otto passi, sedici dalla zona 3), poi se lo prendono verso l'alto, di tre in più a
ogni passo, col gesto 6 e la voce `23B`. Buio dal quarantesimo. **Le zone 3 e 7 stanno a testa in giù**: tornando di lì la telecamera si rovescia di dieci gradi a passo mentre si parte (`0x00307B7C`), andandoci si arriva rovesciati
e dopo trentacinque passi il mondo si raddrizza (stato 24, `0x00271FF8`, `0x00307D20`). All'arrivo si atterra sempre come da una caduta.

La telecamera è quella di quando si cammina: lo sguardo resta su di lui, l'occhio in alto recupera un terzo di quanto manca a ogni passo. **Confrontato con Pocky** il 31/12 (dalla zona 2 alla 3), arrivo a testa in giù compreso; il viaggio di ritorno no.
Fino al 31/12 tutti e due erano porte qualunque.

**Buchi** (tipo `0x28`, dodici, tutti sulla mappa 21: quelli del White; stato 17, `0x002EA4C0`; `Passage.Plunge`). Croce giù, e la posa è quella di un tombino ma a 110 dal centro. Dopo A Flynn salta dentro: stacco al
ventunesimo passo, in su di 8 e poi 2 di meno per volta, avanti di un quarantesimo; il vuoto (`0E7`) dodici passi dopo (`0x002EAAC8`), e dopo trentacinque il sipario si chiude in dieci. Al buio parte lo script del buco. Finito lo scontro ci si
ritrova fuori, a 250 (`0x002706E8`). Fino al 31/12 bastava A e partiva subito la scena. **Confrontato con Pocky** il 31/12 (mappa 21, zona 2) fino al buio: posa, stacco, volo; la scena dopo no.

**Tombino** (`0x00280054`, 15 in tutto): non ha un verso. Croce giù, e Flynn si gira verso il buco da dove si trova. Il gioco vorrebbe portarlo a 100 unità dalla parte da cui arriva, di 30 a passo, ma smette appena la spinta dei muri tocca qualcosa (`0x0027F6FC`), e il pavimento c'è sempre: **fa un passo solo di 30**. Se il buco è a meno di 60 quella parte la dice lo sguardo che ha, se no quello che sta prendendo.
Riquadro `action_manhole` sul buco, girato verso di lui (`0x001FA6BC`); il cartello sta 90 oltre il buco lungo il suo sguardo (`0x001E72B4`). Inquadratura 10 (`0x00307DE4`): in 8 passi l'occhio va a 120 e -110 gradi, alto 210, e guarda 90 avanti, alto 75, tutto contato da dov'era **prima** del passo; poi in 300 passi sale di 40, abbassa lo sguardo di 10 e scivola fin dov'è ora, anche dopo A.
**Confrontato con Pocky** il 31/12: posti di Flynn e telecamera al decimo di unità, riquadro, cartello e gesto uguali.

**La posa** è uguale nei sette passaggi che la chiedono (`0x002E8BA0`, `0x00280054`, `0x002E8F9C`, `0x002E9B20`, `0x002EA100`, `0x002EA4C0`, `0x002D41A0`, `0x002D4838`): tre passi, e dal quarto si ascoltano A e B. Intanto Flynn si accosta
di un terzo a passo (un sesto in altezza) e si gira di un terzo, e **non smette se si preme A a metà**. Misurato in Pocky al tombino, passo per passo; fino al 31/12 da noi A valeva dal dodicesimo.

**Segni durante un passaggio** (`0x001E5D84`, `0x001E83F8`): due bandiere. `0x49FB46` nasconde quelli col cartello aperto: si spegne al primo passo dopo A, al secondo su una scala. `0x49FB45` li tiene vivi: la spengono confini, porte e colonne di luce, e allora chi si
stava esaminando torna sconosciuto; su scale, salti e varchi no, e dalla cima di una scala si comincia già a esaminare il segno di sopra (visto in Pocky). Finché si passa, e per altri due passi, non suonano. Il velo di ognuno segue solo la distanza. Il riquadro giallo sta sul punto se si sale, 80 unità più in là per un cunicolo, 150 per un salto giù.

I terminali si aprono con A (tipo 8, vedi [terminali.md](terminali.md)).

Il tipo è un byte di `MapHaichiTable`; che cosa fa lo decide `0x001B7EA0`. Una porta con una riga che vale (`DoorwayRule`) non fa passare: prima fa partire il suo script
(`0x0027BFBC`).

Le righe stanno in due tabelle, e il gioco guarda prima quella degli incarichi secondari (numero 4, 43 righe buone, `0x0027B980`): incarico in corso, una bandiera accesa, una spenta. Un punto
può quindi esserci solo durante un incarico, o far partire una scena dell'incarico al posto di quella della storia. Poi viene la tabella 2, quella della storia.

**Con un incarico secondario in corso la storia è ferma** (`DoorwayRule.Halted`, `0x0027BB48`; fatto il 31/12, letto). Vale per le righe della storia con un numero di scena fra 1 e 600 (`+0xA`). Che cosa succede lo dice
`+0x1C`: 0 e 1, il punto non c'è; 2, tutto come sempre; 3 (boss), 4 e 5 (scene), il punto c'è ma al posto della scena parte `scr_sq_mq_hajiki` ("Wait a second. You've already accepted another quest"), e poi con 5 ci si
ritrova davanti al punto, a 250, con 4 altrove (`+0x1D`: mappa, zona, arrivo). Tre punti sono esclusi nel codice. Allo stesso modo non si passa da sette ingressi, ognuno fino a una sua bandiera (`0x002817D4`), né oltre il
fondo di un Dominio della storia (`0x001BA7C8`). Lo stesso a Mikado, per i 24 posti dove aspetta una scena della storia
(`CityPlace.Tells`, `+0x7C`, `0x003B9200`). Il pilota, respinto mentre fa la storia, lascia l'incarico.

Uno script senza numero (`ksyometsu`, `akm_fuusa_1`, `ms027_keikoku`) sta nel file della mappa dove si è: sette righe, fra cui gli avvisi delle mappe 27, 28 e 33.

**L'avviso di Burroughs** (`Omen`, tabella 7, `0x00276840`): in 27 righe, una zona o un Dominio intero dove aspetta qualcuno di grosso. Arrivandoci, se non parte una scena, Burroughs lo dice (`scr_boss_warning`).
Una volta sola: lo ripete se intanto si è passati da un posto dove non aveva niente da dire. Due righe, quelle dell'incarico 211, non hanno bandiere e non valgono mai.

Gli altri tipi trattati, da `Doorway.cs`:

| Tipo | Che cosa fa |
|---|---|
| `00` | come un confine |
| `04` | ascensore: A, e la sua procedura di `mapsys_scr` chiede dove andare (`Lift`) |
| `06` | un armaiolo: `e504_03` chiede la parola d'ordine (`050` 2, `084`) e apre il banco che la porta indica (`0DB`, `0DC`) |
| `07`, `09`, `0D` | un negozio di oggetti, un bar, una stanza con persone: il numero sta al posto della mappa. Li mostra `City.tscn` (`Story.Annex`), poi si torna davanti alla porta |
| `10` | qualcosa da guardare con A: di solito uno script. Due porte del campo di Ichigaya (mappa 20) dopo la bandiera 258 aprono invece una stanza, la 65 e la 66: la dice la riga che vale, a `+8` (`DoorwayRule.Room`, `0x0027C378`, `0x001BA488`) |
| `0C` | qualcuno con cui parlare, con A |
| `0F` | uno script che parte passandoci |
| `12` | una porta che c'è sempre (`0x0027BEBC`): il suo script se una riga vale, se no si passa. Il blocco "sealed off" ha un elenco suo, vuoto |
| `13`, `14` | una porta chiusa: A dice perché |
| `15`, `16`, `17` | qualcosa da leggere, con uno script della mappa; il terzo da sé |
| `1F` | tombino: gesto e buio del cunicolo, posa sua (`0x00280054`) |
| `18` | un forziere: lo trattano già i tesori |
| `22` | un vuoto da saltare: A, 40 passi, 18 di volo (`0x001BE7DC`, `0x002C9AD8`); quanto sale lo dice l'animazione. La telecamera gli sta dietro e si gira di un quinto per passo (`0x003079F0`): fino al 31/12 da noi restavano fermi lei e Flynn, che saltava sul posto e poi si trovava di là |
| `23`, `24` | scale a pioli, in su e in giù |
| `25` | una colonna di luce, sulla mappa 29 |
| `26` | un varco che tira su, sulla mappa 22 |
| `28` | un buco con il suo script, sulla mappa 21 |
| `2A`, `2C` | uscite verso un'altra mappa, la seconda con A |

Non si vedono e non fanno niente da noi: `27` (segna in che quartiere si è, `0x001B97FC`) e `29` (cambia il rumore dei passi, `0x001BAE78`). `2B` sono tre ingressi di Domini a caso (vedi Domini).

### Scene d'arrivo

Undici scene partono da sole appena si mette piede in una zona, senza toccare niente: stanno nell'ultima tabella di `MapHaichiTable` (mappa, zona, bandiera da avere,
bandiera che le spegne, evento) e le legge `ArrivalScene` (`0x0027D884`). Il gioco le guarda ogni volta che si ricomincia a camminare: arrivando, tornando da una battaglia o
dalla città, dopo la chiamata di Hope (`0x001B92E4`). La stessa scena ha spesso una riga anche fra le regole delle porte, con un punto che non esiste: lì non serve a niente.

Un'uscita con la mappa da 200 in su porta in città: 201 è la schermata 1 (`0x001BEC58`). La domanda davanti alla barriera di un Dominio vale per la **risposta data**, non per
l'ultimo comando dello script, che dopo guarda una bandiera (`0x0031D6D4`, `0x00297674`).

## I rumori della zona

Torce, acqua e vento (`Ambience`, `0x001D35D0`) si sentono dalla telecamera, in piano (`0x00119B48`), col suono 3D della libreria del 3DS:

- **volume**: pieno fino a 200, poi si dimezza ogni 800 (`0x00105EA0`);
- **lato** (`Ambience.Side`, `0x00377638`): conta l'angolo. A 30 gradi è già tutto da una parte, fino a 120; dietro torna al mezzo. Al massimo 0,9, meno se il rumore è a meno di 250 o sta in alto;
- **dal lato ai due altoparlanti** (`Ambience.Sides`, `0x002A1884`): la radice, 256 gradini (`0x00412D8C`). In mezzo fa 0,707 per parte, e vale per ogni suono a un canale dell'archivio e per le voci; quelli a due canali, musica compresa, escono interi. In più ogni onda manda una parte di sé alle uscite di riserva del processore sonoro, che gliela restituiscono 160 campioni dopo (`SideReturn`): il riverbero nella libreria c'è (`0x0015E930`), ma il gioco non lo accende mai.
  Solo cinque onde a due canali (`184`, `1D4`, `1FC`, `201`, `202`) escono intere;
- **silenzio** (`0x00275A8C`, ripresa `0x00275984`): con lo script `0F3`, col menu aperto, alla fine di un incarico. In battaglia la mappa viene smontata (`0x001BFDD8`). I rumori si fermano e dopo ricominciano da capo.

## Vapore, nebbia e insetti

`MapObjTable`, tabella 3 (`PlumeSpot`, `0x001FA408`): 39 posti su nove mappe, ognuno col nome di un file `effect_editor/*.EPL`. In una zona ce ne stanno al massimo sedici.

- **Il formato** (`PlumeSheet`): 640 byte, e il gioco sulle mappe usa due soli generi su dodici. Nome, tipo e posto di ogni campo li dice **l'editor degli effetti di Atlus, rimasto nel programma**: la tabella di P-SMOKE a `0x0044FEB0`, quella di P-ATOM a `0x00451BB8`. Per gli altri dieci le tabelle vengono dopo.
- **P-SMOKE** (`SM`, *smoke*; passo `0x002DD100`): sale lungo una linea, che il nodo può voltare, e ondeggia di lato sempre più largo. Getti di vapore dalle grate, nebbiolina sui tombini.
- **P-ATOM** (`HA`, *hae*, mosca; passo `0x002D065C`): va dritta dentro una sfera e rimbalza sul bordo. Mosche nere sui sacchi della spazzatura e sul sangue, falene bianche alle luci.
- **Le immagini** sono fisse, `effect/tex/be_0001`–`0022` (`0x002FC16C`): il numero nel file conta da zero. Il fumo è la 8, l'insetto la 9.
- La sonda (`--solo luoghi`) mette file e immagini in `luoghi/effetti`; senza, il visore lo dice e va avanti.

I posti combaciano con la scena (grata, tombino, sacchi). **Confrontato con Pocky** (vapore 6/5, mosche 2/7), leggendo le particelle in memoria e ridisegnandole sulle foto: numero, posti, età e trasparenze uguali. Corretti: la grandezza è da bordo a bordo
(era il doppio), il giro del nodo era al contrario (i quattro versi dei getti), e le immagini girano in senso orario. Il gioco disegna questi effetti dopo filtro e bagliore (priorità `0x80`, `0x001FA594`): `Field.Puff` parte dal colore che, filtrato, dà quello del file.

## Ombre

Chi le fa e chi le riceve lo dice un numero, `shadow`, scritto accanto a ogni materiale (`0x0014E9F4`, `0x002FB5C8`; `StageShader.Shadowed`): 0 la riceve per metà, 1 la fa (i passanti), 2 la fa e la riceve per quattro decimi (Flynn e la sua arma). Vale anche per i
trasparenti: 473 materiali delle mappe. Senza numero, niente. **Serve rilanciare la sonda** (`--solo luoghi`): con i modelli di prima non fa ombra nessuno.

- **La luce** (`0x003085D0`, `ShadeLight`) sta sempre a 50 gradi, a 200 dal centro se la telecamera è a meno di 200, se no a 300. Il centro è Flynn, 20 più in basso; se entro 1100 c'è gente in vista, è la media con loro (mai oltre 400 da lui) e la luce va a 450 più quella distanza.
- **Conta solo la sagoma**: chi la fa è scuro tutto, e l'ombra cade anche su ciò che sta fra lui e la luce, fino al soffitto. Misurato in Pocky con `attrezzi/ombre_pocky.py`, che la isola: uguale alla nostra in 2/7 (due posti) e 6/5.
- **Nel sogno** (mappa 36) il gioco non le monta se all'arrivo lo aspetta una scena, `0C7` (`0x001B8608`). Sulla mappa del mondo mai.

## Il rumore delle porte

Il byte `0x11` della riga dice che suono fa la porta: `STRM_DOOR00` più quel numero, `0x63` nessuno. Parte quattro passi dopo la A (`0x00273530`; a Naraku 2 `0B7`, sentito in Pocky). Lo fanno porte, banchi, locali, stanze, terminali,
persone e punti da toccare (`Doorway.Creaks`), e gli ascensori quando si arriva. Tacciono i punti dietro ai quali c'è un demone forte e che perciò prima chiedono (qui sotto).

## Quanto dura il buio di una porta

Negozi, terminali, bar e stanze spengono in **dieci passi** (stati `0x3A`-`0x3C`, `0x001BD228`, e `0x52`, `0x001BEAA8`); chi esce o cambia zona in sedici (16/255 a passo). Fino al 31/12 da noi erano sedici per tutti. **Al ritorno** la luce torna con tutte e due le lampade insieme, 16/255 a passo e un decimo a passo, moltiplicate (`0x001B8FD4`; misurato in Pocky uscendo dal terminale di Shinjuku, da noi uguale passo per passo: `Field._second`, `Story.Stepped`), e chi arriva da un terminale legge il nome del luogo (`0x001B8DEC`), se non comincia una scena o l'esame del Guanto. **Da bar e botteghe il nome non esce** (chi riprende dal punto di prima salta quella riga, `0x001B836C`) e ci si ritrova **a 250 davanti alla porta**, le spalle alla porta e la telecamera dietro: misurato al bar di Shinjuku e nella bottega della mappa 2, la funzione che mette i 250 non e' stata trovata. Prima da noi la mappa ricompariva di colpo, Flynn attaccato alla porta. Due porte di Tokyo
ne vogliono quindici, solo a una certa bandiera (`0x02702001` con `0x148`, `0x02802001` con `0x291`): non serve,
perché sono fra le quattro tagliate (sopra, «Contenuto tagliato»): non si accendono mai.

## Prima di una scena: la domanda e il buio

- **"I'm detecting a strong demon ahead. Do you want to go on?"**: la tabella 6 (`Peril`, `0x00328D50`) elenca 42 punti da toccare con le bandiere, o l'incarico preso, per cui dietro c'è un boss. Davanti a quelli A non apre: parte `scr_boss_indoor` (stato `0x34`, `0x001BCC98`), e solo col sì si va avanti (`Field.Dreads`). Visto in Pocky con e183_01.
- **Intanto la telecamera va dietro la spalla** (`0x002735C8`, inquadratura 1 della tabella `0x002DF584`: sguardo 145, occhio 165, distanza 130, lato 40): un ottavo della strada a ogni passo (`0x00277830`). Col no torna com'era. `FieldCamera.Hold`.
- **Poi si fa buio in dieci passi e solo allora parte la scena** (stati `0x3C`-`0x3E` e `0x5D`-`0x5E`, `0x0029C660`), che si apre da sola. Vale per tutti i punti in cui si preme A per una scena (`Doorway.Darkens`); le scene che partono camminando non passano dal buio (stato `0x1D`). Segni e cartelli nel frattempo non ci sono.

## I segni sopra i punti, i cartelli e chi sta in piedi

Ogni punto che risponde ad A ha un segno (`BeaconLook`: disegno, cartello, dove sta; tabelle `0x002EABF4` e `0x002526FC`). Che cosa fa passo per passo lo dice `Beacon` (`0x001E5D84`, e visto in Pocky):

| Stato | Si vede | Suono |
|---|---|---|
| mai visto, entro 700 | un rombo col punto interrogativo | |
| mai visto, entro 300 | "Checking" per 31 passi, poi scoppia nel disegno vero in 9 | `1FD`, poi `1FE` |
| visto, entro 2500 | il disegno vero | |
| davanti, o in posa per chi si arrampica o si accuccia | il cartello col tasto, che si srotola in 11 passi | `1FF` |

Il cartello sta 6 unità più in basso del disegno (`0x0025A434`; confrontato sulla mappa del mondo e, dal 01/01, in quattro luoghi a piedi).

**Chi gli sta davanti li vede salire di 55**, anche i segni che il cartello ce l'hanno già disegnato dentro ("Enter", "Exit", "Ride" e le frecce larghe: stati `0xD` e `0xE`, `0x001E7EA0` e `0x001E7F98`), che salgono tutti in una volta.
Fino al 01/01 questi da noi restavano bassi e la testa di Flynn copriva la scritta. Tutti i tipi di punto sono stati messi a confronto con Pocky (`attrezzi/vicino.py`).

**L'anello giallo** lo spegne `0x49F934`, lo stesso interruttore che ferma segni, telecamera e griglia quando il comando non è di chi gioca (`0x002745B0`, `0x001E5D9C`, `0x002D1E3C`, `0x002C884C`).

**Troppo vicini non si disegnano** (`BeaconLook.Closest`, `0x001E85E4`): dalla telecamera al centro del disegno, 210 per frecce larghe, ingressi, "Ride" ed "Exit" (tipi 1–5 e 7), 165 per gli altri. Compaiono di colpo. Da dietro si leggono allo specchio, anche nell'originale (confrontato alla scala di Ginza).
Forzieri, cristalli e armadietti hanno lo stesso segno, ma per il gioco sono sempre già visti (`0x00284AA8`): si vedono da 2500 senza punto di domanda, 110 sopra il punto (140 gli armadietti), e mentre si raccoglie spariscono.
**Segni nascosti** (`0x001E602C`, 31/12). Ogni segno ha un numero di gruppo, con il segno: porte `MapHaichiTable +0x1F`, tesori `ms_takara_Table +0xA`. Zero, si vede sempre; sopra lo zero, solo il più vicino del gruppo; **-1, solo se in mezzo
non c'è un muro**, provando da Flynn + 50 al segno + 50 (`0x0025B6E8`). Il punto è quello del segno, già alzato: così il muro attorno a un forziere non copre il suo. Sono sette porte e sette forzieri, tutti nella mappa 18. Confrontato
con Pocky in tre posti: forziere in vista, ascensore, forziere dietro una porta chiusa.

I segni stanno sotto a chi li copre, ma filtro e bagliore non li toccano: in tutte le foto di Pocky hanno il colore esatto del disegno (misurato), perché il gioco li disegna dopo tutto il resto (`0x001E83FC`): qui hanno gli ultimi posti, dopo `GlbScene.Last`. Da noi li salva una seconda copia dei soli segni
(`Signs.Alone`, `StageGlow.Spare`).

Quelli visti restano nel salvataggio (`Playthrough.Spotted`): il numero è la riga della tabella delle porte, nel gioco un bit a `+0x7D4`. Le frecce larghe fra zone si vedono da 1100 e si esaminano da 800.

**I cartelli da leggere** (`Board`) sono nella tabella 0 di `MapObjTable`: figura `map/obj/obj_NN`, posto, testo. Il gioco monta la figura (`0x0021E3C0`), le mette un muro attorno (`0x0027B100`) e, se è di tipo 6, 7, 9 o 11
e ha un testo, un punto di tipo `1E` a 60 davanti, numerato `0x1000` più la riga (`0x00277E4C`). Le righe con un tipo da 100 in su non sono figure e il gioco le salta.

Chi sta sulla mappa non ha segno: vedi [Persone](#persone).

### La griglia dorata dei passaggi, e la piastra sotto i piedi (01/01)

Due modelli di `map/all` che il gioco tiene sempre pronti (`0x0020D54C`) e che da noi non c'erano, confrontati con Pocky fotogramma per fotogramma (mappa 10, zona 2):

- **`area_next`**: davanti a cio' che si attraversa camminando (tipi 0, 1, 2, `0xA`, `0x2A`) c'e' un secondo volume, largo come il passaggio, da 200 sotto a 200 sopra il suo spazio e profondo 800
  (`0x0027C0EC`), che conta da qualunque parte si guardi. Chi ci sta dentro vede la griglia (`0x00281770`, `0x002C8804`) e, quando si accende, sente `1FF`. Resta accesa mentre si passa. Nove disegni: larghi 300, 600,
  1200, 2200 e 4000, piu' due per chi sale e due per chi scende (`Doorway.Warning`). Da noi `Doorways.Warned` e `Signs.Warn`. Nei Domini non c'e': li' i varchi li crea un'altra funzione (`0x00284C14`).
- **`ar_hit`**: una piastra sul pavimento, 10 piu' in alto del punto, finche' si sta dove si puo' saltare, arrampicarsi o calarsi (tipi 5, `0x1F`-`0x21`, `0x23`, `0x24`; `0x002C8964`): 155 punti. Da noi `Signs.Tread`.
- **Le luci**: la griglia non ha emissione e prende quelle del luogo, come le figure; senza, e' a meta'. Lo stesso per gli strati `ar2` e `ar3` della scheda con cui il Guanto esamina un luogo, in tutte le schede: erano a meta' luce.

## La figura luminosa

Walter e Jonathan nel sogno (`npc_22`) il gioco li disegna **prima** della mappa: aloni, corpo, poi il resto. Il corpo è opaco al 40% ma scrive la
profondità, quindi si mescola con gli aloni sullo sfondo nero e mai con la roccia che ha dietro. `Crowd.BeforeThePlace` ottiene lo stesso con una sagoma
nera sotto. Scarto medio da Pocky nel deserto: 7,6 livelli su 255 sul corpo, 3,7 sul quadro sopra la finestra. Che gli aloni non si fermino sul terreno
è misurato, il perché non è stato letto. Flynn viene dopo la figura, quindi le passa sopra: da noi segna i suoi punti nello stencil e gli aloni lì non si
disegnano (`Crowd.Shield`). Tra il 29 e il 30/12 gli coprivano la testa nella corsa verso Walter: l'ha visto il creatore nel video.

## Forzieri e cristalli

**Forzieri e armadietti sono solidi**, chiusi o aperti (`Treasure.Wall`, `0x0027B424`): 80 per 36 e alti 70 i forzieri, 60 per 36 gli armadietti. Cristalli, caduti e cose lasciate dalla storia si attraversano.
Fino al 31/12 da noi si passava attraverso a tutti: è uscito camminando in zone nuove.

Un forziere si apre una volta, da davanti; un cristallo da ogni lato, e per zona ne luccica uno solo, tirato a sorte entrando nella
mappa, se dall'ultima volta sono passati abbastanza minuti di cammino: venti a Naraku, fino a due ore altrove (`MapSystemTable` 2, `0x002F364C`). Ogni mappa ha il suo
orologio. Che cosa è già stato aperto sta in `HoardMemory`, che fa parte della partita e va nel salvataggio.

## Domini

La mappa 24 non è disegnata: `Maze` monta undici piante di celle da 500 unità con sei pezzi di corridoio e ne costruisce a parte i muri. Quelli numerati e quelli a caso hanno pezzi, aria e fondale diversi: `mr02`, aria 2,
`b001_11` i primi (ocra); `mr01`, aria 1, `b001_07` gli altri (verde scuro). Lo dicono `0x001B8718` e `0x001BFFE4`; misurato in Pocky, colori medi a due centesimi.

**Dentro si salva**, in tutti: provato in Pocky il 30/12, nel numero 1 e in uno a caso. Si riparte dallo stesso punto, e la pianta scavata resta quella, perché sta nel blocco della partita (`+0xA8C0`; `Playthrough.Den`).
Il posto si chiama col nome del Dominio (`0x00250B4C`): "Naraku Domain", "Domain".
`Barrier` dice quando c'è l'ingresso, dove porta e chi sta in fondo. Confrontato con il gioco solo il numero 1; gli altri dieci sono letti.

**Il numero 0 si scava a caso** ogni volta che si entra (`MazeDigger`, da `0x001ABCC8` e `0x00285560`): dalla cella (5, 5) si avanza due celle alla volta, a volte biforcandosi; i vicoli ciechi, nell'ordine
in cui vengono, danno l'ingresso, il varco in fondo (uno della metà più lontana) e ciò che c'è da prendere. **Confrontato con Pocky** dandogli il dado (`0x004651C0`): cinque piante su cinque uguali, cella per cella. Ci portano undici ingressi (`StrayMaze`: `ms_kekai_Table`, tabella 1, 24 byte): tre dentro i luoghi, tipo `2B`
(`0x001BAFE0`), otto sulla mappa del mondo, tipo `37` (`0x001D56B0`), ciascuno con le sue bandiere, l'incarico che può volerci, la misura, la zona da cui vengono gli incontri, il padrone di casa e che cosa custodisce.
- Da prendere non c'è un forziere ma **un caduto da frugare** (`map/unit/u002`, `0x002E0310`), girato sempre allo stesso modo (`0x002E02B8`). Che cos'ha è una riga di `TakaraTable` da 450 in su, più larga più avanti è la storia (`0x001AC3EC`). Lo tiene `Hoard.Leave`, perché nelle tabelle non c'è.
- Vinto il padrone di casa si torna fuori con quello che custodiva (`scr_randmaze_get_item`), e il Dominio si riforma dopo i suoi minuti di gioco, o mai (`0x0027D850`, contatori a `+0xBD8`; `Playthrough.Dens`, nel
  salvataggio). L'ingresso si vede sempre: se non si è ancora
  riformato (`scr_randmaze_notinn`) o non si riforma più (`scr_fuusa_2`) lo dicono due frasi diverse (`0x001BAFE0`). La domanda per entrare è quella di Burroughs che rileva un Dominio (`ibutu_scr`, `0x001E5BA8`).
- La frase del premio arriva quando si è già fuori: la dà il controllo che gira sulla mappa (`0x001A9024`). Provato col pilota il numero 3, da entrare a uscire. In Pocky guardato l'interno; lo scontro in fondo e l'uscita solo letti.

I Domini 5 e 11 non hanno una barriera: ci porta la storia, e oltre il varco in fondo c'è una scena (`e163_01`, che parte passando, e `e146_01`, con A). Lo dice la riga del Dominio (`0x00447F40`, tipo a `+0x2C`,
nome a `+0x34`; i punti li crea `0x00284C14`), in codice `Maze.Beyond` e `Maze.Rules`. Il varco d'ingresso del 5 ha una scena al posto della domanda (`e515_01`).

## La spada e i nemici deboli

In mano Flynn ha il modello dell'arma che porta: spada, lama di energia, lancia o mazza (`player_arms/arm00`–`arm03`; `MapSystemTable`, tabella 0, `0x0020D9AC`).
Ognuna ha il suo colpo (`Swing`).

- **La spada che prende** suona `0x185` un metro e dieci sopra il nemico; `0x187` se lo caccia via (`0x00253D84`). Toccandosi, il nemico geme (`0x002D2D18`).
- **I cubi rossi** (`Field.Burst`, modello `map/all/damage.bam`): nello stesso punto, girato verso Flynn, due passi dopo il colpo parte uno scoppio di cubi (`0x00253CFC`, `0x00274910`), e cinque passi dopo comincia la battaglia. Chi
  è cacciato via non ce l'ha, sulla mappa del mondo nemmeno. Mancava del tutto fino al 31/12; accanto a Pocky combacia passo per passo.
- **Estoma Sword** (abilità 140, 25 MP, dal menu: `0x0018A8C0`; la frase è `camp.bf`, `SpSkillUse`) dura 30.000 unità di strada (`0x001FAFC0`; sulla mappa del mondo la strada conta la metà), poi lo
  dice `scr_estma_off`. Non si salva (`0x001A1374`).
- Finché dura, un colpo di spada caccia chi **non** è della storia, ha la sagoma da 1 a 10 e un livello **minore** di quello di Flynn (`0x00253D3C`). Il livello è quello del demone che dà la sagoma
  (`0x0020AF30`). Sette passi, poi spariscono tutti i colpiti in quindici passi, a velocità doppia (`0x001D2E4C`, stato 11). Toccarli senza spada fa combattere.
- Sulla mappa del mondo basta toccarli (`0x00396664`).
- Per provarla: `Field.tscn -- --estoma=1 --livello=20 --percorso=caccia:400`.

`0x00256780`, che credevamo la "corsa delle App", è il carico del processore in centesimi: misurato in Pocky fra 8 e 9. Oltre 100 allunga i passi per non rallentare. Da noi i passi sono già a tempo.
Nessuna App fa correre: quelle che parlano di camminare curano.

La [mappina](mappina.md) ha una guida sua.

## Muri che mette la storia

Le cose posate (`MapObjTable`, tabella 2) hanno un muro attorno finché ci sono (`0x0027AF3C`, forma a `0x00267420`): larghezza, altezza e profondità per tipo, in `Fixture.Wall`. Il 12 è la barriera di un Dominio, 600×350×160: Flynn si
ferma a 140 dal centro, davanti e dietro, dove si era misurato in Pocky. Gli altri tipi non fermano.

In due posti si aggiunge un secondo file di collisioni, `aNNN_99.col` (`0x001B8CEC`, `0x0027B524`): la frana di 17-1 (bandiera 198 su e 264 giù) e il masso di 5-1 (1817 giù). Il gioco li rifà entrando e col comando `0F2`
(`0x002FB1F8`); da noi `Field.Lay`, a ogni cambio di bandiera. Letto e provato da noi, non visto in Pocky.

## Mucchi da abbattere

`Barricade` (`MapObjTable`, tabella 1, 86 righe; li posa `0x002D3A74`, modello `map/unit/u005`). Le ragnatele che chiudono una strada finché non le si taglia con la spada (`0x001A8BF0`): a meno di 300, entro
70 gradi, e solo dal davanti, cioè dal lato verso cui il mucchio è voltato. Il muro è 500 × 300 × 200 (`0x002D2E50`).

Dal colpo: suono 0x1FB, la terra trema al secondo passo, il muro cade al quarantesimo, la figura sparisce al sessantesimo. Non torna più: la riga resta nel salvataggio (`Playthrough.Broken`; nel gioco un bit a `+0x744`).
Il pilota conta come aperto un mucchio a cui arriva dal davanti (`Field.Trails`), e lo taglia passando.

## Cercare reliquie

I punti di tipo `0x18` (dentro un luogo, `0x001B9CD0`) e `0x36` (sulla mappa del mondo, `0x001D55EC`) sono vecchie insegne: A, e ci si cerca. Regole in `RummageYield`, posti in `RummageSpot`, il resto in `Hoard`.

- **Dove**: `ms_search_Table.tbb`, 197 posti con il loro nome ("Lumines", "Tokyo Tower"). Ci sono sempre: le regole delle porte non li nominano (`0x0027BE3C`).
- **Che cosa** (`0x001F8D04`): `SearchPointTable.tbb`. Si tira quante cose, poi tre oggetti precisi con la loro percentuale, e il resto sono sacchetti (951-1150) delle stelle e dei generi scritti nella riga. Li apre chi sta al banco.
- **Quando tornano**: svuotati restano così finché non scade l'orologio dei cristalli di quella mappa (`0x002F36BC`).
- **La prima volta** in assoluto parte `e071_01` (bandiera 99), che spiega che cosa sono (`0x001E5524`).
- Sulla mappa del mondo si aprono anche i forzieri (righe 341-373), e da qualunque parte (`0x00270914`): la pedina non si china e la telecamera resta ferma.

**Pannello di ciò che si trova** (`0x002CA048`, tempi in `0x001E5448`; `LootPanel`, `Finding`): gruppo 26 di `mapnavi` ("Relics Found", anche per corpi e cristalli) o 30 ("Treasure Found": forzieri e armadietti). Entra di 40 pixel a passo; la prima riga dopo venti passi,
le altre ogni tredici, due per riga; tredici passi dopo l'ultima vale A. Frugando c'è anche la barra col nome del posto, da sinistra. NEW (venti passi sì, dieci no) esce solo frugando: per forzieri e cristalli il gioco guarda se è nuovo dopo averlo messo in borsa. Le reliquie sono
confrontate con Pocky; un forziere no (la mappa 2 usata per la prova fa partire l'esame del Guanto).

**Nome del luogo** (`0x0021EE14`; `PlaceTitle`): la stessa barra, entra in dieci passi già sul nero, si congeda quando torna la luce, resta altri cinquanta passi ed esce in dieci. Confrontato con Pocky a Naraku. Da noi il caricamento è breve, quindi entra mentre la luce torna.

Pilota: `fruga N`. Salvati in `Combed` e `Named`. Un posto già svuotato tiene il suo segno, e Burroughs dice che non rileva niente (`0x0027BEA8`, `ibutu_scr`). Dopo la prima ricerca il posto ha un segno sulla mappina ([mappina.md](mappina.md)). **Manca** il segno delle cose mai avute. La seconda colonna del pannello è dedotta.
Letto e provato da noi; non confrontato con Pocky.

## I sogni

La mappa 36, tre zone. Il gioco la tratta a parte:

- il menu non si apre (`0x001BB32C`), l'arma non si alza (`0x001FA988`), il veleno non morde (`0x001FAE88`), Burroughs non annuncia App nuove (`0x002DFF4C`);
- chi si allontana si sente richiamare: 14 punti di tipo `0x29` (`Doorway.Recall`, `0x001BAE78`), voci `002003`, `003003`, `401004` e `401096`, nessun testo. Confrontato con Pocky al primo sogno.

## Luoghi mai esaminati

`Survey`, `Field.Survey.cs`. Il gioco tiene per ogni mappa se il Guanto l'ha esaminata (`+0xE14`). Finché no:

- il nome non compare arrivando (`0x00277DCC`; la stessa funzione tace sempre nel sogno del prologo, mappa 36, che pure si chiama "Vision", e nel primo Dominio finché non lo si esamina: vale la voce 41, `0x001BD774`), e la mappina non c'è, nemmeno con l'App (`0x003999A4`; visto in Pocky a 18-4). Il nome però ce l'ha: nei salvataggi si legge.
  "???" è solo dei due mondi in rovina (`0x00250B4C`): qui fino al 31/12 era scritto il contrario;
- la prima zona ha un brano suo, quello a `+0x14` della tabella delle zone (`0x0027D35C`, diciassette zone).

**Chi la esamina**: in diciassette luoghi il Guanto da sé, appena ci si arriva (`0x001E266C`, stato `0x41`: la stessa scena di `0E7`); negli altri uno script (`0E7`: Naraku con `e029`, Shinjuku con `e070`...).
I tre gruppi stanno in `0x002705F4`. I due mondi in rovina non dicono i loro nomi fino alle bandiere 324 e 346 (`0x002891E0`). Un salvataggio di prima del 30/12 conta tutto per esaminato.

I Dominii hanno un nome per ciascuno, scritto nel programma: `DomainNames`, `dominii.txt` (`0x00447550` quelli numerati, `0x00447580` quelli a caso: "Usetan", "Jujo Base"). Provato entrando a Kasumigaseki; non confrontato con Pocky.

`0E7` con 1 lascia lo schermo nero quando ha finito (`0x00272E6C`): la luce la ridà lo script. Lo fanno nove scene della storia, confrontato con Pocky su `e070_01` il 01/01.
Prima di alzare il braccio Flynn sta fermo 22 passi (`0x001BD728`); fino al 01/01 da noi partiva subito. In quei passi, se l'esame lo chiede uno script e il luogo e' di quelli che lo aspettano (`0x002705F4`), chi ha calpestato il punto da 150 unita' in su, o girato di piu'
di 60 gradi, ci viene rimesso sopra con la telecamera alle spalle (`0x001BD5F4`, `0x001BD6A8`; `Doorways.Astray`). Confrontato con Pocky su `e508_15`, dai due lati.

## Guardie che si spostano

Undici guardie di quattro incarichi fanno un giro di tre tappe (`ms_k_enemy_Table`, tabella 1: mappa, zona, posto, verso, minuti, fondale). `Patrols` tiene a che tappa sono, anche nel salvataggio.
I minuti passano ovunque (`0x0010B510`, chiamata in coda a `0x00105338`: `+0xF28`, e a zero il segno 8 di `+0xF20`); la tappa cambia camminando o entrando in una zona (`0x002F3BE0`), una per volta.
Chi è in vista svanisce in 30 passi e sbuca al posto nuovo se è nella stessa zona, se no se ne va (stati 18 e 19: `0x0020C2E0`, `0x0020C450`). Chi sta sbucando o ha appena visto Flynn finisce prima.
Il posto nella riga della guardia non conta: vale la prima tappa.
Chi se ne va in un'altra mappa ricomincia da capo coi suoi conti: pazienza, versi, ritardo, e non è più né radunato né richiamato (`0x0020C40C`).
Rigiocate contro Pocky (`attrezzi/nemici/angolo.py`, `MODO=18`): 1752 passi di chi svanisce, tutti uguali; di chi è altrove 140 su 168, e i 28 diversi sono il passo in cui il banco scrive in memoria.

Foto: `attrezzi/passi_foto.sh`, con `--senza=vaganti` per avere solo loro. Il tempo di gioco si conta dai fotogrammi (`Story.Elapse`), quindi passa anche per il pilota e per `--percorso`.

## Memoria nelle partite lunghe

- **La finestra vive per tutta la partita**: chi si iscrive a un suo segnale si deve staccare quando esce. Una sola iscrizione dimenticata (la misura della finestra, in `Field`)
  teneva viva ogni mappa visitata: dopo un'ottantina di viaggi il gioco pesava 1,5 GB, dopo ore 4 GB e il sistema lo chiudeva.
- **A ogni cambio di scena si raccoglie** (`Memory.Sweep`, chiamata da `Meter` a schermo nero): immagini e modelli stanno nella memoria di Godot, che il raccoglitore di .NET non vede.
- **Misurarla**: il pilota scrive ogni cinque minuti di gioco `[pilota] memoria ...`; con `--raccogli=1` prima butta tutto, e ciò che resta è trattenuto davvero. Dopo la correzione
  la stessa prova sta ferma a 430 MB. Chi trattiene che cosa lo dice `dotnet-gcdump`: tante copie quante le mappe viste.
- **Con la grafica accesa si sale ancora, e non e' una perdita** (misurato il 01/01 sul PC di casa, copione `memoria`): 1,5 GB dopo un quarto d'ora, 1,8 dopo due ore, poi oscilla.
  Senza finestra la stessa partita sta fra 0,8 e 0,9. E' il driver della scheda che si tiene cio' che liberiamo: un progetto vuoto che crea e butta immagini si ferma a 340 MB in piu', uno che
  crea finestre interne (`SubViewport`) a 900. La riga dice anche la memoria video secondo Godot (fra 140 e 280 MB, ferma) e, con `--raccogli`, i nodi staccati dall'albero per tipo.
- **Un nodo creato e non attaccato non lo libera nessuno**: `GuestPane` ne perdeva uno a ogni menu costruito. I "modelli tenuti da parte" nell'elenco sono la scorta di `GlbScene.Copy`, al massimo 64.
- **Le scorte di cose annunciate devono far posto**: i disegni dei nemici (`EnemySprite.Begin`) si preparavano per 32 nemici e, se non li si incontrava, i posti restavano presi per sempre.

## Quando un incarico ferma la storia

Con un incarico secondario in corso le scene della storia non partono (`0x0027BB48`, `DoorwayRule.Halted`): Burroughs avverte, un riquadro spiega, e si torna indietro. Confrontato con Pocky a Naraku 4 (scena e023, incarico 155):
finite le frasi si fa buio in 16 passi (`0x00273A98`), al nero Flynn si ritrova davanti al punto, a 250, girato verso di lui, e dopo altri tre passi neri la luce torna in 16 (`0x00276BA4`). Intanto non ci sono né segni né anello, e il menu non si apre.
Per provarlo: `Field.tscn -- --mappa=10 --zona=4 --da=-2000,45,-1000 --bandiere=37 --in-corso=155`.

**Coi piedi per terra** (`0x002711E0`, `Ground.Rest`): ogni volta che il gioco posa Flynn da qualche parte cerca il pavimento, una unità più su e poi quindici più giù per cinque volte. Se non lo trova lo lascia in fondo; noi dov'era.

**Conosciuto senza esserci andati vicino** (`0x0027D67C`, `Field.Acquaint`). Il punto di domanda sparisce anche per altre strade:

- passati per una porta si conoscono quella e la gemella, dove ci si ritrova (`0x002761FC`; la gemella e' la seconda parola della riga, `Doorway.Twin`);
- lo dice uno script col comando `0E1`: gli ascensori, le porte della mappa 18, una trentina di scene;
- tre sono dati per noti appena si arriva: `81001401` sulla mappa 10, `81801401` sulla 18, `10101003` a Tokyo; i primi due anche sulla mappina.

## Un'aria che cambia con la storia

`FieldLook.Instead`, `Field.Breathe`. L'aria di una zona la dice la tabella in fondo a `SKYNNN.TBL`, con un'eccezione sola scritta nel codice (`0x0027D700`): in 18-4 e 18-5, dalla bandiera `0D2`
(la alza `e150_06`) alla `0D4` (`e151_01`), vale la riga 6, una nebbia cremisi che nessuna zona chiede. Il gioco la riguarda arrivando, finita una scena (`0x001BF338`), tornando da uno scontro e dal menu
(`0x001BB6B4`). Confrontata con Pocky a 18-4: la giacca di Flynn è (107, 32, 66) là e (101, 31, 61) qui; con le bandiere giù torna grigia da tutte e due le parti. Il fondale no: `altrove_pocky.py`
lascia disegnata la mappa di prima.

## Il riquadro di chi è avvelenato

`Bane`, `Signs.Ail`. Finché Flynn ha il veleno, accanto gli galleggia il disegno `poison` (`0x0020F564`, chiamata da `0x001E83FC`): 50 di lato rispetto alla telecamera, 100 in alto, mezzo lato 13, su e giù di 5. Con lo
zoom più vicino 30, 150, 8 e 2; sulla mappa del mondo 100 davanti, 400 in alto, mezzo lato 100, onda 25, coricato di 45°. Quattro disegni, sei passi l'uno. Quando il veleno morde trema con la terra ed è rosso, e
torna bianco negli ultimi quattro passi. Messo accanto a Pocky in un Dominio e nel deserto: stesso posto e stessa misura. Con gli altri malanni e coi demoni avvelenati non c'è. Per le foto: `--stati=32`.

## Il tappeto sotto chi raccoglie

`Finding.Carpet`, `Trove.Glow` (`0x0020DC34`; fino al 31/12 era fatto a occhio, cinque strati e colore inventato). Quattro quadri uguali, sommati a ciò che coprono, girati come Flynn: il disegno `scan_tex01` ripetuto sei
volte per lato. Mezzo lato 10, 20, 90 e poi 100, un passo l'uno; dal sesto passo salgono, da 20, ognuno 1,5 per passo più di quello sotto. Opacità 160 su 255, dopo quindici passi scende secondo un seno fino a zero, e ogni
trentuno si ricomincia. Premuto A si spegne subito. Sulla mappa del mondo il disegno è `lmap_scan`, una volta sola: mezzo lato 150, 160, 170, 180, da 50 in su, 4 per passo, opacità 64. I conti sono riletti nella memoria di
Pocky (`[0x4475B8]+0x3C`, `+0x40`, `+0x44`) e le foto messe accanto nella mappa 22; il passo in cui si accende (il ventunesimo) è misurato, e quello del mondo è solo letto.

**Caricando una partita** (misurato in Pocky dal titolo, col salvataggio del Naraku; funzione della luce non trovata) il nome del luogo c'e': e' gia' tutto al suo posto quando lo schermo e' ancora nero, e comincia a uscire dopo 50 passi. Le due luci si
moltiplicano come uscendo da un terminale, ma la seconda sale di un ottavo a passo e parte due passi dopo la prima. `Field` con `Story.Reopened`. Load dal menu del campo da noi fa lo stesso: in Pocky non e' stato misurato.
