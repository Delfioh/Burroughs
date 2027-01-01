# Il laboratorio: ripartire da un PC vuoto

Tutto ciò che serve per riprendere il lavoro con il solo repo e il proprio `.3ds`. Le altre guide spiegano il codice; questa spiega **con che cosa si legge il gioco
originale, come lo si fa girare e come si confronta con il nostro**.

Il laboratorio è una cartella fuori dal repo, qui `C:\Laboratorio`: contiene i file del gioco e tutto ciò che ne esce, che nel repo non entra mai. Gli attrezzi hanno
quel percorso scritto dentro: conviene tenerlo uguale.

| Nel repo | Che cos'è |
|---|---|
| [../laboratorio/diario.md](../laboratorio/diario.md) | che cosa è stato fatto, pezzo per pezzo, con i numeri. **La fine dice dove si è rimasti** |
| [../laboratorio/richieste.md](../laboratorio/richieste.md) | roadmap e revisioni. Vale l'ultima voce |
| [../laboratorio/regole.md](../laboratorio/regole.md) | le regole di lavoro (è il `CLAUDE.md` del laboratorio) |
| [../laboratorio/installati.md](../laboratorio/installati.md) | gli strumenti, le versioni, da dove vengono, come si tolgono |
| [../laboratorio/attrezzi](../laboratorio/attrezzi/README.md) | gli script, uno per uno |

Sono copie. Le buone stanno in `C:\Laboratorio`; `sh attrezzi/nel_repo.sh` le riporta qui prima di ogni push, controllando che non portino con sé niente del gioco.

## Da dove ripartire

1. La fine di `diario.md`, l'ultima voce di `richieste.md`, e [stato.md](stato.md): che cosa funziona, che cosa no, che cosa non viene dall'originale.
2. `dotnet test Burroughs.Tests` da `csharp`: deve essere tutto verde. Non serve nessun file del gioco.
3. Se si vuole vedere il gioco: i passi 1, 2 e 3 qui sotto. Se si vuole anche confrontarlo con l'originale: tutti.

## 1. Le cartelle e gli strumenti

```
C:\Laboratorio\
  Shin Megami Tensei IV (USA).3ds     il proprio dump. È la versione USA 1.0: gli indirizzi valgono solo per quella
  attrezzi\                           copia di csharp\laboratorio\attrezzi
  pocky\                              questo repo, ramo csharp
  pocky-pc\                           lo stesso repo, ramo registro (Pocky per PC, con il registro delle battaglie)
  strumenti\                          godot, cmake, ninja, winlibs, ffmpeg, venv
  gioco\                              ciò che esce dal .3ds: romfs, exefs\code.bin
  sorgenti\                           Guchdog_SMT4-decomp, ast: sola consultazione
  stati\  banco\  banchi\  registri\  tmp\   stati salvati, Pocky compilato, prove, registri, appunti usa e getta
```

Versioni usate, tutte in `installati.md`: .NET SDK 8, Godot 4.7.2 .NET, Rust (rustup, toolchain **gnu**), GCC MinGW WinLibs, CMake, Ninja, ffmpeg, Python 3 con `capstone`, `Pillow` e `numpy`
in `strumenti\venv`. **Visual Studio, LLVM e clang non servono.** Le parti di Pocky richiedono Rust e GCC; per il solo C# bastano .NET, Godot, Rust (per l'estrattore) e ffmpeg.

```
git clone https://github.com/Delfioh/Pocky pocky
cd pocky
git switch csharp
git worktree add ..\pocky-pc registro
```

## 2. Estrarre il gioco

```
cd C:\Laboratorio\pocky\tools\extract
cargo run --release -- "C:\Laboratorio\Shin Megami Tensei IV (USA).3ds" C:\Laboratorio\gioco --only raw
cargo run --release -- "C:\Laboratorio\Shin Megami Tensei IV (USA).3ds" C:\Laboratorio\gioco --only code
cd ..\..\csharp
dotnet run --project Burroughs.Probe -c Release -- C:\Laboratorio\gioco --ffmpeg <ffmpeg.exe>
```

Attesi: 20.126 file nella `romfs`, `exefs\code.bin` di 3.633.152 byte, già decompresso. La sonda riempie `csharp\uscita` ([dati.md](dati.md)), voci comprese: 8.038 file, 337 MB. `code.bin` si carica a `0x100000`:
l'istruzione all'indirizzo A sta al byte A − 0x100000.

## 3. Giocare e provare la nostra versione

