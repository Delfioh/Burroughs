# A che punto è

Controllo del 29/12/2026 sul commit `40268b8`, fatto leggendo il codice e rifacendo le prove; aggiornato la mattina del 30/12. I confronti con il gioco sono quelli scritti
nel [diario del laboratorio](../laboratorio/diario.md): qui non sono stati ripetuti.

## Funzionalità del motore originale

**Circa il 97%, fra 95 e 98** (31/12, 07:30; 95 il 30/12 alle 19:00). Il 95 non contava settanta scale, buchi, colonne e varchi scoperti solo la mattina del 31: valeva 94. Alle 14:00 c'era scritto 95 anche allora, ed era alto di circa un punto: a piedi mancavano agguati, mucchi da abbattere, colpi delle altre tre armi, avvisi prima dei boss e scene degli incarichi sulle porte, e non lo sapevamo, DDS, StreetPass e contenuti scaricabili esclusi. È una media pesata: i pesi e le percentuali delle parti sono a giudizio, tranne dove c'è scritto "contato". Era 55 il 29/12
e 75 all'alba del 30: una parte del salto è lavoro nuovo, una parte è che i comandi degli script erano fermi al conto del 29/12.

**Confrontato col gioco in funzione: circa l'83%** (01/01, 00:16, a giudizio: dalle 16:50 del 31/12 si sono aggiunti i 968 effetti delle abilità, uguali rettangolo per rettangolo, le foto di 908 scene su 909, i finali, il caricamento di una partita, l'entrata in città e nelle stanze, gli ordini del menu; 80 il 31/12 alle 16:50, dopo passo e telecamera rigiocati in tutte le zone e nemici della mappa del mondo; 78 alle 15:15; 76 alle 13:40; 73 alle 12:45, 70 alle 11:45, 64 alle 08:45, 60 il 30/12 alle 19:00). L'ultimo salto sono 12.943 azioni di battaglia rigiocate una per una, due sole diverse e nessuna per una regola; prima i comandi di **tutte le 1083 scene** e dei **401 incontri della storia**, messi accanto a quelli di Pocky (vedi [eventi](eventi.md) e [battaglia](battaglia.md), ultime sezioni), stessi pesi, a giudizio. Il resto è letto nell'originale e visto girare solo da noi. Sono due misure diverse: la prima dice quanto c'è, la seconda quanto sappiamo che è uguale.

