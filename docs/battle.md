# Battaglia

Tutto in `Burroughs.Battle`, senza Godot. Gli indirizzi del gioco sono nei commenti; qui c'è come i pezzi stanno insieme.

| Tipo | Compito |
|---|---|
| `Fighter` | chi combatte: PV, statistiche, stati, abilità, equipaggiamento, crescita |
| `Battlefield` | chi è in campo, il turno, i segni degli script, il generatore di numeri |
| `BattleRules` | una singola azione: colpire, danno, stati, critici, Smirk, contrattacchi, oggetti, inizio, fuga |
| `TurnIcons` | le icone Press Turn e quanto costa ogni esito |
| `Rounds` | l'ordine dei turni e gli stati fra un'azione e l'altra |
| `EnemyMind`, `ScriptRunner` | l'IA: esegue lo script del nemico |
| `Growth`, `Spoils`, `ResultCard`, `Allotment` | bottino, esperienza, livelli, schermata dei risultati, punti |
| `Banners` | i tempi delle scritte |
| `StagingBook`, `Staging` (in `Burroughs.Formats`) | la regia di ogni azione: quali effetti, dove, quando, che suoni, che cosa fa la telecamera |

## Un turno

1. `BattleRules.EnemiesBegin` decide chi comincia; dopo un colpo di spada `Ambush` ferisce i nemici.
2. `Rounds.Begin` mette in fila la squadra, `BattleRules.IconsOf` dà le icone.
3. Per ognuno: `Rounds.Current`, `Rounds.Wakes` (dorme? è nel panico?), l'azione con `BattleRules.Perform`, `Use` o `Flee`.
4. Le icone si spendono con `TurnIcons.After` secondo l'**esito peggiore** fra tutti i colpi; poi `Rounds.Done` fa contagio e veleno.
5. Arrivano i contrattacchi promessi: `BattleRules.Answer`, in ordine inverso di prenotazione.
6. Finite le icone, `Rounds.Finish`; tocca all'ospite (`Rounds.Guest`), poi all'altra squadra. Chi si consuma da solo perde i suoi PV qui.

| Esito | Costo |
|---|---|
| normale, nessun effetto | un'icona, prima quelle che lampeggiano |
| punto debole, critico | una intera comincia a lampeggiare |
| passa | mezza |
| mancato, annullato | due |
| riflesso, assorbito, fuga fallita | tutte |

## Come si vede un'azione

La regia viene da `Skill2EffectData.bin`: la sonda la riduce a `tabelle/regia.txt`, una riga per azione e per parte in campo: la seconda è per ciò che cade sulla squadra, chiunque l'abbia fatto (`0x003CF124`). Gli attacchi
semplici stanno nella tabella 38, riga stile × 3 + (0 uno, 1 tutti, 2 a caso). I tempi sono in passi da un trentesimo dall'inizio della regia.

| Passo, noi / loro | Che cosa |
|---|---|
| 0 | parte la regia: `hatu_atc` su chi agisce, il nemico o il ritratto, poi le linee radiali |
| 2 | l'etichetta col nome, e la telecamera va sul bersaglio (misurato in Pocky, `Banners.LabelComes`) |
| 10 / 18 | l'effetto dell'azione |
| 13 / 21 | il colpo: numeri, suono, nemico che cade |
| 44 | via l'etichetta. La telecamera torna al suo posto solo quando i numeri sono svaniti e le cadute finite (`0x00345FB0`); se dopo l'azione parla uno script è lui a decidere dove, con una dissolvenza sola (`Battle.Owes`) |

- **Effetti** (`.eft`: `EffectFile` legge, `EffectPlay` fa muovere): rettangoli che vanno a **60** passi al secondo. Un effetto fa già due passi nel
  fotogramma in cui nasce. In fondo al nome di un'immagine `_53` o `_35` si taglia. **Tutti i 968 effetti provati contro Pocky** il 31/12, rettangolo per rettangolo e coi dadi veri del gioco (`attrezzi/effetti_tutti.py`): stesso posto, colore e ordine.
  Seni e coseni vengono dalla tavola del gioco (`0x00407FC0`), che ai quarti di giro vale zero esatto: con quelli di C# una scintilla a 90 gradi partiva dal lato sbagliato. L'effetto finisce alla durata scritta nel file (`0x00200B38`).
- **Telecamera sul bersaglio** (`BattleCamera.During`, `CameraAim`): il petto finisce in mezzo allo schermo, e la spinta dell'incontro è già compresa (`0x003D704C`, modo 1; il ramo `0x003D8A60` da solo non si usa. Misurato sul Centaur).
  Avanzando non ci si avvicina a meno di 26, 76 per la fila in fondo; sulle schiere non si avanza e non ci si inclina, e di loro conta solo l'altezza (`0x00344830`).
- **Dove**: `EffectPlace`, dodici posti (`0x003DD8AC`). Sui nemici gli effetti sono ingranditi 5,6 volte; petto e piedi li dice il disegno (`NkdwFile.Heights`).
  Sui ritratti un'unità sono 32 pixel, e ciò che esce dal pezzo di schermo inferiore che mostriamo non si vede. Il posto 6 sta davanti alla telecamera, dieci unità oltre i nemici, ed è
  ingrandito anche lui; il 7 e il 12 stanno sullo schermo di sotto, cioè sui ritratti. In una schiera e nella fila davanti l'effetto si rimpicciolisce con la distanza (`0x002249C0`).
- **Tinta della scena** (`SceneTint`): sta in coda al file dell'effetto, fino a quattro colori col loro tempo, presi da una tavola di quattordici (`0x00433A70`). È la luce d'ambiente del
  fondale; conta solo il primo effetto dell'azione che ne ha una (`0x003D9C18`), e alla fine torna normale in 10 passi (`0x00221B18`). `TONE` è un'altra cosa: riaccende i nemici in penombra.
- **Come si posano**: sopra il bagliore (misurato), dietro ai nemici più vicini (`Battle.Depth.cs`: la sagoma di ognuno porta il suo numero d'ordine). I punti trasparenti la GPU li
  scarta (`0x001AA19C`): si nota solo nel modo 3, dove il resto è pieno, come i sassi di Ragnarok. Le immagini si leggono sfumate, non a quadretti.
- **Da che lato si guarda** (`BattleCamera.Beside`, `0x003D6870`): ogni posto della squadra ha il suo (-12, -6, 6, 12) e l'altezza dipende dalla taglia del demone, piccolo o grande (`Demon.Build`). La telecamera resta dal lato di chi agisce
  fino al colpo e, finito, si scioglie dritta sul lato di chi tocca dopo, o al centro se tocca ai nemici, anche alla vittoria (`Settle`). In automatica non va sul bersaglio nemmeno con due nemici. Misurato in Pocky.
  L'inclinazione è lo scarto del bersaglio in pixel diviso 150, al più uno, preso con la telecamera ancora di lato.
- **Telecamera**: nel menu ogni posto della squadra ha il suo lato, tranne in 73 incontri di storia (bandiera 26, `Formation.Centred`), dove resta al centro. In una nostra azione su uno solo guarda il bersaglio, si avvicina e si inclina
  verso il bordo; durante quelle dei nemici sta ferma. I comandi 16, 17 e 18 girano lo sguardo senza spostarla: guarda un punto a 44,5 unità. Alla fine le due viste si sciolgono in 7 passi.
- **Numeri**: cifre, `HP` e una parola: rosso `DAMAGE`, giallo `RECOVERY`; viola e verde sono i colori dei PM, che ancora non mostriamo. Ogni cifra cresce attorno
  al suo centro, sborda al 145% e in 7 passi si assesta; `HP` e la parola scivolano da destra. In tutto 25 passi, gli ultimi 7 svanendo (`Banners`).
  **Dove**: il petto del nemico, o il centro della schiera (primo vettore del suo file `arngmt`), due unità avanti (`0x0023CE64`), spostato di (−1,7, 2, 0) nel mondo (`0x00493560`).
  `Weak!` e `Critical!` uguale, `Block!` e `Miss!` senza spostamento (`0x00344F2C`).
  **Quando**: la regia ha tre passi, a +0x190 per PV e numero (`0x002282A0`), a +0x192 per parola e sussulto (`0x00228244`, diverso in 242 righe su 975; in `regia.txt` è `?N`), a +0x194 fra un colpo e l'altro.
  Se la caduta è di modo 1 il numero aspetta anche il bersaglio (`0x003CD9B0`). Il numero si vede 4 passi dopo il suo comando, la parola 7 (misurato).
- **Barra e riquadro**: la barra dei PV va subito al valore nuovo e lascia una coda, arancione o verde se è una cura: ferma 10 passi, poi si ritira in 10. Al 20%
  dei massimi o meno barra e cifre sono rosse (`0x002BEAE4`). Il riquadro di chi è colpito si accende di tre colori in fila, sette passi l'uno: li decide la regia
  (`Staging.HuesAt`, `0x00257890`; righe `lampo` di `regia.txt`). Per vederla con Flynn a terra: `--caduto=1`.
- **Un demone che cade** (misurato in Pocky): croce e ritratto scuro 33 passi dopo il colpo, in venti passi il riquadro svanisce, poi EMPTY. Va in riserva morto, e lì resta anche dopo la vittoria. Il pilota riempie il posto con Swap. Prove: `--tasti=cade:1` (cade il primo), `fragili` (tutti a 1 PV), `flynn` (gli altri passano finché tocca a lui).
- **Rialzare** (Recarm, Samarecarm, Revival Bead) apre la finestra della squadra: cursore sul primo caduto, i vivi spenti; chi si rialza resta in riserva. Recarmdra vale solo per chi è in campo (`0x0028D5C4`).
- **Scossa**: 10 passi quando colpiscono uno dei nostri, 3 all'arrivo di ogni nemico.
- **Dalla mappa** (`viewer/Melt.cs`; contatori in `0x00109FD4`, disegno in `0x00113708`): l'ultima immagine resta ferma e le crescono sopra due trame sommate, `common/enc_01` (righe) ed `enc_02`
  (puntini). Dal passo `n` = 3 dopo il contatto: righe `7·(n−6)`, puntini `64·(1−cos(90°·(n−8)/40))`, su 255. Crescono finché la battaglia è pronta, poi a ogni passo l'immagine perde 18, le righe 10, i puntini 4.
  Il primo suono arriva sempre 25 passi dopo il contatto. Coi nemici già in campo si aspetta che siano pronti, e la mappa si scioglie un passo dopo il suono; se devono ancora arrivare si scioglie **prima**: sei passi, nove negli incontri della storia (`0x0023F78C`, `Battle.ReadyAt`; misurato in Pocky sullo stesso contatto nei due modi, e negli incontri 2 e 5).
- **Dal nero** (`Melt(Color)`): se lo script ha chiuso lo schermo senza fermare l'immagine (niente `030` né `275`: otto scene) la mappa non torna. Resta il nero, senza trame, e quando la battaglia è pronta si schiarisce in dieci passi (`0x0023F884`; misurato in Pocky togliendo `030` dallo script di un Fiend).
- **L'ingresso, passo per passo** (misurato in Pocky; passi dal contatto). Se cominciamo noi: riquadri della squadra a 28 (o 11 dopo l'inizio della dissolvenza, se i nemici ci sono già), icone due passi dopo, primo vortice a 35, menu 24 passi dopo i riquadri: con 1, 2, 3 o 5 nemici è lo stesso. Se cominciano loro: verso di chi comincia a 24, riquadri a 30, scritta e icone a 32, colpo 16 passi dopo. Una scena d'inizio parte coi riquadri, senza aspettare i nemici.
- **Icone e striscia all'inizio di un turno** (`0x00206204`, `0x001F52E8`, `Beats.IconEnters`): una ogni due passi, rombo che cresce, bagliore che si somma, figurina ferma e poi in moto. La striscia PLAYER o ENEMY entra in diagonale in quattro passi. Se cominciano loro entrano con la scritta; se cominciamo noi, due passi dopo i riquadri; se c'è una scena, dopo. A fine turno la striscia esce sette passi prima delle icone nuove (misurato).
- **Nemici già in campo o in arrivo**: negli incontri di storia arrivano uno alla volta come negli altri, tranne con la bandiera 5 (129 incontri) o se cominciano loro (`0x00338F38`): allora ci sono già, e al posto
  di `0x1D4` e `0x1D0` si sente solo `0x17B` (`0x0023F78C`, `0x0023FD6C`; `Battle.Posed`). La musica parte sempre 8 passi dopo il contatto. In un'ondata successiva arrivano sempre uno alla volta, qualunque sia la bandiera e chiunque cominci (`0x0023FD5C`, `Battle.Relieve`; tempi letti nella tabella `0x00439A20`). Misurato in Pocky il 31/12 (incontri 2 e 3): l'avviso "Reinforcements have appeared!" parte appena finita l'azione, il buco si apre 10 passi dopo (`WaveLoads`), e chi parla aspetta
  che siano entrati tutti: uno ogni 4 passi, le figure di una schiera una a passo (`Battle.Queue`). La striscia del turno da noi esce 6 passi prima che in Pocky, se il colpo chiude un'ondata.
