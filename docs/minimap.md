# The minimap (Mapper App)

The drawing of the place one is in, uncovered by walking. Rules in `Burroughs.Field/Mapper.cs`, table in `Burroughs.Formats/NaviTable.cs`, screen in `viewer/NaviView.cs` and
`viewer/Field.Navi.cs`, tests in `MapperTests.cs`. Tab, or pressing the left stick: large in the middle, then large zoomed out, then small again.

It is seen with App `0x76` and flag 1024 (`0x0039F678`). **It is uncovered anyway**, even before buying the App. On the screen it is where Pocky (the recompiled original, used as reference) puts it: `map` and `bigmap` in Scripts and recordings named here as `attrezzi/…`, `laboratorio/…` or `registri/…` are test tools kept outside this repository; they are cited to say how something was checked.
`config/hud_layouts.txt`, bottom left at half size or whole in the middle, without background, frame or zoom buttons. On the large one we put the name of the place back
at the top, which Pocky removes.

## The data

`map/all/MapNaviTable.tbb`, four tables:

| | Rows of | Contents |
|---|---|---|
| 0 | 20 bytes | the areas: map, area, **number**, brush, squares (of 500 units), heights (in hundreds), where the origin falls in the drawing |
| 1 | 20 bytes | what is drawn: map, area by number, mark, floor, flags after and until which, type, large and small clip, position |
| 2 | 16 bytes | squares that are uncovered only by standing inside a rectangle |
| 3 | 12 bytes | panels that cover until a mark has been uncovered; there are some only in map 23 |

The drawings are `tex/stex/automap/amNNN.cmp`, one per place with all the areas in it. Clips are numbered a thousand per texture: 9001 is the second of the tenth (`0x0024C3F8`).
Types: 0 the area, 1 the lines between one height and another, 2 the passages, 4 the rooms. Nobody draws 3.

## Rules read in the code

- **The squares**: 1000 units per side, in a row for each area in the order of the table (`0x002F5898`). At every step those under nine points around Flynn are uncovered, at 500 units, or 100,
  700, 300 depending on the brush (`0x00404BD0`, `0x0039F238`).
- **Drawing covers, it does not uncover** (`0x0039D2EC`): the game first lays down the squares still to be seen, invisible, and the drawing underneath does not get through. A square also covers the areas lower
  in the list. The drawing outside every square is seen at once.
- **Passages uncover** (`0x0028550C`, `0x002C86A8`): every point of `MapHaichiTable` has up to three pairs of area and mark, from byte `0xB`. Usually: the stairs, the area beyond, the stairs seen
  from there. Entering an area uncovers the area.
- **How large it is**: 0.024 pixels per unit. The small one is half.
- **Colors**: the area one is in `B4FF83`, the others white at 60%. Only the floor one is on is seen.
- **The arrow**: eight directions, and a cone for where the camera looks (`0x00231E38`).
- Two areas (`0x73` and `0x77`) have a mirrored drawing.

## Which floor one is on

An area with several heights has more than one number (`0x0049F924`). Two things say which, never the heights in the table, which the game does not read:

- **the landing point**: byte 3 of its row in `MapHaichiTable` (`Landing.Floor`; `0x001BDA20`, `0x001BF004`). 255 is none. Coming back from a battle, the earlier one stays (`+0x304`);
- **the ramps**: points of type `0x27` (`DoorwayKind.Storey`), in pairs, one per direction. Whoever crosses them goes to the floor written in place of the map (`0x001B9800`), and uncovers their marks. There are
  36 of them: Ueno 1/1 and the castle, 23/1–4.

If the number does not exist there, the first of the area counts (`0x0039C798`). Verified in Pocky in Ueno, in both directions (`altrove_pocky.py` with `PIANO=1`). Deducing the floor from the heights, as was done before, gave it reversed in 23/4.

Squares are marked only when Flynn is in his place: during an event the game does not do it (`0x002B89D4`).

## Browsing the floors

In the game the minimap has five touch buttons (clips 4021–4025, pressed 4026–4030, dimmed to half; drawing `0x0023239C`, touch `0x0039B864`): floor above, zoom in, back to where one is, zoom out, floor
below. Zoom in and zoom out are in the same place, one at a time; the arrows go off if there is nothing on that side. The list of floors (`0x0039CE04`) is those of which something has already been uncovered, from the highest; the
arrows go to the neighboring one (`0x0039AE80`). The browsed floor stays until one changes area or goes back. **On another floor Flynn's arrow and cone are not drawn** (`0x00399B50`). Naraku has nine, labyrinth 22 seven.