**Fatto girare da noi: circa il 96%** (31/12, 08:45), a giudizio. Contate riga per riga dal 31/12 (`copre`): in un'ora di giri ne sono passate tre su quattro; il resto sono soprattutto ordinamenti dei menu, negozi, prove, e pezzi che chiedono lo schermo o una mano vera. Contati: 1487 incontri su 1487, 2481 entrate in tutte le zone e 264 nei Domini senza guasti, fra l'89 e il 97% dei comandi degli script. **Incarichi secondari: 114 su 114 completabili** (31/12: ai 104 si sono aggiunte le dieci sfide d'allenamento, che non avevamo mai contato; diciotto li danno i demoni parlando, `subQuest_Main` di `talk.bf`, provato il 31/12), portati in fondo dal pilota con la consegna vera (30/12, 22:05); 180, 190, 206 e 115 vinti a difficoltà normale e senza sconfitte col pilota che usa il Press Turn, il 105 dal suo momento della storia, a livello 16. Quasi tutti gli altri con una squadra a livello 99: provano gli script, non la difficoltà. I due che mancano ai 106 della tabella Atlus li ha tagliati: il **196** (Mido) non lo nomina nessuno script, il **217** vuole "Integrity Wave" (oggetto 1991), della famiglia 11, che nessuno dà (condizione 7 di `0x00251100`). Trattative: 25.240 simulate col copione vero, 0 bloccate. Non provati: i dispositivi veri (Android, Switch), e lunghe partite di una persona.

| Parte | Peso | C'è | Che cosa manca |
|---|---|---|---|
| Regole di battaglia e IA | 20 | 98% | contato: 86 comandi dell'IA su 86, 1487 incontri su 1487 giocati fino in fondo. Mancano i pochi casi elencati sotto |
| Trattative e crescita | 6 | 98% | [crescita](crescita.md) e chi chiede PV, PM o un compagno confrontati con Pocky il 31/12 |
| Eventi e dialoghi | 15 | 97% | contato il 30/12: 375 comandi su 387 fra quelli usati, senza IA, script di prova `e9xx` e `Systematic`. Gli altri 12 stanno nei copioni di Caronte, dei risultati e del banco, che qui hanno codice loro, e in `citta/npc.bf` e `sample.bf` |
| Dungeon a piedi | 12 | 97% | i pochi casi elencati sotto. Il 93% di prima era in realtà circa 83 |
| Città, taverna, negozi | 6 | 97% | casi elencati sotto; i clienti dei locali confrontati con Pocky da K il 31/12; quelli di Tokyo solo da noi |
| Suono | 5 | 97% | non portate solo le voci di StreetPass; quanto trema e quanto si allarga qualche suono è a occhio. Il 94% di prima era falso: fino al 30/12 sera, di 10.138 battute doppiate se ne sentivano giuste 209 |
| Menu del campo, equipaggiamento, App, salvataggi | 9 | 95% | i tasti in fondo alle schermate ci sono; si vedono anche sotto frasi e domande, e rientrano uno per passo quando cambiano. Le App hanno tutte il loro sistema |
| Effetti delle abilità | 8 | 96% | i 968 file uguali a Pocky; restano i casi sotto |
| Fusioni | 6 | 98% | riquadri del rito che scivolano, tasti dei dialoghi (elenco in fondo a fusioni.md); vedi [fusioni.md](fusioni.md) |
| Compendio | 3 | 95% | confronto col gioco in funzione |
| Terminali | 3 | 98% | i gesti di Burroughs nel viaggio; viaggio e quattro lampi confrontati con Pocky il 31/12; vedi [terminali.md](terminali.md) |
| Mappa del mondo | 5 | 98% | pedina, telecamera e nemici rigiocati passo per passo (31/12): vedi [mappa-del-mondo.md](mappa-del-mondo.md) |
| Finali, titoli di coda, nuova partita | 2 | 97% | confrontati con Pocky titoli, domande e scene dei quattro finali (31/12) |

**Effetti che mancano.** I 968 file si leggono tutti e le loro 446 immagini ci sono. Non si vedono:

- dieci nomi che la regia chiede e che fra i file non esistono: `ef_e_attack_c`, `ef_e_attack_y`, `ef_e_mjama_c`, `lawraid`, `lawraid3`, `nraid`, `nraid3`,
  `s_charaid`, `s_lawraid`, `s_nraid`;
- delle morti: boss e schiere cadono come nel gioco. Delle schiere non è portato che col modo 1 le icone del turno aspettano `Every` passi in più (uno o due);
  Chi resta in piedi dopo il colpo è letto (31/12): un nemico per cui lo script ha un momento 5, "caduto" (`0x003DE1D4`, `0x0027E658`), che la morte in 3D (`0x249`) la chieda oppure no. Non c'è nessun segno da cercare.
  Che fine fa quando lo script ha parlato: misurato in Pocky (31/12, incontri 57 e 113, e 57 con un secondo nemico aggiunto). Se non è morto in 3D, un passo dopo l'ultimo comando cade come tutti: suono `188`, nero, sfumatura; dopo 34 passi la battaglia va avanti (`Battle.Falls`).
  Lo stesso per le coppie script-demone che chiedono `249` senza una riga in `BossDeadTable` (`BtlEvent360` e 365 in Pocky): il comando non fa niente e poi si cade così. Nostro: la telecamera aspetta la fine di una caduta al più 4 secondi;
- chi, nel gioco, disegna `Dead_12` e `Dead_13` dopo il bagliore: il segno c'è (`0x00282A90`, poi il bit `0x08000000` a `0x003453A0`), chi lo legge non è stato
  trovato (cercato fra tutti i `tst` e gli spostamenti su quel campo). Che stiano sopra è misurato: rosso mediano 168 in Pocky, 162 da noi, 225 sotto il bagliore. Vale anche per i veli;
- battaglia automatica: misurati i colpi normali, il turno loro e la morte di un boss. Anche lo Smirk. Le abilità scelte da Auto-Pinpoint: guardate in Pocky contro un nemico noto con un punto debole, sedici elenchi, e tornano; non guardati i colpi che prendono tutti.
- i posti 8 e 9 degli effetti: il punto del posto 6, sullo schermo di sotto e senza ingrandimento (`0x003DDAD0`, `0x003D9BE4`). I cinque usi sono avanzi: 195 e 296 si chiamano "Dummy", `lbreath`, `boss_l_out` e `boss_c_out` non stanno in nessuna tabella, e la regia si chiede solo per nome (`0x00247214`). Forzata la 296 in Pocky, sotto non si vede niente, come da noi. I comandi di telecamera 12, 13 e 21–25
  nessuna azione li usa, e l'8, il 19 e il 20 non fanno niente: lì non manca nulla;
- chi copre chi: ogni rettangolo si confronta con i nemici dal suo centro, non punto per punto come fa la GPU. Uno molto inclinato può coprire tutto o niente.
- ordine dei trasparenti (`0x003F8910`): il numero del materiale lo prendiamo dall'ordine nel file. In Pocky, in due zone su quattro guardate (10/6 e 5/11), alcuni materiali tengono il numero che avevano nella zona prima: la fila lì dipende da dove si arriva. Non rifatto.

Funzionalità non vuol dire partita finita. **La storia arriva in fondo**: il pilota ha raggiunto **tutti e quattro i finali**, il "nulla" (bandiera 1656), il neutrale (1659, con Merkabah e Lucifer), la Legge
(1657) e il Caos (1658), i titoli di coda e la nuova partita. Ma con i **livelli alzati apposta** e saltando gli scontri per strada: dice che gli eventi si incatenano, non che il gioco sia giocabile o equilibrato fin lì. **Ai livelli guadagnati** il pilota è arrivato al finale "nulla" il 31/12 alle 04:15, con Flynn a 78: dalla bandiera 163 in poi senza nessun livello regalato, riprendendo più volte dal salvataggio automatico. Fino alla 163 gli aiuti erano stati tre (un livello dopo dieci sconfitte). **Da New Game a un finale senza nessun aiuto**: il 31/12 alle 08:12, difficoltà normale, `--senza-aiuti=1`, finale "nulla", Flynn a 60, 66 ore e mezza di tempo di gioco, circa 75 sconfitte. Non è stata una corsa sola: quando il pilota si fermava lo si correggeva e si ripartiva dal salvataggio automatico (tre fermate nell'ultimo tratto, tutte sue e non del gioco). Gli incarichi 210 e 211 li ha presi senza passare dalla lavagna.

**Il ramo di Jonathan** al bivio di Mikado (bandiera 219, `e158_02`; e160-e168) è stato percorso il 31/12 con la squadra alzata a 95: prima il pilota sceglieva sempre Walter. La bandiera 257 la alza solo `e164_01`, che nessuna riga delle tabelle fa partire: la storia va avanti senza.
I filmati dal quarto in poi qui non c'erano, e non si sono visti.

## Le prove automatiche

1412 su 1412 il 01/01, 02:03. Righe coperte, contate a `40268b8`: Battle 90%, Formats 87%, Events 86%, Field 85%, Models 79%, sonda 50%.

**Il visore, circa 8.000 righe, non ha prove automatiche**, ma il pilota lo gioca da cima a fondo e due giri automatici aprono ogni scena e ogni zona (vedi [visore](visore.md)). Fra i file poco coperti: `CtrFont` 0%,
`SoundArchive` 23%, `Negotiation` 58% (la sonda però ne gioca migliaia a caso). I nemici in giro (`Prowlers`) dal 31/12 sono rigiocati passo per passo contro Pocky, angoli e agguati compresi.

## Come è stata verificata ogni parte

| Livello | Che cosa |
|---|---|
| confrontato numero per numero con il gioco | azioni, armi, passive, turni, contrattacchi, ospiti, crescita, inizio e fuga; camminata; nemici in giro; comandi del prologo; un brano intero |
| misurato su foto o istanti | tutti i 72 fondali, titolo, sogno (anche la figura luminosa), passaggio dalla mappa alla battaglia, città, Flynn, tempi di testi, voci e turni di battaglia; suoni di una battaglia, tutti i 968 effetti (31/12), telecamera delle azioni |
| solo a occhio | corsa di Flynn, primi piani, stanze, cerimonia, figure degli eventi di battaglia |
| solo letto nel codice | nessuna parte intera: le righe singole sono in fondo, in "Letto nel gioco" e nei difetti aperti |

I confronti con il gioco sono fatti da stati salvati e memoria scritta a mano, non da partite giocate. Da New Game ad Alraune, a livelli veri, l'ha
giocata il pilota: i numeri stanno nel diario.

## Difetti aperti

| | Gravità | Che cosa | Dove |
|---|---|---|---|

## Letto nel gioco e non ancora fatto

- **Guardie che si spostano** (incarichi 133, 137, 148 e 178): fatte e rigiocate contro Pocky passo per passo, vedi [mappa.md](mappa.md).
- **Menu del campo**: ci sono Skill, Item, Stock (Summon e Delete), Equip, Status, Quest e, dentro Burroughs, Save, Load e Difficulty. Quali comandi compaiono, e quando, lo dice `CampComTable`:
  menu al byte 1, bandiera a `+0x56`, App a `+0x58` (`0x002994B4`). Il Play Log (`Deeds`, `PlayLogLine`) ha i quarantadue contatori dell'originale (`0x002544E4`), con le righe a zero nascoste. Fino al 31/12 nove non salivano mai: colpi di spada andati a segno, Dominii, posti visitati, viaggi col terminale, tempo nella Cattedrale e i tre delle sfide; mancano la macca del DDS e le macerie frugate (`0x1A`: nel programma nessuno lo alza). Manca DDS (si vede spento), il denaro in alto. L e R in Skill sono "Have" (`0x001902C4`): le abilità di chi ha quella scelta, nell'ordine dei suoi posti; il cursore resta finché non cambia il proprietario (misurato). X ordina ogni elenco (`Shelving`, `0x002831F0`; i criteri sono in `laboratorio.md`), tranne le reliquie. Il gioco ha anche un elenco 10 (abilità, con "Macca Cost"): non sappiamo di quale schermata sia. Salvando, l'avviso
  di non spegnere non fa in tempo a comparire nemmeno in Pocky. Sopra c'è la scheda di chi ha salvato, col vestito di allora, e su un posto vuoto la cornice con la fascia "No Data" (`0x001C8D28`); il posto non scelto si vede a metà (`0x001C9748`); la domanda aspetta A prima di Yes/No. Caricando, tutto va a metà luce con la fascia "Loading", i quadratini che girano e l'avviso di non spegnere per 31 passi (`0x001C9B54`, `0x001C9BEC`, `0x00214964`); poi i posti tornano chiari, il resto no, e dice "Load complete.". Salvando la fascia "Saving" sta su 10 passi: misurato in Pocky, nel codice non c'è un minimo. Anche comprando un'App la domanda aspetta A; nel compendio no (misurato). Nelle App, finché si legge la domanda, il gioco lascia sotto i tasti dell'elenco: noi mettiamo quelli della frase, che a schermo singolo copre la striscia. Titoli di coda, nuova partita e cartellini "Cycle" e "Clear Data": [eventi.md](eventi.md). Le pagine di Status (`StatusPages`, `0x00293D64`, `0x001CC914`) sono quelle dell'originale: Flynn All, Skill, Equip; un demone All, Skill, History, Profile. L e R girano in tondo, sinistra e destra passano a un altro. History conta chi è finito nelle fusioni (`Fighter.Lineage`, `0x0029C7C8`, `0x003C8BA8`; nei salvataggi di prima è vuota). X le mette in ordine (razza, volte, livello, nome: `0x0032C4BC`), e l'ordine resta. Mancano le righe che si accendono toccandole, "H.Rate" e DNA (servono ad altri giocatori). Dalla Cattedrale le pagine sono le stesse quattro (visto in Pocky). Comprata l'App 127, Status chiede Party o Analyze: Analyze (`CampMenu.Study.cs`, `0x001E4640` modo 2) elenca i demoni di cui si conoscono le affinità, coi valori che hanno da nemici, e apre la scheda a tre pagine; confrontato con Pocky, tranne dove riparte il cursore riaprendolo. Equip dice di no ai pezzi dell'altra parte (Law, Chaos): la regola c'è, ma nei dati la portano solo pezzi segnaposto («予備枠»), quindi giocando non si vede. X ordina la riserva (`Playthrough.Stocked`, `0x0026BED8`) fra i comandi, in Status, in Summon e in Delete; in Delete L e R sfogliano le pagine di chi si sta per lasciare. Da Status A porta a Stock, e Summon parte da
  chi si guardava (`CanStock`). In Equip c'è la figura di Flynn col vestito provato addosso (`Mannequin`), e Y apre ciò che si ha indosso; la levetta e Start la muovono (`Posing`), sulle altre schede Start mette la figurina di battaglia (`CardFigure`). Chi toglie l'oggetto dalla borsa nell'originale non l'ho trovato: da noi se ne va quando ha fatto effetto. Letti: `0x00259018` (chi serve), `0x00262498` (quanto rende),
  `0x0026C8C0` e `0x0026C6D0` (uno, tutti), `0x00298AE4` (che cosa si può usare), `0x0025067C` (oggetti), `0x0017FE9C` e `0x0028BA60` (menu e squadra),
  `0x00189B24`, `0x001A6C88`, `0x001AF748` e `0x00197D2C` (incarichi), `0x0029A03C`, `0x001AE434`, `0x002841F0` e `0x002DAF8C` (elenco di Equip), `0x001A310C` (scheda), `0x001F4480` (riga sugli stati). Visti in Pocky il 31/12: scelto per primo uno in campo, il cursore va sulla sua voce nello Stock e da lì non risale; ordinando a primo scelto, il primo segue il suo demone e si accende la voce "Party" di chi è sotto il cursore; nelle cure il cursore passa sulle voci "Party", la scheda cambia e A suona il no.
- **Negozi**: si compra, si vende, chi sta al banco apre i sacchetti di reliquie e le paga (`0x003A442C`, `0x003A63D0`), ci si mette addosso ciò che si compra (`0x003A18B8`–`0x003A604C`, prezzi `0x0023088C`, quantità `0x00230DB0`).
  Le offerte cambiano ogni quarto d'ora di gioco (`Sales`, `0x00107208`); NEW sta su ciò che è arrivato dopo e non si è mai visto. X mette in ordine (`SortMenu`, `0x001A1E90` e `0x003A4144`), destra e sinistra vanno di pagina, L e R cambiano reparto.
  Dal fabbro la stanza lascia il posto alla scheda e alla figura di Flynn vestita di ciò che si guarda (`FittingRoom`, `MirrorView`), e Y apre ciò che si ha indosso: tempi e posti misurati in Pocky.
  Chi legge Y **non trovato**: cercato fra chi chiama `0x0024C48C`, in `0x003A1ABC` e in `0x003A5984`. Il suo suono è a occhio. Non rifatti: gli otto passi in cui il gioco carica la figura.
- **Cercato partendo dall'originale (30/12)**: le voci di `CampComTable` senza seguito da noi sono solo quelle del DDS (49-52, cloud). Di `0x001E4640` restano fuori il modo 3 (comando 36, vende abilità: nessuna riga della
  tabella lo contiene) e il modo 4 (elenco per zona: non trovato chi lo apra): sembrano contenuto tagliato.
  Tabelle delle schermate ripassate una per una contro chi le apre: di `camp/` restano fuori le `Cec*` di StreetPass; `ButtonHelpTable` è solo la striscia dei tasti (238 righe, ognuna corrisponde a tasti che abbiamo o a schermate di StreetPass e del compendio tagliato). `ItemTable` 5 è del DDS (cloud).
  **Locali di Tokyo** (`0x00384304`, `0x0038315C`, `0x00382014`): la cura a 100 macca, le voci che scalano di una, le altre tre scene e la scena di Ueno che parte dalla mappa ci sono, confrontate con Pocky a Shinjuku e, per scena, clienti e saluto, nei locali 9, 11 e 13 (Law e Chaos). La bacheca dà le materie dei cacciatori, e il torneo solo quando c'è (`0x002355AC`): le materie sono viste in Pocky, il torneo è solo letto. Anche la scena di Ueno è solo letta. A schermo singolo Pocky non mostra le frasi d'aiuto (`QcName` tabella 1) né il tasto Y: nemmeno noi. Non letto: il modello in più quando il terzo argomento vale 2 (`+0x21`).
  Fuori da `camp/`: `battle/ContractSheetData.tbb`, `terminal/tmnldata.tbb`, `saveLoadER/` (salvataggi rovinati). Tavole mai disegnate: `playlog` (cornice e titolo del Play Log), `grimoire` (un libro e uno zodiaco: non trovato chi la apra),
  `config`, `dlc`, `surechigai`. Le frecce "Prev" e "Next" della scheda da noi non si toccano.
- **Oggetti dal menu**: `ItemTable` `+0x6D` dice dove si usano (1 campo, 2 battaglia, 3 tutti e due; `0x0028FF04`). Incensi (+3 fino a 999, `0x0031C494`), grimori (`+0x74`, una parte dell'esperienza del livello: il livello arriva coi risultati
  della battaglia dopo, visto in Pocky), tessere (`+0x76`, punti App fino a 9999): `BattleRules.Helps` e `Use`. A chi non servono resta spento. Il 25% di maledizione dei grimori nel codice c'è, ma nessun oggetto ci arriva.
- **Squadra con qualcuno ferito**: il segno dello stato prende il posto di "Lv." e scorre quando sono più d'uno (`0x0033C3F0`: venti passi fermo, quattro di scivolata), il viso ne ha la tinta, il nome è rosso solo per chi è a terra (`0x00252300`).
- **Caratteri**: il gioco ne ha sei (`0x00102AA0`): 0 `rodin_6_6` alzato di 10, 1 `gmaru_9_9` alzato di 2, 2 `rodin_12_12`, 3 `rodin_14_14`, 4 `rodin_16_16`, 5 `demo_font`. Il numero 1 è lo stesso file del 2 e serve ai **nomi**: squadra, figurine, coppie,
  riquadri e bersaglio in battaglia, risultati (`GameText`, `lift`). La riga comincia alla `y` del ritaglio, senza correzioni (`0x002B2D6C`). `attrezzi/scritte.py` elenca tutte le 209 scritte col loro carattere. Cinque funzioni
  chiedono un pixel in più fra le lettere (`0x00125D88`, `0x0021EE14`, `0x0021F25C`, `0x002CA048`, `0x00384180`): nell'ordine un menu di sviluppo mai visto in partita, il nome del luogo, il terminale mentre si apre, gli oggetti trovati, la taverna.
- **Difficulty** (`0x0018B878`, `CampMenu.Grades.cs`): i gradi in fila, destra e sinistra, la frase di `ConfigTable`, la conferma di `config.mbm`; dopo la risposta si resta nella pagina. Misurata in Pocky con due e con tre gradi (bandiere 1365, 1366, 1367).
  Passare a Fellow alza "Times given up" (`0x0018BE74`): prima da noi non lo alzava nessuno. Manca "Please select a difficulty level.", che nel gioco sta sullo schermo di sopra, come le frasi di Mido. La domanda sul volume (`SoundConfig_Change`) è della pagina Audio Settings del titolo.
- **Pannello di Party e Stock** (`CampMenu.Panel.cs`, `SquadGrid`): lo Stock ha tanti posti quanti se ne possono tenere, in pagine da dodici (`0x00293A84`); si gira pagina uscendo di lato (`0x0026D080`). Y lo rimpicciolisce (`0x0026D910`), in
  menu, Status, Summon, Swap e cure, e resta così anche a menu chiuso. In Summon e Swap ci sono anche le schede con L e R, e X ordina anche a primo scelto; in battaglia chi ha il turno ha la cornice ferma (`0x0021308C`). Quando si cura si parte dal
  primo che ne ha bisogno, chi sta bene è spento, sopra c'è la sua scheda con quanto tornerebbe, e guarito uno si passa al prossimo. Numero e barra dei PV cambiano colore a un quinto troncato (`0x00289010`); azzurro se il massimo è allargato in battaglia
  (`0x00289044`). Misurato in Pocky con 8 e 22 posti. Cambiando misura le caselle scivolano al posto nuovo in otto passi (`0x002939A4`). Il cursore è uno solo per Status, Summon e Delete e resta dov'era; se lì non si può scegliere, Summon cerca nella riserva e poi in campo, Delete il contrario (`0x0028AB8C`). Riordinando il cursore sta fermo, e si sposta solo il segno di chi è già scelto. **Con squadra, borsa e App piene** (31/12, stessa partita nei due) gli elenchi coincidono con Pocky: oggetti e abilità hanno 11 righe, il numero sta su una casella scura con «×», le righe normali sono nel carattere da 12, barra e frecce coi tasti sono bianche, e coi criteri aperti nessuna riga è accesa. **Non fatto**: il grigio che nel gioco resta sui liberi dello Stock se si chiude Sort con B a primo scelto; la pressione col dito
  sulle frecce di pagina e un tasto Y a schermo nel menu e in battaglia. **Non letto**: se la scelta dello zoom finisce nel salvataggio
  (da noi spenti), e dove va il cursore se dopo un cambio non resta nessuno libero.
- **Come si muove un cursore**: `Rolling`, una regola per tutti gli elenchi (`0x001FF3C4`, preparata da `0x0029FAE8`, che la usano in 109 punti). L'elenco scorre una riga prima del bordo; prima da noi scorreva una riga dopo, ovunque (corretto,
  misurato su Skill e Play Log). Freccia tenuta: si ripete dopo 8 passi e poi ogni 2 (`0x002B902C`), e ai capi si ferma; **letto, non misurato**, perché in Pocky quel contatore resta fermo. Vale anche per croce e levetta, che prima non ripetevano.
  Le domande dei dialoghi e la quantità al banco hanno funzioni loro: lì ai capi si gira sempre, e se tenendo premuto si fermino non è letto. Nella griglia Party e Stock idem.
