# Eventi, città, incarichi

Regole in `Burroughs.Events`; chi le mette in scena è `viewer/Director.cs`.

## La macchina degli script

`Script` esegue una procedura di un file `.bf`, trenta volte al secondo. Va avanti finché un comando nativo risponde "non ho finito"; al
passo dopo quel comando viene richiamato, e `Script.Elapsed` gli dice da quanto aspetta. **I comandi che durano usano `Elapsed` come
orologio**, e preparano le loro cose quando vale zero.

- `Script.Int(0)` è l'**ultimo** argomento messo sulla pila, cioè il primo del comando. `Answer` risponde.
- Quanti argomenti toglie ogni comando lo dice la tabella del gioco (`CommandTable`, `eventi/comandi.txt`).
- Le variabili comuni a tutti gli script stanno in `Shared`.
- L'IA usa un esecutore a parte, `ScriptRunner`, perché decide in un colpo solo.

## Chi risponde ai comandi

`EventStage.Run` riceve tutto. Durante una trattativa passa prima da `Negotiation`; in battaglia ciò che non conosce va a `BattleCues`.
Quello che resta **non fa niente**, finisce in `EventStage.Unknown` e lo script prosegue. Il visore per ora non lo segnala (difetto D5).

| Gruppo | Comandi |
|---|---|
| bandiere, attesa | `000`–`002`, `00C` |
| messaggi, narratore, domande | `003`–`006`, `020`, `021`, `026`, `043`, `051`, `27A`, `27B` |
| sipario, veli, fumo, risveglio | `007`, `008`, `024`, `025`, `046`–`049`, `04C`, `04D`, `052`, `053`, `056` |
| musica, effetti, voci | `036`, `038`, `03B`–`03E`, `082`, `083`, `0DD`, `0DE` |
| filmati, nome o parola d'ordine, Guanto da toccare | `044`, `050`, `084`, `05E` |
| evento seguente | `04A`, `057`, `0C6`, `0C7` |
| incarichi, taverna | `02C`, `02D`, `031`–`033`, `059`, `060`–`065`, `067` (lo si lascia), `06A`, `276`, `0FD`, `0FE` |
| primi piani | `085`–`08E`, `0AE`, `0AF`; `09D` e `27C` fanno venire avanti uno (posto A) e passare dietro l'altro (B), `090` libera i posti; `0A7` le linee di velocità (il velo 10 delle azioni, per N passi) |
| effetti di battaglia in scena | `0BB` accende il banco, `081` carica `EV_NNN.eft`, `0BD` lo mette in scena, `0BE` aspetta che finisca, `0BC` toglie tutto: e202, e250, e259, e685. Telecamera ferma in (0, 0, 5), campo 60° (`SceneFlares`) |
| lampo bianco | `01B`: sale a 0,8 in dieci passi, dal nono se ne va in dodici, si aspetta il ventunesimo |
| immagini e figure | `094`–`09B`, `09F`, `0A1`–`0A6`, `0A8`–`0AC`, `0B0`, `0B3`–`0B7` |
| la fine: titoli di coda, e di nuovo al titolo | `01D` |
| mappa: viaggi, riprese, pose, esame | `0C1`, `0CA`, `0CD`, `0F4`, `0D1`, `0D9`, `0DA`, `0E2`–`0E5`, `0E7` |
| città, terminali, armaioli | `0F7`–`0FA`, `055`, `0DB`, `0DC` |
| denaro, borsa, squadra, animo di Flynn | `017`, `207`, `209`, `20C`, `20D`, `05B`, `05F`, `035`, `1FF`, `200`, `07C`–`07F` |
| la terra trema: passi, forza | `0EF` (`Tremor`, `0x00287C44` e `0x00276D70`) |
| battaglie e compagni | `045`, `04B`, `076`, `077`, `078`, `079`, `0C4`, `0CF`, `0D0`, `0D6` |
| dentro una battaglia | vedi [battaglia.md](battaglia.md#battaglie-della-storia) |
| trattative | da `100` in su, in `Negotiation`; `041`, `123`, `143`, `144`, `149` in `EventStage` |

**Le persone di Tokyo.** Chi compra oggetti per strada paga il triplo di un negozio (`272`) e poi per 15 minuti di gioco non vuole altro (`0ED`, `0EE`; il gioco toglie uno ai suoi contatori ogni 1.801 fotogrammi, `0x00105338`). In `m003` chi mette alla prova guarda una caratteristica di Flynn, che deve arrivare a 100 (`258`).

**Quanti ne mancano.** Li conta `laboratorio/attrezzi/manca.py`. Al 30/12, sui 354 script `eNNN` fino a `e8xx`: quattro, e nessuno ferma niente; sulle battaglie della
storia e sui bar nessuno.

| Comando | Dove | Che cosa si sa |
|---|---|---|
| `02B`, `091`, `279` | uno o pochi ciascuno | in parte letti: niente che fermi la storia |

**Accettati senza effetto**, perché da noi non c'è niente da fare:

- `010`, `011`: scritte di prova degli sviluppatori.
- `22F`, `230`: preparano e liberano la memoria del busto che parla di `063`, `146` e `148` (`0x002959C4`, `0x00252630`).
- `0F1`, `24F`: cambiano i sei pulsanti dello schermo di sotto (`0x002B8B78`, disposizioni `90` e `DD`).
- `030` (`0x002FB4C0`) e `275` (`0x00316FFC`): prima di una battaglia un'immagine ferma copre tutto e ci cresce sopra la trama (`0x0027605C`, `0x0031EC60`); sotto, lo script fa buio e porta via le figure, ed è quell'immagine che si scioglie nel campo: `Field.Weave`. **`030` ferma la sola mappa**, con chi ci sta sopra ma senza fondale, busti e finestre: in una scena col fondale si torna di colpo sulla mappa. **`275` ferma tutto ciò che si vede.** La differenza è il segno a `+0xF99`: `0x0010A340` copia lo schermo prima che si disegni la scena, `0x0010B1B4` dopo. Visto in Pocky su `e263_06` ed `e226_01`; l'immagine compare al primo passo e la trama si conta dall'inizio del comando (misurato su `e213_01`). Delle 126 scene che finiscono in battaglia 66 usano `030`, 52 `275`, 8 nessuno dei due. Chi chiude lo schermo senza va in battaglia dal nero: vedi [battaglia](battaglia.md).
- `03A`, `093`, `0C0`, `0C5`, `0D4`, `0D8`, `20B`, `0E1`, `0C9`: letti, niente da fare qui.
- `0D0`, `0D6` e `0CF`: uno scontro voluto da uno script partito da un punto della mappa. Dopo, Flynn si ritrova davanti a quel punto, a 250: sempre con `0D0` (`0x002EB59C`), solo se non ha vinto con gli altri due (`0x002EB634`; lo rimette `0x001B8260`). `EventStage.Footing`. Misurato in Pocky il 31/12: guardia di `e014_02` (`0D6`) e incappucciato di `e023_01` (`0D0`); dopo una sconfitta con Caronte coincide. La vittoria con `0D6`, che lascia sul posto, è solo letta.
- In battaglia `261` toglie il segno da chi sta agendo (`0x003253D8`); finito lo script il segno torna (`0x003C7A20`, visto in Pocky col Minotaur).
- In battaglia `240` (carica i disegni di chi arriverà), `256` (il fondale), `257` (a che brano tornare). Anche in `Negotiation` ce n'è qualcuno muto, segnato nel codice.

**La terra che trema** (`0EF`) sposta soltanto il punto guardato dalla telecamera: si muovono la mappa e chi ci sta in piedi, non i messaggi, i busti e il riquadro di Burroughs. Con forza 50 sono 5 unità in su e in giù e 2 di lato. Misurato in Pocky su e272_01. È lo stesso tremore di spada, cadute, muri e veleno.

**La scena che trema** (`080` per immagini e figure, `092` per i primi piani): `SceneTremor`. **La musica del posto** torna a metà scena con `0F0`, in quattordici eventi.

## Ciò che gli script mettono in scena

`EventStage` tiene solo stato: `StageMessage`, `StageChoice`, `StageFigure`, `StagePicture`, `CloseStage` (primi piani, 28 riprese pronte),
`StageScan`, `StageEngage`, `Waking`, `SmokeFade`. Ciò che riguarda il mondo lo chiede a chi lo ospita, con delle funzioni: la scena è
pronta? la ripresa è finita? Chi non risponde lascia il valore predefinito.

I testi hanno codici che dicono chi parla, con che faccia e con quale voce (`Dialogue`). Quale immagine corrisponda lo sa `CastTable`. La voce attacca quando la finestra
comincia a scrivere; premere A a testo finito passa avanti e la taglia (`0x0010EDD4`), e così rispondere a una scelta (`0x00114E0C`).
Dove il suono arriva tardi alle casse (Android: circa un decimo di secondo, a stima) la voce si manda prima di altrettanto, e voltando pagina aspettano le lettere: `EventStage.Leads`, nostro, zero nei
confronti. Le voci di un testo si preparano tutte appena si apre (`Foresees`, `Sounds.Foresee`).

## Leggere i messaggi

A va avanti; L accende e spegne l'automatico (Q sulla tastiera), X o giù tenuti scorrono, R tenuto (E) nasconde la finestra e le risposte: con quelle nascoste A non risponde, B e le frecce sì (`0x00114B80`, `0x001158D4`; visto in Pocky). Sta in `viewer/Reading.cs`, uno solo per eventi, battaglia e menu. Al terminale, e solo lì, va avanti anche B (`0x001D9F24`).
L'automatico aspetta 105 passi a testo finito, o 8 se c'era una voce, dopo che ha smesso (`0x00115AE8`); resta acceso da un dialogo all'altro, e davanti alle istruzioni non preme. Voltare pagina suona 16C, finire di scrivere è muto.
Si prova col pilota: `parla.txt` con `--parla=auto`, `scorre` o `nasconde`.

## La storia, fin dove arriva

| Tratto | Eventi | Provato |
|---|---|---|
| prologo, sogno, deserto, spiaggia | da `e001_01` | di fila; fino al primo filmato contro il registro di Pocky, 54 comandi su 54 |
| risveglio, piazza, città, Guanto, compagni | `e004_01`, `e004_02`, `e005_01` e seguenti | di fila |
| Naraku, due battaglie guidate | `e010_01`–`e012_01` | la prima di fila con l'evento prima e dopo; la seconda dalla mappa |
| terzo incarico, guardia, forziere, ritorno | `e014_01`–`e017_02` | a pezzi |
| taverna, tre incarichi, Orthrus | `e021_01`, `e022_02` | a pezzi |
| uomo incappucciato, due ondate | `e023`–`e029` | di fila, a livelli veri |
| Dominio di Alraune | `e029_02`–`e033_01` | di fila, a livello 10 |
| Mikado, mappa 13, incontri 5, 6 e 7, mappa 36 | `e034`–`e043`, bandiere 52–81 | di fila, dal pilota (`dopo-alraune.txt`) |
| di nuovo a Naraku: Minotaur, terminale, incontro 9 | `e060`–`e068`, bandiere 82–96 | di fila, dal pilota ai suoi livelli (il Minotaur a 18) |
| l'ascensore e i primi passi a Tokyo | `e069`, `e079`, bandiere 97 e 110 | dal pilota, coi livelli alzati (`alza`) |

`e011_02` ed `e012_02` non li chiama nessuno: scarti di sviluppo. Dopo il Minotaur (`e062_01`) vengono il terminale
a cui si dà un nome (`e064_01`, comando `050` col numero 1: il nome resta in `Playthrough.TerminalName`) e l'ascensore per Tokyo. Dopo Alraune niente è stato confrontato con Pocky.

## Incarichi

`Quest` è la scheda, `QuestLog` a che punto è: consegnato, in corso, condizioni a posto, fatto, concluso. Le consegne le chiude la taverna,
le cacce lo script della mappa al ritorno dalla battaglia. `QuestSheet` e `QuestEnd` sono la scheda e la fascia COMPLETE.

**La fascia COMPLETE** (`0x0026A02C`, `0x001955BC`, `0x00186948`; moti a `0x00402E54`): si apre in sei passi, la scritta arriva tripla e si stringe, un lampo passa su tutto, poi **aspetta A** con sette
righe d'oro che vanno su e giù. A conta solo dal passo 41; prima è ignorata. Se ne va a sinistra in cinque passi. Righe, aloni e lampo si sommano a ciò che coprono: per questo `QuestView.End` disegna
cinque fogli. Finché ci sono la fascia e il conto spariscono di netto tutte le figure, anche il demone che parla da vicino (`EventStage.Cleared`; `0x00221C60`, `0x002D652C`, `0x00295780`). Vale uguale in taverna.

**Se c'è tutto** (`QuestLog.Fulfills`, `0x00251100`) lo chiedono gli script con `064(incarico, 5)`, la taverna e `063` prima di chiudere. Una caccia conta le prede battute; negli altri un
demone chiesto deve essere con noi (incarichi 121 e 136); un trasporto o una scorta vogliono solo che chi si accompagna ci sia e sia vivo; chi non chiede niente è sempre a posto.

**`063` chiude solo se si può** (`0x00213B24`, `EventStage.Conclude`). Se manca qualcosa risponde 0 e l'incarico resta aperto. Le consegne fatte a qualcuno, e i trasporti, passano da
una domanda per ogni cosa ("Hand over…?", messaggi 8, 9 e 10 di `questsys.mbm`): col no risponde 2 e non si tocca niente, con tutti i sì gli oggetti si tolgono, i demoni se ne vanno e si legge chi
ha consegnato (58 e 59). Poi il premio, gli incarichi rivali scartati se era quello preso (16), e risponde 1. Fino al 30/12 sera chiudeva e pagava sempre, senza togliere niente.
Lasciarne uno (`067`, `0x00223090`) lo si dice, con la frase 2. Gli incarichi 210 e 211 fanno partire il loro script di rinuncia solo dopo che un altro l'ha permesso (`018`, `QuestLog.Quitting`, `0x002904EC`).
Chi sveglia Flynn dopo una cura (`06B`, `0x002F6038`) è a sorte uno di chi gli cammina accanto, o Burroughs.
In taverna un demone smarrito non si può dare (frase 110). La 109, per un demone affidato al servizio in rete, non c'è: quel servizio da noi non esiste.

Dopo la fascia viene la stessa schermata dei risultati di una battaglia (`EventStage.Tally`, `Rewards`). L'esperienza è una percentuale del livello di Flynn:
intera a chi è in campo, tre decimi in panchina, niente ai caduti; le passive contano per i demoni (`Growth.Study`, `0x002CDE7C`). Se Flynn sale, distribuisce i
punti anche qui. Da 99 in su la misura è quella del 98 (`Growth.Measure`, `0x00333F9C`). Denaro e oggetti arrivano quando si chiude.

**Le cacce si prendono dal menu del campo**, Quest, Challenge: K le fa solo conoscere. Se ne tiene una per volta (`QuestLog.Active`); prenderne un'altra fa prima lasciare quella di
prima, con la fascia ABANDONED (`0x00196204`, `0x00196710`). Le consegne non si prendono. Quali frasi e quali domande, e in che ordine, lo dice `QuestLog.Talks`; che cosa si può
prendere dipende anche dal lato di Flynn e dalle bandiere (`QuestTerms`). Alcune si possono rifare. NEW va via restando sulla riga più di due passi e poi spostandosi, o uscendo
(`0x001AFCA4`, `0x002542F8`). Gli ordini di X sono in `QuestLog.Sorted` (`0x0032ACB8`).

**Premi** (`QuestPay`, `0x00333DA8`): un oggetto, denaro, o un sorteggio (`QuestLot`): da tre a otto estrazioni sullo stesso elenco, sei oggetti al più. Chi rifà un
incarico prende il secondo premio, se c'è: ce l'hanno in 28; se è denaro è un decimo del primo. In 20 si può vincere un sorteggio.

**Il compito** sulla scheda è scritto nella riga, oppure è una frase di `QuestSys.mbm` scelta da quante cose chiede (`Quest.Phrase`, `0x00333910`). I codici 72, 73 e 78
dei testi sono l'oggetto, il demone e quanti (`Quest.Word`, `0x0028EFE0`). Una scheda qualunque si apre con `City.tscn --taverna=1 --scheda=102`.

**Un incarico che va avanti** (`06A` di un passo, `276` al passo detto; una quarantina di file di eventi, un'ottantina di punti) apre la sua scheda sulla nota nuova di Burroughs, e lo script aspetta che la si chiuda
(`0x002231FC`, `0x0031C418`, `0x00215BD8`, stato `1D` di `0x001955BC`): L e R voltano le linguette, A o B chiudono (`0x00196B08`). Da noi fino al 31/12 l'incarico avanzava e basta. `QuestSheet.Leaves`, `EventStage.Present`.
Il `0x90` che lì passa a `0x002B8B78` non è un suono: è la striscia dei tasti in fondo. Lo stesso il `3C` delle sfide. Visto a schermo da noi, da guardare in Pocky.

**Le sfide** (tipo 6, `QuestKind.Challenge`: *Training Battle* 1-10, numeri 221-230) non le offre nessuna lavagna. Entrando da K o da un'associazione, se dall'ultimo controllo sono passati 900 secondi di gioco
(`0x003492A4`), arrivano da sole tutte quelle che la storia permette (`0x003491C8`, `QuestLog.Challenged`): `qc_sysque_add` e poi il saluto di sempre. Le bandiere che le aprono si accendono arrivando in un posto (1740, 1746,
1751), alla 147 e alla 1608. Presa una dal menu, appena lo si chiude si combatte l'incontro scritto a `+0x148` (campo `0x001D8F44`, mappa del mondo `0x001C00C4`, città `0x003B96FC`, banco `0x003837CC`); finita, `scr_sbq_sysbtl` chiede `064`
con la domanda 5, che per una sfida guarda solo com'è andata (`0x0025116C`): vinta la conclude (`063`) e paga, se no `067` la lascia, e si può riprendere. Dopo il sì e il suono Burroughs avverte che
si combatte subito (frase 50, `0x00195CB4`); un no lascia tutto com'era. Detto "accepted", e l'eventuale lezione, il menu si chiude da solo (`0x0019603C`). Al banco si aspettano sette passi col locale davanti,
suona `184`, e la battaglia si scioglie da lì (`0x0038379C`, `City.Muster`); finita, si è in piazza. Presa in un'associazione si torna sulla mappa, e `scr_sbq_sysbtl` parte di là. Provato accanto a Pocky con la 221: stesse
domande, stessa squadra prestata, la prima scritta della sfida cade allo stesso passo (62 dopo il suono). Il tipo 9, che porta altrove (frasi 57, 60, 63-65), ce l'hanno solo gli incarichi scaricati.
**Le procedure di un locale** si cercano prima nel suo file e poi in `qc_common` (`0x002356EC`): K non ha `qc_sysque_add`, e senza questo l'annuncio delle sfide dava errore. Copione `sfida-banco`; pilota: `sfida N`;
`incontro N` fa combattere un incontro qualunque.

## Perdere

Chi perde finisce sul fiume: `gameover.bf`, e la seconda volta `level_event.bf`, dove i due carcerieri rianimano gratis e sbloccano la
difficoltà facile. Lo script decide se si torna (`EventStage.Verdict`). La musica della battaglia se ne va in quindici
passi appena comincia `Dead_eyes` (`0x001FD528`): `gameover.bf` poi mette la sua (la 2), `level_event.bf` no, e la scena resta in silenzio. Chi ha perso non salta
niente: fino alla 0.1.19 la A chiudeva la battaglia prima di `Dead_eyes`, e la musica restava. Il prezzo lo fa `Charon.Price` (`0x003BF674`). Si torna alla
fotografia di prima (vedi [architettura](architettura.md)), e Caronte riscuote subito, sulla mappa: se i soldi non bastano resta il debito
(`Charon.Collects`), e con un debito aperto la prossima sconfitta è l'ultima. Lo riscuote in fondo alla prima schermata
dei risultati che trova abbastanza Macca, dopo i livelli di tutti (`0x0018F0CC`, `Charon.Settles`, `Rewards.Settle`): dopo una battaglia, un incarico o una fusione. Visto in Pocky.

Un comando che non conosciamo non ferma lo script, ma il primo incontro con ognuno finisce nel registro con script, procedura e istruzione.

## Città e taverna

`Town` è la macchina a stati della città: si sceglie un posto o una persona, e `TownExit` dice dove si va. Che cosa c'è in elenco dipende
dalle bandiere. `Tavern` fa lo stesso per la taverna di K e per le associazioni dei cacciatori: lavagna, classifica, chiacchiere, consegne. Per le classifiche vedi sotto.

I locali sono di quattro specie (`Tavern.SceneOf`, tabella a `0x00405958`): K, i cacciatori, e i due mondi di Law e Chaos, ognuna con la sua scena in `uscita/taverna`. Fuori da Mikado la prima voce è la cura: 100 macca per tutta la squadra, conto e buio
compresi, e le altre scalano di una. Se una scena si svolge in un locale ma parte dalla mappa (comando `032`, Ueno) la mostra `Barroom`, davanti al luogo in cui si cammina.

**Chi beve** (`viewer/Drinkers.cs`): sei figure per locale, ognuna su un osso della scena, ferme in ombra. La loro animazione va dall'ombra alla luce e ritorno in 60 passi, ma il gioco non la lascia girare: velocità zero al passo 0, si accende
solo quella con cui si parla (passo 30, il pieno) e finito di parlare torna in ombra (`0x00384E00`, stati 1-4). Mentre si sceglie con chi parlare, su quella sotto il cursore pulsa un secondo modello, `_add1` (trenta passi in ciclo, `0x00385028`).
A Tokyo ogni posto ha due figure, un uomo e una donna, e se ne vede una: chi c'è dice quale (`Patron.Kind`, `+0x64` della riga), i posti senza nessuno la tirano a sorte entrando (`0x00383650`). Fino al 31/12 da noi si accendevano
e si spegnevano tutte insieme ogni due secondi, uomo e donna uno sopra l'altra. Guardato accanto a Pocky il 31/12, da K, passo per passo: scelto uno, quello si volta quattro passi prima di parlare (`Tavern.Loads`); la telecamera resta su di lui
anche quando ha finito, e il cursore torna sul suo nome (`EventStage.Met`, `+0xFC0`). Il bagliore va disegnato dopo la figura, se no non si vede. Da noi è un po' più bianco: in Pocky il blu è al 70%, non trovato perché. Tokyo non è stata guardata.

**La punta del fumetto** (`EventStage.Tail`): la decide l'etichetta `7A` del testo (`0x00108018`). Se nomina uno in scena va verso di lui, se nomina uno che non si vede non c'è, se vale 0 torna in mezzo. **Resta così anche per i messaggi dopo**, che non
nominano nessuno; se non l'ha mai detto nessuno sta in mezzo (`0x001AA144`). Fino al 31/12 un testo senza etichetta restava senza punta: circa 300 negli eventi, 140 sulle mappe e tutti i clienti dei locali. Nei bar di Tokyo (`27A`, `27B`) il sesto posto l'ha a destra (`0x003823C8`).

In una stanza con più persone la domanda usa la finestra comune (`StageChoice`), aperta da `Town.Ask`: finché si muove nessuno risponde.

In caserma si dorme (`ones_room`): la squadra torna intera, caduti compresi. Il terminale ha la sua pagina: [terminali.md](terminali.md).

Le consegne si scelgono dalla schermata Quest, anche con una sola pronta (`0x00189C00` quali, `0x003823E8` il giro): A la dà, dopo si riapre finché ce n'è un'altra. Y dal banco di K apre le sfide da
leggere, anche se non ce ne sono. In codice `Tavern.Ready` e `Tavern.Pick`, a schermo `CampMenu.Deliver`.

`Counter` è il banco dei negozi. Ci si arriva dalla città o con `0F7` (numero, tipo), che chiude la prima visita da Q e da B. I listini sono in `shop/ShopTable.tbb`
(`Shop.cs`), le frasi in `shop_*.mbm` con i numeri che usa `shop.bf`: 25 saluto, 26 ritorno, 27 congedo, 28 e 29 conferma, 30 grazie, 31 indossarlo, 32 e 33 gli elenchi, 23 e 24 le reliquie.

## Classifiche sulla lavagna

`Rankings` (`RankingTable.tbb`) e `Slates`; le mette in fila `Tavern.Rank`. Quale lavagna c'è lo dice il locale (`0x00384318`).

| Locale | Frase | Che cosa c'è |
|---|---|---|
| 1, Mikado | `qc_LookBoard` | i samurai: una delle quattro materie |
| 2-8, Tokyo, di solito | `qc_LookBoard`, poi `qc_RankOut_Hunter` se Flynn non c'è | i cacciatori: le stesse quattro materie |
| 2-8, Tokyo, durante il torneo | `qc_N_Route`, poi `qc_N_RouteReAct` | il torneo dei campioni |
| 9 e 10-13, gli altri due mondi | `qc_L_Tokyo`, `qc_C_Tokyo` | solo il cartello, poi gli incarichi nuovi |

- Le righe sono tirate a sorte (`0x003816E4`): i punti di ognuno dipendono da **quanto è avanti la storia** (tabella a `0x0044DB62`), non dalla materia.
- **Flynn fra i samurai**: dal sesto posto con la bandiera 37, dal primo con la 85. A ogni posto libero ci prova, con una probabilità che viene dagli incarichi finiti e da quanto ha fatto in quella materia
  (scontri, fusioni, reclutati, reliquie: gli stessi numeri del Play Log), 80 su 100 al massimo. Se c'è, K non commenta.
- **Flynn fra i cacciatori**: dal sesto posto con la bandiera 108, dal primo con la 124 (`0x00382C1C`); lì nessuno è primo per diritto.
- **Quando c'è il torneo** (`0x002355AC`): dalla coppa (565) finché Flynn non l'ha vinto (448 e 1060) e il risultato non scade, un quarto d'ora dopo. Le classifiche di Mikado e di Tokyo si tengono a parte.
- **Flynn nel torneo**: il posto lo decide la speranza (`0x00287790`). Sotto l'1% dodicesimo-quattordicesimo, sotto il 20 settimo-undicesimo, sotto il 50 quarto o quinto, poi terzo, secondo, e a 100 primo: cambia il titolo e si alza la 1060.
- Il suo nome cambia colore ogni quindici passi. Una classifica resta quella per un quarto d'ora di gioco, anche uscendo.

Confrontate con Pocky il 31/12: cacciatori e torneo a Shinjuku, Mikado, e i due mondi alternativi (uno col solo Kenji, uno vuoto). Uguali, commento del barista e nome che cambia colore compresi.

## Il Guanto da toccare

`05E`, una volta sola in tutta la storia (`e007_06`). Gli stati sono di `0x00221214` (`StageEngage`), il disegno di `0x002ED5D0` (`EngageSheet`), coi ritagli di `tex/event`:

- si apre in cinque tempi da otto passi: la barra in cima, la fascia che cresce dal mezzo, i riquadri di lato (due e due), l'icona con la scritta;
- aspettando, l'icona trema (quindici passi, `0x0043DC48`) e si illumina (venti su, quaranta giù);
- toccata, da destra scivola "Engaging" con otto punti che girano ogni cinque passi (`0x0043DC2C`); poi si chiude, si apre "Engaged", lampeggia e lo schermo sbianca.

La scritta "Please touch the icon." sta nel programma (`0x002D7CC4`): la sonda la mette in `interfaccia/guanto.txt`.

## La finestra del Guanto che cerca

`SearchWindow`, comandi `022` (apre: 0 "Receiving data...", 1 "Searching...") e `023` (chiude, e aspetta che sia uscita): `0x001C2980`, `0x002008B4`, passo `0x001AD07C`, disegno `0x001ACCD4`. Entra da destra a 55, 50, 45...
pixel per passo; esce di 330 in quattro passi svanendo. La scritta è col carattere da 16 a grandezza piena: lo `0,5664` che le passa è la profondità, non la scala. I quadretti accesi sono due opposti e girano ogni cinque passi. La usano una decina di eventi da `e063` in poi e il primo arrivo a Tokyo.

## La targhetta in alto a destra

`SideTag`, una sola per eventi, trattative e taverna: quanti soldi si hanno (`208`, disegno `0x00124C48`), con sotto quanti ne arrivano (`017`, `01C`), o quanti di un oggetto (`20E`, disegno `0x0010AAD4`). Quella dei soldi non si disegna finche' la bandiera 1026 e' spenta (`0x00124C50`; la accende `e008_02`); la seconda riga ha il segno ed e' verde se arrivano, rossa se se ne vanno, grigia a zero (`0x002BDEB8`). Confrontata con Pocky in `e098_03`, schermo basso, con quella bandiera accesa.
Entra con gli scarti della finestra delle risposte ed esce a sinistra di 80 a passo (`209`, `20F`; moti 6 e 7 a `0x00403D8C`). Se la cifra cambia (`207`, `20D`) i soldi corrono in dieci passi e gli
oggetti saltano (`0x001144A0`); `20B` e `210` aspettano che abbia finito. `209` aspetta che la targhetta sia uscita, cinque passi, solo se ha ancora una seconda riga da pagare (`0x0029CEE4`; in Pocky 60 casi su 60); `20F` mai. Alla consegna compare con "Deliver" e sparisce di colpo quando la finestra è uscita: confrontata con Pocky passo per passo.
A schermo singolo Pocky taglia lo schermo basso e non la mostra; da noi sta nello stesso angolo di quello alto.

L'icona di un oggetto la sceglie `0x002BE548` (`LootPanel.IconOf`): i 48 oggetti da incarico hanno il carretto, detto da un loro byte (`+0x53`), le reliquie le stelle.

## Scene all'ingresso di K e coppa della speranza

Entrando da K, prima che parli, tre scene prendono il suo posto (`0x0044DBB0`, `0x001A9A74`; `Tavern.Entrances`): `e022_02` a Mikado coi tre incarichi fatti, e a Tokyo `e270_02` (bandiere 445-446) ed `e271_01` (529-448).

La seconda dà la **coppa** (565). Da lì, entrando in un locale di Tokyo o dopo una consegna, il gioco conta quanti incarichi conclusi ci sono fra quelli che danno speranza (bit `0x80` a `+7`, `Quest.Hopes`; `0x002C60EC`)
e alza le bandiere della percentuale (`0x00287790`): `0x535` sempre, `0x534` sopra zero, `0x533` da 20, 531 da 50, 530 da 80, 529 a cento, che apre `e271_01`. Le frasi su quanto è piena (`qc_N_Route`, `qc_N_RouteReAct`) e quelle delle altre due vie (`qc_L_Tokyo`, `qc_C_Tokyo`; `0x00385658`)
si sentono davanti alla lavagna: vedi le classifiche.


## Dopo l'ultima scena

Il comando `01D` (`0x002CD85C`) apre `Finale` (viewer), in tre tempi.

- **Titoli di coda** (`Credits`, `0x002CABCC` e `0x0030947C`): dodici tavole da 512 una sotto l'altra, un punto a passo. Sessanta passi per accendersi, 165 fermi in fondo, sessanta per spegnersi. Un tasto li chiude solo se si sono
  già visti (bandiera `0x565`). Sulla 3DS vanno dallo schermo basso a quello alto; qui la strada è di uno schermo solo, quindi dura nove secondi meno.
- **Come ricominciare** (`clear_save`, `0x001B0FE0`): "Reincarnation Restart", "New Life Restart", o di nuovo la spiegazione. Poi si sceglie il posto; chi rinuncia può tornare al titolo o ripensarci.
- **Che cosa passa** (`Playthrough.Reborn`, `0x001C35D8`):

| Sempre | Solo reincarnandosi |
|---|---|
| compendio, demoni analizzati, Play Log, tempo di gioco, nome | livello, statistiche, abilità ed equipaggiamento di Flynn |
| App da `0x77` a `0x7E` (Skill Expansion, Demon Skill+) | Macca e punti App |
| bandiere: fusioni permesse, finali visti, `0x800`-`0xA1F` | oggetti fino al numero 830: poi ci sono quelli importanti e le reliquie |
| | l'affetto di ogni demone |

I demoni non passano mai, tranne quello affidato al DDS, che non abbiamo. Un finale alza `0x555` e `0x556`: Master si può scegliere dall'inizio (`0x0018B878`, `Playthrough.Grades`).
Il salvataggio non ha un posto (`Cleared`): riaprendolo si comincia dal prologo e il giro sale di uno (`0x002CECD8`). Sul posto ci sono una stella per finale (bandiere `0x67A`, `0x67B`, `0x679`, `0x678`) e "Clear Data", poi "Cycle".

Da soli: `res://Finale.tscn` con `--titoli=no`, `--passo=`, `--premi=`, `--foto=`. `attrezzi/finale.sh` ne fa la foto. **Confrontato con Pocky** il 31/12 (`attrezzi/comando_pocky.py`): titoli, posizioni, velocità e testi uguali. Dietro alla domanda sta il fondale
131 (`0x001E1318`); la riga che spiega ogni risposta nel gioco è sullo schermo basso, qui appena sopra il messaggio. Le abilità già viste nella ricerca di Mido ripartono da zero. Non capiti venti byte a `0x24B1C` e `0x24B9C`.

## Burroughs insegna a prendere gli incarichi

La prima volta in città dopo K (`mNNN_MapIn`, bandiere 36 e 532) Burroughs chiede se spiegare le Challenge Quest. Se sì, il comando `0C5` (`0x002EEB2C`) apre il menu: lì, scelto Quest e Challenge, continua `e899_02` (bandiera 533, `0x00195890`),
e preso un incarico finisce `e899_03` (534, `0x001AFB08`). In codice `EventStage.Camps`.

**Le lezioni tengono fermo il menu.** Ogni comando di `CampComTable` ha cinque bandiere (`+0x5A`): se una è alzata il comando è spento (`0x00198E7C`). Le lezioni sono 533 (incarichi), `0x520` (Scout),
`0x521` (Demon Fusion), `0x527` (Mapper); `0x526` è di uno script che nessuno chiama. Finché ce n'è una B non fa niente (`0x00332E5C`), il cursore salta i comandi spenti, l'elenco delle App mostra solo quella
indicata e comprarla chiude tutto (`0x00329BBC`). In Pocky l'aspetto è questo. Nostro: se l'App non si può comprare, o niente è acceso, B funziona: nel gioco si resterebbe chiusi dentro. Nostro anche questo: due lezioni accese
insieme, che nel gioco non capitano, vengono da una partita salvata prima che le lezioni ci fossero, e aprendo il menu si spengono (`Playthrough.Unteach`).

## Burroughs parla sulla mappa

Senza fermare nessuno (`0x0019DB00`, `IdleTalk`, `Remarks`): una frase a chi sta fermo novecento passi, contati solo quando ne sono passati 3600 dall'ultima (`0x001FA840`; all'inizio il riposo è già carico, `0x001A1360`),
e l'avviso di un'App nuova tornando sulla mappa. La striscia si apre otto passi dopo la voce, la scritta entra da destra, e dopo 90 passi se ne va (`0x001E813C`). Confrontato con Pocky passo per passo.

**Quanto manca a un incarico** (`0x001A8FFC`, `QuestLog.Count`, `Tally`): ogni nemico della caccia presa (`0x00348E68`) e ogni cosa voluta da una consegna cominciata (`0x003490E0`) si segna, e appena si è
sulla mappa Burroughs dice quanti ne restano, quanti tipi, o che c'è tutto. Qui la striscia esce insieme alla voce, senza gli otto passi. Di una caccia finita tace: parla il suo script. Con una consegna completa
Flynn sta fermo, e il menu non si apre, finché la striscia non se n'è andata. Il menu, negli altri casi, non la interrompe. Confrontato con Pocky per la consegna; per la caccia solo letto.

## Demoni in scena, sagome, e che cosa resta fra uno script e l'altro

Trovati mettendo accanto a Pocky la scena di Lucifero e Walter (e259_02, poi e260): nessun giro li vedeva, perche' non si ferma niente, si vede solo la cosa sbagliata.

- **`0A0` mette in piedi un demone** (`0x00221F28`, `0x002523D0`), con il disegno che ha in battaglia; `097` un personaggio (`0x001AB7E8`). Posto e passo sono gli stessi. Nei testi un demone e' il suo numero col meno davanti, in sedici bit
  (`StageFigure.Name`): serve per sapere chi parla, e quindi chi resta in luce e da dove esce la coda del fumetto. I demoni 873, 874 e 875 non si scuriscono mai (`0x002B7510`).
- **`0A8` e `09F` valgono per i primi piani** (`0x002A8AB0` casi 8 e 9, passo `0x001CE3A4`): il primo fa comparire la lastra tutta nera e la lascia nera, il secondo la porta alla luce. Cosi' entrano i demoni piu' grossi, in 18 scene.
- **Alla fine di ogni script** il gioco porta via tutto, anche se ne segue un altro (`0x0019F608`): primi piani, figure, quadri, velo, caduta; la finestra si chiude. Resta il sipario. Da noi `EventStage.Sweep`.
- Per guardarle: `Event.tscn -- --evento=e259_02 --bandiere=416 --premi=sempre` (`--premi` adesso vale anche senza `--passo`).

**Una frase con domanda** (`004`, `020`, `021`, `051`; stato 4 di `0x00286928`): il comando finisce appena la frase è scritta tutta, senza aspettare A; ad aspettarlo è `005`, che apre le risposte col suono `0x183` (`0x001150D4`). Si vede solo se fra i due c'è altro: in
`e508_03` ed `e508_04` la borsa dei Macca (`208`) entra mentre la domanda è appena scritta, in `e007_06` il Guanto (`05E`) compare senza premere niente. Misurato in `e029_03`: 49 passi, da noi 48. Fino al 31/12 da noi si aspettava A prima.

## Le scene a tappeto accanto a Pocky (31/12)

Tutte le 1083 scene degli eventi sono partite in Pocky (`scene_pocky.py`, senza disegnare) e i loro comandi sono stati confrontati coi nostri: stesso ordine, stessi argomenti, stesse attese entro un passo, stesse voci, stessi suoni.
**1037 arrivate in fondo, 1023 uguali in tutto; 46 chiuse prima della fine, 45 uguali fin lì. Comandi uguali 30539 su 30658.** Le 15 che restano:

- otto (`e172_01`, `e173`, `e175`, `e176`, `e179_01`) dimenticano un argomento, e nel gioco da lì in poi ogni numero è 0; da noi valgono quelli scritti. Nessuna riga le fa partire: `e18x` le ha sostituite;
- `e508_03` ed `e508_04`: in Pocky i Macca in tasca erano altri, e la strada cambia; `e514_03`, `e269_01`, `e064_01`: lì chi giocava è rimasto fermo sulla tastiera del nome o sul tempo; `e185_02`: una voce ascoltata mentre la scena si chiudeva; `e94_01`: è un copione di battaglia.

Che cosa ha corretto il confronto: le frasi che portano una domanda (`005` non aspetta la frase), `209`, e la scena che ne chiede un'altra. **Chi chiama `057` o `0C6` ha ancora tre passi**, poi è tagliato anche a metà di
un comando (misurato in `e159_01` ed `e169_02`, funzione non trovata; `Director.Yields`): il resto del suo script non si vede mai.

**Le immagini.** Una foto al penultimo passo di ogni attesa (`00C`), da noi e in Pocky, solo lo schermo di sopra: **3352 confrontate, 3168 valide in 906 scene, piu' due filmate a mano (`e115_01`, `e167_01`)** (184 stanno sopra la mappa, che nel nostro giro non c'è; al 31/12 notte ci sono anche i quattro finali e le scene dopo un filmato). Scarto medio
sotto 2 su 255 in 2609, sotto 4 in 2815. Le 149 scene aggiunte per ultime sono state guardate a occhio dalle foto piu' lontane in giu', perche' Pocky dopo un filmato mescola le due viste a strisce e lo scarto sale da solo. Le cause di chi sta sopra 4 sono queste:

