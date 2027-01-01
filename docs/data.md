# Data: the converter, the `uscita` folder, the formats

## The converter

```
dotnet run --project Burroughs.Probe -c Release -- <folder made by tools/extract> [--uscita <folder>] [--modello <text>] [--quanti <n>] [--solo <text>] [--ffmpeg <path>]
```

`--solo` repeats a single part, chosen with a piece of its title. The parts, in order: TABELLE (tables), SCRIPT, MODELLI (models), BATTAGLIA (battle), TRATTATIVE (negotiation), IA DEI NEMICI (enemy AI), INTERFACCIA (interface), LUOGHI (places), MAPPA DEL MONDO (overworld), TITOLO (title), EVENTI (events), CITTÀ (towns), SUONI E FILMATI (sounds and movies), FORMATI DA CAPIRE (unknown formats). If one fails the others go on and the report says `PROVA INTERROTTA`: **after a full run, look for those words.**

Folder names, options and titles are still in Italian and will be renamed together, because existing data, saves and scripts depend on them.

| In `uscita` | What |
|---|---|
| `rapporto.txt` | counts and errors; with `--solo` it is `rapporto-parte.txt` |
| `tabelle/`, `comandi.csv` | CSV files to read by hand: demons, skills, what each enemy chooses, which commands the scripts use |
| `modelli/` | sample models for `Viewer.tscn` |
| `battaglia/` | battle: effects, enemies, backgrounds, tables, positions, AI, story battles, talking demons, groups, negotiations, results |
| `luoghi/` | maps on foot: models, collisions, tables, shapes, Domain layouts |
| `eventi/`, `titolo/`, `citta/`, `taverna/`, `negozi/` | events, title, towns, tavern, shops: scripts, texts, pictures and scenes |
| `rito/` | the Cathedral of Shadows in 3D: the room, and the rites with two, three and four demons, each with its camera |
| `interfaccia/` | menu pieces, portraits, fonts |
| `suoni/`, `filmati/` | effects, voices, music; movies in Ogg Theora |

## Containers

| Format | Reader | Notes |
|---|---|---|
| `TBCR` / `TBL1` (`.tbb`) | `TbcrFile`, `TblTable` | tables with fixed rows. Two files declare a wrong row size: `GuestParamData` and `TitleTable` |
| `FLW0` (`.bf`) | `Flw0File` | scripts. `PushI` and `PushF` take two places in the instruction count |
| `MSG2` (`.mbm`) | `MessageFile`, `Dialogue` | texts; codes that start with `F8` give speaker, face, voice, color, placeholders |
| `NKDW` (`.bin`) | `NkdwFile` | animated 2D figures of enemies and characters |
| `MAP4` (`.col`) | `Map4File` | collisions: floors and walls |
| `STEX`, pieces | `StexImage`, `SpriteTable` | textures and interface pieces |
| `CFNT` (`.bcfnt`) | `CtrFont` | fonts |
| `VER.` (`.eft`) | `EffectFile` | action effects: layers, keys, particles. Up to version 1.3 sizes are in 4096ths and opacity goes from 0 to 30 |
| `CWAV`, `CSTM`, `CSAR` | `CtrWave`, `SoundArchive` | short sounds, music, archive |
| `CGFX` (`.bam`, `.bcmdl`) | `CgfxFile`, `GlbWriter` | models, through SPICA |
| LZ11 | `Lz11` | compression of some files |

Texts in the tables are in Shift-JIS.

## Who reads what

| Game table | Type |
|---|---|
| `NKMBaseTable` 0 and 1: demon as an ally, enemy sheet | `Demon`, `EnemySheet` (`GameTables`) |
| `NKMSortIndex`: names, races, drawings | `GameTables` |
| `SkillData`: active and passive | `Skill`, `Passive` |
| `Skill2EffectData`: direction of the actions | `StagingBook` |
| `EncountData`, `EventEncountData`: zones, groups, story encounters | `EncounterArea`, `Formation` |
| `ItemTable`: items and equipment | `Item`, `Gear`, `Thing` |
| `PlayerGrow`, `GuestParamData` | `Growth`, `GuestSheet` |
| `GrowEventTable` | `GrowEvents`, see [growth.md](growth.md) |
| `UniteTbl.bin`, `UniteTable`, `InheritTable` | `FusionTable`, `SpecialFusion`, `MishapSheet`, `Heirloom` |
| `BibleCalcTable` | `Grimoire`: compendium prices |
| `TalkBaseData` | `ParleyTables` |
| `MapHaichiTable`: points to touch, arrivals, rules, notices | `Doorway`, `Landing`, `DoorwayRule`, `Lift`, `Peril`, `Omen`, `ArrivalScene`. Table 5 is empty |
| `MapEnemyTable`, `MapSystemTable`, `ms_k_enemy_Table` | `ProwlerZone`, `Ambush`, `Sentry` |
| `ms_takara_Table`, `TakaraTable` | `Treasure`, `TreasureLot` |
| `MapNpcTable`, `MapObjTable`, `ms_kekai_Table` | `MapPerson`, `Fixture`, `Board`, `Murmur`, `Barricade`, `Barrier` |
| `MapNaviTable` | `NaviTable`, see [minimap.md](minimap.md) |
| `QuestData`, `SubQuestData` | `Quest` |
| `MikadoTable`, `NpcRoomTable`, `NpcHaichiTable` | `CityTable`, `CityRooms`, `Patron` |
| `NpcData`, `BgData` | `CastTable` |
| `BTLSTAGEFOG.TBL`, `SKYNNN.TBL`, `MapAccessory` | `StageLook`, `FieldLook`, `StageSky` |

The fields, with their offsets, are in the comments of each type.

**Rows chosen by flags.** Many tables have several rows for the same thing, with one flag that must be raised and one that must not be. The first row that fits is used, and zero means that the flag does not matter. In the types they are always `After` and `Until`, checked by `Holds`.

**Flags raised by the engine.** Scripts raise almost all of them; about seventy are set by the game itself through `0x002899C4`. Here they are in `Playthrough` (`Whereabouts.cs`): `0x223` and `0x224` in the two ruined worlds, `0x295` on map 21, `0x465` on map 22 (`0x0021BB08`), one for each place visited (`MapSystemTable` 2, `+22`), `0x262` and `0x263` with two specific guests, and those of the Fiends. `Tavern` sets those of hope and of the three quests with `0x669`. The story raises `0x520`, `0x521` and `0x527`, and buying Apps 46, 24 and 118 lowers them (`0x0026E690`; `Playthrough.Courses`). Not done: `0x522`, and `0x461` in fusions.

## Models and materials

- `GlbWriter` writes geometry, skeleton, animations and the first texture. glTF has no room for the rest: draw order, hidden parts, shaders and lights go into the `extras`, and only `GlbScene` uses them.
- `StageShader` rewrites the six stages of the 3DS as a Godot shader. `StageLight` and `StageFog` read lights and fog from the environment.
- `MaterialTint` is the fallback for those who open the GLB elsewhere: a tint and the vertex colors.
- The 3DS has 5, 6 and 5 bits per color. `StageShader` removes the average loss **once per pixel**, not at every layer.