- **Leggere i dialoghi**: L va avanti da solo ("Auto", 105 passi senza voce, 8 dopo una voce), X o giù tenuti scorrono e zittiscono le voci, R tenuto nasconde la finestra e le risposte (`0x001147C0`, `0x0010EDD4`, `0x001158D4`; Auto confrontato con Pocky). Nei dialoghi del menu i suoni ci sono, Auto e scorrimento no.
  Vale anche per le frasi dentro al menu (incarichi, Mido, domande). B va avanti come A solo al terminale (`+0xA34`, acceso in `0x001D9F24` e spento in `0x001DAE64`). La striscia dei tasti qui non si vede: a schermo singolo non la mostra nemmeno Pocky (`talk` in `config/hud_layouts.txt`).
- **Segni della mappa**: ci sono, con i loro suoni ([mappa.md](mappa.md)). Il gioco li mette a tutti i punti; noi non a quelli che da noi non fanno ancora niente. I suoni non vanno a destra e a sinistra. Dal 01/01 ci sono anche la griglia dorata davanti ai passaggi e la piastra sotto chi può saltare o arrampicarsi. L'anello giallo c'è; durante i passaggi in posa è spento, come in Pocky (visto al tombino); i segni seguono le due bandiere del gioco, e quando il gioco lo nasconde è la stessa condizione (`0x49F934`).
- **Cartelli e persone in piedi**: si leggono e si parlano. A Naraku 2 il cartello è uguale a Pocky. Le persone, tutte a Tokyo, confrontate il 01/01 in tre posti (1/6, 6/3 e la mappa del mondo): stessa inquadratura, stessa frase. Quando un muro copre l'inquadratura di chi passeggia si prova un quarto di giro per volta dalla parte di Flynn (`0x002712D4`).
- **Salti, cadute, arrampicate, cunicoli**: suoni, polvere, scossa, buio e gesti d'arrivo sono letti nell'originale; confrontati con Pocky passo per passo tutti i tipi: caduta, bordo, cunicolo, scale a pioli, salto fra due bordi, buco, varco, colonna di luce. Quanto trema la terra in pixel è a occhio. Il buio di uscite e terminali segue quello dei passaggi: non misurato.
- **Brani delle zone** (`0x0027D35C`): quello che cambia dopo una bandiera c'è. Quello di un luogo mai esaminato anche ([mappa.md](mappa.md)). I brani 37 e 38 sono quelli di chi ha un incarico in corso (`0x0027D5B8`): fatti, e sentiti in Pocky.
- **Pavimenti**: i riquadri dritti e quelli girati di 180° combaciano con la memoria di Pocky. Il tipo 3 torna anche camminando nelle 158 zone rigiocate; il tipo 1 (pozze) e il 2 (lacci) sono confrontati passo per passo dal 01/01.
- **Voci non portate**: solo quelle di StreetPass (`0x002D6CD8`). Quelle di `0x001CA648` sono di chi impara un'abilità: gruppo 0 quando la nuova entra (c'era), gruppo 3 quando ci si rinuncia e si conferma (dal 31/12; `0x0018E75C`, `0x001CAFBC`).
  L'araldo del comando `252`, al byte 6 della riga dell'incontro, è dedotto: chi scrive `+0xF2` non è stato trovato, ma anche `+0xF4` e `+0xF6` tornano coi byte 8 e 10 della stessa riga (`0x003BDB00`).