- la mappa dietro, che nel giro delle foto manca: 41, più una quindicina col Guanto davanti (`e711_02`, `e230_01`, `e128_01`);
- la **fase** di ciò che si muove da solo, busti che galleggiano e demoni a riposo: conta i passi da quando compaiono, e fra il comparire e la foto ci sono frasi che chi preme fa durare in modo diverso. Una quarantina. Il moto in sé è uguale passo per passo;
- `e271_01`, `e270_02`, `e022_02`: in Pocky resta lo schermo sporco dello stato da cui partono; `e250_05`: il gioco aspetta il disco due passi; `e684_00`: il tremito colto in un altro istante;
- `e711_11` ed `e711_12`: in Pocky è già cominciata la battaglia.

Che cosa hanno corretto: 165 demoni senza ritratto né busto, l'immagine che si ferma prima di una battaglia (`030` e `275`), "Searching…" troppo piccolo, **chi sta dietro a un busto che parla e deve spegnersi** (`0x00118E3C`, `e695_03`), il busto che
compare in otto passi e non in sette, il Guanto davanti ai busti, i busti che si spostano di punti interi (`0x002BEF70`). Lo schermo di Pocky è due passi indietro rispetto al registro: `foto_pocky.py` ne tiene conto.

Le attese di `0BF`, `063`, `085`, `0B6`, `044`, `033`, `0E7`, `0D9`, `249` e `24D` non si confrontano: aspettano il disco, un filmato o chi preme.

