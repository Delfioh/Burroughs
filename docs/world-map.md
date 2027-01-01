# World map

Tokyo seen from above, and the other two worlds. Rules in `Burroughs.Field` (`Walker`, `FieldCamera`, `Token`, `Wanderers`), scene in `viewer/Field.World.cs` and
`viewer/WorldTokens.cs`, tests in `WorldTests.cs`. Made by reading the code, compared with Pocky (the recompiled original, used as reference) in Ikebukuro. Scripts and recordings named here as `attrezzi/…`, `laboratorio/…` or `registri/…` are test tools kept outside this repository; they are cited to say how something was checked.

In the game it has a loop of its own (`0x001D3D40`, 99 states) next to that of the dungeons. Here it is the same scene, `Field`: story, menu, battles, saves and
defeats are the same, and `Wide` says when step, framing, enemies and touchable points change.

## The data

| Map | Folder | Contents |
|---|---|---|
| 101 | `map/L001` | Tokyo: 74 panels, nine areas |
| 102 | `map/L002` | the desert: 43 panels, three areas |
| 103 | `map/L003` | the city in flames: 30 panels, one area |

- **Panels**: `LNNN_div.bcmdl` contains one per model. In Tokyo each area turns on only its own: nine grids of 8 by 10 in the program, from `0x00447088`, 80 bytes each
  (`0x00328440`). `WorldRegion.Lit` reads them, the converter merges the lit panels into one model per area (`GlbJoin`) and puts it in `uscita/luoghi/m101_01.glb`.
- **Things that move**: the files `LNNN_NN.bcanim` (clouds, water, poison, street lamps) become `m101_vivoN.glb`. How many there are is given by `0x00447078`; in Tokyo the game skips the fourth, the light
  of the tree.
- **Walls**: `a001_NN.col` is an area. Ten is walls for the camera only, nobody loads 99.
- **Air**: `SKYNNN.TBL`, always the row of area 1 (`0x001D4954`), whatever the area.
- **Tokens**: `map/all/lmap_pc`, `lmap_ene`, `lmap_boss`, `lmap_hune` (the boat). In `uscita/luoghi/sagome`.

`--solo mondo` redoes only this. With `--solo luoghi` all the places of Tokyo come out: about 190 areas and 750 MB.

## The rules

- **Step** (`0x002FB94C`): 35 units per step, in the exact direction of the stick. On stopping, still.
- **Camera** (`0x001D480C`, `0x0026617C`): eye 2800 above Flynn and 2000 behind, opening 40 degrees, L and R turn it by 3 degrees per step, B (or L and R together) brings it back north by 15 (`0x00264368`). Only the walls of file
  ten bring it closer; in one alley (x between −11724 and −10700, z between −11000 and −9900) not even those.
- **Replayed against Pocky** (`attrezzi/passi/mondo.py`): 24 random walks in all twelve areas, 6604 steps, body, eye and angle the same; the return north separately, step by step. Four things were wrong: L and R
  turned five times too fast (the 15 degrees belong to the return), B did nothing, a building in front lowered the eye (the game looks for it on the plane, at the height of the eye, `0x00266290`), and on poison one stopped for one step less.
- **Enemies** (`0x00266704`, `0x00264B14`, `0x003958A8`): on entering, four are born between 900 and 3000 from Flynn, then one every four seconds between 300 and 4000. They live from 5 to 15
  seconds. Every half second, with 30% probability, whoever is within sight sets off straight toward Flynn. Sight and speed grow by walking (from 600 to 1500, from 20 to 35) and start
  over after every battle; for the first two seconds they are blind. At 150 the fight starts (`0x0039658C`).
- **The enemies replayed against Pocky** (`attrezzi/nemici/mondo.py` and `passi -- nemici`): the state of the game is loaded at every step, one step is taken here and compared with the following one. In five areas 2395 steps are the same, including 16 births (point and duration), 234 steps of
  chase and five contacts out of five at the same step. The other 47 are not comparisons: the first step of the recordings in which the sight is set by hand, and the switch to battle after contact. Fixed: the limit of four, which the game writes but does not enforce (nobody raises the counter `+0x14`, `0x00232C64`; in Pocky the fifth is born, the real limit is sixteen); sight grows by 1 when walking **or** by 0.2 when standing still (it was 1.2 when walking);
  time passes before the decision, not after; while the token shakes on poison sight and speed do not grow; contact is checked at the end of the same step (`0x001D59C0`).
- **They tilt** (`0x003955FC`, was missing): when a building brings the eye almost straight down, the enemies rise up to 100 and bend up to 60 degrees toward the viewer. Flynn's token does not, and neither do the enemies placed by the story, which look the way written in their row (`0x003962B8`; in the rows of the world map that direction is always 0, so visibly nothing changes). In Pocky, quest 142: hidden at 118 from Flynn, pops up at 315, rises in ten steps, dashes at 148. With two enemies in range the closest wins (`0x0039658C`). Next to Pocky in area 8: the same.
- **Terrain** (`Terrain`; `MapYukaTable`, table 0, type 7): 181 rectangles in Tokyo and 48 in the city in flames. It gives the **backdrop** of encounters (`0x001D8EC8`): 0 `b001_06`, 1 `b001_04`, 2 `b005_29`, 3 `b001_05`, 4 and 9 `b005_31`,
  5 `b005_36`, 6 `b005_38`, 7 `b005_30`, 8 `b005_35`; where it says nothing, `b001_06` in Tokyo, `b005_36` in the desert, `b005_38` among the flames.
