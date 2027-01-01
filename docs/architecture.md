# Architettura

## I progetti

| Progetto | Che cosa fa | Dipende da |
|---|---|---|
| `Burroughs.Formats` | legge i file del gioco: tabelle, script, disegni, collisioni, suoni, testi | niente |
| `Burroughs.Battle` | regole della battaglia, turni, crescita, IA | Formats |
| `Burroughs.Field` | a piedi: passo, muri, telecamera, nemici, passaggi | Formats, Battle |
| `Burroughs.Events` | macchina degli script, comandi, dialoghi, città, taverna, trattative | Formats |
| `Burroughs.Play` | una partita: squadra, bandiere, borsa, incarichi, forzieri, soldi, salvataggi | Formats, Battle, Field, Events |
| `Burroughs.Models` | da CGFX a GLB, shader e luci dei materiali | SPICA |
| `Burroughs.Probe` | la sonda: converte il dump in `uscita` e ne fa un rapporto | Formats, Battle, Events, Models |
| `Burroughs.Tests` | prove con file finti, il dump non serve | tutti tranne il visore |
| `viewer` | il progetto Godot | Formats, Battle, Field, Events, Play |

**Regola che tiene in piedi tutto: solo `viewer` conosce Godot.** Regole, tempi e stato stanno negli altri, in C# puro: per questo si
possono provare in un secondo e far girare decine di migliaia di battaglie senza grafica.

`third_party/SPICA` è di pubblico dominio. Le modifiche ai suoi sorgenti sono elencate in `third_party/README.md`: vanno aggiornate lì.

## Da dove passano i dati

```
.3ds ──smt4-extract──> romfs + code.bin ──Burroughs.Probe──> uscita/ ──viewer──> schermo
                                                          │
                                     Burroughs.Formats li rilegge quando servono
```

Il visore non apre mai la ROM. Le tabelle del gioco (`.tbb`), gli script (`.bf`) e i testi (`.mbm`) sono copiati così come sono e letti da
`Burroughs.Formats`; modelli, texture e filmati sono convertiti dalla sonda. Ciò che sta nel programma e non nei file (numeri della battaglia,
sagome dei nemici, piante dei Domini, nomi delle zone, tabella dei comandi) la sonda lo ricava da `code.bin` e lo scrive in file di testo.

## Il tempo

Il gioco ragiona a **trenta passi al secondo**. Le classi con un metodo `Step` o `Tick` avanzano di un passo e non sanno niente di
fotogrammi. Le scene accumulano il tempo vero, fanno i passi che servono e sfumano fra l'ultimo e il precedente, così a 60 fotogrammi il
movimento è fluido ma le regole restano quelle.

Le durate nel codice sono quindi in passi, non in secondi.

## Il caso

`GameRandom` è il generatore del gioco: stesso seme, stessi numeri. Nella battaglia **l'ordine dei tiri fa parte della regola**: un tiro in
più o in meno, anche a vuoto, sposta tutti quelli dopo e i confronti con Pocky saltano. Non spostare una chiamata a `UpTo` o `Between` senza
rifarli.

## Le scene e lo stato

```
Title ──New Game──> Event ──> Field <──> City
                                │
                                └── Battle (figlia di Field, non una scena a parte)
```

- `Director` esegue gli script sopra a qualunque scena. Lo usano `Event`, `Field`, `City` e, per gli script di battaglia, `BattleTale`.
- `EventStage` è ciò che gli script hanno messo in scena; `EventView` lo disegna.
- `Playthrough` (in `Burroughs.Play`) è la partita: tutto ciò che resta da una scena all'altra. New Game e Load Game ne creano una nuova, ed è vera (`Playing`, si salva) solo dopo `Begin` o `Resume`: una scena provata da sola non lo diventa. `Story` e
  `Party` (in `viewer/Story.cs`) dicono solo quale si sta giocando.

| Che cosa | Va nel salvataggio |
|---|---|
| nome, bandiere, incarichi, compagni, squadra con PV, PM, esperienza e abilità, borsa, macca, punti App, affetti | sì |
| forzieri aperti e cristalli, debito con Caronte, sconfitte, difficoltà, tempo giocato, incontro prenotato, posto | sì |
| viaggio in corso, evento dopo la battaglia, scontro chiesto da uno script | no: durano un cambio di scena |

`FlagSet` tiene le bandiere e un numero di versione che cresce a ogni cambiamento: chi disegna la mappa guarda quello.

**La fotografia.** Prima di ogni incontro e di ogni evento la mappa mette da parte tutta la partita, come il gioco (`0x00276488`). Chi perde e
paga Caronte torna lì, bandiere comprese (`Playthrough.Rewind`, `0x00285F14`): perso uno scontro della storia, l'evento si può rifare.

`Story.Underway` dice se si sta giocando la storia o provando una scena da sola: è vero se la partita è cominciata (`Playing`) o c'è già una bandiera alzata.

## Come si aggiunge una cosa

1. Leggere la regola nel codice del gioco e annotarne l'indirizzo.
2. Scriverla nel progetto senza Godot, con una prova su dati finti.
3. Se serve un file nuovo, farlo preparare alla sonda, non al visore.
4. Confrontarla con Pocky, dallo stesso stato salvato. Dire com'è stata verificata.
5. Solo alla fine disegnarla in `viewer`.