- **Incarichi nel menu**: confrontati con Pocky a elenco pieno (37 incarichi, `attrezzi/incarichi.py`). Ci sono Main e Challenge, prendere e lasciare, Info, Brief e Note (`0x0029025C`; finito l'incarico resta solo Info, salvo principali, il numero 1 e le consegne dalla 350, `0x00299084`; sui tasti L e R c'è "Note" nei principali e "Brief" negli altri, `0x00290878`), NEW, ordine con X. Sotto le domande ci sono "MW Off", "Cancel" e "OK", sotto le frasi di avviso "Auto", "MW Off", "FFWD" e "Next" (mentre si legge una domanda "Auto" non c'è: riga 0xE2, `0x00195EFC` e `0x001AFF30`) (righe 0x9A–0x9E di `ButtonHelpTable`, `0x001150FC`), sopra la finestra e senza riquadri; R nasconde la finestra anche a domanda aperta. Quando i tasti cambiano rientrano dal basso uno per passo, da L ad A, quelli vuoti compresi (`Beats.Keyed`, `0x002B8B78`, `0x001C0B38`, moto 0 di `0x0028DA74`). Nel gioco rientrano se cambia la riga, da noi se cambiano le scritte: due schermate con gli stessi tasti qui non li muovono.

## Migliorie facoltative (il creatore, 31/12, 19:32–19:42)

Si accendono e si spengono da Options (vedi [visore](visore.md)); spente, il gioco è quello di prima, e i confronti con Pocky si fanno sempre a opzioni spente. In ordine:

1. **Seconda levetta per la telecamera**: fatta il 31/12, compreso il tocco. Da provare sul telefono.
2. **Animazioni 2D fluide** (nemici, effetti, menu e battaglia fatti il 31/12, 20:15, vedi [visore](visore.md); restano le lettere dei testi): fra un passo e l'altro si disegna la via di mezzo, come già camminata e telecamera (`Pace.Smooth`). Dei pezzi del corpo dei nemici, contati su 600 file, il 47% tiene lo stesso disegno da una posa
   all'altra e si interpola bene; il 50% è ridisegnato, e va deciso guardandolo.
3. **Filtro di upscaling** per i disegni 2D e per le texture di modelli, mappe e fondali: fatto il 31/12, 20:25 (`Upscale`, vedi [visore](visore.md)). Da misurare sul telefono.
4. **Materiali HD**, in futuro: texture, disegni, modelli e shader ad alta risoluzione da una cartella facoltativa, con gli stessi nomi di `uscita`.

## Che cosa non viene dall'originale

Elenco unico, da smaltire passando da quelle parti. Regola: prima si legge il gioco; se non si capisce, si misura; se non si misura, si lascia il buco e lo si scrive qui.

I puntini mobili del menu del campo non sono un buco: stanno sullo sfondo nuvoloso dello schermo basso, che a schermo singolo non c'è.

| Che cosa | Perché | Dove |
|---|---|---|
| posto del Guanto da toccare | la schermata è quella del gioco (`EngageSheet`, `0x002ED5D0`), ma se ne vede la fascia di mezzo sopra la scena, come in Pocky: restano fuori la barra "Engage" in cima e gli orli della luce. Si tocca solo col tasto, non sull'icona (`0x0029E2F4`). Senza i ritagli di `event` torna la fascia nostra | `EngageView.cs` |
| la frase di Mido mentre si sceglie il posto del figlio, in battaglia, se ne va al primo tasto | nostro: là sta sull'altro schermo, qui copre il pannello | `CampMenu.Squad.cs`, `Hushes` |
| voci grigie nel titolo | nostre: nel gioco nessuna è grigia. Load senza salvataggi tace, come là; Add-On Content non fa niente | `Title.cs` |
| i salvataggi automatico e rapido sotto i due posti, in Load dal titolo; dove sta "No Data" | nostri: il gioco ha due posti, e la fascia sta in mezzo allo schermo di sopra, che qui è occupato | `CampMenu.Volumes.cs`, `CampMenu.Saves.cs` |
| volume di musica, effetti, voci e rumori | letto (`Volumes`, `0x00126774`, `0x0010DD70`, `0x0010B7F4`, `0x0011A244`). Misurati in Pocky nella memoria del processore sonoro (`attrezzi/voci_dsp.py`): brani a due canali interi, a un canale e voci a 0,707, mandate comprese; da noi gli stessi numeri. Manca solo la barra da toccare (`0x001EAC58`). Non ascoltato a orecchio accanto al gioco | `Sounds.cs` |
| nomi vietati quando si scrive un nome ("That name cannot be used.") | li decide il dizionario del 3DS (`0x00309F94`), che non è nel gioco: da noi ogni nome va bene. In più, nostro, si scrive con la tastiera vera | `NameEntry.cs` |
| levetta e Start della figura da tastiera: W A S D e V | il 3DS non ha tastiera; sul pad a schermo di Android mancano ancora la levetta e Start nei menu | `Fingers.cs` |
| salvare e difficoltà con F5 e F6, Start e Select | scorciatoie nostre: F5 scrive un file suo, non uno dei due posti. Il menu del campo adesso si apre anche in città: si possono togliere quando vuole il creatore | `Fingers.cs`, `Field.cs`, `City.cs` |
| disegno del comando Difficulty | riconosciuto dalla scritta fra i ritagli, funzione che lo sceglie non trovata | `CampMenu.Looks` |
| tasto M per il menu del campo | nostro | `Field.cs` |
| abilità sprecata nel panico, morte sul colpo annunciata | lette e provate coi numeri, non viste in Pocky. Che la prima costi un'icona e i PM come sempre è dedotto | `BattleRules.cs`, `Waste` |
| la striscia PLAYER/ENEMY che scivola | misurata in Pocky al pixel, funzione non trovata: `0x001E1000` è la fascia grande, `0x00206204` le icone | `Beats.RibbonOut` |
| abilità rare non messe a confronto | resta la 127 con qualcuno in riserva: in Pocky vista solo grigia, a riserva vuota, come da noi. La 321, Panic Caster, Doping, il muro e la macca rubata tornano (30/12) | `BattleRules.cs`, `Battle.Swap.cs` |
| l'evocazione del DDS in battaglia (abilità 387-398, `DDM01`-`05`, byte `+0x4B` da 1 a 12) | la battaglia passa per una fase sua, la 12 di `0x003D2AFC` (scelta in `0x003D2EDC`, stati in `0x003D1E48`), col modello e la telecamera `battle/army_summon` (`0x0033A120`). È l'unico modello di battaglia che il gioco apre e noi no | con il DDS (cloud) |
| servizi del DDS in battaglia (abilità 201-250) | costano macca, non PM: la cifra a `+0x50` o la percentuale a `+0x54` (`0x0028D498`), e si paga con lo stesso riquadro del furto (`0x003CC8D8`). Noi quelle colonne non le leggiamo: servono solo al DDS, che manca | `GameTables.cs`, `Skill` |
| la griglia dietro il menu, dove non la mettiamo o la mettiamo a modo nostro | nel campo, in città e nel titolo c'è, col denaro (`Curtain`, `0x00108840`, `0x00275E58`). Nostri: su uno schermo più largo di 400 si allarga con lui; chiuso il menu si riprende subito a camminare, mentre là si aspetta che la griglia se ne vada (`0x0025A2BC`). In battaglia, in taverna e nel finale resta la nostra ombra: `0x003BABB8`, che la accende, sembra il salvataggio del finale e non è letto. Il menu si apre subito, là passano una quindicina di passi | `CampMenu.Grille.cs` |
| Status in battaglia: due cose della finestra dei nemici | le cinque facce di una schiera (`+0x5958` dell'oggetto di battaglia) sono i suoi disegni a turno: misurato su una schiera sola, chi le scrive non l'ho trovato (visto solo chi le azzera, `0x0030BC00`). Su e giù con due file: non misurato, da noi non fanno niente. Manca il cartellino della mira sul nemico guardato: a schermo singolo lo copre la scheda | `FoeWindow.cs`, `CampMenu.Foes.cs` |
| nelle fusioni la seconda riga di colore, verde, sotto la voce scelta | non si disegna: quando compaia non è letto. Nel menu del campo è sempre rossa (visto in Pocky) | `CampMenu.Cathedral.cs` |
| dove stanno i pezzi del controller a schermo | nostra e voluta: sul 3DS non c'era | `Fingers.cs` |
| quando si salva da sé | nostra | `Playthrough.Fit` |
| il pezzo di fondo grigio sotto ai posti di Party e Stock dove dietro si vede il mondo | scelta nostra per lo schermo singolo: sul 3DS quel fondo c'è, sommati al mondo i posti diventerebbero bianchi | `CampMenu.DrawGround` |
| formato dei salvataggi, schermo singolo | scelte volute, restano | `SavedGame.cs`, `config/hud_layouts.txt` |

## Misurato in Pocky, funzione non trovata

Fa quello che fa il gioco, ma non sappiamo quale funzione lo decide: i casi non misurati possono essere diversi.

| Che cosa | Come lo si sa | Dove |
|---|---|---|
| l'ombra è la sola sagoma vista dalla luce, senza guardare chi sta più vicino | misurato in tre posti. Il gioco il confronto lo prepara (scarto `0x00464B3C`, `0x00131BBC`) ma in Pocky non si vede; può essere Pocky e non la console: lo direbbe Azahar | `StageShader.Shadow` |
| il nemico mirato lampeggia di bianco, 15 passi su e 15 giù | misurato: non è nelle tabelle di `attrezzi/moti.py`, funzione non cercata altrove | `Beats.Aimed` |
| il menu di battaglia che entra, i pulsanti uno per uno, l'elenco riga per riga, chi non agisce a metà | misurato passo per passo; letto solo dove comincia (`0x0019CA50`) | `Beats.Enters`, `BattleMenu.Begin` |
| la scritta "info" della battaglia automatica resta finché B non la ferma, poi sparisce di colpo | misurato | `BattleBanner.Keep` |
| la riserva nella schermata dei risultati | le carte sono quelle del gioco (`0x003B6150`), ma sul 3DS stanno nello schermo basso: qui sono una riga a metà grandezza sotto il titolo, e se non ci stanno tutte si voltano ogni due secondi. Posto e pagine nostri | `BattleResult.EachReserve` |
| NEW sugli oggetti trovati | nel gioco è un bit del salvataggio (`+0xF49`); da noi la borsa, che ricorda anche ciò che è finito. Se in una partita nuova dopo un finale il gioco lo tenga non è stato letto: da noi si tiene solo ciò che si porta con sé | `Playthrough.Fresh` |
| le luci della sala nel rito della fusione, e quanto lontano sta il nuovo nato | misurate sui colori e sull'ombra: vedi [fusioni.md](fusioni.md). Cercato in `0x00340790`, `0x0026385C` e fra chi le chiama; per la distanza, `0x002A0DE8` | `StageLight.Around`, `Rite.Reach` |
| il nuovo nato di una fusione resta in riserva anche con un posto vuoto | misurato, funzione non trovata | `Playthrough.Bring` |
| giro da un bordo all'altro nel menu del campo | misurato su comandi, abilità e squadra, funzione non trovata | `CampMenu.Move`, `Step` |
| destra e sinistra negli elenchi saltano di una pagina | letto (`0x001FF3C4`, il cursore comune) e misurato sulle abilità (dodici voci) e sugli incarichi (ventidue, tre pagine); borsa non misurata | `Rolling.Leaf` |
| voltando la scheda di un incarico il foglio esce a sinistra di 80 a passo e il nuovo entra come le finestre dei messaggi | misurato in Pocky, funzione non trovata | `CampMenu.Quests.cs`, `Slide` |
| un demone caduto lascia il posto e va in riserva, morto; il posto resta vuoto anche a battaglia finita. Flynn resta a terra | misurato in Pocky il 31/12, funzione non trovata. Fino al 30/12 qui c'era scritto il contrario: la misura del 29 partiva da una squadra messa così a mano, che in partita non capita | `Battle.Bury`, `Playthrough.Bury` |
| passi di Swap, Sabbatma e Invitation: riquadro che scende, cerchio, chi arriva che ci sale dentro | misurati in Pocky, funzione non trovata (l'effetto è `summon_on`, `0x004362D4`). Quanto scende è in proporzione al riquadro, che a schermo singolo è più basso: nostro | `Beats.SeatDown`, `Battle.Crosses` |
| i riquadri della squadra compaiono da fermi, uno alla volta, quando nel gioco finiscono di scivolare | nostro: nel gioco scivolano da destra sullo schermo di sotto (`0x0028C0B8`), che a schermo singolo non c'è | `BattleMenu.Seats` |
| il velo rosso di chi si prende una vita copre i riquadri, non tutto lo schermo | nostro: nel gioco copre lo schermo di sotto, che a schermo singolo non c'è | `BattleMenu.Reddens` |
| la croce di Flynn che cade arriva con lo stesso ritardo dei demoni (33 passi) | nostro, non misurato | `Beats.CrossComes` |
| nel pannello della squadra il cursore passa ovunque, voci "Party" e posti vuoti compresi; dove A non vale suona il no (0x16E) | misurato, funzione non trovata | `CampMenu.Reachable`, `Exchange`, `Use` |
| i tre posti accanto a Flynn, come si riempiono e si scambiano | misurato, funzione non trovata: letti solo i disegni | `Playthrough.Posts`, `CampMenu.Exchange` |

## Da tenere d'occhio

- **Il visore è caduto una volta** (31/12, 07:05), a metà del giro dei luoghi: `Disposable not registered`, un nome di Godot raccolto due volte dalla pulizia della memoria. Nasce dentro Godot 4.7, non da noi, e non si era mai
  visto prima in centinaia di ore di gioco accelerato. Se torna: tenere da parte i nomi usati a ogni passo (`StringName`) invece di rifarli.
- `Battle.cs`, `Field.cs` ed `EventStage.cs` hanno circa 900 righe ciascuno, e nelle prime due gli argomenti di prova sono mescolati al gioco.
  Da separare quando ci si torna sopra.

## Ordine di lavoro

(30/12, 22:50; prima qui c'era ancora il piano del 28.) Manca poco di grosso; conta di più sapere che ciò che c'è è giusto.

1. Schermata dei risultati, quella di ogni vittoria: da misurata a occhio a letta (`0x0018BFEC`). La fa Code.
2. Partita ai livelli guadagnati fino a un finale: fatte "nulla" e Legge (31/12); neutrale (31/12, 11:53) dallo stesso salvataggio, ma con la squadra portata a 99 agli spiriti della mappa 22, dopo venti sconfitte. **Caos** raggiunto il 31/12 alle 16:36 (bandiere 441 e 1658, titoli di coda): ai livelli guadagnati fino alla 436, poi squadra portata a 99, perché Flynn era rimasto solo e coi debiti; e con l'inclinazione messa a -10 nel salvataggio, perché il pilota aveva risposto a metà strada e con 0 il gioco manda alla neutrale. **Tutti e quattro i finali visti, partendo da una sola partita nuova.** Resta il **secondo giro** dopo il finale: oltre la 163, con 60000 Macca dati al pilota, che al traghetto restava senza. E altri semi.
3. Confronti con Pocky di ciò che è solo letto. Fatti: crescita, mappina, mappa del mondo, Mido, titoli di coda, classifiche, pianta dei Domini a caso. Vapore, mosche e ombre. Incarichi con un ospite. Invitation su un vivo ferito e Sabbatma lanciata da un demone (31/12). Fusione a metà battaglia, passo per passo (31/12).
   Incontri 31 e 33 e il tombino: fatti il 31/12. Se alla fine di un'azione parte uno script la dissolvenza è una sola, verso il fronte, nel passo in cui spariscono i numeri (31/12, incontro 31).
4. **Il confronto a tappeto** (deciso il 31/12 con il creatore, è la strada verso una versione stabile): scene, incontri e schermate fatte partire in Pocky da stati preparati e scritture in memoria, e confrontate in automatico. Vedi [laboratorio.md](laboratorio.md), parte 7.
   Insieme, ciò che ancora manca nel motore: le voci della tabella qui sopra sotto il 98%.
5. Una persona che giochi, e i dispositivi veri.

## Contenuti scaricabili: previsti, non provati

Deciso dal creatore il 31/12 (09:27): "prevediamo che ci possano essere ma non testiamoli". Non contano nelle percentuali, e nessun giro li prova.

- **Che cosa sono**: pacchetti che si sommano al gioco (`aoc%d:`, nella sorgente `addon`). In `romfs/addon/testdata` Atlus ha lasciato 18 pacchetti di prova: non è detto che siano uguali a quelli venduti.
- **Come sono fatti**: `aoc_base.bin`, `aoc_data.dat` (nessuno dei due letto) e tre cartelle nei formati di sempre: `tbl` (righe in più per `SubQuestData`, `ItemTable`, `NKMBaseTable`, `SkillData`, `BossDeadTable`,
  `EventEncountData`; testi `quest351`–`quest378`), `evt` (scene `e851`–`e853`, `e856`–`e860`), `tex` (figure dei demoni, busti, fondali). Il 10 ha solo `aoc_base.bin`; dal 16 al 18 solo oggetti.
- **Da predisporre**: una cartella facoltativa `uscita/contenuti/NN` con le stesse parti, che la sonda converte se c'è e il motore somma alle tabelle all'avvio. Se manca, tutto resta com'è oggi. Non ancora scritto; viene dopo ciò che manca al gioco di base.
- Il negozio e lo scaricamento (`aocMain`, `aocBoot`) non si rifanno: erano del 3DS.

## Le frasi scritte nel programma (01/01)

Molte scritte non stanno nei file dei testi ma dentro `code.bin`. `attrezzi/frasi_sole.py` elenca quelle che da noi non ci sono. Guardate tutte, una per una:

- **"No skills are available."** (`0x00188010`): mancava, ora c'è. Chi di abilità non ne ha: Flynn a inizio partita (visto in Pocky), e un nemico che si può conoscere (`+0x16`, bit 0). Gli altri nemici danno "Its skills are unknown." (`0x0018841C`).
- **Avanzi di prova**: "Fusing" e "A fusion accident has occurred." (`0x001ADF4C`, `0x001AE014`), "No quests can be completed." (`0x00384180`). Scritte grezze in un angolo; nel rito in Pocky si vede la barra disegnata, non la scritta. La terza è solo letta.
- **Una schermata tolta**: demoni, botteghe e scavi di una zona ("encounter list", "Shop Info", "Area excavation points"; `0x003ECBC4`-`0x003F1A40`). Nel programma non ci arriva nessuna chiamata e nessun puntatore.
- **Del DDS e di StreetPass**: "New registration possible!", "Already obtained." (stati 0x16-0x1B della scheda, otto posti presi dagli oggetti 1951-2050, `0x00311494`).
- **Dei contenuti scaricabili**: "Please select content to purchase." (`0x003903B0`).