`dotnet build viewer`, poi `godot --path viewer Title.tscn`. Scene, tasti e argomenti in [visore.md](visore.md).

**Il pilota** gioca da solo. I copioni stanno in `attrezzi\copioni\pilota`; le righe che capisce sono in cima a `viewer/Pilot.cs`.

```
sh attrezzi/copia.sh                                     # mette da parte il visore compilato, così si può ricompilare mentre gioca
V=/c/Laboratorio/banchi/copia/a/b SEME=101 H=--headless sh attrezzi/pilota.sh partita-intera.txt 1800
sh attrezzi/esiti.sh partita-intera
```

`partita-intera.txt` va da New Game a dopo Alraune, circa venti minuti. Il registro è `tmp\partita-intera.log`. È andata bene se l'ultima riga è `pilota: FINE`, le ricariche sono 0 e gli
errori 0. `FERMO` dice in quale punto si è bloccato e perché. Le sconfitte sono normali (da 2 a 5 su circa 190 battaglie): si paga Caronte e si va avanti. Il seme rende la partita ripetibile, ma
solo finché il codice non tira un dado in più o in meno.

**Il giro dei menu** (`python attrezzi/giromenu.py [secondi] [caso…]`) apre ogni schermata e prova ogni tasto in ognuna, da cinque partite fatte apposta: normale, pieno (ogni voce accesa, borsa e riserva piene), vuoto, prima
(nessuna bandiera), citta. Circa un minuto. Dice che cosa si guasta e quali pagine non ha mai aperto; una pagina nuova va aggiunta all'enum `Page`, e lui se ne accorge se resta chiusa. Dentro un copione è il verbo `giromenu N`.
Le ultime misure: 0 guasti, tutte le pagine aperte in almeno un caso. Non guarda se il disegno è giusto: per quello ci sono le foto e Pocky.

## 4. Leggere una funzione dell'originale

È la prima cosa da fare davanti a qualunque comportamento (vedi `regole.md`). Dal laboratorio, con `strumenti\venv\Scripts\python.exe`:

| Che cosa voglio | Comando |
|---|---|
| una funzione intera, con le costanti risolte | `attrezzi/leggi.py f:001F9290` |
| un tratto, compatto | `attrezzi/giu.py 0x1F9290 0x1F9530` |
| chi la chiama | `attrezzi/chi.py 0x1F9290` |
| come si muovono e lampeggiano i pezzi di una schermata: posizioni, luci, scale e sequenze, passo per passo | `attrezzi/moti.py`, poi `attrezzi/moti.py 0x28A688` |
| un numero in memoria, intero e decimale | `attrezzi/leggi.py v:00439A94` |
| dove si legge un campo, cercando due istruzioni vicine | `attrezzi/cerca.py "ldrb.*#0x7d\]" "cmp"` |
| nomi, dimensioni e versione C++ se c'è | `attrezzi/full.py`: da Python, `text(indirizzo)`, `callers(indirizzo)`, `d.dis(indirizzo)` |

`tutto_asm.py` va lanciato una volta: scrive `tmp\code.asm`, che serve a `leggi.py c:`. `full.py`, `chi.py` e `smtdis.py` usano come **indice** `Guchdog/SMT4-decomp` al commit `e70f981`, in
`sorgenti\Guchdog_SMT4-decomp`: dice dove comincia ogni funzione. Non ha licenza: si consulta, non si copia. Le sue tabelle dei comandi degli script contraddicono il formato: non fidarsi.

Punti fissi, misurati, versione USA 1.0:

