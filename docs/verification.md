# Verification

How a behavior is worked out, and how it is checked against the original. Names of variables and options are still in Italian in the code.

## The reference

The reference is **Pocky**, a static recompilation of the original program that runs on PC and Android. It executes the original code, so what it does is what the game does, apart from the graphics chip, which it imitates. It adds a log of battle functions, script commands and sounds, and it can start from a saved state, press keys from a list and write bytes in memory. From the same state with the same keys it always repeats the same playthrough, to the frame.

The tools used for the comparisons, the saved states and the logs contain memory or data of the game, so they are not in this repository.

All addresses in the code and in these guides are for the **USA version, 1.0**. `code.bin`, already decompressed, is loaded at `0x100000`: the instruction at address A is at byte A − 0x100000. It is 3,633,152 bytes long, and the `romfs` has 20,126 files.

## From the program to the code

1. **Read** the function in the original, and write its address in the comment next to the rule.
2. **Measure** in the reference what cannot be read, and say so.
3. If it can be neither read nor measured, leave the gap and write it in [status.md](status.md).

A disassembler is enough: the program is ARM code with no protection. Useful fixed points:

| Address | What |
|---|---|
| `0x435D90` | pointer to the battle, zero outside. Fighters: pointer at `+0x1FC0`, 648 bytes each; HP `+0x1B4`, maximum `+0x1B6`, ailments `+0x1C6`, resistances `+0x1F2` |
| `0x435E48`, `0x4651C0` | the two seeds: battle and map. At startup they come from the clock |
| `0x447600` | pointer to the map manager: 32 enemies of 384 bytes from `+0x34`; position `+0x20`, encounter `+0x70`, state `+0x84`, wait `+0xA4` |
| `0x447E88` | pointer to Flynn on foot, position at `+0x1C` |
| `0x49F91C` | zone data; from `+0x2F8`, where Flynn reappears after a battle |
| `0x8291C00` | the save block; story flags at `+0xB9A4`, quests from `+0xBBA4` (4 bytes each), active quest at `+0xC1E4` |
| `0x306038` | table of the script commands: address and number of arguments, 8 bytes per command |

`0x2C0BCC(n)` gives a number from 0 to n **included** (`GameRandom.UpTo`).

## Comparing

- **Battle rules.** The reference plays and logs each action: state before, seed, result. Each action is then redone with `BattleRules` from the same state and seed. 12,941 out of 12,943 give the same result.
- **Movement and enemies on the map.** Positions are logged at every step and replayed.
- **Scenes.** Both write one line for each script command with the step at which it happens (`--traccia=1` here), and the two lists are compared. Loading times and movies are not counted as differences.
- **Pictures.** The same moment is photographed in both (`--foto=` here) and the two pictures are put side by side. Since there is one screen here, they are compared with the upper screen; for what is on the lower one, contents, timing, keys and sounds count, not the position.

A comparison is worth as much as the cases it covers. When reporting one, say how many cases, which ones and what is left out, and keep apart what was **read**, what was **measured** and what was judged **by eye**.

## Checking without the original

```
dotnet test Burroughs.Tests
```

needs no game files. With converted data, the viewer can also play by itself: see *The automatic player* and *Automatic tours* in [viewer.md](viewer.md). `coverage` says which lines have never run, adding up as many runs as wanted.

Before closing a change: tests passing, no warnings, the viewer builds, and the guide that it touches is updated in the same commit.

## Two tables worth knowing

**The Sort window** is a single one (`0x0029E63C`, state at `0x0043DD20`); whoever opens it passes the entries with `0x0029E5C8`. The numbers are rows of `camp/SortMenuTable.tbb`.

| From | Criteria |
|---|---|
| `0x0022FBC0`, shops | buying 28, 7, 3, 12, 16, and 15 for swords, guns and bullets; selling 12, 7, 16, 15 |
| `0x0017FE9C` | 1, 2, 49, 3; elsewhere 1, 2, 7, 3 |
| `0x0018844C`, equipment | swords (5) and guns (6) 6, 17, 18, 3; bullets (7) 6, 31, 19, 3; head (8) and legs (10) 4, 36–40, 3; body (9) 4, 50, 3; accessories (11) 51, 3 |
| `0x0018A2E0`, Skill (1) | 11, 32, 13, 15, 17, 3 |
| `0x001AFB08`, quests | 34, 33, 24, 25, 26 |
| `0x001CA648`, Status | 1, 33, 3 (list 21, the DNA page, other players' data, not done); 1, 8, 2, 3 (list 22, History) |
| `0x0026D910`, Stock (list 0) | 2, 1, 4, 5, 31, 3 |
| `0x00329404` | 33, 21, 22, 3 |
| `0x0032CB08`, skills (2), screen not identified | 11, 14, 15, 17, 3 |
| `0x0033138C`, Item | Expendable (3) 12, 16, 3; Valuable (4) 33, 16, 3 |
| `0x003A8670`, `0x003A9AD8`, `0x003AC0F8` | 1, 2, 7, 3; 1, 2, 4, 5, 3; 11, 7, 15, 17, 3 |

**The keys of every screen** are in `camp/ButtonHelpTable.tbb`. The first table has 238 rows of 16 bytes: six 16-bit numbers for **L, R, Y, X, B, A** (the order is given by the small table at `0x00402550`), then at +12 a mark for a strip without background. The second has 82 labels, each with its piece in `tex/buttonhelp`. `0x002B8B78` sets the row and is called in 303 places, so the caller tells which screen it belongs to. This is a good way to find functions that are still missing here.