- **Arrivo**: `Move_on_c`, un nemico ogni 4 passi. Una **schiera** arriva una figura a passo, da quella più vicina al mezzo, con `Move_onG_c` che va più svelto e senza scossa (`0x0023FD38`, tabella `0x00439A20`, ordine `0x0019D6CC`; `Horde.Coming`). **Caduta** di un attacco semplice: nero dal passo del colpo, svanisce in 15. Le altre sotto.
- **Come si muore** lo decide l'**abilità**, non il nemico (`Skill.Death`, byte `+0x57`, `0x003D3B70`): 0 svanisce in nero, da 2 a 14 un modello di `battle/dead_effect` col
  disegno del demone addosso (`viewer/Battle.Falls.cs`). La sonda li mette in `battaglia/morti/NN.glb`. Tremito, durata e suono: righe `caduta` di `regia.txt`.
  Il quadrato sta attorno al centro della figura, tranne per i 29 disegni di `battle/devil/DeadEffectOffset.tbb` (`centri.tbb`): numero del disegno, non del demone, e il punto da mettere in mezzo; 0 vuol dire a metà. Il quadrato si allarga quanto basta (`0x00340A08`, `0x00340C30`, `BossDeath.Around`). La carica l'elenco delle tabelle a `0x0049382C`, voce 59. Senza, Arachne scoppiava sul filo.
  Il modello parte 2 passi dopo il suono, perché aspetta il ritratto della figura (`0x0034417C`).
- **Restare in piedi** (bandiera 6, incontri 75, 77, 78 e 79: `Formation.Lingers`): chi cade resta fermo dov'è e sparisce di colpo quando si passa ai risultati, così lo script può ancora farlo parlare (`0x003CF6B0`, `0x00240820`; visto in Pocky accendendo la bandiera in un altro incontro).
- **Niente premi** (bandiera 8, `Formation.Unpaid`: incontri 7, 60, 75, 77, 78 e 79): vinta la battaglia si passa subito alla scena, senza risultati, esperienza, macca né oggetti (`0x001FD7E0`; visto in Pocky). In quei sei la chiude comunque lo script.
- **Procedure che mancano**: gli incontri 180 e 186 registrano una procedura che nel loro script non c'è. Il gioco non la trova e va avanti (`0x00291018`, `0x002971E4`); noi ci piantavamo alla vittoria.
- **Morire sul colpo** senza Luce né Buio (proiettili, 18, 177, 262, 270): prima si tira sulla percentuale di Death's Door di chi lo prende (`+0x216`, `0x003BDB68`): 100 Flynn, 100 o 0 demoni e nemici. A zero ci sono i boss: non muoiono mai così.
- **Uno stato che qui non prende**: l'incontro 261 (allenamento 2) toglie cento punti allo stato 5 (`Formation.Tilt`).
- **Schiere** (`Horde`): cadono una figura alla volta, ognuna col suo modello e la sua attesa, contata su tutte le figure in campo (`0x0023E688`) con la riga `DEAD_LEGION`, o `DEAD` se manca (`0x00228060`); nel
  modo 5 con 40 figure o più nessuna attesa. Un suono solo per passo. Colpo mortale: tutte (`0x003DE10C`). Se la schiera regge, se ne vanno quelle in più (`0x002553EC`): con `m = max(3, figure / 10)` ne restano
  `max(m, (figure + m) · PV / PVmax)` (`0x002555AC`), le più lontane dal centro per prime (`0x001920C8`), mai il capofila (`0x002556CC`). Capofila è chi in prima fila ha |x| minore (`0x003348AC`).
  Per vederle: `attrezzi/orda.sh 3 Agi 300 "758 764 770 776 782"`.
- **I boss** hanno la loro (`BossDeath`, `BossDying`, `viewer/Battle.Boss.cs`): il colpo dà un lampo bianco e li lascia in piedi; poi lo **script** chiede la morte con `0x249` (numero del boss, demone), dice
  che cosa vuole, la lascia finire con `0x24A` e aspetta con `0x24B`. Tre modelli per file (`dead_effect15` i più alti di 512 punti, `16` gli altri, `19` quattro finali), uno dopo l'altro: entrata, attesa in giro, uscita.
  Tempi, tinta del fondale, tremolii di figura e telecamera, lampi, telecamera che arretra: una riga da **156** byte di `battle/BossDeadTable.tbb`, che ne dichiara 124. La sonda li mette in `battaglia/morti/NN_1..3.glb` e `boss.tbb`.
  Minotaur misurato in Pocky passo per passo: entrata 58, giro 45, uscita 104, uguali. Per vederne uno: `attrezzi/muore.sh 8 "230 334 500 606 720"`.
- **Chi parla e poi non chiede `0x249`** (24 incontri) cade dopo lo script come un nemico qualsiasi: un passo, suono `188`, nero e sfumatura, 34 passi prima di andare avanti. Misurato in Pocky (`attrezzi/cade_pocky.py 57 821`).
  La striscia del turno tolta con `21D` torna insieme alla caduta se c'è ancora un nemico vivo; a battaglia vinta non torna più.
- **Attenzione agli stati salvati dei boss** (`incontro.py`): la riga è scritta a mano, quindi la battaglia non sa quale numero ha, la telecamera resta sulle zampe e la riga della morte non si trova. In una partita vera no.
- **Veli** (`ScreenFilter`, `FILTER00`–`10`, fabbrica `0x002467B0`): un'immagine di `interface/BtlFilter` davanti a tutto il campo, anche dopo il bagliore. Quello dei
  fendenti (8) rovescia i colori di ciò che sta sotto. Un velo non è mai pieno: la dissolvenza smette di salire un passo prima (`0x00340958`).
- **Schizzi** (`Staging.Spills`): le caselle 12–15 della regia valgono solo se l'azione abbatte qualcuno (`0x003D4D0C`). Ci stanno `DEAD`, i veli e, in 21 abilità, `Dead_12` o `Dead_13`.
- **Chi cade insieme cade a turno**: `DEAD` dice passo, ordine e intervallo (`StagedFall.Waits`, `0x0023E688`).
- Per vederle: `--tasti=1,deboli,noi:Agi,0.9,x20/4` lancia un'abilità su nemici a 1 PV e fa venti foto, una ogni quattro fotogrammi.

Il disegno è in `viewer/Battle.Effects.cs`.

### Prosciugare, e pesare su un'indole

- Life Drain, Spirit Drain, Energy Drain e simili (+0x3E e +0x3F della riga, quanto torna su cento): il danno è un terzo di quello solito, al massimo 100, ai PV,
  ai PM o a tutti e due con un tiro ciascuno (`0x003BDCD8`, `0x003BE55C`). Spirit Drain non toglie PV. Dei PM non se ne prendono più di quanti ne restano; dei PV
  il limite è il massimo del bersaglio, quindi a chi colpisce può tornare più di quanto l'altro aveva.
- Ciò che torna (`0x003CEBA8`) arriva a raffica finita. Annullato, assorbito o riflesso: niente. Con lo stato 3 torna un punto solo.
- Strange Ray ed Enigmatic Ray tolgono metà dei PM che restano, senza tiro e senza danno.
- Macca Beam porta via un quinto della macca di Flynn, Wastrel Beam la metà, senza danno e chiunque le usi (`0x003BCE40`, `0x003D43BC`); se non c'è niente da
  prendere lo dice.
- Un'abilità dei contenuti aggiuntivi (la 317) fa 333 per ogni elemento che il bersaglio annulla, riflette o assorbe, fino a 999 (`0x003BDFE8`).
- "No more can be drained..." (1002) è nella tabella delle frasi, ma nessuna azione dà mai quell'esito: le statistiche già in fondo (`0x003CEAF8`) e la macca già
  a zero (`0x003D4468`) sono le uniche due (`0x00228AC4`). Nel gioco non si legge, e da noi neppure.
