# La mappina (App Mapper)

Il disegno del posto in cui si è, che si scopre camminando. Regole in `Burroughs.Field/Mapper.cs`, tabella in `Burroughs.Formats/NaviTable.cs`, schermo in `viewer/NaviView.cs` e
`viewer/Field.Navi.cs`, prove in `MapperTests.cs`. Tab, o la levetta sinistra premuta: grande in mezzo, poi grande da lontano, poi di nuovo piccola.

Si vede con l'App `0x76` e la bandiera 1024 (`0x0039F678`). **Si scopre comunque**, anche prima di comprarla. Sullo schermo sta dove la mette Pocky: `map` e `bigmap` di
`config/hud_layouts.txt`, in basso a sinistra a metà grandezza oppure in mezzo intera, senza fondo, cornice e pulsanti dello zoom. A quella grande abbiamo rimesso in cima
il nome del posto, che Pocky toglie.

## I dati

`map/all/MapNaviTable.tbb`, quattro tabelle:

| | Righe da | Che cosa |
|---|---|---|
| 0 | 20 byte | le zone: mappa, zona, **numero**, pennello, quadretti (da 500 unità), altezze (in centinaia), dove cade l'origine nel disegno |
| 1 | 20 byte | che cosa si disegna: mappa, zona per numero, segno, piano, bandiere dopo e finché, tipo, ritaglio grande e piccolo, posto |
| 2 | 16 byte | caselle che si scoprono solo stando in un rettangolo |
| 3 | 12 byte | riquadri che coprono finché non si è scoperto un segno; ce n'è solo nella mappa 23 |

I disegni sono `tex/stex/automap/amNNN.cmp`, uno per luogo con tutte le zone dentro. I ritagli si numerano a mille per texture: 9001 è il secondo della decima (`0x0024C3F8`).
Tipi: 0 la zona, 1 le righe fra un'altezza e l'altra, 2 i passaggi, 4 le stanze. Il 3 non lo disegna nessuno.

## Regole lette

- **Le caselle**: 1000 unità per lato, in fila per zona nell'ordine della tabella (`0x002F5898`). A ogni passo si scoprono quelle sotto nove punti attorno a Flynn, a 500 unità, o 100,
  700, 300 secondo il pennello (`0x00404BD0`, `0x0039F238`).
- **Disegnando si copre, non si scopre** (`0x0039D2EC`): il gioco stende prima le caselle ancora da vedere, invisibili, e il disegno sotto non passa. Una casella copre anche le zone più in
  basso nell'elenco. Il disegno fuori da ogni casella si vede subito.
- **I passaggi scoprono** (`0x0028550C`, `0x002C86A8`): ogni punto di `MapHaichiTable` ha fino a tre coppie zona e segno, dal byte `0xB`. Di solito: la scala, la zona di là, la scala vista
  da là. Entrare in una zona scopre la zona.
- **Quanto è grande**: 0,024 pixel per unità. La piccola è la metà.
- **Colori**: la zona in cui si è `B4FF83`, le altre bianche al 60%. Si vede solo il piano in cui si è.
- **La freccia**: otto direzioni, e un cono per dove guarda la telecamera (`0x00231E38`).
- Due zone (`0x73` e `0x77`) hanno il disegno specchiato.

## A che piano si è

Una zona a più altezze ha più di un numero (`0x0049F924`). Lo dicono due cose, mai le altezze della tabella, che il gioco non legge:

- **il punto d'arrivo**: il byte 3 della sua riga in `MapHaichiTable` (`Landing.Floor`; `0x001BDA20`, `0x001BF004`). 255 è nessuno. Tornando da una battaglia resta quello di prima (`+0x304`);
- **le rampe**: i punti di tipo `0x27` (`DoorwayKind.Storey`), a coppie, uno per verso. Chi li attraversa va al piano scritto al posto della mappa (`0x001B9800`), e scopre i loro segni. Ce ne
  sono 36: Ueno 1/1 e il castello, 23/1–4.

Se il numero lì non esiste vale il primo della zona (`0x0039C798`). Provato in Pocky a Ueno, nei due versi (`altrove_pocky.py` con `PIANO=1`). Prima lo deducevamo dalle altezze: in 23/4 era rovesciato.

Le caselle si segnano solo quando Flynn è al suo posto: in un evento il gioco non lo fa (`0x002B89D4`).

## Sfogliare i piani

Nel gioco la mappina ha cinque pulsanti da toccare (ritagli 4021–4025, premuti 4026–4030, spenti a metà; disegno `0x0023239C`, tocco `0x0039B864`): piano di sopra, avvicina, torna dove si è, allontana, piano
di sotto. Avvicina e allontana stanno nello stesso posto, uno alla volta; le frecce si spengono se da quella parte non c'è niente. L'elenco dei piani (`0x0039CE04`) sono quelli di cui si è già scoperto qualcosa, dal più alto; le
frecce vanno al vicino (`0x0039AE80`). Il piano sfogliato resta finché non si cambia zona o si torna. **Su un altro piano la freccia e il cono di Flynn non si disegnano** (`0x00399B50`). Naraku ne ha nove, il labirinto 22 sette.

Il disegno si trascina (`0x0039B58C`): senza limite, e camminando resta spostato. Lasciandolo mentre si muove scivola ancora, ogni passo la metà di prima; tenuto fermo per tre passi, no. Allontanando si dimezza anche lo spostamento.