- **Poison** (`0x002D4EF4`, `0x00264E18`): on terrains 4 and 9, 47 rectangles, every 1500 units the token shakes for 15 steps and stays still for 17, camera included, 3% of HP is lost and 15% of the time one gets poisoned. It is a quarter of the streets
  of Shinjuku and Shibuya. Of type 1, the burning floor of the dungeons, there is none here.
- **Points**: those of `MapHaichiTable` count in all areas. The mark is given by `0x002EABF4`.

| Type | What it does |
|---|---|
| `2E` | one enters a place with A: the token shrinks, then the dark |
| `2F` `30` `31` `35` | with A a script starts: encounters, passages between two areas, whoever takes one elsewhere |
| `33` | the script starts by itself |
| `36` | points to search: old signboards ([field.md](field.md)) |
| `37` | the entrance of a random Domain ([field.md](field.md), Domains): A, then the question |
| `0A` | inside a place: one exits by walking into it (`0x001BA044`) |

- **Between two areas** one moves with a script of `l001.bf`: the token shrinks, flies in a straight line at 30 per step, lands on the other side and grows back. These are commands `0E9`, `0EA`, `0EB`
  and `0EC` (`0x001E2384`, `0x00310D00`, `0x002D1AE8`, `0x00317ED8`).

## The marks

`Landmark` (rules), `viewer/WorldTokens.cs` (drawing). The game makes them upright, turned only with the camera (`0x0025AB10`, `0x001E83FC`), after everything else and behind whatever covers them.

- **When**: at 1200 units those never seen, which appear all at once with sound `1FD`; at 2500 the others.
- **Still**: 200 above the point, up and down by 35; half size 120. Below, on the road, the tiled carpet (`lmap_scan`), 300.
- **When one can enter**: it grows to 168 and rises by 300 in 4 steps, and next to it "Enter (A)" unrolls in 6, with sound `1FF` (`0x0024F2E8`). On arriving in an area they are already in place (`0x00264900`).

Sizes, distances and heights were also read in the memory of Pocky (`attrezzi/segni_pocky.py`): the same.

## What covers what

The transparent pieces of all files are queued together, and this applies to every model of the game, not only here. The comparison is at `0x003F8910` (opaque ones at `0x003F8778`, subtractive and additive ones at `0x003F8834`, the queue is built at
`0x001116xx`), in this order: **layer, type, priority (only the 4 low bits: 20 counts as 4, 100 counts as 4), material number, distance**, farthest first. The material number (`+0x2D4`) is a counter that goes up when the file is loaded.

Here the animated files are loaded before the ground, in the order 4, 2, 1, 0: the numbers measured are 36, 37, 38, 39, and the ground from 44. This is why the water (priority 0) stays under the red woods, and the obstruction lights stay under the buildings, which do not write depth.
Sorting on the whole priority and then on the order of the pieces, as was done before, cut the woods north of Shinjuku in half with the water. In code `GlbWriter` (order within a file), `GlbScene.FixMaterials` and `GlbScene.Together` (across several files).

**The order within a file is created at extraction**: with an old `uscita` the previous one stays. Also measured in four areas: in two the numbers follow the order of the materials in the file, in two they do not (10/6 and 5/11, materials partly reused from the previous
area), and there the queue depends on how one gets there. This last thing is not present here.

## Who stands on the map

The green tokens are people (`MapNpcTable`, figure 19): the three closest to Flynn are seen, and within 200 one can talk to them. The model is small and the game enlarges it by 50 when creating it, looking only at the figure number (`0x001E3768`).
Whoever is close enough to talk has the "Talk" sign above, already open, 500 higher and shifted by 360 (`0x001E8F34`, `WorldTokens.Hail`); while a script runs it is not visible. In dungeons the game always turns that sign off (`0x001D3444`).

## Trying it

- `Field.tscn -- --mappa=101 --zona=4 --da=-16452,113,-1100 --percorso="a:1,-:60"`: in front of Shinjuku station, one enters.
- `--zona=6 --da=-6500,-100,10630 --percorso="a:1,leggi:500"`: the passage over the sea.
- Pilot: `luogo N` goes to map N, from outside or inside; `evento l001_06to06a` looks for that point. The script `mondo.txt` starts from a game saved on the map: it enters Shinjuku, exits,
  fights on the street. It succeeded.
- From the landing point of each area one can walk to the places in it: verified with `Footpaths` in eight areas (the ninth has no landing point).

## The first arrival

`Field.Sight.cs`, from state `0x39` of `0x001D3D40`. The first time in area 1 (flag 1321 off; `e069` takes one there) Flynn is placed at (−565, 0, −4709), the Gauntlet opens a sign over him
(`lmap_fast`, 50 times larger, sounds at steps 2, 45, 156 and 240) and `scr_lmap1st` shows the "Searching..." window (`022`, `023`: [events.md](events.md)). Once the sign is over there is a wait of 90 steps, the name
of the area appears, and after another 30 one walks.

## Read and left out

- **The boat**: `lmap_hune` is loaded in every arrival state (`+0xD8`) and freed on exit; nobody ever shows it. It is a leftover.
- **The view from above** (`+0xB`, `0x002FB7A0`, states `3B`–`4C`): Flynn rises and area 99 is seen, the whole of Tokyo. It starts only from a door of type `3C`, and there is none in the table.
- **Who starts the encounter**: states `5F` and `60` pass only the number of the encounter; it is an even roll, as here.

## What is missing

| What | Note |
|---|---|
| comparison with Pocky | done in Ikebukuro: scene, marks, carpets, sign, minimap. Step and camera replayed in all areas. The colors of the desert and of the city in flames, and the flight between two areas, were not looked at |
| the story | to get there by playing, the flags after 50 are needed |