**Chi riaccende i busti.** Dopo una battuta chi tace resta scuro. Li riaccendono tutti solo i testi narrati detti con `006` e `04E` (`0x00201040`, `0x00220458`: non li chiama nessun altro), non `021`, `026` e `051` (visto in Pocky su `e185_02`). Un livello
preso con la ricompensa di un incarico (`063`) dice le sue frasi con un `006` di `Result.bf`, quindi al ritorno sono accesi (`e203_01`).

**Aperto: `e202_01`.** E' l'unica delle 50 scene fotografate con `275` in cui Pocky ferma un'immagine nera e noi il demone (in 3D, `0BD`). La copia (`0x0010B1B4`) non ha condizioni diverse: non si sa se sia il gioco o Pocky.

### L'elenco della città che entra

Misurato in Pocky ad Aquila Statue Plaza, caricando una partita (`attrezzi/titolo_pocky.py`, due fotogrammi per passo); funzione non cercata. In codice `Town.Row`, `Town.Aside`, `Town.Tall`, `Town.Strip`.

| Che cosa | Passi da quando torna la luce |
|---|---|
| righe | una per passo, ognuna in quattro passi |
| foto | dal passo 4, parte a 40 punti per passo e frena di 5; ferma al 10 |
| riquadro delle parole | si apre dal mezzo in tre passi, vuoto |
| riga scelta | all'11; il testo un passo dopo |
| domanda | la striscia "info" (`InfoStrip`, la stessa delle battaglie) si apre al 12, la scritta e' ferma al 31 |

