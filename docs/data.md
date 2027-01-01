# Dati: sonda, cartella `uscita`, formati

## La sonda

```
dotnet run --project Burroughs.Probe -c Release -- <cartella di smt4-extract> [--uscita <cartella>] [--modello <testo>] [--quanti <n>] [--solo <testo>] [--ffmpeg <percorso>]
```

`--solo` rifà una prova sola, scelta con un pezzo del titolo. Le prove, in ordine: TABELLE, SCRIPT, MODELLI, BATTAGLIA, TRATTATIVE, IA DEI
NEMICI, INTERFACCIA, LUOGHI, MAPPA DEL MONDO, TITOLO, EVENTI, CITTÀ, SUONI E FILMATI, FORMATI DA CAPIRE. Se una va storta le altre continuano, e il rapporto
dice `PROVA INTERROTTA`: **dopo un giro completo, cercare quella scritta.**

| In `uscita` | Che cosa |
|---|---|
| `rapporto.txt` | conteggi ed errori; con `--solo` è `rapporto-parte.txt` |
| `tabelle/`, `comandi.csv` | CSV da leggere a mano: demoni, abilità, che cosa sceglie ogni nemico, quali comandi usano gli script |
| `modelli/` | i modelli di prova per `Viewer.tscn` |
| `battaglia/` | `effetti`, `nemici`, `fondali`, `tabelle`, `posizioni`, `ia`, `storia`, `parlanti`, `schiere`, `trattative`, `risultati` |
| `luoghi/` | mappe a piedi: modelli, collisioni, tabelle, sagome, piante dei Domini |
| `eventi/`, `titolo/`, `citta/`, `taverna/`, `negozi/` | script, testi, immagini e scene |
| `rito/` | la Cattedrale delle Ombre in 3D: la sala, e i riti con due, tre e quattro demoni, ognuno con la sua telecamera |
| `interfaccia/` | ritagli dei menu, ritratti, caratteri |
| `suoni/`, `filmati/` | effetti, voci, brani, filmati in Ogg Theora |

## I contenitori

| Formato | Lettore | Note |
|---|---|---|
| `TBCR` / `TBL1` (`.tbb`) | `TbcrFile`, `TblTable` | tabelle a righe fisse. Due file dichiarano una misura di riga sbagliata: `GuestParamData` e `TitleTable` |
| `FLW0` (`.bf`) | `Flw0File` | script. `PushI` e `PushF` occupano due posti nel conto delle istruzioni |
| `MSG2` (`.mbm`) | `MessageFile`, `Dialogue` | testi; i codici che cominciano per `F8` dicono chi parla, faccia, voce, colore, segnaposto |
| `NKDW` (`.bin`) | `NkdwFile` | figure 2D animate di nemici e personaggi |
| `MAP4` (`.col`) | `Map4File` | collisioni: pavimenti e muri |
| `STEX`, ritagli | `StexImage`, `SpriteTable` | texture e pezzi dell'interfaccia |
| `CFNT` (`.bcfnt`) | `CtrFont` | caratteri |
| `VER.` (`.eft`) | `EffectFile` | effetti delle azioni: strati, chiavi, particelle. Fino alla versione 1.3 le misure sono in 4096esimi e l'opacità va da 0 a 30 |
| `CWAV`, `CSTM`, `CSAR` | `CtrWave`, `SoundArchive` | suoni brevi, brani, archivio |
| `CGFX` (`.bam`, `.bcmdl`) | `CgfxFile`, `GlbWriter` | modelli, attraverso SPICA |
| LZ11 | `Lz11` | compressione di alcuni file |

I testi delle tabelle sono in Shift-JIS.

## Chi legge che cosa