- Panic Caster (117) alza la magia di un quarto (`0x0022A9BC`) per il turno in corso e i due dopo (`0x003BFF78`, `0x001FCEDC`), e manda in panico chi la usa. A ogni suo turno si legge la 31, se non ha di peggio da dire.
- Il muro dei boss (272-275, `0x003C0118`) riflette ogni elemento tranne uno (`0x002464F0`); quello lo rompe, ma non se il colpo è critico (`0x002291B0`). Frasi 35 e 34. In Pocky, col muro dato alla squadra: rimandati tutti i colpi tranne quelli del suo elemento.
- La macca rubata (73 lascia l'80%, 74 il 50%, `0x003BCE40`): al posto del numero del danno entra il riquadro della macca, scende in dieci passi, e quando esce si legge "Some of your Macca is gone!" (`0x003DDC4C`, tempi misurati). Nell'automatica da noi si vede lo stesso; in Pocky non guardato.
- Doping (138) porta i PV massimi al 130% per la battaglia, una volta sola e senza curare (`0x003C0154`); all'uscita tornano quelli della scheda (`0x003C1224`).
- **Rinforzi**: Gaki, Mouryo e un boss chiamano un altro demone (141, `0x003D1600`). Lo script dice prima chi (`14D`), poi la usa: costa un'icona come il resto.
  In Pocky, due Preta davanti a Flynn: chi chiama spende un'icona, il nuovo sta a -6,752 (gli altri a -2,251 e 2,251) e tocca subito a lui. Se prende la casella di un morto
  non ne prende il posto: cinque chiamate su cinque nel primo vuoto a sinistra. Il gioco avrebbe un caso prima, con i posti del file, che lì non è mai scattato.
  Chi arriva si mette nel primo vuoto, da sinistra (`0x0033AA2C`, `Arrangement.Gap`; a destra il conto del gioco è sbagliato e non ci va mai nessuno), compare sette passi dopo il colpo
  e **agisce già in questo turno**, dietro a chi sta agendo e secondo l'Agilità (`0x0033B3E0`).
- La 127 rimette in campo i tre demoni di livello più alto fra tutti quelli in piedi, a parità la razza col numero più basso (`0x003D0F48`, `0x0032B580`); si sceglie solo se in riserva c'è qualcuno (`0x0033FE88`).
- Trafuri (137) scappa sempre, è grigia dove non si può scappare (`0x0023D99C`) e conta fra le fughe del Play Log. Spariscono tutte le icone, come con Flee.
- **Dove non si può scappare** (310 incontri di storia su 401) Flee si sceglie lo stesso, con "Chance of escape: 0%" (`0x003BF424`): il menu si chiude, dopo 12 passi esce "You cannot escape from this battle!" (`0x003CA724`) e dopo 56 si torna a scegliere con la stessa persona, senza spendere icone. Misurato in Pocky. Negli incontri 260-269 (bandiera 24) si scappa sempre (`0x003BF430`).
- La 321 dà tre icone in più, già lampeggianti, fino a nove in tutto (`0x0026C2F4`); è grigia da otto in su. La 318 porta al massimo le statistiche di chi la usa, qualunque cosa succeda all'altro
  (`0x003D5350`). La 139 non serve a chi ha già uno stato (`0x0023D9F4`), e dice un avviso solo, col nome di
  chi riceve (`0x00345AF0`): quello di sempre dello Smirk tace (`0x003CB91C`).
- Death's Door (77) lascia un PV a chi è malato, con la probabilità scritta nella sua scheda (+0x33 i demoni, +0x6B i nemici, otto bit da +0x08 gli ospiti; Flynn sempre, `0x00337B00`; il tiro è a `0x00228F44`); agli altri ne toglie uno (`0x003BE40C`).
- La 266, di Lucifer, rimanda in riserva un demone della squadra senza fargli danno (`0x003D4214`); se prende Flynn è andata a vuoto. Il posto resta vuoto.
- Gli stati si tirano anche per chi non colpisce nessuno (`0x003CCD84`): sono solo la 117 e la 139, che dà lo Smirk.
- Chi perfora una difesa vera lo sente dire (37, `0x003BD4B4`, `0x00345A80`), anche con l'attacco normale, al posto della frase dell'abilità.
- **I PM scendono quando compare l'etichetta**, non al colpo (misurato in Pocky con Zan, Sabbatma e Invitation: due passi e mezzo prima no, sì al quarto): i conti il gioco li fa all'inizio dell'azione. **I PV pagati invece scendono al colpo** (misurato con Blood Ritual, 123: una quarantina di fotogrammi dopo l'icona).
- **Abilità che si pagano coi PV**: Blood Ritual (123) lascia un punto a chi la usa, Recarmdra (95) lo uccide, e lui non se ne giova (+0x38, bit `0x400` e `0x200`: `0x003D5410`, `0x003D54AC`,
  `0x00218598`). Mentre si sceglie, la barra dei PV mostra il prezzo, come quella dei PM.
- Sophia's Sword e Longinus fanno il 30% in più a chi è della Legge e a chi è del Caos (oggetti, tabella 2, `+6D`–`+6F`; `0x003BF020`).
- Judgement, Holy Wrath e Sea of Chaos fanno una volta e mezza a un'indole sola (+0x40, `0x003BED18`): quella del demone è nel byte +5 della sua scheda, quella di
  Flynn viene da quanto pende, da 9 in su o da -9 in giù (`0x00247344`).
- A schermo (misurato in Pocky): PV in rosso, 12 passi dopo i PM in viola al loro posto, 10 passi dopo i PV in giallo su chi ha prosciugato, e 12 dopo i PM in verde.

### Gli avvisi nella striscia "info"

La striscia sale da sotto in otto passi, resta trenta e scende in quattro (`InfoStrip`, `0x0011B1BC`, moti a `0x00403AA8`).

`BattleNotices` dice quale frase, `BattleBanner.Info` le mette in fila: una alla volta, 45 passi ciascuna, nessuna con la battaglia automatica (`0x0022A76C`, `0x001B5398`). I testi sono del gioco: `common.mbm`, `SkillInfoMess.mbm`, e la terza tabella di `SkillHelpMess.tbb`, che per ogni abilità ne ha tre.

- **Inizio del turno** (`0x003D30CC`): dorme, bloccato, chiacchiera, nel panico. Chi agisce lo stesso ne dice una sola: marchio, malattia, veleno (`0x003C06AC`).
- **Fine dell'abilità** (`0x003459E0`): conta il bersaglio andato meglio. Un attacco che abbassa le statistiche dice che non può scendere oltre solo se erano tutte in fondo; Tarukaja dice che è salito anche quando non è vero. È così nel gioco.
- **Dopo**: chi non è caduto, chi sorride (se sono tutti e quattro, una frase sola), chi è stato portato via dal vento, chi si è ammalato (`0x003CB610`).
- Quando cominciano i nemici la scritta non sta fra i testi del gioco ma nel programma (`0x003AE4B4`): la mostra `0x003AE354`, 40 passi, insieme al bordo rosso e alle icone. La sonda la copia in `interfaccia/comincia_nemico.txt`.

**Attacchi che spostano le statistiche** (`0x003CE8BC`): Jihad, i colpi mirati, parecchi dei boss. Solo se il colpo arriva; se è riflesso ci rimette chi l'ha dato. Valgono dalla prossima azione.

## Swap e battaglia automatica

Riletti nell'originale il 29/12, provati in Burroughs. Confrontate tutt'e due con Pocky (30/12).

- **Swap** (ordine 9, `0x003D49C4`, `0x0026C120`) manda in campo un demone della riserva al posto di uno in piedi o caduto, e costa quanto passare. Il nuovo prende il posto del
  vecchio nel giro dei turni (`Rounds.Relieve`, `Battlefield.Relieve`). La voce compare con la bandiera 1025; Flynn non si scambia. La finestra è quella della squadra, e si apre
  anche se in riserva non c'è nessuno. Tasto per tasto, in Pocky:
  - lo chiede Flynn: il cursore parte dal primo dei suoi; scelto il primo salta dall'altra parte e da lì si muove solo in quella metà, posti vuoti compresi; B torna sul primo;
  - lo chiede **un demone**: è già scelto lui, può solo farsi sostituire o tornare in riserva ("Select yourself to return to the stock"), e B esce;
  - chi va in riserva lascia il posto **vuoto**, con EMPTY: gli altri non si spostano (`BattleMenu.Slot`);
  - i caduti sono spenti.
  **Come si vede** (misurato): etichetta "Summon", o "Return" se il posto resta vuoto; l'icona si spende al quarto passo; al 23° chi lascia il posto scende in sei passi; 21 dopo si apre il cerchio (`summon_on`) e chi arriva ci sale dentro; il turno passa 32 passi più tardi. Su un posto già vuoto il cerchio si apre al 12°.
- **Sabbatma** (124) e **Invitation** (125, anche dall'oggetto 28) sono uno Swap che costa un'azione intera, coi suoi stessi passi. Con Invitation si può scegliere anche un caduto, che entra a PV pieni; un vivo ferito entra coi PV che ha. L'etichetta è il nome dell'abilità. Un demone che le lancia può scambiare chiunque tranne sé stesso e Flynn (spenti, A suona 16E), e il cursore parte dal primo che si può; scegliere due volte chi è in campo lo rimanda in riserva e lascia EMPTY (tutto misurato in Pocky, `attrezzi/invita_pocky.py`). Grigie solo se non si ha nessun demone (`0x0033FD64`).
  Nel menu del campo Summon fa lo stesso, ma il cursore parte dalla riserva.
- Su una voce grigia il gioco non dice niente e resta fermo, col suono di chi torna indietro (16E), qui come nel menu del campo. Coi comandi in vista **B riporta su Skill**; lì non fa altro. Le righe di servizio in alto a sinistra (`_choices`) si vedono solo nelle battaglie di prova.
- **Incontri con la bandiera 24** (`+0x44A0`, bit `0x40000`): senza caso. Si colpisce sempre (`0x00228834`), niente critici (`0x00228FDC`), il danno non oscilla (`0x003BDF18`) e la difficoltà non lo tocca (`0x003BECA8`, `0x003BEFDC`),
  le raffiche sono le più lunghe (`0x003CF830`), uno stato attacca sempre se il bersaglio non ne è immune (il gioco tira la sola oscillazione e la butta: `0x003BD9F0`, `0x003BDB80`), il vento non porta via nessuno ma il suo dado lo tira, chi può rispondere risponde sempre (`0x003BD3CC`, `0x003BF10C`), nel panico non si lanciano abilità (`0x003CF480`), lo Smirk sta fermo, la fila va per Agilità e Talk non c'è. In Pocky, acceso il bit in un'altra battaglia: 11 tiri di dado contro 159.
- **Scegliendo un alleato** i pulsanti del comando restano (confronto con Pocky del 31/12). Con un'abilità o un oggetto per tutti si accendono di verde solo quelli a cui serve. La barra dei PV (dei PM, con un
  oggetto) mostra in verde quanto tornerebbe: `0x00259018` e `0x00232CFC` chiamate a vuoto, `BattleRules.Gain`. Un oggetto che lancia un'abilità non fa vedere niente.
- **I posti di Party e Stock** (`0x0021243C`, `0x00251FD8`): il fondo si **somma** a ciò che c'è sotto, grigio o verde se è sotto il cursore o scelto, vuoto compreso. Chi non si può scegliere va a mezza forza pezzo
  per pezzo, il viso di chi è già in squadra a 0,32. Dei vuoti: chiamando un demone sono spenti in riserva e accesi accanto a Flynn; fondendo spenti tutti; curando, quelli della riserva seguono Flynn
  (il gioco usa -1 sia per "nessuno" sia per lui). In battaglia dietro da noi c'è il mondo: sotto ai posti va il pezzo di fondo grigio dello schermo di sotto (nostro, per lo schermo singolo).