Tutto questo visto in Pocky il 31/12 toccando lo schermo di sotto (`mappina_pocky.py`, righe `touch`): i pulsanti ci sono, e il disegno resta dove lo si lascia. Prima qui c'era scritto il contrario.

Da noi i pulsanti stanno su quella grande, col mouse o col dito, in una striscia a destra. In più, nostri: **croce su e giù, o R e F** per i piani (`Mapper.Turn`, `NaviView.Turn`), e chiudendo quella grande si torna al proprio posto.
"Last Map", "Next Map", "Last Point" e "Next Point", che stanno nello stesso foglio, non le disegna nessuno: avanzi.

## Sulla mappa del mondo

`0x00399F28`. Il disegno è `tex/stex/mapnavi/big_map001`, `002` e `003`, a riquadri da 64 pixel, cinque per sette. Si scoprono quelli a pochi pixel da Flynn: 8 a Tokyo, 14 e più nel secondo
mondo, dove in certe parti si guarda ancora più lontano. I luoghi già visitati sono puntini, e li scopre entrarci.

Serve anche la bandiera 1321, quella del primo arrivo. Il nome in cima è il quartiere (`Quarters`, `0x002E0328`): `MapYukaTable`, tabella 0 tipo 6, rettangoli per zona, e la tabella 2 per i nomi.
Vale il primo che contiene Flynn, coi templi prima dei quartieri; fuori da tutti resta l'ultimo.

## I segni messi sui punti

Non stanno nella tabella: li aggiunge il gioco (`0x0039DB4C`, `0x0039DF14`, `0x0039B054`), a 0,024 pixel per unità dall'origine della zona. `Mapper.Pin`, `Field.Pins`.

- **Posti di reliquie** in cui si è cercato almeno una volta: ritaglio 7015. Il 7055 da lontano.
- **Varchi dei Domini a caso** dentro un luogo (tipo `0x2B`, ce ne sono tre): 7015, da quando ci si è bussato e se non è chiuso per sempre (`0x001BB048`). Quello di Shinjuku lo perde con la bandiera 239.
- **Guardie che si spostano**: 7013, dov'è la loro tappa di adesso (`0x002672A0`).

## Che cosa è nostro, e che cosa manca

- **I riquadri della tabella 3**: qui coprono come le caselle. Letti, non visti.
- Le guardie qui hanno il segno sempre pieno; nel gioco è a metà finché sono nascoste (`0x002F3EB8`).
- **Confrontata con Pocky** (`navi_da_pocky.py`, `mappina_pocky.py`: stesso posto, stesse caselle): disegno, colori, segni, freccia e cono uguali. Il velo dietro quella grande è nostro.
- I piani in Pocky li ho sfogliati scrivendone due finti in memoria: frecce, pulsante di mezzo e freccia di Flynn che sparisce sono veri, il disegno di un altro piano non l'ho visto.

Per le prove: aggiungendo `su` o `giu` si sfoglia di un piano. `--mappina=tutta` scopre il luogo intero, `--mappina=grande` la apre in mezzo; insieme, `--mappina=tutta,grande`.

## Dove la mappina non riesce, e i Dominii

- **"Mapper Analysis Failed"**, in un riquadro rosso al posto del disegno (`0x0039BC48`; scritta a `0x00404CF0`, colore a `0x0044CDD4`, ritagli 4376-4379 di `mapnavi`): nei tre corridoi di Tsukiji 19-6, 19-7 e
  19-8 (`0x0039F6E0`), nei Dominii a caso (`0x001B8ED8`), e nei due mondi in rovina finché la storia non li spiega (`0x002891E0`). Senza freccia né pulsanti. `Survey.Baffles`. Visto in Pocky in 19-6, 25-1,
  102-1 e in un Dominio a caso; da noi uguale. Nel mondo in rovina non c'è nemmeno il nome in cima.
- **I Dominii della storia la mappina ce l'hanno**: il disegno sta sotto un altro luogo (`0x001B8748`, `Mapper.Host`): il primo è 10-11, il secondo 4-6, e così gli altri nove. Da noi fino al 31/12 non c'era.
  Confrontato con Pocky nel secondo, stesso punto: stessi due pezzi scoperti, stesso posto.
- **"Activating..."** (`0x0039BF20`, `StageScan.Aside` e `Lights`): mentre il Guanto esamina un luogo, al posto della mappina c'è una striscia nera con la scritta arancione, carattere da 16, e nove quadretti; due
  coppie opposte girano sugli otto del bordo, un posto ogni quattro passi. Entra da destra in otto passi, e due passi dopo l'inizio del buio esce a sinistra (moti 5 e 6 a `0x00404ACC`). Solo con l'App: senza, in
  Pocky lo schermo di sotto resta vuoto. Messo accanto a Pocky nella mappa 8: scritta e quadretti allo stesso punto. Nostro: chi teneva aperta quella grande non ha il velo scuro sopra la scena.
- **Non si vede**: arrivando in un Dominio a caso il riquadro rosso entra da destra in otto passi, dal primo in cui il sipario si apre (`0x001B8ED8`, `0x0039CB84`). Da noi la mappina sta nascosta finché il buio non è a metà, cioè proprio per quegli otto passi.
- **Manca** un esame senza la scena, dove il riquadro si accende al passo 20 (`0x001BD740`): non si è trovato quando succede.
