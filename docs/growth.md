# Come crescono i demoni, e che cosa insegnano a Flynn

Salire di livello non dà solo punti: un demone impara, un'abilità può mutare, può portare un dono, insegnare a Flynn (il "sussurro") o trasformarsi in un altro.
Le regole sono lette nel programma, i numeri vengono dalle sue tabelle; i testi li dice ogni demone nel suo modo di parlare.

## Dove sta

| File | Che cosa |
|---|---|
| `Burroughs.Formats/GrowEvents.cs` | `GrowEventTable`: di quanto cambia di valore un'abilità che muta, e le file dei doni |
| `Burroughs.Formats/GameTables.cs` | in `Demon`: in chi si trasforma e quando, probabilità di mutazione e dono; in `Skill`: i miglioramenti a ogni livello |
| `Burroughs.Battle/Maturing.cs` | che cosa succede a chi sale (`Omens`), le mutazioni, i doni |
| `Burroughs.Battle/Fighter.cs` | i livelli delle abilità di Flynn (`Ranks`, `Hear`, `Bonus`) |
| `Burroughs.Play/Playthrough.cs` | `Foresee`, `Mutation`, `Present`, `Evolve`, `Lessons`, `Whisper` |
| `viewer/Ripening.cs` | la sequenza, con gli script del gioco |
| `viewer/DemonPage.cs` | le tre pagine: scheda, abilità, sussurri |
| `Burroughs.Play/Whispering.cs`, `WhisperStorm.cs`, `Metamorphosis.cs` | che cosa si sceglie nei sussurri; il vortice; la luce della trasformazione |
| `viewer/Storm.cs`, `Becoming.cs` | i loro disegni |

La sonda copia `battle/GrowEventTable.tbb`, `battle/DevilLvUp.bf` e `battle/DevilMsg/*.mbm` (in `battaglia/risultati/demoni`). Senza, tutto va come prima: si impara e basta.

## L'ordine

Dopo i risultati della battaglia viene Flynn, poi i demoni saliti, prima chi era in campo (`0x00217590`). Per ognuno (`0x0018BFEC`):

1. la scheda con ciò che è cambiato;
2. ciò che impara. Se non c'è posto si sceglie a che cosa rinunciare: il cursore parte dalla prima che sa, e alla nuova si rinuncia con Y ("End"). B non fa niente;
3. la mutazione;
4. il sussurro;
5. la trasformazione, o l'avviso che è vicina;
6. il dono.

Che cosa succederà si decide tutto insieme appena si sale, prima di mostrarlo (`0x0018D2A0`).

## Le regole

- **Affetto** (`0x003C27C4`, `Playthrough.Cherish`). Cinquanta punti per ogni livello preso, fino a 9999, dati **prima** di decidere che cosa succede. Misurato in Pocky: da 2 a 6, 200 punti. Cresce anche parlando
  (comando `112`). Si perde solo ricominciando con "New Life Restart".
- **Mutazione** (`0x0033BA6C`, `0x0033C0C4`). A ogni livello preso: la percentuale della scheda, più affetto / 500, più 30 con l'App Skill Augment. Serve un'abilità che possa mutare
  (`InheritTable`, bit `0x40`). La nuova ha un valore vicino alla vecchia, da due in meno a due in più secondo `GrowEventTable`; con l'App, uno in più. Mai una che il demone sa o imparerà.
  Si può rifiutare. **Stranezza dell'originale, tenuta**: tira da zero a quante sono meno una e poi conta da uno, quindi lo zero non trova niente e l'ultima della lista non esce mai.