La voce scelta e' **bianca**; diventa verde solo dopo aver premuto. La striscia comincia a scendere tre passi dopo la scelta. Da noi la foto entra da sinistra, perche' l'elenco sta a sinistra sullo stesso schermo, e l'elenco
sparisce quando parte la ripresa (nel gioco resta, ma sull'altro schermo): nostre tutte e due. La striscia e' una sola: se Burroughs parla, la domanda le lascia il posto. **Non misurato**: come se ne va la frase di Burroughs quando si sceglie
(da noi di colpo).

### La luce di una stanza

Una stanza della citta' non si accende in dieci passi: appena e' caricata il gioco chiede una dissolvenza lunga **un passo** (`0x001941D4`, `0x001941E0`), che scavalca quella gia' partita. In Pocky, castello di Mikado: 0,18 e poi
piena; dal passo dopo entrano figure ed elenco, insieme. In codice `Town.Lights`. La camerata (Barracks) non e' una stanza ma uno script, `onesRoom_00`: li' la luce fa i dieci passi del suo `008`, e Burroughs entra insieme (`09B` appena prima).
Confrontate tutte e due; copioni `stanza` e `stanza-due`. Quanto dura il nero prima dipende dal caricamento: non si confronta.

**Uscire dalla stanza con B**: l'elenco scivola via (80 a passo), poi fascia e luce si spengono **insieme**, la fascia in quattro passi e la luce in dieci. Scegliendo una persona, invece, prima si spegne la fascia e poi si parla. Misurati in Pocky
tutti e due al castello di Mikado (`Town.Answer`).

## Il bagliore su chi si sceglie, nei locali

E' ambra, non bianco. Il modello `_add1` ha un'emissione (1; 0,74; 0,28) e sta nel primo gruppo di luci, quello delle figure: nei `.bcenv` dei locali li' e' accesa solo `Light_Player2`, un faretto con la sua tabella. Noi gli davamo la luce
piena del secondo gruppo, che lo portava a bianco. Misurato in Pocky nella taverna di K: si somma (1; 0,95; 0,72); da noi adesso (1; 1,01; 0,77), prima (1; 1,01; 0,99). La scena attorno torna (scarto medio 2,3 su 255). Sta nella sonda
(`CityProbe`): con una `uscita` di prima del 01/01 va rilanciata, `--solo "10. CITT"`, mezzo minuto. Senza, resta bianco e basta.

**`e514_03` non la chiama nessuno** (01/01): non sta in `MapHaichiTable`, nessun copione la chiama e il codice la nomina solo nell'elenco che da' a ogni scena il numero del suo file (`0x0043E3D8`, 1052 righe da 16 byte). Fatta partire da
sola resta nera in Pocky, perche' non apre il sipario ne' sceglie uno sfondo. Era l'unica delle 909 senza confronto: non c'e' niente da confrontare.

Nello stesso elenco ci sono otto nomi senza copione fra gli eventi, da `e507_04` a `e507_11`. Due stanno nello script della mappa (`m004.bf`: `e507_08` ed `e507_10`, voci di due passanti) e da noi girano; gli altri sei non ci sono in nessun file `.bf`.