| Indirizzo | Che cosa |
|---|---|
| `0x435D90` | puntatore alla battaglia, zero fuori. Combattenti: puntatore a `+0x1FC0`, 648 byte l'uno; PV `+0x1B4`, massimi `+0x1B6`, stati `+0x1C6`, resistenze `+0x1F2` |
| `0x435E48`, `0x4651C0` | i due semi del caso: battaglia e mappa. All'avvio vengono dall'orologio |
| `0x447600` | puntatore al gestore della mappa: 32 nemici da 384 byte da `+0x34`; posizione `+0x20`, incontro `+0x70`, stato `+0x84`, attesa `+0xA4` |
| `0x447E88` | puntatore a Flynn a piedi, posizione a `+0x1C` |
| `0x49F91C` | dati della zona; da `+0x2F8` dove si riappare dopo una battaglia |
| `0x8291C00` | il blocco del salvataggio; bandiere della storia a `+0xB9A4`, incarichi da `+0xBBA4` (4 byte l'uno), incarico attivo a `+0xC1E4` |
| `0x306038` | tabella dei comandi degli script: indirizzo e quanti argomenti prende, 8 byte per comando |

`0x2C0BCC(n)` dà un numero da 0 a n **compreso** (`GameRandom.UpTo`).

## 5. Far girare l'originale: Pocky per PC

`sh attrezzi/compila_pocky.sh` compila il ramo `registro` e lo mette in `banco\mikado.exe`; la prima volta circa 7 minuti. È Pocky con in più `overrides/registro.c`, tutto spento salvo richiesta.
Si lancia con `--headless <fotogrammi> --mute "<rom>"` e queste variabili:

| Variabile | Che cosa fa |
|---|---|
| `MIKADO_ROOT` | cartella isolata, con dentro una copia di `config` e una `save` |
| `MIKADO_HARVEST=0` | non raccoglie schermate: va messa sempre |
| `MIKADO_SCRIPT` | il copione: una riga per azione, con il fotogramma davanti |
| `MIKADO_STATE` | lo stato salvato da cui partire. Senza, si parte dall'accensione |
| `MIKADO_REGISTRO` | dove scrivere il registro: argomenti e risultati delle funzioni di battaglia, comandi degli script, suoni |
| `MIKADO_EFFETTI=1` | nel registro anche effetti, rettangoli e telecamera della battaglia |
| `MIKADO_EFFETTO=nome,altro` | quando il gioco chiede l'effetto `nome` gli dà il file `altro`: così un'abilità qualunque li fa vedere tutti. Nel registro `carica` dice il file, `caso` ogni dado tirato dagli effetti |
| `MIKADO_LEGGE=16,150` | gira i testi da solo: 16 fotogrammi dopo la voce, 150 se voce non c'è |
| `MIKADO_RIPRESA`, `MIKADO_FFMPEG` | un filmato dei due schermi, senza estensione, e il programma che lo scrive |

Righe del copione: `F press a hold 6` (tasti `a b x y l r start up down left right`, levetta `cup cdown cleft cright`), `F shot nome` (due PNG), `F dump nome INDIRIZZO LUNGHEZZA` e
`F poke INDIRIZZO BYTE` (esadecimali), `F state nome`. Il gioco fa un passo ogni due fotogrammi. Dato lo stesso stato e lo stesso copione, **la partita è sempre identica**.

**Quando si aggiunge una riga al registro**: ciò che si scrive dopo `CALL(...)` può andare perso, perché il gioco può cambiare filo a metà chiamata; ciò che si scrive prima può uscire due volte, se la chiamata viene ripresa. I dadi si scrivono
prima, calcolati dal seme, e lo stesso seme due volte di fila conta una volta.

Da Python fa tutto `prova.py`: `prova(nome, stato, copione, fotogrammi, base=banco)` gioca e restituisce il registro, `dump(nome, banco)` rilegge la memoria. Se ne possono lanciare tre o quattro insieme.
Per arrivare in un punto senza giocare fin lì, `porta.py` mette Flynn in una mappa e una zona qualunque con le bandiere volute; `dopo_sconfitta.py` è l'esempio completo da copiare.

## 6. Gli stati salvati

Sono la memoria del gioco, quindi non stanno nel repo. Si rifanno tutti con

```
strumenti\venv\Scripts\python.exe attrezzi\rifai_stati.py
```

che gioca i copioni di `attrezzi\copioni\stati` uno sull'altro, dall'accensione: soli tasti, più i due semi del caso scritti una volta all'inizio. Con un nome rifà solo quello e i suoi antenati.

**Fin dove ci si può fidare (misurato, tre giri il 29/12):** fino a `dopo-rito`, e tutta la catena della città in prologo, si arriva sempre allo stesso punto. Dopo no: già all'accensione la
memoria si dispone in modo diverso, i due semi non bastano, e la battaglia guidata può andare in un altro modo; da lì i copioni premono tasti nel posto sbagliato. In un giro su tre sono venuti buoni anche
città libera, taverna e risultati. Quindi: si lancia, **si guarda la foto di ogni stato**, e quelli sbagliati si rifanno a mano dal primo buono, correggendo i fotogrammi del copione. Partendo da
uno stato già fatto, invece, Pocky ripete tutto al fotogramma. La via per toglierlo di mezzo, non provata: un orologio finto in Pocky, ramo `registro`.

| Stato | Dove si è |
|---|---|
| `dopo-rito` | dopo il rito del Guanto, prima di Naraku |
| `tutorial`, `centaur` | la battaglia guidata; una battaglia vera contro un Centaur |
| `naraku-libero`, `cammina`, `contatto` | a Naraku, liberi; a piedi; un attimo prima di toccare un nemico |
| `incontro`, `inizio`, `risultati` | la dissolvenza verso la battaglia; il primo menu; la schermata dei risultati. Da `risultati` parte `porta.py` |
| `naraku-pistola` | con una pistola addosso |
| `citta-prima`, `citta-meeting`, `taverna-k`, `taverna-menu` | la città durante il prologo, la città libera, la taverna di K |

I boss e gli ospiti si fanno con `incontro.py 8 minotaur` e `ospite.py 8 4 mino-walter`: scrivono in memoria una riga presa dalla propria `romfs`, per questo non sono copioni. Stati usati nel
diario che non hanno una ricetta pronta: `naraku-menu`, `squadra-mino`, `incontro-squadra`, `fuga-squadra`, `video`, `demone-sale`, `campo-demone` (in Naraku, quattro demoni, menu libero, da `demone-sale` comprando il Mapper), `prima-gruppo36` (da `campo-demone` camminando avanti e indietro 800 fotogrammi, con tutte le righe di `EncountData` in memoria, da `0x8396750`, uguali alla 36). Erano prove con una squadra di demoni scritta in memoria.

## 7. Confrontare i due

- **Regole di battaglia**: `raccogli.py`, `sorteggio.py`, `armi.py`, `boss.py` e gli altri giocano in Pocky e lasciano registri in `registri\`; `sh attrezzi/confronta.sh registri/*.tsv` rifà ogni azione con
  `BattleRules`, stesso stato e stesso seme, e dice quante tornano. `giri.py` e `giri_cs` fanno lo stesso con turni, guarigioni e veleno. Prima, `dotnet build -c Release attrezzi/confronto`.
- **Movimento e nemici sulla mappa**: `passi` e `nemici`.
- **Tempi degli eventi e della battaglia**: Pocky con `MIKADO_REGISTRO`, il visore con `--traccia=1`: le stesse righe.
- **Tutte le scene e gli incontri della storia**: vedi "Confrontare a tappeto" in fondo.
- **Che cosa manca nell'interfaccia**: `copre/pezzi.py` elenca i ritagli e i posti che il gioco nomina nel codice e noi no. Quando si aggiunge una schermata si rilancia.
- **Schermo singolo**: da noi c'è uno schermo solo. Le immagini si confrontano con lo schermo di sopra del gioco (scene, mappa, battaglia); di ciò che là sta sotto valgono contenuto, tempi, tasti e suoni, non il posto, che è quello di Pocky (`config/hud_layouts.txt`).
- **Immagini**: Pocky con `shot`, il visore con `--foto=`; `foglio2.py` le mette accanto. Le foto restano in `tmp`.

Un confronto vale quanto i casi che copre: nel diario si scrive quante azioni, quali, e che cosa resta fuori.

**Un menu, tasto per tasto.** `tasti_campo.py STATO TASTI…` preme in Pocky un tasto alla volta e lo fotografa (`tmp/sum-STATO.png`); in `banchi/sumSTATO/p.tsv` restano i suoni, con il fotogramma
(`suona`, `subito`, `suono`, `posto`: vanno presi tutti e quattro). Da noi il pilota fa gli stessi passi con `menu …` e, con `--suoni`, scrive ogni effetto: le due file devono essere uguali.
`tasti_battaglia.py` fa lo stesso in battaglia. Il pilota con le foto va lanciato anche senza `--headless`: certi blocchi si vedono solo lì.

## 8. Quando si chiude un pezzo

1. Prove verdi, zero avvisi, visore compilato.
2. La guida toccata e [stato.md](stato.md) aggiornati nello stesso commit: che cosa funziona, che cosa no, prossimo passo.
3. Una voce in `diario.md`, distinguendo **letto**, **misurato**, **a occhio**. Lavoro lasciato a metà: una riga che lo dica, prima di fermarsi.
4. `sh attrezzi/nel_repo.sh`, commit, push sul ramo `csharp`. Per il registro, ramo `registro`. `main` e `android-port` non si toccano senza chiedere.

## La finestra Sort, elenco per elenco

La finestra è una (`0x0029E63C`, stato in `0x0043DD20`), le voci le mette chi la apre con `0x0029E5C8`. I numeri sono righe di `camp/SortMenuTable.tbb`.
Funzione che la apre e criteri, nell'ordine in cui compaiono; quale schermata sia dove non è scritto resta da guardare.

| Da | Criteri |
|---|---|
| `0x0022FBC0`, negozi | comprando 28, 7, 3, 12, 16, e 15 per spade, pistole e proiettili; vendendo 12, 7, 16, 15 |
| `0x0017FE9C` | 1, 2, 49, 3; altrove 1, 2, 7, 3 |
| `0x0018844C`, equipaggiamento | spade (5) e pistole (6) 6, 17, 18, 3; proiettili (7) 6, 31, 19, 3; testa (8) e gambe (10) 4, 36–40, 3; busto (9) 4, 50, 3; accessori (11) 51, 3 |
| `0x0018A2E0`, Skill (1) | 11, 32, 13, 15, 17, 3 |
| `0x001AFB08`, incarichi | 34, 33, 24, 25, 26 |
| `0x001CA648`, Status | 1, 33, 3 (elenco 21, la pagina DNA: dati di altri giocatori, non rifatta); 1, 8, 2, 3 (elenco 22, History) |
| `0x0026D910`, la riserva (elenco 0) | 2, 1, 4, 5, 31, 3 |
| `0x00329404` | 33, 21, 22, 3 |
| `0x0032CB08`, abilità (2), schermata non individuata | 11, 14, 15, 17, 3 |
| `0x0033138C`, Item | Expendable (3) 12, 16, 3; Valuable (4) 33, 16, 3 |
| `0x003A8670`, `0x003A9AD8`, `0x003AC0F8` | 1, 2, 7, 3; 1, 2, 4, 5, 3; 11, 7, 15, 17, 3 |

## I tasti di ogni schermata, dall'originale

`camp/ButtonHelpTable.tbb` è l'elenco completo di che cosa fa ogni tasto in ogni schermata: utile per trovare funzioni che da noi mancano. Prima tabella: 238 righe da 16 byte, sei numeri a 16 bit per i posti **L, R, Y, X, B, A** (l'ordine lo dice la
tabellina a `0x00402550`: Y e X non sono nell'ordine che ci si aspetta), poi a +12 un segno: la striscia sta sopra la scena, senza fondo. Seconda tabella: 82 etichette, ognuna col suo ritaglio in `tex/buttonhelp`. La riga la imposta
`0x002B8B78`, chiamata in 303 posti: chi la chiama dice a quale schermata appartiene. Esempi: `0x63` (scelta dei punti) è X Equal, B Reset, A Allot; `0x3F` (sulla mappa) Y Menu, X Attack, B Camera; `0x34` (battaglia) L Pinpoint, R Auto, Y Analyze,
X Effects.

### Confrontare a tappeto (31/12/2026)

Pocky (ramo `registro`) ha tre interruttori per i giri senza nessuno davanti: `MIKADO_LEGGE=16,60` volta i testi e prende la prima risposta; `MIKADO_SCENA=250` preme A se niente si muove da tanti fotogrammi, non aspetta la fine delle voci e chiude il programma
dopo dieci volte tanto senza comandi; `MIKADO_BUIO=1` **non disegna**: i comandi restano gli stessi (controllato su quattro scene) e quattro scene passano in venti secondi. Al buio le foto vengono nere.

- **Scene**: `F=16000 MIKADO_EXE=banco/mikado-buio.exe MIKADO_BUIO=1 MIKADO_SCENA=250 QUANTI=16 python -P attrezzi/scene_pocky.py tutte` (riprende da dove era), `bash attrezzi/copia.sh h3; bash attrezzi/nostre_scene.sh`, poi
  `VERBOSO=1 python -P attrezzi/confronta_scene.py registri/nostre.txt gioco/romfs/event "registri/scene/*.tsv"`. Non sono differenze: i caricamenti e i filmati (`085`, `0B6`, `044`, `033`, `0E7`, `0D9`), una scena chiusa prima della fine, `050` (la tastiera aspetta chi scrive).
- **Battaglie della storia**: `python -P attrezzi/battaglie_pocky.py tutte` con gli stessi interruttori, undici secondi l'una; da noi `ALTRO=--traccia=1 bash attrezzi/incontri.sh 1086 1486 3000`; poi `confronta_battaglie.py`. Il registro di Pocky tiene anche il ragionamento dei nemici, comando per comando.