- **Dono** (`0x0033B9D4`, `0x0033BB28`). A ogni livello: percentuale della scheda, più affetto / 400, più 40 con Gift Augment. Uno di dodici oggetti; una volta su quattordici (due con l'App) uno dei dodici rari.
- **Sussurro** (`0x003C2254`, `0x001CE98C`; `Whispering`). Quando un demone non ha più niente da imparare, una volta sola: chi si trasforma ricomincia. Le abilità che Flynn sa già e che il demone insegna
  (`0x0026A9FC`) salgono di un livello **da sole**, con una striscia che lo dice; le altre si mettono una per una nelle caselle di Flynn. Finché non si preme Y niente vale: B disfa l'ultima mossa (`0x001C897C`), e
  alla domanda finale si può tornare a scegliere. Il cursore va sulla prima casella vuota.
- **Il vortice dei sussurri** (`WhisperEffect`: prepara `0x002F6734`, passo `0x00203B98`, disegno `0x0022404C`; `WhisperStorm` e `Storm`). Due anelli di scritte che tremano e tre veli stanno **dietro** al demone,
  cinque gruppi di parole **davanti** (visto in Pocky). L'abbiamo letto in due, separati: i conti concordavano tranne tre, decisi sull'originale. Il brano diventa `0x8A` + la specie di voce del demone (`+0x32`).
  Alla fine si spegne in 15 passi, il vortice svanisce in 13, e torna la musica della vittoria, `0x3C` (`0x001CFEC0`). Negli script lo accende `01E` e lo spegne `01F`, ma li usa solo la prova Atlus `e903`.
- **Livelli delle abilità** (`0x0033428C`, `0x0028412C`). Solo Flynn. Risentire un'abilità che sa la alza di uno, fino a quanti miglioramenti ha più uno. Ogni livello dà ciò che dice la tabella: potenza, cura,
  probabilità dello stato o un PM in meno. La potenza si somma a danno già calcolato, dopo la divisione per i colpi (`0x003BEDD0`, `0x003BEB40`). Le passive restano al primo.
- **Trasformazione** (`0x0033C074`, `0x0033BDC8`). Dal livello scritto nella scheda, se non c'è già un demone così; due livelli prima avvisa. Si può rifiutare, e lo richiede al livello dopo. Il nuovo nasce al **suo** livello
  di partenza, prende il posto del vecchio e tiene le abilità finché ci stanno; per le altre si sceglie. Dopo una fusione non succede (`0x0018DD84`).
- **La luce della trasformazione** (`0x00216D68`, disegno `0x001A1640`; `Metamorphosis`, `Becoming`). Un'onda verde sale in otto passi, poi tutto si fa bianco; al sedicesimo, sotto il bianco, cambia il demone.
  58 passi in tutto, uguali a Pocky. Suono `115`.
- **Chi parla è vicino**: tolta la scheda, il demone sta a mezzo busto finché ha qualcosa da dire, spostato di lato se accanto c'è il suo elenco. Il nome sulla targhetta è il codice `F871` del testo.
- **Posti per le abilità**: quattro, più le App Skill Expansion per Flynn (119–122, `0x0029AD98`) e Demon Skill+ per i demoni (123–126).

## Che cosa è nostro

- La posizione degli elenchi è quella di Pocky a schermo singolo (`newskill` e `whisper` in `config/hud_layouts.txt`).
- Il demone si sposta di lato in un quinto di secondo, invece di saltarci: sul 3DS gli elenchi stanno nell'altro schermo.
- Se fra le abilità di Flynn resta una casella vuota in mezzo, noi le accostiamo; l'originale la lascia vuota.

## Il livello delle abilità di Flynn

`+N` sul segno dell'abilità (`0x002B6F74`): verde, oro quando non può più salire. Sta nell'elenco Skill del menu (`0x001AEC14`), in battaglia nelle righe, nella barra della scelta e nel cartello (`0x0025D3FC`,
`0x002F150C`, `0x0011A8E4`), nella scheda e nei sussurri. Visto in Pocky nel menu e in battaglia, cartello compreso; nella scheda solo letto. Da noi `SkillBook.Grade`.

## Che cosa manca

- Il verso in cui girano gli anelli: letto, non misurato. Da un fotogramma all'altro non si distinguono abbastanza.
- Sussurro e trasformazione confrontati in Pocky con un demone ciascuno (Mokoi, Angel); il dono con Mokoi.

## Che cosa è misurato in Pocky

Stato `demone-sale`, Mokoi dal 2 al 6; le sue abilità stanno a `0x8291D50`, dove si scrivono per riempirgli i posti. Passi, trenta al secondo:

| | che cosa | suono |
|---|---|---|
| impara | sotto "Learnable Skills" il segno col `?` pulsa; chiuso il messaggio esce a sinistra di 8 a passo; dal passo 10 il nome entra da destra, 320 × (1 − n/11)²; al 21 il lampo; al 52 il cursore è su di lui, e un passo prima, se non c'è altro da imparare, "None" | `179` |
| al posto di un'altra | prima dice la frase di quando impara, poi chiede. Dopo il "Sì", dal passo 12, la vecchia esce di 40 a passo e la casella "New Skill" di 24; la nuova entra dal 19 e il resto è uguale. Al 26 il verso (`0x001CB158`) | `17A` al 17 |
| rinuncia (Y) | al 9 il verso contento, gruppo 3 (`0x001CAFBC`); dal 12 la casella esce di 24 a passo e il cursore non c'è più; al 20 "None" o ciò che resta; al 22 si va avanti (`DemonPage.Refuse`) | |
| muta | il verso è quando risponde (`0x0018EA74`), o quando ci si rifiuta (`0x0018EB4C`); poi uguale, con l'entrata al passo 10, in verde; dal 3 la striscia "Changed Skill" esce di 40 a passo, e l'aiuto resta quello della nuova. Niente frase dopo: `ProcSkillChangeResult` c'è nello script e non parte | `17A` subito |

Il lampo usa i colori del gioco (ritagli `4ED` e gruppo 28 di `status`), ma quanto cresce è a occhio sui fotogrammi.

## Provarla

`Growing.tscn` mostra la crescita di un demone senza doverla aspettare:

    godot --path viewer Growing.tscn -- --demone=78 --livello=5 --cresce=muta,sussurra

`--cresce=` prende `muta`, `sussurra`, `vicino`, `cambia`, `dono`; `--sa=` e `--flynn=` danno le abilità di partenza; `--figlio=1` lo tratta come appena fuso; `--menu=1` apre il menu del campo.
Per farla andare da sola `--tasti=` (a, b, s su, g giù, punto aspetta, f foto) con `--foto=file.png`. Regole in `MaturingTests`, trasformazione in `PlaythroughTests`.