The drawing can be dragged (`0x0039B58C`): without limit, and it stays shifted while walking. Released while moving it slides on, each step half of the one before; if held still for three steps, it does not. Zooming out halves the shift too.

All this was seen in Pocky by touching the lower screen (`mappina_pocky.py`, `touch` rows): the buttons are there, and the drawing stays where it is left.

Here the buttons are on the large one, used with mouse or finger, in a strip on the right. In addition, ours: **d-pad up and down, or R and F** for the floors (`Mapper.Turn`, `NaviView.Turn`), and closing the large one goes back to one's own place.
"Last Map", "Next Map", "Last Point" and "Next Point", which are in the same sheet, are drawn by nobody: leftovers.

## On the world map

`0x00399F28`. The drawing is `tex/stex/mapnavi/big_map001`, `002` and `003`, in panels of 64 pixels, five by seven. Those a few pixels from Flynn are uncovered: 8 in Tokyo, 14 or more in the second
world, where in some parts one sees even farther. Places already visited are dots, and entering them uncovers them.

Flag 1321 is also needed, that of the first arrival. The name at the top is the district (`Quarters`, `0x002E0328`): `MapYukaTable`, table 0 type 6, rectangles per area, and table 2 for the names.
The first one that contains Flynn counts, with temples before districts; outside all of them the last one stays.

## The marks put on points

They are not in the table: the game adds them (`0x0039DB4C`, `0x0039DF14`, `0x0039B054`), at 0.024 pixels per unit from the origin of the area. `Mapper.Pin`, `Field.Pins`.

- **Relic spots** where one has searched at least once: clip 7015. 7055 from afar.
- **Gates of the random Domains** inside a place (type `0x2B`, there are three): 7015, from when one has knocked on them and if they are not closed for good (`0x001BB048`). The Shinjuku one loses it with flag 239.
- **Sentries that move**: 7013, where their current stage is (`0x002672A0`).

## What is ours, and what is missing

- **The panels of table 3**: here they cover like the squares. Read in the code, not seen.
- Here sentries always have the full mark; in the game it is half while they are hidden (`0x002F3EB8`).
- **Compared with Pocky** (`navi_da_pocky.py`, `mappina_pocky.py`: same place, same squares): drawing, colors, marks, arrow and cone are the same. The veil behind the large one is ours.
- The floors in Pocky were browsed by writing two fake ones into memory: the arrows, the middle button and Flynn's arrow disappearing are real; the drawing of another floor was not seen.

For tests: adding `su` or `giu` browses by one floor. `--mappina=tutta` uncovers the whole place, `--mappina=grande` opens it in the middle; together, `--mappina=tutta,grande`.

## Where the minimap fails, and the Domains

- **"Mapper Analysis Failed"**, in a red panel in place of the drawing (`0x0039BC48`; text at `0x00404CF0`, color at `0x0044CDD4`, clips 4376-4379 of `mapnavi`): in the three Tsukiji corridors 19-6, 19-7 and
  19-8 (`0x0039F6E0`), in the random Domains (`0x001B8ED8`), and in the two ruined worlds until the story explains them (`0x002891E0`). Without arrow or buttons. `Survey.Baffles`. Seen in Pocky in 19-6, 25-1,
  102-1 and in a random Domain; the same here. In the ruined world there is not even the name at the top.
- **The story Domains do have a minimap**: the drawing is under another place (`0x001B8748`, `Mapper.Host`): the first is 10-11, the second 4-6, and so on for the other nine.
  Compared with Pocky in the second, same point: same two pieces uncovered, same place.
- **"Activating..."** (`0x0039BF20`, `StageScan.Aside` and `Lights`): while the Gauntlet scans a place, in place of the minimap there is a black strip with the orange text, size 16 font, and nine small squares; two
  opposite pairs turn on the eight of the edge, one position every four steps. It comes in from the right in eight steps, and two steps after the dark begins it leaves to the left (motions 5 and 6 at `0x00404ACC`). Only with the App: without it, in
  Pocky the lower screen stays empty. Put next to Pocky in map 8: text and squares at the same point. Ours: whoever had the large one open does not have the dark veil over the scene.
- **Not visible**: on arriving in a random Domain the red panel comes in from the right in eight steps, from the first one in which the curtain opens (`0x001B8ED8`, `0x0039CB84`). Here the minimap stays hidden until the dark is halfway, that is, exactly for those eight steps.
- **Missing** a scan without the scene, where the panel lights up at step 20 (`0x001BD740`): when it happens has not been found.
