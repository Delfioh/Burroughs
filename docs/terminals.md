# Terminals

From one terminal you go to another already seen. Rules in `Burroughs.Events/Terminal.cs` (tests in `TerminalTests.cs`), scene in `viewer/TerminalScene.cs`.
In the game it is scene 0x15: start `0x001DAFBC`, everything else `0x001D98C4`.

"Pocky" in this guide is the recompiled original, used as reference.

## Where it is reached from

- **From the town**: the "Terminal" entry of the square, when flag 89 is set. It is always number 0, Mikado (`0x001F5E18`).
- **From a map**: a point of type 8 in `MapHaichiTable`, with A. The terminal number is where the other points have the destination map. Almost all wait for a flag
  (`DoorwayRule`); the one of Sky, at the bottom of Naraku (map 10, area 8), does not.

The twenty terminals are not in a file but in the program, at `0x00432CF8`, 36 bytes each: map (above 200 it is a town screen), area, landing point, world, model
of the room, name, greeting. The converter writes them into `uscita/terminali/terminali.txt`.

## Rules read in the code

- **Seen**: opening one marks it (`0x00263734`), and that is what ends up in the save. 10 and 12 are always open, 11 from flag 631.
- **Where one can go** (`0x002FBFCC`): same world (0 Mikado and Tokyo, 1 Blasted, 2 Infernal), already seen, not the one one is in. Mikado does not need to have been seen.
- **When one cannot go** (`0x001D9D9C`): the entry stays, grayed out, and Burroughs says there is an error.

  | Toward | Closed if |
  |---|---|
  | Mikado | 1640 without 471; or 611; or one of 315, 416, 442, without 396 or 472 |
  | Lucifer Palace | 500 or 481 |
  | Purgatorium | 499 or 472 |

- **The phrases** are procedures of `tmnl_scr.bf`, called by position: from 1 to 20 the greeting of each one, 23 departing, 24 arrived, 25 the error, 26 there is nowhere to go.
- **The journey**: 383 steps, which can be skipped after the first 6 with X, B or down (`0x001DA5E4`; not with A); then dark in 20 and the arrival, 135 steps. Whoever skips gets the dark in 10 and finds the room still, with Flynn settling.
- **Flynn** (`0x001D9A3C`): standing on the platform, dressed as he is. Animation 0 when still, 0x13 leaving (from step 20), 0x1A arriving; he disappears at step 324. Arrival sounds: 1FC at step 90, 0A9 at 123.
- **The list** opens after the greeting (`0x001DA268`) and closes only in the dark at the end of the journey (`0x001DA7C0`): the chosen entry stays, green, with its help below. At the bottom Exit and OK while choosing, Skip while traveling (rows `A6` and `57` of `ButtonHelpTable`). After a refusal it is still the same one, it does not reopen. While Burroughs speaks the help gives way to her window (ours).
- **The room** has three animations, one per camera: journey, arrival, still (`0x00263BB4`). Bones and materials change together.
- **The light**: on arrival the room is at 60%, and between steps 60 and 100 it rises to full (`0x001DABE4`, `0x0026389C`; `Terminal.Light`). The game also raises the back light along with it, but only Flynn takes it, and he is not there yet. Whoever skipped the journey finds it already high.
- **Once arrived** one can leave again at once. On exiting one re-enters where the last one reached is, even if it is the starting one.

## Trying it

- `--terminale=N --visti=1,4,5` on `Terminal.tscn`, with the usual `--tasti`, `--passo` and `--foto`.
- Pilot: `viaggia N`, from the town or from a map. Done in a resumed playthrough: Mikado → Sky → on foot to the terminal → Mikado, zero errors.
- **Compared with Pocky**, button by button: sounds, timings, camera tilt, Flynn, colors of the room.

## Ours, or missing

| What | Why |
|---|---|
| the position of the list | in the game it is on the lower screen, here on the left under the name bar, so as not to cover Flynn. Look, rows and timings are the game's (`0x0029E63C`, third mode: `0x001A2704`); the small scroll bar is missing, needed beyond ten places |
| the color of the dark | black, inferred: the function does not say the color, it was not followed |
| places not extracted | they are treated as closed, so that one does not leave for a map that is not there. Today this applies to all of Tokyo |
| Burroughs's gestures during journey and arrival, and the menu voices | not done: she is seen only when speaking |
| closing the game while leaving the terminal | one time in five the engine reported materials not freed, with the game already shut down |
| flag 1125 | on opening the game clears it; we do not, and it is not known who looks at it |

## How an EPL is made

