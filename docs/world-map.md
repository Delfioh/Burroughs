# Mappa del mondo

Tokyo vista dall'alto, e gli altri due mondi. Regole in `Burroughs.Field` (`Walker`, `FieldCamera`, `Token`, `Wanderers`), scena in `viewer/Field.World.cs` e
`viewer/WorldTokens.cs`, prove in `WorldTests.cs`. Fatta il 29/12/2026 leggendo il codice, confrontata con Pocky a Ikebukuro il 31/12.

Nel gioco ha un ciclo tutto suo (`0x001D3D40`, 99 stati) accanto a quello dei sotterranei. Da noi è la stessa scena, `Field`: storia, menu, battaglie, salvataggi e
sconfitte sono gli stessi, e `Wide` dice quando cambiano passo, inquadratura, nemici e punti da toccare.

## I dati

| Mappa | Cartella | Che cos'è |
|---|---|---|
| 101 | `map/L001` | Tokyo: 74 riquadri, nove zone |
| 102 | `map/L002` | il deserto: 43 riquadri, tre zone |
| 103 | `map/L003` | la città in fiamme: 30 riquadri, una zona |

- **Riquadri**: `LNNN_div.bcmdl` ne contiene uno per modello. A Tokyo ogni zona accende solo i suoi: nove griglie da 8 per 10 nel programma, da `0x00447088`, 80 byte l'una
  (`0x00328440`). `WorldRegion.Lit` le legge, la sonda unisce i riquadri accesi in un modello per zona (`GlbJoin`) e lo mette in `uscita/luoghi/m101_01.glb`.
- **Cose che si muovono**: i file `LNNN_NN.bcanim` (nuvole, acqua, veleno, lampioni) diventano `m101_vivoN.glb`. Quanti sono lo dice `0x00447078`; a Tokyo il quarto, la luce
  dell'albero, il gioco lo salta.
- **Muri**: `a001_NN.col` è una zona. Il dieci sono muri solo per la telecamera, il 99 non lo carica nessuno.
- **Aria**: `SKYNNN.TBL`, sempre la riga della zona 1 (`0x001D4954`), qualunque sia la zona.
- **Pedine**: `map/all/lmap_pc`, `lmap_ene`, `lmap_boss`, `lmap_hune` (la barca). In `uscita/luoghi/sagome`.

`--solo mondo` rifà solo questo. Con `--solo luoghi` escono tutti i luoghi di Tokyo: circa 190 zone e 750 MB.

## Le regole

- **Passo** (`0x002FB94C`): 35 unità a passo, nella direzione esatta della leva. Fermandosi, fermi.
- **Telecamera** (`0x001D480C`, `0x0026617C`): occhio 2800 sopra Flynn e 2000 dietro, apertura 40 gradi, L e R la girano di 3 gradi a passo, B (o L e R insieme) la riporta a nord di 15 (`0x00264368`). La avvicinano solo i muri del file
  dieci; in un vicolo (x fra −11724 e −10700, z fra −11000 e −9900) nemmeno quelli.
- **Rigiocata contro Pocky** (`attrezzi/passi/mondo.py`, 31/12): 24 passeggiate a caso in tutte e dodici le zone, 6604 passi, corpo, occhio e angolo uguali; il ritorno a nord a parte, passo per passo. Quattro cose erano sbagliate: L e R
  giravano cinque volte troppo in fretta (i 15 gradi sono del ritorno), B non faceva niente, un palazzo davanti abbassava l'occhio (il gioco lo cerca in piano, alla quota dell'occhio, `0x00266290`), e sul veleno ci si fermava un passo in meno.
- **Nemici** (`0x00266704`, `0x00264B14`, `0x003958A8`): entrando ne nascono quattro fra 900 e 3000 da Flynn, poi uno ogni quattro secondi fra 300 e 4000. Vivono da 5 a 15
  secondi. Ogni mezzo secondo, con probabilità del 30%, chi è entro la vista parte dritto verso Flynn. Vista e velocità crescono camminando (da 600 a 1500, da 20 a 35) e ripartono
  da capo dopo ogni battaglia; per i primi due secondi sono ciechi. A 150 si combatte (`0x0039658C`).
