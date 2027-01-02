# Architecture

## Projects

| Project | What it does | Depends on |
|---|---|---|
| `Burroughs.Formats` | reads the game's files: tables, scripts, drawings, collisions, sounds, texts | nothing |
| `Burroughs.Battle` | battle rules, turns, growth, AI | Formats |
| `Burroughs.Field` | on foot: steps, walls, camera, enemies, passages | Formats, Battle |
| `Burroughs.Events` | the script machine, commands, dialogue, towns, tavern, negotiation | Formats |
| `Burroughs.Play` | a playthrough: party, flags, bag, quests, chests, money, saves | Formats, Battle, Field, Events |
| `Burroughs.Models` | from CGFX to GLB, shaders and lights of the materials | SPICA |
| `Burroughs.Probe` | the converter: turns the dump into `uscita` and writes a report | Formats, Battle, Events, Models |
| `Burroughs.Tests` | tests on made-up files; the dump is not needed | everything except the viewer |
| `viewer` | the Godot project | Formats, Battle, Field, Events, Play |

**Only `viewer` knows about Godot.** Rules, timing and state live in the other projects, in plain C#. This is why they can be tested in a second and why tens of thousands of battles can run without graphics.

`third_party/SPICA` is in the public domain. Changes to its sources are listed in `third_party/README.md` and must be kept up to date there.

## Where the data goes

```
.3ds ──tools/extract──> romfs + code.bin ──Burroughs.Probe──> uscita/ ──viewer──> screen
                                                           │
                                      Burroughs.Formats reads them when needed
```

The viewer never opens the ROM. Game tables (`.tbb`), scripts (`.bf`) and texts (`.mbm`) are copied as they are and read by `Burroughs.Formats`. Models, textures and movies are converted. Some things are in the program rather than in the files: battle constants, enemy shapes, Domain layouts, zone names, the command table. The converter takes them from `code.bin` and writes them as text files.

**One door.** Whoever reads the converted data asks `GameFiles` (`ReadAllBytes`, `Exists`, `List`, `At`), never `File` directly. With a mod on, a file that the mod has takes the place of the game's, and nobody else has to know.

## Time

The game thinks in **thirty steps a second**. Classes with a `Step` or `Tick` method advance by one step and know nothing about frames. Scenes accumulate real time, run the steps that are due and blend between the last two, so movement is smooth at 60 frames while the rules stay the same.

Durations in the code are therefore in steps, not in seconds.

## Chance

`GameRandom` is the game's generator: same seed, same numbers. In battle **the order of the draws is part of the rule**. One draw more or less, even with no effect, shifts all those after it, and comparisons with the original fail. Do not move a call to `UpTo` or `Between` without repeating them.

## Scenes and state

```
Title ──New Game──> Event ──> Field <──> City
                                │
                                └── Battle (a child of Field, not a separate scene)
```

- `Director` runs scripts on top of any scene. It is used by `Event`, `Field`, `City` and, for battle scripts, by `BattleTale`.
- `EventStage` is what the scripts have put on stage; `EventView` draws it.
- `Playthrough` (in `Burroughs.Play`) is the playthrough: everything that lasts from one scene to the next. New Game and Load Game create a new one, and it counts as real (`Playing`, it can be saved) only after `Begin` or `Resume`. A scene opened by itself for a test never becomes real. `Story` and `Party` (in `viewer/Story.cs`) only say which one is being played.

| What | Saved |
|---|---|
| name, flags, quests, companions, party with HP, MP, experience and skills, bag, macca, App points, affinities | yes |
| opened chests and crystals, debt to Charon, defeats, difficulty, time played, booked encounter, position | yes |
| trip in progress, event after the battle, battle asked by a script | no: they last for one scene change |

`FlagSet` holds the flags and a version number that grows with every change. Whoever draws the map watches that number.

**The snapshot.** Before every encounter and every event the map puts the whole playthrough aside, as the game does (`0x00276488`). Those who lose and pay Charon go back to it, flags included (`Playthrough.Rewind`, `0x00285F14`), so a lost story battle can be attempted again.

`Story.Underway` says whether the story is being played or a scene is being tried alone. It is true if the playthrough has begun (`Playing`) or a flag is already raised.

## Adding something

1. Read the rule in the game's program and write down its address.
2. Write it in a project without Godot, with a test on made-up data.
3. If a new file is needed, have the converter prepare it, not the viewer.
4. Compare it with the original, from the same saved state. Say how it was verified.
5. Only then draw it in `viewer`.