Read in the code (`0x002A51DC`); those placed on the maps are in [field.md](field.md). At the head the position, rotation and size of the root; at `+0x80` how many nodes, at `+0x88` where they start, 192 bytes each. Of each node: size at `+0x20`,
position at `+0x40`, rotation at `+0x50`, scale at `+0x60`, the step at which it starts at `+0x80`, the data at `+0x90` (or, with bit 2 of `+0x98`, its own data and the image of the node written at `+0x94`), the name at `+0x9C`.
The data start with version, **kind** (`+4`) and **variant** (`+0xC`). For each kind the program has seventeen functions, table at `0x00464110`, 68 bytes each: the first creates it, the second counts the steps, the fourth draws it.

Name, type and position of each field are given by Atlus's effect editor, left inside the program: one table per kind, from `0x0044FEB0` to `0x0045E390`. Color, size and transparency always have the same shape, with at most two stages in between
(`FlashTint`, `FlashSpan`; `0x002698F4`, `0x00269768`).

## The four flashes

`FLASH01` at step 180 of the journey, `FLASH02` at 319, `FLASH03` at 90 of the arrival and `FLASH04` at 123, all at (0, 100, 0) (`0x003FF000`, `Terminal.Strikes`). `FlashFile` and `Flash` read them, `Flashes` draws them. **The converter must be run again: `--solo terminali`** (`terminali/lampi`).

| Kind | Name in the editor | What it does | Read at |
|---|---|---|---|
| 1 | `P-SMOKE` (variant 1), `P-SPARK` (2) | particles: smoke rises, sparks fly from a point and fall (`Plume`) | `0x002DD100`, `0x002DDA20` |
| 5 | `F-MULTI` (2) | a disc of color in the middle of the screen, solid at the center and transparent at the edge, which widens | `0x002C7090`, `0x001F6704` |
| 7 | `T-BOARD` (1) | a flat image that grows and turns | `0x001F72D0` |
| 10 | `S-RADI` (1), `S-RAD_T` (4), `S-SPK_T` (5) | rays around a center: without image, with image, detached from the center | `0x00313AAC`, `0x0031FAB0`, `0x00319BBC` |
| 12 | `R-NOMAL` (1), `R-TRACK` (2) | rings that open while slowing down, or close; `R-TRACK`, if it opens, with one tip per wedge stretching toward the center | `0x00303AC8`, `0x002F9914`, `0x0030EFB0` |
| 1 and 15 | `P-SPHRE` (variant 4), `K-SPHRE` (15, 4) | particles going round on a growing sphere; the latter drag behind them a ribbon of eight rings with a drop-shaped head, and an effect inside the head (`Wake`) | `0x002E5C18`, `0x0030F244` |
| 13 | `D-BUG` (3) | jolts snaking on randomly placed circles | `0x00304164` |
| 16 | `N-SPHRE` (3) | bands with a scrolling image, on a widening sphere; they fade at the edges and at the two ends | `0x00305AD8`, `0x00326BCC` |

**Compared with Pocky**, step by step, in the Sky → Mikado journey: size, colors and timings match.

- **The image**: rays and bands discard the number written in the file and always use their own (`0x002D1674`): `be_0019` for `S-RAD_T`, `be_0020` for `S-SPK_T`, `be_0021` for `N-SPHRE`. The image of the bands repeats.
- **Whatever turns** (`+0x68` of the node): with bit `0x20` the figure ignores its rotation and shows its face to the viewer (`0x0025CB28`); with `0x40` it turns only around, keeping its own (not present in the four flashes, not done).
- **The lens** of the journey camera changes (from 0.74-0.99 to 0.265 rad): `FilmedScene.Opening` follows it. The dome panels open on the dots because the image is **enlarged** (`MaterialTexCoordScale`): the converter used to skip it, and in the whole game only the terminal and `area_next` use it.

- **The offset of the whole flash** is in the first three numbers of the file (0, 4 and 8): in the second and third it is (5, 20, −15).
- **The size of the image counts**: boards and particles are as large as the file says times the side of the image divided by 32 (`0x001F7768`, `0x002DE554`, `0x002DE608`); with `be_0003`, 64 wide, twice as large.
- **What covers what**: the order is that of the file. Every figure has a `Z TEST` (editor name; boards `+0x94`, rays `+0x56`, rings `+0x3C`, jolts `+0x5C`, bands `+0xB9`, particles `+0xC0`): on, whatever is in front covers it; off, it is seen
  through everything (`0x002C5F7C`, `0x002DF3CC`). None of them covers the others. **On the maps** the smoke effects all have it off, and yet in Pocky the walls cover them (measured in 3/2, by moving the source behind the wall): the flag is not looked at there, and why has not been found.
- **The trails of `K-SPHRE`** measured in memory (frames 902–904 of the journey): center, vertices and colors equal to the thousandth. A tiny difference remains in the rate at which the head grows.
Inferred: the twenty-five smoke images change one per step (in the file the duration is zero), and the rays of `S-RADI`, every other one, are fainter.