- **Le cifre piccole** (`0x002BE16C`): serie 1 nude 5x10 (ritaglio 54), serie 2 col bordo nero (66). PV, PM, conteggio dello Stock, prezzi e quantità in battaglia sono in serie 2.
- **L'elenco del turno** (`0x0025D4xx`-`0x0025F088`), confrontato con Pocky il 31/12 su tutti i sessanta oggetti:
  - gli oggetti vanno **nell'ordine loro** (`Item.Shelf`, byte `+0x6F`, `0x00219510`), non per numero e non in quello scelto dal menu;
  - la quantità ha il "×" davanti e sta quattro posti più in là dei PM (posti 135-138, 164-167, 298-301 di `battlelow`);
  - il colpo semplice costa **0 MP scritti**, si chiama "Attack" o **"Shoot"** (il fucile, e i demoni che colpiscono con quell'elemento: 87, 88 e 233), e la sua icona è quella dell'elemento di spada, proiettili o demone (`0x00245060`);
  - oltre le sei righe ci sono frecce e barra (`0x00290C38`), insieme alla riga scelta; la barra del bersaglio ha in fondo il quadratino per chiudere (`0x002F173C`), che si tocca.
  - Nostro: la sesta riga si vede intera. Pocky a schermo singolo la taglia e ne ridisegna il fondo, piccolo, sotto i pulsanti.
  - I posti col simbolo dei Macca (120-122, 141-149, 159, 170-178) non li usa nessuno: resti di lavorazione.
- **Il dito** (`Tapping`, `BattleMenu.Touch`; `0x00107CCC`, letto e misurato in Pocky il 1/1). Ogni posto che si tocca ha un numero (`0x0029E2F4`); appoggiando il dito il cursore va lì, e **si decide solo
  rialzandolo subito**: entro dieci passi e senza spostarlo di nove punti. Tenuto o trascinato passa da una voce all'altra e basta (`0x00230AE8`, `0x0029F878`). Le frecce dell'elenco danno un colpo e poi, dal
  quindicesimo passo, uno ogni quattro (`0x002AF060`). Si toccano comandi, righe, frecce, riquadri della squadra (se l'effetto è per tutti, uno qualunque conferma: `0x0019C7F4`) e il quadratino. Anche col mouse.
  - Nostro: i nemici si toccano dove stanno, perché a schermo singolo la loro griglia non c'è; con l'elenco aperto si può toccare un altro comando, o il suo per chiudere. La barra dell'elenco non si trascina.
  - Per provare: `--tocchi=0.5:0.7:90:4` mette un dito al 50% e 70% della finestra, dal fotogramma 90 per quattro.
  - Gli altri menu che si toccano: vedi [visore](visore.md).
- **La borsa in battaglia è di Flynn.** Un demone ha il comando Item solo con un'abilità apposta (`0x00292BB8`), e ci trova solo gli oggetti di quel genere (`0x00394FAC`): 471 i rimedi, 475 pietre e gas. Il genere è nei quattro bit alti di `+0x6E` dell'oggetto.
- **Battaglia automatica** (`0x001B5054`, `0x003CA184`): un tasto la fa partire coi soli colpi normali, un altro con **Auto-Pinpoint** (App 16, `0x003D0910`), B la ferma.
  Si spegne anche con uno scambio. R è quella coi soli colpi normali, L quella con l'App (tasti 8 e 7, provati in Pocky). Con la bandiera 1317 non si può (`0x003ADCD8`).
- In automatica le azioni sono **brevi** (`+0x44A0` bit 0x140, sequenze con 0x80; `Banners.Brief…`): niente effetto, etichetta, numeri né primo piano, un solo suono per colpo (1A0, `0x00255A54`; prima il suo chi rimanda, assorbe o annulla), 21 passi l'una anche nel turno loro.
  Secondo com'è andata (`0x003CD654`–`0x003CD950`; misurato cambiando le resistenze del Minotaur): annullato `1EA` e 20 passi in più (17 se agisce l'ospite); riflesso `1CD` insieme a `1A0`, 3 in più; assorbito `1CE` e `1C1`, 2 in più;
  mancato muto, uno in meno. Prima suonavamo `1EA` sul colpo a vuoto: era sbagliato. **L'ospite** in automatica non ha velo né ritratto: si smorza tutta la squadra, la sua finestrella resta accesa con l'alone verde fino a fine turno; colpisce
  dopo 9 passi e chiude dopo 12 (`Banners.BriefGuestWaits`, misurati con Walter). Quanto duri di più l'azione di un nemico annullata da noi non è isolato: usiamo lo stesso numero.
- **Chi riflette o assorbe ha una sfera sua**, `ef_e_ref` (`1CD`) e `ef_e_abs` (`1CE`) (nomi a `0x004006B0`, voce 9 della coda `0x00345738`, messa in `0x003CD21C`), che parte al colpo; su di lui l'effetto e il suono dell'attacco non partono, e
  "Block!" non compare: è solo di chi annulla. Il numero sta su chi ci perde o ci guadagna, e chi assorbe a PV pieni mostra lo stesso quanto. Visti uguali in Pocky con un bersaglio; con un'azione su tutti e uno solo che rimanda non è misurato.
- **Icone perse in più** (mancato, annullato, riflesso, assorbito): 5 passi dopo il colpo suona `175` (`0x0026C22C`, `0x0026C2B4`), a chiunque tocchi; non in automatica e non per l'ospite. Vale anche per ciò che costa la trattativa.
- **La 126** (`SkillData` `+0x35` bit 4) alza il bit `0x400` di `+0x44A0` (`0x003C014C`): da lì mancare e farsi annullare costa **tre** icone e non due (`0x0026C234`), a tutte e due le parti. Chi lo spenga non l'ho trovato; in Pocky, acceso a mano,
  dopo quattro turni c'è ancora, quindi vale fino alla fine (`Battlefield.Dearer`). L'abilità lanciata dal vivo in Pocky non l'ho vista.
  Chi cade sparisce di colpo; un boss muore a modo suo. Misurato in Pocky, 42 fotogrammi fra un esito e l'altro da tutte e due le parti.
  Lo Smirk in automatica non ha scritta né suono: dieci passi dopo il colpo il ritratto cambia colore. L'icona spesa parte dal colpo come a mano. Il segno in Pocky: `+0x1C6` della scheda, bit `0x10`.
- **Un'icona che diventa mezza suona `173`**, sei passi dopo il colpo, a mano e in automatica: solo se le mezze aumentano (`0x00338294`, `0x001E0CDC`, `TurnIcons.Halved`).
- Auto-Pinpoint guarda solo i nemici di cui si conoscono le affinità, da chi ha meno PV. In ordine: colpo normale su un punto debole, abilità che costa meno su un punto debole, colpo
  che nessuno ferma, abilità che nessuno ferma. Se conosce qualcuno e non c'è niente di buono, passa; se non conosce nessuno, un colpo su uno solo, anche con un'arma che li prende tutti (`0x003D0CDC`).
  Chi ha lo Smirk non ha punti deboli, e le abilità di stato guardano le resistenze agli stati. Una passiva in mezzo all'elenco ferma il conto dei costi: con 20, 450, 19 lancia la 20, più cara (visto in Pocky). Regole in `AutoPlay`, prove in `AutoPlayTests`.

## Fusion, la fusione a metà battaglia

Con l'App **Demon Fusion Lite** (27; la voce del menu chiede anche la bandiera 1037). Letta nell'originale (macchina a stati `0x001C3ED4`; `0x001C5A58`, `0x0026CC2C`, `0x001D1728`) e confrontata con Pocky passo per
passo il 31/12, con `attrezzi/fondi_pocky.py`.

- **Scelta**: due demoni, in campo o in riserva, anche a terra. Lo scelto è verde nelle due liste; la stessa specie due volte no (`0x0026CC2C` guarda la specie). L e R aprono le schede, X l'ordine, Y lo zoom. B toglie l'ultima scelta.
- **Coppia che non fa nascere niente**, o figlio non ancora sbloccato (`0x001D1728`, `0x002626F0`): lo dice Mido, e si resta lì.
- **Scheda del figlio**: "Result", con le abilità ereditate in verde; destra e sinistra passano ai due genitori, L e R a Profile e History. Troppo forte, o già con noi: la scheda si vede lo stesso (in ombra se è troppo
  forte, `0x001C7018`) e Mido lo dice quando si conferma (`0x001C7078`).
- **Posto**: i genitori portano scritto "Fuse". Uno dei tre posti, e chi ci sta torna in riserva; oppure la voce di un genitore nello Stock: **il figlio resta in riserva e i posti dei genitori restano vuoti**.
- **Come va** (passi dalla scelta del posto, in `Beats.Melt…`): etichetta "Demon Fusion" a 2, il pannello si scurisce, all'ottavo un cerchio verde su due strati sul primo genitore dello Stock, col suono `0x1E1` (`0x001C7764`; fino al 31/12 muto) (moti 3 e 4 di `0x00402AA0`:
  cresce in 8, sfuma in 24), icona spesa a 13, pannello chiuso a 45, i genitori svaniscono da 47 col suono dei caduti (`0x0019CE30`). Poi etichetta "Summon", il posto si svuota, e 18 passi dopo si apre il cerchio
  dell'evocazione. In riserva niente "Summon": il turno passa a 94.
- Il figlio prende anche il turno di chi stava nel suo posto; un posto lasciato vuoto il turno lo perde.
- Le abilità dei genitori passano da sole, nell'ordine di `Cathedral.Choices`, finché c'è posto. Niente incidenti. L'esperienza in dono è quella di sempre. Costa un'icona intera (`0x003D49AC`).
- **Nostro, per lo schermo solo**: la frase di Mido sul posto là sta sull'altro schermo e non ferma niente; qui copre il pannello, e il primo tasto la toglie e fa anche il suo mestiere. Mentre i due si fondono la scheda sparisce e si rivede il campo.

Codice: `Playthrough.Foretell` e `Merge`, `CampMenu.Squad.cs` (`Merge`, `Present`, `Lodge`, `Fulfil`), `Battle.Swap.cs` (`Merges`).

**Merkabah e Lucifer** (ospiti 92 e 93) si mettono al fianco di Flynn in fondo alla strada della Legge e a quella del Caos: li chiama il comando `07A` (`0x00245414`, in `e250` ed `e260`). In `GuestParamData` hanno
una riga sola, che vale a qualunque livello (`0x002B6D94`).

## Chi va portato sano e salvo

Undici incarichi danno a Flynn qualcuno da proteggere: una persona, un sarcofago, la candela accesa di Tsukiji Hongwanji. È un ospite, ma con regole sue (`Escort`, terza parte di `SubQuestData.tbb`: la tabella dichiara
8 byte per riga e il gioco ne legge 16, `0x0022A0C4`). I PV restano fra una battaglia e l'altra (`QuestLog.Escorted`, nel salvataggio), e se ne va quando l'incarico finisce o si lascia (`0x00290374`).

| Campo | Regola |
|---|---|
| `+2` | i nemici non mirano a lui (`0x003C8608`) |
| `+3` | non agisce (`0x00245DE4`) |
| `+4`, bit 0 | Flynn non prende stati alterati (`0x0023DE18`) |
| `+6` | quanta parte dei colpi presi da Flynn sente anche lui, in centesimi (`0x003CE230`) |
| `+10`, `+14` | quanti PV perde da solo, e ogni quanti turni (`0x003CBCB0`): 100 a turno la candela, che ne ha 2.000 |

- **Se cade** la battaglia finisce subito (`Ending.Bereft`, `0x001FB418`) e parte lo script scritto nella riga dell'incarico (`+0x128`, `Quest.Mourns`). Lasciando l'incarico dal menu parte quello a `+0x138` (`Quits`).
  Il gioco ha anche uno script di riserva, `scr_sbq_sysbtl` (`0x001A8FFC`, uscita 3), per chi non ne avesse uno: tutti e undici ce l'hanno, quindi non serve mai e da noi non c'è.