- **I nemici rigiocati contro Pocky** (`attrezzi/nemici/mondo.py` e `passi -- nemici`, 31/12): si carica lo stato del gioco a ogni passo, si fa un passo da noi e si confronta col passo dopo. In cinque zone 2395 passi uguali, compresi 16 nascite (punto e durata), 234 passi di
  rincorsa e cinque contatti su cinque allo stesso passo. Gli altri 47 non sono confronti: il primo passo delle registrazioni in cui la vista e' messa a mano, e il passaggio alla battaglia dopo il contatto. Corretti: il limite di quattro, che il gioco scrive ma non fa rispettare (il contatore `+0x14` non lo alza nessuno, `0x00232C64`; in Pocky il quinto nasce, il vero limite e' sedici); la vista cresce di 1 camminando **o** di 0,2 da fermi (prima 1,2 camminando);
  il tempo passa prima della decisione, non dopo; mentre la pedina trema sul veleno vista e velocita' non crescono; il contatto si guarda alla fine dello stesso passo (`0x001D59C0`).
- **Si inclinano** (`0x003955FC`, mancava): quando un palazzo porta l'occhio quasi a piombo, i nemici si alzano fino a 100 e si piegano fino a 60 gradi verso chi guarda. La pedina di Flynn no, e nemmeno i nemici messi dalla storia, che guardano dalla parte scritta nella loro riga (`0x003962B8`; nelle righe della mappa del mondo quel verso è sempre 0, quindi a vista non cambia niente). In Pocky, incarico 142: nascosta a 118 da Flynn, sbuca a 315, sale in dieci passi, scatta a 148 (31/12). Con due nemici a tiro vince il più vicino (`0x0039658C`). Accanto a Pocky nella zona 8: uguali.
- **Terreno** (`Terrain`; `MapYukaTable`, tabella 0, tipo 7): 181 rettangoli a Tokyo e 48 nella città in fiamme. Dice il **fondale** degli scontri (`0x001D8EC8`): 0 `b001_06`, 1 `b001_04`, 2 `b005_29`, 3 `b001_05`, 4 e 9 `b005_31`,
  5 `b005_36`, 6 `b005_38`, 7 `b005_30`, 8 `b005_35`; dove non dice niente `b001_06` a Tokyo, `b005_36` nel deserto, `b005_38` fra le fiamme.
- **Veleno** (`0x002D4EF4`, `0x00264E18`): sui terreni 4 e 9, 47 rettangoli, ogni 1500 unità la pedina trema per 15 passi e sta ferma 17, telecamera compresa, si perde il 3% dei PV e il 15% delle volte ci si avvelena. È un quarto delle strade
  di Shinjuku e di Shibuya. Di tipo 1, il pavimento che scotta dei sotterranei, qui non ce n'è nessuno.
- **Punti**: quelli di `MapHaichiTable` valgono in tutte le zone. Il segno lo dice `0x002EABF4`.

| Tipo | Che cosa fa |
|---|---|
| `2E` | si entra in un luogo con A: la pedina rimpicciolisce, poi il buio |
| `2F` `30` `31` `35` | con A parte uno script: incontri, passaggi fra due zone, chi porta altrove |
| `33` | lo script parte da solo |
| `36` | punti da cercare: vecchie insegne (`mappa.md`) |
| `37` | l'ingresso di un Dominio a caso (`mappa.md`, Domini): A, poi la domanda |
| `0A` | dentro un luogo: si esce camminandoci dentro (`0x001BA044`) |

- **Fra due zone** ci si sposta con uno script di `l001.bf`: la pedina rimpicciolisce, vola in linea retta a 30 a passo, si posa di là e ricresce. Sono i comandi `0E9`, `0EA`, `0EB`
  e `0EC` (`0x001E2384`, `0x00310D00`, `0x002D1AE8`, `0x00317ED8`).

## I segni

`Landmark` (regole), `viewer/WorldTokens.cs` (disegno). Il gioco li fa in piedi, girati solo con la telecamera (`0x0025AB10`, `0x001E83FC`), dopo tutto il resto e dietro a ciò che li copre.

- **Quando**: a 1200 unità quelli mai visti, che compaiono di colpo col suono `1FD`; a 2500 gli altri.
- **Fermo**: 200 sopra il punto, su e giù di 35; mezza misura 120. Sotto, sulla strada, il tappeto a caselle (`lmap_scan`), 300.
- **Quando si può entrare**: cresce a 168 e sale di 300 in 4 passi, e accanto si srotola "Enter (A)" in 6, col suono `1FF` (`0x0024F2E8`). Arrivando in una zona sono già al loro posto (`0x00264900`).

Misure, distanze e altezze lette anche nella memoria di Pocky (`attrezzi/segni_pocky.py`): uguali.

## Chi copre chi