| Tabella del gioco | Tipo |
|---|---|
| `NKMBaseTable` 0 e 1: demone alleato, scheda da nemico | `Demon`, `EnemySheet` (`GameTables`) |
| `NKMSortIndex`: nomi, razze, disegni | `GameTables` |
| `SkillData`: attive e passive | `Skill`, `Passive` |
| `Skill2EffectData`: regia delle azioni | `StagingBook` |
| `EncountData`, `EventEncountData`: zone, gruppi, incontri della storia | `EncounterArea`, `Formation` |
| `ItemTable`: oggetti ed equipaggiamento | `Item`, `Gear`, `Thing` |
| `PlayerGrow`, `GuestParamData` | `Growth`, `GuestSheet` |
| `GrowEventTable` | `GrowEvents`, vedi [crescita.md](crescita.md) |
| `UniteTbl.bin`, `UniteTable`, `InheritTable` | `FusionTable`, `SpecialFusion`, `MishapSheet`, `Heirloom` |
| `BibleCalcTable` | `Grimoire`: prezzi del compendio |
| `TalkBaseData` | `ParleyTables` |
| `MapHaichiTable`: punti toccabili, arrivi, regole, avvisi | `Doorway`, `Landing`, `DoorwayRule`, `Lift`, `Peril`, `Omen`, `ArrivalScene`. La tabella 5 è vuota |
| `MapEnemyTable`, `MapSystemTable`, `ms_k_enemy_Table` | `ProwlerZone`, `Ambush`, `Sentry` |
| `ms_takara_Table`, `TakaraTable` | `Treasure`, `TreasureLot` |
| `MapNpcTable`, `MapObjTable`, `ms_kekai_Table` | `MapPerson`, `Fixture`, `Board`, `Murmur`, `Barricade`, `Barrier` |
| `MapNaviTable` | `NaviTable`, vedi [mappina.md](mappina.md) |
| `QuestData`, `SubQuestData` | `Quest` |
| `MikadoTable`, `NpcRoomTable`, `NpcHaichiTable` | `CityTable`, `CityRooms`, `Patron` |
| `NpcData`, `BgData` | `CastTable` |
| `BTLSTAGEFOG.TBL`, `SKYNNN.TBL`, `MapAccessory` | `StageLook`, `FieldLook`, `StageSky` |

I campi, con gli spiazzamenti, sono nei commenti di ogni tipo.

**Righe scelte dalle bandiere.** Molte tabelle hanno più righe per la stessa cosa, con una bandiera che deve essere alzata e una che deve
essere spenta: vale la prima riga giusta, e zero vuol dire "non importa". Nei tipi sono sempre `After` e `Until`, interrogate da `Holds`.

**Bandiere che alza il motore.** Quasi tutte le alzano gli script, una settantina no: il gioco le mette da sé con `0x002899C4`. Da noi stanno in `Playthrough`, `Whereabouts.cs`:
`0x223` e `0x224` nei due mondi in rovina, `0x295` sulla mappa 21, `0x465` sulla 22 (`0x0021BB08`), quella di ogni luogo visitato (`MapSystemTable` 2, `+22`), `0x262` e `0x263` con due
ospiti precisi, e i Fiend. Quelle della speranza e dei tre incarichi `0x669` le mette `Tavern`. L'elenco lo fa `laboratorio/attrezzi/bandiere_orfane.py`. `0x520`, `0x521` e `0x527` le
alza la storia e le abbassa l'acquisto delle App 46, 24 e 118 (`0x0026E690`; `Playthrough.Courses`). Non fatte: `0x522`; `0x461` nelle fusioni.

## Modelli e materiali

- `GlbWriter` scrive geometria, scheletro, animazioni e la prima texture. glTF non sa dire il resto: ordine di disegno, parti nascoste,
  shader e luci vanno negli `extras`, e solo il nostro `GlbScene` li usa.
- `StageShader` riscrive i sei stadi del 3DS come shader di Godot. `StageLight` e `StageFog` leggono luci e nebbia dall'ambiente.
- `MaterialTint` è il ripiego per chi apre il GLB altrove: una tinta e i colori dei vertici.
- Il 3DS ha 5, 6 e 5 bit per colore. `StageShader` toglie la perdita media **una volta per pixel**, non a ogni strato.