- **Provato col pilota**: la prova della candela vinta con 500 PV rimasti; con la candela quasi finita si spegne contro il guardiano, l'uomo chiede se riprovare e ne accende un'altra.
- **La sua finestrella** (`GuestPane`): faccia, nome e PV; sotto un quinto la barra cambia colore (`0x002BEAE4`). **Non si vede camminando**: sta dietro al menu, in basso a destra, ed entra ed esce col riquadro del denaro (`0x002993D4`, `0x0026A7C4`:
  le chiamano solo le pagine del menu; visto in Pocky pagina per pagina). Scivola di 320 punti in otto passi, moti a `0x00403A08`; il primo strato si somma alla scena, il nome è nero. Ritagli 201-218 di `messagewindow` (`0x0011A9B4`).
- **In battaglia** è la stessa, da `battlelow` 94-112 (dentro `0x0025F8F0`, da `0x002619D0`): sotto i ritratti, a mezza luce mentre si sceglie. Vale anche per gli ospiti della storia, che hanno la faccia nella loro riga (`GuestParamData` `+0x5A`). A schermo solo Pocky
  non le dà un posto: sotto i quattro della squadra è scelta nostra.
- **Mentre tocca a lui** lo schermo di sotto si spegne, tranne la finestrella, che batte di verde: un nero al 50,7% che scende in quattro passi, resta e risale (`Beats.Hush`). Di un ospite della storia passa il ritratto: entra da destra rallentando, esce a
  sinistra di 80 punti a passo (moto 6 di `0x003AD98C`); è `st_bu_en` col numero della faccina (`0x00262288`). Il velo dura 39 passi sia con l'attacco di Walter sia con la candela: **misurato, la funzione non è stata trovata**, e con un'azione più lunga non è provato.
  Il ritratto a schermo solo sta accanto alla colonna della squadra, più piccolo: posto nostro.
- **La candela che si consuma**: la scritta all'ottavo passo, i PV al ventitreesimo col lampo viola e il suono del veleno (colore 11, `185`, `0x003D0624`), poi trenta passi (`0x003CBD60`). I PV persi restano arancioni come sui riquadri della squadra. Se un nemico
  colpisce lui, effetto e lampo si aprono sulla finestrella; il numero no (visto in Pocky).
- Per provarla: `--scorta=671,900` (chi, quanti PV), in Field con `--estoma=1` per avere la squadra, e in Battle. In Pocky `attrezzi/scorta_pocky.py`.
- **Che cosa si legge** nella striscia "info" (`event/quest/SubQuestGuest.mbm`): che non può muoversi (`+4`, senza il bit 0), che si è fatto male anche lui (`+8`), che si consuma (`+12`, `0x003C8AA8`). La candela che si consuma l'abbiamo vista in Pocky, le altre due solo lette.
- Le altre dieci missioni non sono state giocate.

## Le schede in battaglia

A metà turno, senza spenderlo (`0x0019AA60`), dalla striscia dei comandi o da un elenco:

- **X, Effects** (tasto 9), sempre: per ognuno in campo AT, DF, HT da -3 a +3, PR "Yes" se ha Tetraja, e tre stati alla volta: da due in su girano, venti passi fermi e quattro di scivolata, e quello in testa tinge la faccina. I nemici stanno in fila come in campo, 76 pixel l'uno dall'altro. `EffectsPanel`, tempi e posti in `EffectsMotion` (0x0033CEB8, 0x0033C960, 0x0033D324). Per provarlo: `effetti` fra i `--tasti`, e `--stati=744` accende cinque stati a tutti.
- **Y, Analyze** (tasto 10), solo con l'App **Demon Analyze** (127): una finestra "Status" fa scegliere fra "Enemy" e "Demon" (righe 10 e 9 di `SortMenuTable`).
  - **Demon** apre Party e Stock interi, sempre da Flynn: L Equip o Profile, R Skill, X Sort, niente A; il cursore va anche sui posti vuoti, dove L e R tacciono. B torna ai comandi.
  - **Enemy** apre la finestra "Analyze" (`0x002F150C`) con le figurine nei posti di `FoeWindow` (`0x00198FCC`, ordine `0x001D1C34`): una fila, o due se non stanno tutti alla stessa distanza. L e R girano fra
    All, Skill e Profile, destra e sinistra cambiano nemico in ogni pagina, e in campo lampeggia quello guardato. Una schiera è una striscia sola con cinque facce.

Che cosa si vede di un nemico
(`0x001A3110`, `0x0032BE34`):

- livello, razza, nome e figura: sempre;
- PV e PM: mai, c'è scritto "??";
- affinità, statistiche e abilità: solo se lo si è avuto o battuto (`Playthrough.Knows`), sennò "?", "??" e "???".

Codice in `Battle.Study.cs` (la scelta), `CampMenu.Foes.cs` (il pannello e la finestra), `StatusSheet.Foe`. In battaglia il pannello si apre senza il suono dei riquadri, anche per Swap e Fusion (misurato). Per provarlo: `--tasti=6,schede,…` o `nemici`, poi frecce, `l`, `r`, `x`, `cancel`.

### Chi agisce e chi è scelto
Chi ha il turno ha un alone che batte (ritagli `74-77`, `0x0025F538`) e gli altri sono velati a metà, anche mentre colpisce i nemici; se la mossa è per i compagni il velo cade (`0x001E0924`).
Scegliendo un compagno chi agisce ha la cornice ferma `86-89` e il bersaglio diventa verde, `459`, con lo stesso alone (`0x0025CEE4`). Con "tutti" si tinge e riceve l'effetto solo chi ne ha bisogno
(`0x0033FF9C`); con "uno" si passa anche dai sani, ma A lì non fa niente (`0x0019C5DC`). A schermo singolo i ritagli dei riquadri tagliano quasi tutto l'alone: è così anche in Pocky.

### La fuga

`Getaway` (`0x003CA6DC`), uguale a Pocky riuscita e fallita: "Escaping...", la telecamera che arretra e i nemici che diventano neri (svaniscono in 66 passi, o tornano dopo 44), le linee di velocità al passo 32 e "You can't escape!" al 37 se va male.
Per tutto il tempo gli altri restano velati e chi scappa non ha l'alone (`BattleMenu.Leaving`, visto in Pocky il 31/12).
Riuscita, si vede la schermata dei risultati tutta a zero, con la musica della vittoria, e poi si torna a camminare da dove si era. Il pilota la prova con `--fugge=N`: le prime N volte che può, scappa.

### Smirk e stati sui riquadri

`SmirkMark` (`0x0019CEDC`, `0x0019E130`): il ritratto si scurisce in 8 passi, la scritta arriva da quattro volte la sua grandezza in 4, uno scoppio le gira dietro, al passo 41 va a farsi piccola
dov'è la sua icona; dal 47 il ritratto si accende di giallo, trenta passi a giro, finché lo stato dura. Un nemico ha solo scritta e scoppio, sul petto: è il punto di `0x0023CE64`, senza scarto (`0x003461F8`, `0x003AE638`),
lo stesso di Block! e Miss!, del segno di chi si mira e della linea della sua targhetta (`0x00229308`, `0x00229490`). Ogni altro stato tinge il ritratto (`0x002B0788`), a turno
ogni 24 passi se sono più d'uno, e ha la sua icona in colonna (`0x002889F8`).

## Le regole da non rompere

- L'ordine dei tiri di dado conta quanto le formule. Ci sono tiri a vuoto voluti: il secondo del danno, quello del critico contro chi ha lo Smirk.
- Nessuna statistica del bersaglio riduce il danno. "Resiste" con 50 in tabella vuol dire **un quarto**.
- Numero di colpi, precisione e critico di una raffica si tirano una volta sola; critico è solo il primo colpo.
- Le abilità "a caso" scelgono un bersaglio per colpo.
- Lo Smirk è uno stato, il bit 4: dura fino alla propria azione, qualunque sia.
- **Quattro Smirk insieme** (`0x003CBDA4`): finita l'azione, ognuno dei quattro riprende metà dei PV e dei PM massimi, un punto solo con lo stato 3 (`0x003CA558`), e si legge "Everyone has gained their composure!". Suono `1C1` una volta sola (`0x0027E468`), poi le barre salgono una alla volta: la prima dopo sei passi, le altre ogni cinque. Misurato in Pocky.
  Una volta sola finché restano in quattro. Vale solo per la squadra. L'effetto `ef_d_niyari` passa sui ritratti a cinque passi l'uno dall'altro (`BattleRules.Compose`, `Battle.Compose`; confrontato con Pocky).
- Nel panico certe abilità non fanno niente: "It had no effect!" (29, `0x00228448`): tipi 7, 9 e 11, mire 7 e 8, chi dà lo Smirk. Sono 92, 93, 123, 124, 126, 138, 140, 144 e 145 (`Skill.Vain`).
- La morte sul colpo che non è di Luce né di Buio si annuncia: "The instant kill activated!" (32, `0x003CE1B0`), ma non se era già bastato il danno.
- Endure ed Enduring Soul si segnano **per specie**, non per combattente.
- A un nemico i PM non mancano mai: se non bastano lancia lo stesso (la scelta dello script passa in battaglia senza controlli, `0x003CB470`; li paga a prezzo pieno, `0x003D5574`). Omoikane (27), sotto un quinto dei PV, lancia Diarahan ogni volta: o lo si finisce in un turno, o si ricomincia.
- `BattleRules.Steady`: la battaglia guidata (incontro 10) non tira a sorte niente.
- Bandiera 24 (`+0x44A0`, bit `0x40000`, incontri di storia 0 e 260-269): lo Smirk coi colpi non si prende e chi ce l'ha non lo perde (`0x0022AA5C`), fila senza dadi, niente vento (`BattleRules.Rooted`).
- Gli stati si sommano: chi dorme può anche avvelenarsi (`0x003BD0EC`).

## Difficoltà

Riga 0 Prentice, 1 Fellow, 2 Master. Moltiplicatori in `Difficulty`; la 1 e la 2 hanno anche regole loro per cominciare e per fuggire. La
storia comincia dalla 0. Con la bandiera 1367, che alzano i carcerieri, si può passare a Fellow e tornare; Master chiede la 1365 (`0x0018BE84`).
Si cambia da Difficulty, nel menu del campo, o con F6.

## Dopo la battaglia

`Spoils.Of` somma ciò che lasciano i caduti, `Growth.Reward` lo distribuisce, `Fighter.Leave` toglie gli stati.

- Un quarto dell'esperienza a testa, corretta sul livello del nemico più forte; in panchina tre decimi, ai caduti niente.
- **Il conto si riempie quando un nemico cade** (`0x003BE9F8`), non alla vittoria: chi scappa dopo averne abbattuto uno si tiene esperienza, macca e oggetti. Le abilità che curano a battaglia vinta invece valgono solo vincendo (`0x003389D0`).
- **Rinforzi** (`0x003BF2CC`, regole in `Reinforcements`): vinto un gruppo della mappa, può arrivarne un altro della stessa zona. La probabilità sta nel gruppo (`EncountData` 2, `+0x18`: 5 in 888 gruppi su 979), più 3 punti ogni volta che la mano è passata in quell'ondata (`+0x44B5`), al massimo tre volte (`+0x44B7`). Non arrivano se i nemici se ne sono andati tutti parlando. Il sorteggio (`0x00253634`) toglie dalla somma i gruppi con una schiera ma non dall'elenco. Dalla seconda ondata gli oggetti cadono con 50 punti in più. Visto in Pocky; si provano con `--rinforzi=100`.
- Chi sale guarisce del tutto. Flynn mette cinque punti dove vuole, un demone a caso secondo le sue inclinazioni.
- Un demone impara le abilità della sua scheda fra il livello vecchio e il nuovo. Con le caselle piene restano in `Fighter.Waiting`.
- La schermata è `Rewards`: la squadra coi suoi punti, poi la scheda di Flynn se è salito, poi i punti App. **La usa anche un incarico
  concluso**, con altri titoli, come nel gioco (`0x0018CE7C`).