I pezzi trasparenti di tutti i file vanno in fila insieme, e vale per ogni modello del gioco, non solo qui. Il confronto è a `0x003F8910` (gli opachi a `0x003F8778`, i sottrattivi e gli additivi a `0x003F8834`, la fila si monta a
`0x001116xx`), in quest'ordine: **strato, tipo, precedenza (solo i 4 bit bassi: 20 vale 4, 100 vale 4), numero del materiale, distanza**, prima il più lontano. Il numero del materiale (`+0x2D4`) è un contatore che sale quando il file si carica.

Qui i file animati si caricano prima del terreno, nell'ordine 4, 2, 1, 0: misurati i numeri 36, 37, 38, 39, e il terreno da 44. Per questo l'acqua (precedenza 0) resta sotto al bosco rosso, e le luci d'ostacolo restano sotto ai palazzi, che non scrivono la profondità.
Prima ordinavamo sulla precedenza intera e poi sull'ordine dei pezzi: il bosco a nord di Shinjuku usciva tagliato a metà dall'acqua. In codice `GlbWriter` (ordine dentro un file), `GlbScene.FixMaterials` e `GlbScene.Together` (fra più file).

**L'ordine dentro un file nasce nell'estrazione**: con una `uscita` vecchia resta quello di prima. Misurato anche in quattro zone: in due i numeri seguono l'ordine dei materiali nel file, in due no (10/6 e 5/11, materiali in parte riusati dalla zona
precedente), e lì la fila dipende da come ci si arriva. Quest'ultima cosa da noi non c'è.

## Chi sta in piedi sulla mappa

Le pedine verdi sono persone (`MapNpcTable`, figura 19): si vedono le tre più vicine a Flynn, e a meno di 200 gli si parla. Il modello è piccolo e il gioco lo ingrandisce di 50 quando lo crea, guardando solo il numero della figura (`0x001E3768`).
Chi è abbastanza vicino da parlare ha sopra il cartello "Talk", già aperto, 500 più su e spostato di 360 (`0x001E8F34`, `WorldTokens.Hail`); mentre uno script gira non si vede. Nei sotterranei quel cartello il gioco lo spegne sempre (`0x001D3444`).

## Provarla

- `Field.tscn -- --mappa=101 --zona=4 --da=-16452,113,-1100 --percorso="a:1,-:60"`: davanti alla stazione di Shinjuku, si entra.
- `--zona=6 --da=-6500,-100,10630 --percorso="a:1,leggi:500"`: il passaggio sul mare.
- Pilota: `luogo N` va nella mappa N, da fuori o da dentro; `evento l001_06to06a` cerca quel punto. Il copione `mondo.txt` parte da una partita salvata sulla mappa: entra a Shinjuku, esce,
  combatte per strada. Riuscito il 29/12.
- Dal punto d'arrivo di ogni zona si raggiungono a piedi i luoghi che ci stanno: provato con `Footpaths` in otto zone (la nona non ha un arrivo).

## Il primo arrivo

`Field.Sight.cs`, dallo stato `0x39` di `0x001D3D40`. La prima volta nella zona 1 (bandiera 1321 spenta; ci porta `e069`) Flynn è posato a (−565, 0, −4709), il Guanto apre un cartello su di lui
(`lmap_fast`, 50 volte più grande, suoni ai passi 2, 45, 156 e 240) e `scr_lmap1st` mostra la finestra "Searching..." (`022`, `023`: [eventi.md](eventi.md)). Finito il cartello si aspettano 90 passi, compare il nome
della zona, e dopo altri 30 si cammina.

## Letto e lasciato fuori

- **La barca**: `lmap_hune` si carica in ogni stato d'arrivo (`+0xD8`) e si libera all'uscita; nessuno la mostra mai. È un avanzo.
- **La vista dall'alto** (`+0xB`, `0x002FB7A0`, stati `3B`–`4C`): Flynn si alza e si vede la zona 99, tutta Tokyo. Parte solo da una porta di tipo `3C`, e nella tabella non ce n'è nessuna.
- **Chi comincia lo scontro**: gli stati `5F` e `60` passano solo il numero dell'incontro; si tira alla pari, come da noi.

## Che cosa manca

| Che cosa | Nota |
|---|---|
| confronto con Pocky | fatto a Ikebukuro: scena, segni, tappeti, cartello, mappina. Passo e telecamera rigiocati in tutte le zone. Non guardati i colori del deserto e della città in fiamme, e il volo fra due zone |
| la storia | per arrivarci giocando servono le bandiere dopo la 50 |
