# Fusioni, compendio e App

Dal menu del campo: **Burroughs, App** per comprare "Demon Fusion" (2 punti; la domanda e le sue parole in rosso sono di `camp/gauntletApp.mbm`, con la voce 405600), poi **Mido**. L'App compare quando l'evento `e013` alza la bandiera 1313, quindi a Naraku. Il giro è quello del gioco: consigli di Mido
oppure Fusion, Search, risultato, coppia, abilità, scheda, fusione.

| Dove | Che cosa |
|---|---|
| `Burroughs.Formats/Fusion.cs` | le tabelle: coppie, condizioni di ogni demone, abilità che si ereditano, fusioni speciali, numeri degli incidenti |
| `Burroughs.Formats/GauntletApp.cs` | le App: costo, livello, bandiere e App che chiedono |
| `Burroughs.Play/Cathedral.cs` | le regole: chi nasce, perché no, che cosa si aggiunge, consigli, dono, incidenti |
| `Burroughs.Play/Grimoire.cs` | il compendio: quanto costa richiamare un demone |
| `Burroughs.Play/Playthrough.cs` | `Ledger` (che cosa è scritto nel compendio), `Summon`, `Register`, `Buy`, `Draft` (com'è il figlio prima di decidere), `Fuse` |
| `Burroughs.Formats/MidoTables.cs`, `Burroughs.Play/FusionSearch.cs` | le condizioni della ricerca: la tabella e le prove |
| `viewer/CampMenu.Cathedral.cs`, `CampMenu.Compendium.cs`, `CampMenu.Mido.cs` | le pagine |
| `Burroughs.Probe/RiteProbe.cs`, `viewer/Rite.cs` | il rito in 3D |

Servono `UniteTbl.bin`, `UniteTable.tbb`, `InheritTable.tbb` e `BibleCalcTable.tbb` in `uscita/battaglia/tabelle`, e in `uscita/interfaccia` la cartella `fusion`, `unite.mbm`, `GauntletAppTable.tbb` e `GauntletAppHelpMessage.tbb`. Li copia la
sonda: con una `uscita` di prima va rilanciata (`--solo battaglia` e `--solo interfaccia`). Senza, App e Mido restano spenti; se manca solo `BibleCalcTable.tbb`, restano spenti compendio e speciali; se mancano `SearchTable.tbb`
e `unite.bf`, la ricerca parte senza condizioni e Mido non parla.

**Tasti nella scelta delle abilità**: A mette o toglie, X riempie da solo (`0x00183774`), Y va avanti (`0x00183878`), B toglie l'ultima e poi esce.

## Le pagine, dal 30/12 come in Pocky

- **Il fuoco**: su un consiglio, una coppia o una speciale, destra e sinistra passano dal figlio ai genitori, in tondo; chi è a fuoco ha nome e cornice verdi, e l'aiuto dice le sue resistenze. **L e R** ne aprono le schede (Profile, Skill, History).
  Rientrando si riparte dal figlio. "Change Skill" c'è solo dalla scheda di un consiglio.
- **Risultati**: figurine o elenco, Y cambia, X ordina. **Conditions**: gruppi uno dentro l'altro e tendina, in verde la voce in vigore.
- **Chi non si conosce** (speciali): viso "?", nome "???", razza e livello veri (rosso se troppo forte), sagoma al posto del ritratto; la scheda ha i segni delle abilità senza i nomi, un "?" al posto della storia, niente History; l'aiuto è il
  testo 2 di `camp.mbm`.
- **Mido risponde** prima di fondere (testo 16) e saluta quando si esce (7). Summon e Register chiedono subito, senza passare dalla scheda.

## Le regole, dal gioco

- **Chi nasce** non si calcola: `UniteTbl.bin` elenca 90.525 coppie col risultato (`0x00311D20`). Zero vuol dire niente.
- **Se si può** (`0x0029ED44`, `0x003C8FDC`): la scheda non lo vieta, la sua bandiera è alzata, il demone che chiede è stato **battuto** almeno una volta. Mido dice che basta anche averlo arruolato, ma il conto sale solo quando
  un nemico muore (`0x00227DF4`, `0x00223A34`). La ricerca mostra anche chi è troppo forte o c'è già: il perché lo si dice scegliendo la coppia (`0x00182EA0`).
- **Livello massimo** (`0x0029E080`): quello di Flynn, più 1, 2, 4, 6, 9, 12 o 15 secondo l'ultimo Booster; con la Booster X nessun limite.
- **Abilità** (`0x001E034C`, stati 0x0F–0x12 di `0x0017FE9C`): si sceglie fra quelle di nascita del figlio e quelle dei genitori che si ereditano. Anche una di nascita si può lasciare
  (`0x0018307C`, `0x00185B70`, `0x00183A00`); almeno una ci vuole. I posti sono quattro, più uno per ogni App da 123 a 126 (`0x0029CB94`).
- **L'ordine di Mido** (`0x0029B3CC`, `MidoOrder`): prima ciò di cui la squadra ha meno, poi il valore; una passiva sta con l'attacco che potenzia, in fondo ciò che il figlio imparerà da solo. Decide l'elenco, che cosa
  prende X e che cosa passa nelle fusioni in battaglia.
- **Consigli** (`0x001DE238`, `0x002626FC`): i primi tre demoni diversi, fra quelli fattibili subito, per livello × 20 + statistiche + 5 × valore di ogni abilità ereditabile.
- **Esperienza in dono**: la prende **tutta la squadra**, riserva e nuovo nato compresi, corretta per quanto ognuno è più forte del nuovo nato (`0x002CE234`, `Growth.Bestow`); in Pocky con Angel +8 a tutti,
  e da noi lo stesso. Le fusioni fatte in battaglia si pagano alla fine, coi premi (`0x001F81EC`, `TakeGifts`). Quanto (`0x0029C360`): quella della scheda per 1, 1,2, 1,5, 2 o 3 secondo le App 33–36. Il gioco la alza anche per ogni antenato diverso, ma il segno che li distingue è zero in tutte le schede: la parte è costante.
- **Incidente** (`0x003C8B18`, `0x003C94E0`): una volta su 64, il doppio con un genitore Foul. Nasce un demone di livello più alto, a volte uno Slime o un Famed. Le abilità non si scelgono (`0x001893FC`). **Un genitore a terra** dimezza il divisore, due lo portano a un terzo (`0x0027F66C`, `0x003C8B18`: bit 1 di `+0x44`, che è il KO).
- **Il nuovo nato va in riserva**, anche se accanto a Flynn c'è un posto vuoto (misurato in Pocky).
- **Le App dei demoni**: più posti in squadra, da 8 a 24 (73–88, `0x0033522C`); un PM in meno per abilità, mai sotto uno (12–15, `0x0029ABC0`); una statistica in più a ogni livello (7–11, `0x003C26D0`). Quelle delle trattative
  sono in [battaglia.md](battaglia.md).
- **Comprare un'App** (`0x00282C44`, `0x0026E690`): livello, bandiere e App richieste; poi contano i punti.

## Le fusioni speciali

- **68 ricette**, da due a quattro ingredienti precisi. Il risultato non nasce mai da una coppia.
- **Quali si vedono** (`0x0029FCAC`): il risultato si può fare (bandiera, demone battuto) e almeno un ingrediente lo si ha o lo si è avuto. Finché non li si è avuti tutti, il risultato è "???".
- **Gli ingredienti** (`0x0029BA58`, `0x00215C6C`): chi è in squadra va da sé, chi manca viene dal compendio e si paga. Di chi non si è mai avuto si vedono razza e livello, non il nome.
- **Perché no** (`0x0018588C`), in quest'ordine: manca un ingrediente, mancano i Macca, livello troppo alto, c'è già, squadra piena (non conta se un ingrediente la libera).
- Le abilità si scelgono fra quelle di **tutti** gli ingredienti. **Niente incidenti**: li chiama solo la fusione normale (`0x001893FC`).

## La ricerca e le chiacchiere di Mido

- **Le condizioni** sono righe di `SearchTable.tbb` (tabella 0, 144 byte: genere, nome a `+4`, spiegazione a `+64`). Tre righe aprono e chiudono quelle che seguono.
- **Chi passa**: demone o razza del figlio, solo demoni mai avuti, ingredienti che ci devono essere e che non ci devono essere (due al massimo), niente Element (razza `0x26`) (`0x003C8FDC`). Un demone scelto conta più della razza.
- **Abilità, gruppo, resistenza** (`0x003C997C`): si guardano insieme quelle di nascita e quelle dei genitori, se si ereditano. Per la resistenza basta che il figlio non sia normale né debole, oppure una passiva che la dà: da 401 in poi
  quattro per elemento, 427–428 luce, 425–426 buio.
- **Che cosa si può scegliere** (`0x002A043C`): i demoni che si possono fare e che si sono già visti; le abilità che si ereditano e che un nostro demone ha avuto almeno una volta
  (`0x001A14E4`, `Playthrough.Skilled`: entrando in squadra, nascendo, trasformandosi o imparandole, `0x0029C084`), una sola per volta. Le tre tendine aperte in Pocky il 31/12: stesse voci, stesso ordine.
- **Troppi risultati** (`0x001DE238`): oltre 300 coppie, 2.000 col compendio, si chiede di stringere. Col compendio si guardano solo le schede da dieci livelli sotto il massimo in su. Chi viene dal compendio si paga.
- **TOP 10**: i dieci demoni diversi col voto più alto, lo stesso dei consigli (`0x002626FC`).
- **La pagina di Talk**, "Details" (`0x00203554`): dieci righe col pallino, e NEW su ciò che non si è ancora ascoltato: un bit per argomento, nel salvataggio (`0x00200410`, `0x002D7804`; `Playthrough.Heard`). Fino al 31/12 era un elenco del menu del campo. Confrontata con Pocky il 31/12: la barra è il ritaglio 31 e sotto resta la frase del comando Talk.
- **Di chi è la scheda**: aprendo con L e R quella di chi nasce o dei suoi, in cima c'è una fascia arancione con "Result", "1st", "2nd", "3rd", "4th" e le frecce (`0x0029EB30`, `0x001A327C`; `StatusSheet.Turn`), in nero col carattere piccolo. Aperta con A, sulla scheda di chi nasce, c'è "Result" senza frecce. Uguale a Pocky punto per punto (31/12).
- Scegliendo che cosa eredita, chi crescendo non impara più niente ha "None" al posto dei segni (`0x001F1164`).
- **Talk**: i titoli stanno nella tabella 1 (64 byte: numero, bandiera, procedura di `unite.bf`, titolo a `+8`).
- **Entrando** gira sempre la procedura 0. La prima volta Mido si presenta (bandiera 1048). Poi, col comando `0FB` (`0x0031172C`), annuncia una volta sola i demoni con una condizione appena soddisfatta (tabella 9 di
  `UniteTable`, 65) e le ricette speciali di cui si sono avuti tutti gli ingredienti (`0x0029BA58`): `Playthrough.News`, `Told`.

## Il rito in 3D

`Rite` mostra la scena del gioco (`camp/jakyou_union2`, `3`, `4`, e `union2_ac` se va storta; `0x001EE99C`); che cosa succede, passo per passo, sta in `Burroughs.Play/RiteCourse.cs` (`0x00329DA4`, prove in `RiteCourseTests`):

| | Due demoni | Tre o quattro |
|---|---|---|
| suono d'inizio | 0AA | 0AB, 0AC |
| lampo, e dal passo dopo si vede chi è nato | 654 | 785 |
| lo stesso se va storta | 800 | 885 |

Musica 6B, suono 0AD al lampo, 0AE se va storta. **X o giù** porta al lampo; se va storta si salta due volte. A e B non fanno niente. Poi resta la scena `_loop` a telecamera ferma, il nuovo nato svanisce in 20 passi, si
presenta col suo ritratto (`ProcNkmResult` di `DevilLvUp.bf`), dieci passi per farsi buio e dieci per schiarirsi, e nella sala senza Mido arriva "Fusion Result" con la musica 3C: tutta la squadra al suo posto, coi punti
presi. Lì nessuno si trasforma (`0x0018DD84`). Se va storta tutto si tinge di rosso, e prima del demone si scusa Mido, senza nessuno davanti (`ProcUniteAccident`). Confrontato con Pocky il 30/12, incidente compreso:
`attrezzi/storto.py` trucca il dado (byte 1 della tabella 0 di `UniteTable`).

- **Il rosso** è il solo materiale del gioco che toglie invece di aggiungere (`FuncReverseSubtract`); uno solo moltiplica, il murale in `m002_09`, guardato da noi e non in Pocky. Prima si sommava l'uno e si copriva con l'altro.

- **Luci**: Mido e i demoni prendono l'ambiente pieno, la sala niente: solo la sua emissione. Misurato in Pocky (corde (16,125,248), da noi (17,138,255)); il file metterebbe le luci nei gruppi al contrario, e chi le assegna non l'ho trovato
  (`StageLight.Around`). Il gruppo di ogni materiale (`+0x294` da MTOB) SPICA lo legge e non lo riporta: lo mette `CgfxFile`.
- **Dove sta il nuovo nato**: 7,5 sotto la mira, a 94 dalla telecamera (`Rite.Reach`). Misurato, più o meno 3: il gioco prende la distanza da `+0x52C` del gestore della telecamera (`0x002A0DE8`), chi la scriva non l'ho trovato.
- `271`, che in `DevilLvUp.bf` dà alle frasi il numero di chi è nato, è dedotto da dove sta: la funzione non è stata letta.
- Senza la cartella `rito` resta la barra "Fusing" da sola. `jakyou_in`, `jakyou_out` e `jakyou` il gioco non li carica mai.

## La sala di Mido

`Hall`: la stanza (`jakyou_all`) e Mido (`jakyou_all_mido`), che sul 3DS riempiono lo schermo di sopra finché si sta da lui (`0x001F2F58`). La telecamera gira da capo ogni 510 passi e i due modelli vanno insieme
(`0x0026C7E8`). Qui sta sotto al menu, al posto del mondo: ai lati delle pagine, e intera quando Mido parla. Vista a schermo il 30/12. La musica è la 67; dopo ogni fusione passa alla 68, alla 69, e da capo
(`0x00184858`). Uscendo torna quella del posto.

## Il compendio

- **Si scrive da solo una volta**, quando si ha un demone per la prima volta, arruolato o fuso (`0x0029C178`). Poi resta com'era finché non lo si riscrive a mano (Book, Overwrite): è gratis. In verde ciò che è migliore di quanto
  c'è scritto, in rosso ciò che è peggiore (`0x0022D33C`).
- **Quanto costa** (`0x0029D100`, `BibleCalcTable`): PV, PM e statistiche; resistenze per livello; le abilità di nascita; la più alta fra quelle aggiunte. Per il moltiplicatore della scheda, per 3 alla difficoltà 2, e con lo
  sconto migliore fra le App 42–45 (5, 10, 20, 50%).
- **Perché no** (`0x003A80E8`): i Macca, c'è già, squadra piena.
- **Sort** (tasto X, `0x0022D5C8`): razza e poi dal più forte, livello della scheda, nome, dal più caro. Al contrario si rovescia tutto, pari merito compresi. La scelta resta nel salvataggio (elenco 15).
- I salvataggi di prima non hanno il compendio: ci si trova la squadra di allora, e gli altri demoni già avuti com'erano di nascita.

## Provato

Provato sulle tabelle vere con le squadre del pilota, 3.000 fusioni ciascuna: un incidente ogni 65. Il 30/12 pagine, tasti, suoni e rito sono stati confrontati con Pocky un tasto alla volta, e provati in partita, sul campo e in città
(copioni `mido`, `mido-libro`, `mido-registra`, `mido-riscrivi`, `rito`, `rito-citta`). `--rito=3`, `4` o `storto` fa vedere quel rito
qualunque sia la fusione. Quello con tre e quattro demoni è guardato da noi, non in Pocky.
Le schede e la ricerca le provano `mido-schede` e `mido-cerca`.

## Che cosa è nostro

- La scheda del figlio e la barra "Fusing" stanno su uno schermo solo: la barra in fondo al rito (nel gioco è sullo schermo di sotto).
- Nell'elenco del compendio il pallino verde segna chi è già in squadra: il ritaglio è del gioco, il significato è una nostra lettura.
- La riserva con più di otto demoni scorre due file alla volta, dietro al cursore: come lo mostri il gioco non è stato guardato.
- Si vendono solo le App che da noi fanno qualcosa (`CampMenu.Working`): dal 29/12 sono tutte quelle della tabella con un nome.

## La cornice verde

Nei risultati (`0x002D9F5C`) e nel rito (`0x002413F0`) la cornice della figurina scelta, gruppo 13, si somma a ciò che copre: gialla sulla striscia arancione, verde chiara sul grigio. "New", la riga che sale e la freccia
vengono dopo e coprono. Da noi sono due fogli sopra al menu, `_gleam` e `_above` (`CampMenu.Fusion.cs`); sul secondo sta anche la finestra dell'ordine.

## A squadra e compendio pieni (31/12)

Stessa partita nei due (`attrezzi/pieno.py`), stessi tasti, foto affiancate (`attrezzi/menu_coppie.py`). Coincidono con Pocky contenuto, ordine e pagine di Results, Combination, Select Skill, Special, View, Overwrite; i prezzi del compendio, 27 demoni
com'erano e 12 a un livello di meno, tornano tutti alla cifra (`0x0029D100`).

- **I tre consigli** si raggiungono anche dalle file di Fusion e di Book, non solo dalla prima; B con un consiglio acceso torna alla fila, e dalla scheda di un consiglio si torna alla fila da cui si era partiti.
- **Il fondo** di Recommended, Conditions e Select Skill è quello grigio dei menu (`commonbg`), senza foglio bianco sopra. In Conditions destra e sinistra non fanno niente.
- **I PM** sono quelli che pagherebbe chi si guarda, con gli sconti delle App (`0x0029ABC0`), nelle schede e in Select Skill; le passive dicono 0. In Analyze il prezzo è pieno (tipo 6, `0x0029AB24`).
- **Overwrite**: la scheda di com'è adesso si colora contro com'è scritto (numeri, livello, NextEXP e scarti, `0x001A4030`–`0x001A41D4`); Y passa da NEW a OLD anche a scheda aperta. In OLD il gioco mette anche una targhetta "Compendium" sullo schermo di sopra: da noi no.
- **Special**: il titolo è "Result" come in Search, e chi è "???" non è grigio.
- "MW Off" (R) nasconde la finestra di Mido dello schermo di sopra: da noi quella finestra non c'è, e nemmeno il tasto.

## Che cosa manca

- **I riquadri del rito** sono fermi e in piccolo, in alto a destra: nel gioco stanno sullo schermo di sotto. La scritta "Scanned" sale di venti punti in otto passi, e rifà il moto quando diventa rossa (`0x00403494`, `0x0032A528`). I tempi sono quelli delle tabelle `0x403404`, `0x403414`, `0x403424`.
- Le frasi di Mido che nel gioco restano sullo schermo di sopra mentre si sfoglia ("Which demon do you wish to create?", testi 8–14): da noi non c'è posto.
- La frase che dice quante coppie ci sono è nostra. Il giallo di "Run Search" è misurato. I pari merito fra le passive (`0x002C6C54`) restano nell'ordine in cui stavano: fino a dieci voci l'ordinamento del gioco (`0x002B7F0A`) non li scambia.
- **Recovery** (da 100 a 107): camminando, ogni 1500 unità Flynn riprende il 2% o il 5% di HP e MP, e con le due App della squadra anche i demoni in campo (`Playthrough.Stroll`,
  `0x003A68E0`, `0x003A6BA4`). Gli orecchini 678 e 683 danno il 2% in più, le abilità 454 e 455 il 2% al demone che le ha. Sulla mappa del mondo la strada conta la metà.
- Le App hanno tutte il loro sistema. **Demon Fusion Lite** (27) sta in [battaglia.md](battaglia.md).
- **Le figurine** dei risultati e del rito hanno il ritratto di 91x145 posato al ritaglio 218 e tagliato dal riquadro (`0x002D9BE8`, `0x00241118`).