- Flynn caduto torna con 1 PV se gli altri vincono; un demone caduto resta fuori finché non lo si rialza: oggetti, abilità, il letto in caserma o la cura nei locali di Tokyo.

**Chi resta in riserva** prende tre decimi, per difetto: misurato in Pocky il 31/12 (Napaea rimandata nello Stock con Return: 2, i tre in campo 7).

### La schermata dei risultati

`ResultCourse` dice che cosa succede a ogni passo, `ResultCard` conta l'esperienza di uno, `BattleResult` disegna (`0x0018BFEC`, moti e oggetti `0x003B7D78`, schermo alto `0x003B35A8`, basso `0x003B6150`). È la
stessa dopo una battaglia, un incarico e una fusione. In passi da un trentesimo, dal primo in cui il pannello è ancora fuori; riscontrati in Pocky con `attrezzi/risultati_pocky.py`:

- **2-6** entra il pannello, **1-11** la cassa. **17-25** crescono le cifre del guadagno, **41-48** svaniscono.
- **17, 27, 37…** entrano gli oggetti, dieci passi l'uno; arrivati, un suono (`174`) e un lampo. NEW lampeggia solo su ciò che non si era mai avuto (`0x0025B920`).
- **40** corre il denaro, in dieci passi. **50** comincia il conto: un sessantesimo del guadagno a passo, il resto al sessantunesimo.
- **A ogni livello** il conto di quella carta si ferma 31 passi, e l'avanzo torna da contare in sessantesimi del guadagno. Suona `17E`, ma non se c'è già un lampo in corso.
- **A vale solo dal passo 50**: finisce il conto, e la seconda volta chiude. Affrettando si sente `17E` una volta sola, e solo se non si era ancora sentito.
- **Chi è salito** lo dice la striscia "info", uno alla volta ogni 90 passi, riserva compresa (`0x002961F8`); l'ultimo resta. Chi sale per la fretta non viene annunciato.

`attrezzi/risultati.sh NOME PASSI` fotografa la nostra ai passi chiesti (`Growing.tscn --premi=…`).

## IA

Ogni nemico ha uno script in `battle/AI`; senza, si usa `tmp.bf`. `EnemyMind` ne esegue i comandi e restituisce una decisione. Gli stessi
script muovono gli ospiti.

## Trattative

`Negotiation` (in `Burroughs.Events`) esegue `talk.bf`. Tutto ciò che la trattativa chiede alla battaglia passa dall'interfaccia `IParley`, che
il visore realizza in `Battle.Parley.cs` e le prove con una finta. Il costo in icone è `ParleyCost`.

**Sei proposte, ognuna con la sua App** (`0x0025E02C`: 46 più il numero della proposta): Scout, Negotiate, Chitchat, Plead, Fundraise, Trade. Le regole stanno tutte nello script, che chiede da sé quali altre App ci sono (comando
127). All'inizio non ce n'è nessuna: Talk compare quando `e012` alza la bandiera 1034, e **Scout si compra** (un punto), come dice Burroughs. Chi riprende un salvataggio di prima ce l'ha già. Che cosa fanno fuori dallo script:

- **Negotiate**: la battaglia finisce, senza spendere icone (`0x003CFC28`), e si prende quello che c'è nel conto, come dopo una fuga.
- **L'esperienza presa parlando** (comando `215`) sta in un conto a parte (`+0x1B4`), col livello più alto fra quelli con cui si è parlato (`0x003CFB78`), e **non si divide per quattro** come quella dei caduti (`0x00223268` contro `0x0021446C`). Misurato in Pocky: 1000 nel conto, 1000 a Flynn. Le bandiere di prova del menu interno possono azzerarlo, il gioco no.
- **Chitchat**: chi ascolta perde uno o due turni (`0x003001E8`, `0x003D30CC`), e l'icona se ne va come per un'azione normale.
- **Chiede un compagno**: `213` (`0x00318A34`) ne sceglie uno a sorte dalla riserva, o dal campo se lì non c'è nessuno; mai un suo simile. Accettare gli costa la vita: `10A` (`0x002176EC`) lo lascia a zero PV ("The enemy takes …'s life"). È in `Tribute`. Si vede subito, con la frase: lampo sul riquadro, velo rosso, scossa, suono 0x178; dopo 25 passi la croce, poi EMPTY. Preso dalla riserva, solo velo e scossa.
- **Chiede PV o PM**: numero e lampo sul riquadro di Flynn, suoni 0x185 e 0x1B5 (`0x002F7948`, `0x002F7A90`); mai sotto 1 PV. Le cure suonano 0x1C1, uno ogni cinque passi, e chi è marchiato riprende un punto solo (`0x002F12EC`, `0x002F7F18`).
- **La squadra si vede** mentre si parla, 28 punti più in alto, spenta tranne Flynn; le icone dei turni no; le risposte stanno a destra. Per provare una richiesta: `--variabili=13=5,12=1,6=1` (13: 3 PV, 4 PM, 5 un compagno).
- **Quello che gli si dà non è perso**: `217` e `218` se lo segnano addosso, sei cose e i soldi, e chi cade lo restituisce (`0x003C10F8`).
- **La rabbia**: prima ancora di parlare può rifiutarsi, 5, 15, 25, 40 o 50 volte su cento secondo quante azioni l'hanno colpito (`23C`, `begin_ChkAngry`).
- **App 55**: chi si unisce impara un'abilità del grado della sua migliore, se ha una casella vuota (`10C`, `0x0033BB94`).

Nessun comando dei copioni resta senza codice (25.240 trattative simulate il 30/12, 0 bloccate). I riquadri di soldi e oggetti ci sono. L'App che sta aiutando la dice l'etichetta dell'azione (`13A`, `0x0033B2E0`), per i passi che lo script vuole.

**Demolingual** (App 72) la usa lo script da solo. I demoni con il tono 12, 13 o 14 non si capiscono: senza App lo script alza la bandiera 1120, che la mette in vendita, e chiude; con l'App
prende l'altro tono della scheda e la trattativa va avanti. Provato con Zaccoum (gruppo 101, `--app=46,72 --solo-flynn=1`).

## Battaglie della storia

Le bandiere all'inizio della riga (`0x003BC470`, `Formation.ReadEvent`): 0 e 1 chi comincia, 3 si può scappare, 4 non si recluta, 5 nemici già in campo, 6 chi cade resta in piedi, 7 chi muore svanisce in nero, 8 niente premi, 10 niente dadi, 24 fila per sola Agilità, niente
smarriti e niente Trafuri, 25 l'ondata non si annuncia, 26 telecamera ferma, 27 chi comincia non si fa sentire. La 2, la 9, la 13 e la 23 non le usa nessun incontro.

Un incontro di `EventEncountData` può avere uno script `BtlEventNNN` e una tabella che dice quando chiamarlo: `BattleHook` e `BattleMoment`
(inizio, nostro turno, turno loro, dopo un'azione, un caduto, vittoria). `BattleCues` è ciò che questi script leggono e comandano. Un
incontro può averne un altro dietro (`Formation.Next`): le due ondate dell'uomo incappucciato. L'ondata dopo si annuncia ("Reinforcements have appeared!", `0x001B638C`, salvo bandiera 25),
e se l'incontro non dice chi comincia cominciano i nemici tre volte su dieci, comunque siano fatti (`0x00338FA4`).

Ciò che uno script fa a chi combatte passa da `IArena` (nel visore `Battle.Arena.cs`). Un **posto** è quello che risponde `22E`; -1 è Flynn, -2 tutta la squadra.

| Che cosa | Comandi |
|---|---|
| turno, icone, salute, posti | `195`, `1FE`, `1A5`, `22E`, `22C`, `102` (i PV di Flynn: a uno a terra nessuno parla), `104`, `23C` (quante azioni l'hanno colpito senza debolezze né critici, `0x003CDEC4`) |
| segni che restano fra una chiamata e l'altra | `21A`–`21C` |
| PV e PM, mai a zero | `103`, `106`, `227`, `228` (percentuale del massimo, di quanti se ne hanno, o un numero), `229` |
| potenziamenti: 0 attacco, 1 difesa, 2 agilità, 3 tutti | `223` Flynn, `224` la squadra, `225` un nemico |
| stati, con o senza resistenza | `220` Flynn, `221` la squadra |
| icone date o tolte; i nemici rinunciano | `21F`; `243` |
| striscia del turno e icone nascoste, e di nuovo a posto; i ritratti restano (visto in Pocky col Minotaur) | `21D`, `21E` |
| chi parla da vicino, scena scura, nemici nascosti | `146`, `147`, `236`, `238` |
| **i nemici entrano quando lo dice lo script**: escono dal vortice uno ogni quattro passi, col suono, e chi aspetta riparte dopo l'ultimo (23 passi con uno, 35 con quattro; `0x00336E20`, `0x003369F8`) | `241`, `242` |
| velo colorato, effetto in mezzo alla scena | `246`, `247`; `24C`–`24E` |
| un nemico che non può cadere, e che cosa succede quando ci arriva | `239`, `27D` |
| uno che se ne va; la battaglia chiusa dallo script | `139`; `231` (per noi è vinta, senza premi) |

Le **Horde** (`Horde`) sono un nemico solo disegnato con tante figure, che si assottigliano con i PV. **Parlano** (`HordeTalk`, `battle/Legion`): all'inizio, se non cominciano loro, con una frase d'arrivo o,
colpite di sorpresa, un'altra (`0x001B5A04`); e quando invece di agire discutono o litigano (abilità 144 e 145, `+0x45`, `0x003D454C`). Le frasi sono per demone, venti righe di `LegionMsgTable`. Viste a schermo da noi, non in Pocky.

**I momenti di uno script di battaglia** (`ProTable_*.tbb`, `BattleMoment`; li smista `0x0027E668`): 0 l'inizio, 1 e 2 i turni, 4 la fine di un'azione, 5 un nemico caduto, 6 la fuga riuscita, 8 la vittoria, **9 l'apertura**
(`0x00334C58`): prima di ogni altra cosa, sfumata la mappa, davanti al fondale vuoto. L'hanno dieci incontri (6, 13, 48, 52, 58, 74, 76, 86, 93, 98); in sei (13, 48, 52, 58, 86, 93) ci si parla, come Kuebiko nel 13: finché parla la squadra non si vede, poi entrano insieme i riquadri e la scena d'inizio, e per ultime le figure (visto in Pocky); negli altri si prepara soltanto un disegno. Il 4 e il 5 possono valere per un demone solo
(`+1` a 1 e il numero a `+2`). Il 3 e il 7 non li usa nessuno. Agli script si può chiedere tutto ciò che si chiedono i nemici (`EnemyMind.Answer`): "sé" è chi ha appena agito. `041` chiude la finestra che c'è e aspetta (`0x002ED50C`).

**Le sfide d'allenamento** (*Training Battle* 1-10, incarichi 221-230, incontri 260-269): vedi [eventi](eventi.md). Con la bandiera 24 nella riga, squadra e borsa tornano com'erano, vinta o persa (`0x001B6604`, `Playthrough.Rehearse`), e chi perde non
muore: l'esito è 4, sfida fallita (`Battle.Ending.Failed`). Gli script sono `Systematic_001`-`010`.
Non si combatte con la propria squadra: `battle/Systematic.tbb` (`DrillSheet`, `0x0033B02C`; la riga la dice l'incontro a `+4`) dà a Flynn livello, vestiti, PV, PM, statistiche e abilità, presta i demoni e la borsa, e conta il tempo.
Quando la mano è passata tante volte quante ne dice il limite meno una, coi nemici ancora in piedi, è persa (`0x001FD358`): nella seconda sfida c'è un turno solo. Va rilanciata la sonda (`battaglia`): senza il file si combatte coi propri e senza limite.

**Come si lascia il campo** (`Parting`, incontri della storia, byte `+0B`; `0x001FD804`, `0x001B6504`): di solito nero in dieci passi; 3 taglia e basta (sei incontri seguiti da una scena, e il 43); 1 fa girare
`battle/Common/btlfade.bf`, un suono e il fumo bianco in 101 passi, e la mappa riaffiora dal bianco. Sono dodici incontri (12, 15, 16, 27, 32, 38, 40, 49, 50, 51, 98, 99), non solo i signori dei Domini nei sogni. Il bianco sta nella finestra della battaglia, che va a dormire appena prima della mappa: lo toglie `BattleTale.Uncover`, e da lì lo apre la mappa. Va rilanciata la sonda (`battaglia`): senza il
file si chiude come prima.

**La barriera di Xi Wangmu** (incontro 31): `245` la alza e la toglie. Finché c'è, ogni colpo a un nemico vale 1, di PV e di PM (`0x003CD430`, `BattleRules.Warded`); al terzo colpo parte la scena
in cui cade, e in fondo `25D` fa ricominciare il turno: tutte le icone di quando era cominciato e la fila rifatta (`0x00327D24`). Prima da noi si poteva ferirla, e batterla, senza la scena.
Confrontata con Pocky: i due Gaeani stanno sopra il bagliore (disegno 111, `0x0030A0B8`), altrimenti si slavano; gli effetti di `24E` si aprono davanti alla telecamera (posto 6, `0x00282A90`, `0x003DDA68`), non al centro del campo;
e con `24F`, come nei momenti dello script che non sono turni, l'inquadratura di lato torna di fronte (`0x002E4008`, `0x003C7988`). Resta che nel gioco la scena parte prima che la telecamera torni dall'azione: una dissolvenza sola, da noi due in fila.

**Il coro** (`Choir`, `0x0028DF98`, `0x00116954`): un'Orda non parla in una finestra. Ogni riga della frase è un fumetto suo, in uno dei cinque posti dello schermo di sopra, mescolati ogni volta, e
arriva con un ritardo a caso fino a dieci passi. Le voci sono cinque finché ne resta il 70%, quattro fino al 40%, poi tre (`0x0024BB80`). Confrontato con Pocky nell'incontro 33: posti, larghezze e lettere uguali; il carattere è quello da 14 (misurato, dove lo sceglie non è stato trovato). Lo chiedono `25B` (`LegionScr`), `123` (le trattative di gruppo) e
**`235`**, che nelle battaglie della storia credevamo una cosa della musica: le Lilim dell'incontro 33, il branco degli incarichi 148–152 e altre erano mute.

### Chi parla da vicino si muove

**Confrontati in Pocky** (31/12) Thunderbird, Ometeotl e Inferno: stesso posto, stessi colori, stessa somma delle luci; Ometeotl gira in senso orario, con la testa che va a destra.

**Più disegni dicono lo stesso ritaglio** della tabella (167 di `devbu` su 613, 165 di `stbustup` su 614): il numero si cerca dentro il foglio (`0x002BF6D0`, `SpriteTable.Numbered`), mai scorrendo i ritagli. Finché la lettura dava ogni ritaglio a un foglio solo, Aniel, Cu Chulainn, Orthrus, Asmodeus, Lucifer e altri non avevano né busto né ritratto.

Il disegno grande (`tex/devbu.ttd`) non è fermo: galleggia di quattro punti, sedici passi in giù e ventiquattro in su, più uno a ogni svolta, per punti interi (`asr #12` in `0x002BEF70` e `0x003883C0`); prima compare in otto passi. Traccia uguale a Pocky passo per passo (31/12, `e614_01`, `e697_02`). Una trentina di demoni ha un modo suo, scritto nella sua riga (`NKMBaseTable` 1, `+0xA2`): i lampi di Thunderbird, l'alone di
Vidofnir e di Amaterasu, il cuore di Virtue, l'occhio di Slime, e Ometeotl che ogni otto secondi si capovolge e mostra l'altra faccia. Regole in `TalkerPose`: quali pezzi `0x0032C630`, quale moto `0x00199700`, i passi `0x002063C4`, in che ordine e
quali si sommano `0x00330068`. I fogli con più pezzi prima si vedevano interi, pezzi di scorta compresi, e senza la trasparenza del ritaglio (Raiju 90%, Inferno 75%).

I moti sono pacchi nel programma: tratti (da, a, in quanti passi) e, per ogni moto, la fila dei tratti di posto, trasparenza e grandezza, che vanno ognuno per conto suo (`MotionPack`, `SpriteMover`; `0x002BF030`, `0x002BF9F0`). Finire un tratto costa un
passo in più. **Tutti i menu usano lo stesso formato**: ciò che oggi è misurato a occhio o in Pocky si può leggere da lì, basta trovare il pacco (chi lo prepara chiama `0x002C32F8`). Per guardarli tutti: `Faces.tscn -- --demoni=50,169 --foto-in=CARTELLA
--ai-passi=40,140`. Serve la sonda, parte battaglia (`parlanti/ritagli.ttd`, `parlanti/moti.bin`); senza, restano fermi come prima.

## Il demone smarrito

Il vento può portare via un demone della squadra (`Ailment.Lost`, stato 10, probabilità 1). Non è caduto: PV e PM restano suoi, ma non combatte, non prende esperienza e nessuna cura lo riporta, nemmeno il terminale (`0x00249D6C`).
Ai nemici e a Flynn il gioco lo toglie subito (`0x003BD164`).

All'inizio di ogni battaglia si conta che è mancato (`0x003BF140`), poi, se non è una battaglia della storia, si tira (`0x003BF1B8`): 25%, 75, 90 e poi 99. Se torna, **al posto dei nemici** si presenta lui: `stray_Main` di `talk.bf`, con le
sue battute, il verso, "return" e una volta su due un oggetto. Non si combatte. Regole in `Straying`, scena in `Battle.Welcome`. Si prova con `Battle.tscn -- --smarrito=9 --legge=1`.
Non letti: che cosa succede sulla mappa al nemico che si era toccato (da noi come dopo una fuga), e il bit di `+0x44A8` che li fa tornare sempre.

## Le voci di chi accompagna Flynn

`btlGuestVoceTable.tbb`, righe da 80 byte (ne dichiara 76): ospite, demone da proteggere, tre gruppi di sei voci (`GuestVoices`). Si tira fra quelle del gruppo, mai la stessa di prima (`0x00245BE8`).

- **All'inizio** (`0x00338E6C`): 24 passi dopo il suono `1D4`. Misurato in Pocky con Walter, `800202`. Tace se torna uno smarrito, contro una schiera e se la battaglia comincia con una scena.
- **Quando tocca a lui** (`0x003091D8`), se nessun'altra voce è in corso. Misurato in Pocky, `800208`.
- **La terza non si sente mai.** `0x00338938` la chiede quando l'ospite viene rimesso in piedi (evento `0x33`: bit `0x800` del risultato per chi sta dal posto 54 in su, `0x00339310`; bit `0x80`, che mette solo la rianimazione a `0x003BD2EC`).
  Ma `0x003BCFD8`, che mette e toglie gli stati, salta chi ha il segno `0x20`, e quel segno è l'ospite: misurato in Pocky, Flynn ha `7` e Walter `0x21`. Fatto cadere Flynn con Walter accanto: nessuna voce.

Si provano con `--ospite=4 --traccia=1`; quella dell'inizio c'è solo arrivando dalla mappa, quindi col pilota.

## I versi dei demoni

`devilVoceTable.tbb`: per ogni razza quattro gruppi di voci, da 8, 8, 5 e 3 posti (`DemonVoices`). Si tira fra il primo e l'ultimo pieno (`0x002954CC`). Il caso dei versi è a parte da quello delle regole.

- **Cominciano i nemici** (`0x0023F65C`): parla il primo a cui tocca, gruppo 3, poco prima che la mappa si sciolga. Misurato in Pocky: cinque semi su cinque. Se comincia la squadra, silenzio.
- **Comando `252`** (`0x00312B8C`): l'araldo dell'incontro, gruppo 3, solo se non hanno cominciato i nemici. Che l'araldo stia al byte 6 della riga è dedotto: lo hanno 79 incontri su 81 con quel comando.
- **Comando `255`** (`0x0030BB60`): demone e gruppo li dice lo script. Trattative, incontri della storia, crescita (lì il demone lo dà il comando `070`).
- **Mutazione di un'abilità**: gruppo 3 a cosa fatta (`0x0018EB4C`).

## Dove stanno i nemici

- **Il file del gruppo** (`battle/pos_arrange`, `0x0033A250`): nemico per nemico, e solo la X. Chi non è nominato, o lo è con un altro disegno, tiene il posto d'ufficio.
- **I posti d'ufficio** (`0x0023F8F8`, `Arrangement.Abreast`): uno accanto all'altro, 2,5 pixel fra una figura e la vicina, la fila centrata; se è più larga di 35 comincia dal bordo sinistro
  e a destra esce. Accanto a una schiera la fila sta più avanti (15) ed è larga 20. Ne hanno bisogno 41 gruppi senza file con più di un nemico, e quelli il cui file parla di altri demoni.
- Misurato in Pocky col gruppo 17, quattro figure di larghezza diversa: -7,980, -1,374, 4,297, 8,974; da noi gli stessi numeri (`attrezzi/fila.py`).

**Ciò che uno script fa alla squadra si vede e si sente** (31/12; prima cambiavano solo i valori). `103` e `106`: il numero sul ritratto e il suono di un colpo (`0x185`, `0x1B5` per i PM; `0x002F7948`). `227` e `228`: uno dopo l'altro, 8 passi a testa,
un suono solo (`0x00300538`). `229`: numero, suono `0x1C1`, e se la **terza cifra** è più di zero passano veleno, panico, sonno, blocco e malattia (`0x002F1330`, maschera `0x3E0`; la usano sette script, e il `107` delle trattative fa lo stesso). `220` e `221`: preso
`0x1BD`, resistito la parola "Block!" e `0x1EA` (`0x003003F4`). `223`–`225`: la regia `commonUp` o `commonDw`, una volta sola anche quando la cifra è 3; con zero niente (`0x0030B840`). L'effetto viola su Flynn col Minotaur è stato visto accanto a Pocky; gli altri sono letti.

## Gli incontri della storia a tappeto accanto a Pocky (31/12)

Tutti e 401 sono partiti in Pocky (`battaglie_pocky.py`) e da noi (`incontri.sh`, con `--traccia=1`): chi c'è, musica, frasi, comandi dello script. **389 uguali in tutto**; i 12 che restano non sono difetti: tre sono il primo incontro di un nostro giro (la
musica era un'altra), quattro (226-229) da noi arrivano alla seconda ondata perché si vince, cinque sono allenamenti e boss con bandiere che dipendono da come va la battaglia.
**Che cosa fanno i nemici**: `attrezzi/repertorio` gioca ogni incontro trecento volte senza grafica e scrive tutte le abilità che i nemici possono scegliere. Delle 986 coppie incontro-abilità viste in Pocky, 983 ci sono anche da noi; le altre tre sono un
ospite e l'allenamento 262, dove il gioco presta la squadra e il repertorio no.
Trovati e corretti così: `241`/`242` (otto incontri: chi entrava a comando affiorava senza vortice né suono, e il suono partiva prima), e nel giro degli incontri il preludio dello script, che in partita si vedeva già.
Non dice ancora niente su immagini, danni in quegli incontri e frequenza con cui ogni abilità è scelta.

## Ogni colpo rigiocato (31/12)

Dai registri di Pocky degli incontri a tappeto (401 della storia e 1142 gruppi a caso) `confronta.sh registri/battaglie` e `confronta.sh registri/battaglie-caso` prendono ogni azione, danno a `BattleRules` lo stesso stato e lo stesso seme, e guardano esito, danno e **seme finale**.

- **Storia: 2854 azioni su 2856. A caso: 10.087 su 10.087.** Registri mirati di prima (armi, passive, contrattacchi): 2416 su 2417. Le due della storia non sono regole: Flynn con la spada del prologo, che il registro non dice, e un compagno che risponde senza essersi mai visto.
- Righe che l'attrezzo non rifà: 123 "perse" e 71 "non lette", cioè registri che finiscono a metà di un'azione e chi passa il turno.
- **Difetti trovati così, e corretti**:
  - il danno usciva **di un punto più alto** in 179 colpi: il gioco moltiplica per 1/3 e per 0,01, noi dividevamo, e tiene insieme prima i due potenziamenti (`0x003BEB40`, `0x003BEDD0`). Quando il conto esatto è un intero, il suo resta un filo sotto e troncando perde un punto. Dopo un critico, i colpi seguenti di una raffica valgono ×1,5×0,66667, non ×1 (`0x00228B14`);
  - le passive che riparano dagli stati si applicano **prima** del limite "mai sotto la metà" (`0x003BDABC`), non dopo: proteggevano troppo;
  - con la bandiera 24, il dado degli stati (sopra).
- **Chi c'è**: in tutti i gruppi a caso i nemici sono quelli chiesti. **Schede**: 642 specie viste in Pocky, uguali alle nostre in PV, PM, statistiche e resistenze. **Scelte**: 3643 coppie incontro-abilità viste nel gioco, tutte possibili anche da noi.
- **Resti di lavorazione**, da non rifare: un ×3 al danno se `+0x92` (fisico) o `+0x94` (magico) sono accesi, ma il gioco li azzera e basta (`0x003D4850`, `0x003D48AC`; nessuno scrive altro con `0x002553C0`); le passive 467, 468 e 469, che moltiplicano per 1,5, 2 e 2,5 contro chi ha il segno `0x100`, si chiamano "Dummy".

## I numeri delle cure

Il numero dice **quanto vale la cura**, non quanto mancava: Dia su chi ha perso 3 PV scrive 70, Healing Water 50, Recarmdra i PV massimi. Chi è già pieno non ha numero, salvo quando i quattro Smirk ridanno metà di tutto
(`0x003CA558`, `0x0027E1A0`: lì nessuno guarda se serve). Il prezzo in PV di Recarmdra e Blood Ritual non ha nessun numero. Misurato in Pocky con i PV scritti nelle schede dei combattenti (`0x086F8100` + 0x288 a posto: PV a `+0x1A2` e `+0x1B4`,
massimi a `+0x1A4` e `+0x1B6`; PM due posti dopo). Basta che serva **una sola cosa** e si leggono tutte: Soma su chi ha i PV pieni scrive "75 HP" e poi "52 MP". Chi si sacrifica perde i PV al passo dell'ultima mossa di telecamera
della sua riga di regia (`Staging.Pays`, `$N` in `regia.txt`; 120 se non ne ha: `0x003D50D8`, `0x003D531C`, `0x003D5564`): 14 passi dopo il colpo con Recarmdra, poi cade in altri 25 (`0x003D5548`).

## Azioni su più bersagli: uno alla volta

Il gioco non colpisce mai tutti insieme. Fa la fila dei bersagli (`0x003CF724`) e la gira uno per uno (`0x003D3F1C`); a ogni posto la regia aggiunge il suo passo `=N` (+0x194).

- **Aspettano il posto** effetto e suono sul bersaglio (`0x003D45B4`), numero, PV e PM, parola, lampo del riquadro, scossa, cura (`0x003CE7AC`). Il numero aspetta anche i colpi già presi (`0x003CD9B8`): `BattleRules.Places`, `Staging.NumberWaits`.
- **Le cadute di modo 4** (147 azioni, fra cui Maragion) aspettano anche il posto (`0x003CDD00`, `Staging.FallWaits`).
- **Le icone** se ne vanno con l'ultimo della fila; il riquadro cambia i PV un passo prima che compaia il numero (tutt'e due misurati con Maragion su quattro).
- **Chi si salta**: una cura (tipo 3) salta chi non ne ha bisogno; un potenziamento no, anche se è già al massimo; un attacco non apre l'effetto su chi riflette o assorbe, che ha la sua sfera.
- **A caso**: ogni colpo è un posto suo (`0x003D4750`). Per sapere prima chi sarà colpito, `BattleRules.Line` prova l'azione su copie dei combattenti e rimette a posto i dadi.
- Con la **battaglia automatica** le attese sono zero (`0x002934D4`).
- Misurato: Media 5 passi a testa, Maragion 8, Tarukaja 5. Gli schizzi (caselle 12-15) invece si aprono una volta sola, fuori dalla fila (`0x003D4D0C`).

**Oggetti che lanciano un'abilita'**, provati in Pocky (`oggetti.py`, 31/12): Attack Mirror, Magic Mirror e Tetraja Stone valgono come l'abilita', costano un'icona intera e un oggetto. Dekaja, Dekunda e Summon Stone quando non servirebbero a niente non partono:
e' la stessa regola delle abilita' grigie (`BattleRules.Idle`). Nessuno dei tre oggetti che rialzano (13, 14 e 22) ha PM nella tabella: la domanda non si pone.

### L'ingresso, passo per passo (confrontato il 01/01)

Contato dal primo vortice che si vede, in Pocky e da noi, con le schiere 686, 687, 688, 693, 698, 681 e 703 e con una coppia di nemici (gruppo 121).

- **Le figure prendono corpo** 4 passi dopo il vortice, in 5; quelle di una schiera 3 dopo, in 4 (`0x0023FD38`, tabella `0x00439A20`), piu' i due che il vortice ci mette ad aprirsi. Da noi aspettavano 10: si vedevano quattro e cinque passi tardi.
- **Quanto e' grande il vortice**: 5,6 per la distanza della figura dalla telecamera, divisa per quella della telecamera dal centro (`0x002249C0`). Era una costante: sulle file lontane tornava per caso, su quelle vicine era quasi il doppio. Sui
  nemici singoli della fila davanti la regola e' letta, non confrontata.
- **Il coro**: la prima voce parte sempre subito (`0x0028E93C` rimette a zero il suo ritardo), le altre fino a dieci passi dopo. Il fumetto diventa grande in 4 passi e si vede del tutto in 8, la scritta esce al nono; andandosene resta intero un passo,
  gia' senza scritta, poi due terzi, un terzo, niente. La prima voce si vede 26 passi dopo il primo vortice, con 8, 12 o 19 figure: misurato, il lavoro che fa aspettare non trovato.
- **Una schiera che non ha niente da dire** (non sta in `LegionMsgTable`: 681, 703-722) fa come gli altri nemici: le icone PLAYER entrano coi vortici.
- Le schiere 703-722 (gruppi 50-69) sono avanzi: nessuna zona le estrae. Da noi facevano cadere la battaglia, perche' non hanno un ritratto loro; adesso una schiera si giudica dalle figure.

**Per rifarlo**: `sh attrezzi/pilota.sh schiera.txt 42 --gruppo=31`. `--gruppo=N` adesso impone il gruppo anche agli incontri della mappa, e nel copione `scatti 1 lotta` fotografa solo mentre si combatte.
La prima riga del registro del pilota dice quali miglioramenti nostri sono accesi: nei confronti devono essere tutti spenti ("animazioni fluide no, filtro Off, 3D al 100%"), ed e' cosi' da solo con pilota, tasti e foto.

### Dopo un discorso (misurato il 01/01, Minotaur, incontro 8, Flynn solo)

Contato dal passo in cui il testo sparisce. Chiusa la scena (`0x003C7988`) il gioco rifa' da capo il respiro che c'e' dopo ogni azione; chi conta i passi non l'ho trovato.

| | Gioco | Noi, prima | Noi, adesso |
|---|---|---|---|
| Discorso a meta' battaglia, icone rimaste: torna il menu | 15 | 17 | 15 |
| Lo stesso, icone finite: entrano le icone nemiche | 20 | 17 | 20 |
| e la striscia PLAYER | torna e se ne va subito | non tornava | torna e se ne va |
| Discorso d'apertura: dalla prima icona al menu | 5 | 1 | 5 |

Senza discorso era gia' giusto. Non misurato: un discorso dopo l'azione di un nemico, dove valgono gli stessi numeri.

**Per rifarlo**: in Pocky `mino.py` (incontro 8 coi PV del boss scritti al 79%); da noi `Battle.tscn -- --evento=8 --demoni=0` e `pv2140` fra i tasti. `--demoni=N` e' quanti demoni ha la squadra di prova.

### Il dito, misurato (01/01)

Con `touch x y [to x y] hold n` nei copioni di Pocky, sulla riga Attack dell'incontro 8.

- **Decide fino a dieci passi compresi**: 20 fotogrammi si', 22 no. **La distanza e' troncata all'intero** (`0x00107E3C`), quindi si resta un tocco fino a nove punti esclusi, non otto.
- Finche' il dito e' giu' **la riga sotto la voce e' verde** invece che rossa (pezzo 155 del foglio `battlelow`, il 154 e' quella rossa).
- Sui comandi in basso basta appoggiarlo: il cursore ci va e l'elenco cambia subito.

### La musica di un incontro normale (01/01)

Lo squillo `03A` suona finche' qualcuno non agisce; il tema lo mette `0x00246E5C`: un passo dopo la conferma del bersaglio (`0x003CC89C`, misurato), o quando comincia l'azione di chi non passa dal menu (`0x003D3DB8`; misurato in automatica
e con i nemici che cominciano: allora il tema parte 30 passi dopo lo squillo, 9 prima dell'etichetta, `Banners.TuneWarns`). Confronta col suo ultimo tema, non con quello che suona: la musica messa da uno script resta. Da noi partiva con l'etichetta dell'azione, e **con l'automatica accesa dal primo turno non partiva mai**.
