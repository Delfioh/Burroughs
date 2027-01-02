# On foot

The rules are in `Burroughs.Field`, the scene is `viewer/Field.tscn`. The world map is the same scene with other rules: [world-map.md](world-map.md). Game units: a hundred is about a meter.

"Pocky" in this guide means the recompiled original, used as a reference to compare against. Scripts and recordings named here as `attrezzi/…`, `laboratorio/…` or `registri/…` are test tools kept outside this repository; they are cited to say how something was checked.

| Type | Job |
|---|---|
| `FloorTable` | what the floor is made of, for the footstep sounds: the area (`MapSystemTable`, table 3), and the boxes that are exceptions (`MapYukaTable`, table 3) |
| `Ground`, `GroundFace` | collisions: pushes out of walls and floors, says whether a wall blocks the view |
| `Walker` | the one who walks, and the sword swing |
| `FieldCamera` | the dungeon camera |
| `Prowlers`, `Prowler` | the roaming enemies |
| `Doorways`, `Passage` | what is being touched, and the move that goes through. Events trigger from whichever side you come, everything else only if you look at it (`0x002E00F0`) |
| `Hoard`, `Finding` | chests and crystals, and the move that picks them up |
| `ScanShot` | the camera shot of the Gauntlet scanning a new place |
| `Maze` (in Formats) | the floor plans of the Domains |

## Footstep and camera

- The body moves 20 units per step, at once and with no inertia. The figure follows it by a third at a time, and that is where the smoothness comes from. There are thirty-two
  directions. Pushing the stick halfway does not make Flynn walk slowly.
- Angles are in degrees, 0 toward +Z and 90 toward +X, and `Turn.Between` throws away the decimals: the game does the same.
- Among the walls of an area there are horizontal quads, with the normal pointing up: the game skips them while loading (`0x001C2240`, normal over 0.9). Keeping
  them meant a floor plane with no bounds: in Ueno Flynn walked in mid-air. Walls made of triangles are not filtered this way.
- Some oddities are intentional, and the comment says so: the first step does not record the angle, and the last edge crossed wins over the tighter one.

- **Buttons** (`0x002D1DA0`): L and R turn. B, or L and R together, put the camera back behind Flynn, 12 degrees per step, and from more than 100 it starts at 45 already. D-pad right and
  left switch among the three distances (`FieldView.Dungeons`), instantly. Just after arriving or just after the camera is put back, it ignores input for three steps.
- **On stairs** the eye follows the slope: `Ground.Rise` says how much higher the slanted plane is back there, and the eye gets there by 20 per step while staying at the same distance (`0x0021AFF4`, `0x002773EC`).
  Whether you are on it is decided by the body, not by the figure that follows (`0x0028075C`). The height is taken at the end of the camera's pass, before the step (`0x002D27E8`). While jumping a gap it keeps the previous one.
  Footsteps and camera were replayed against Pocky in **158 areas out of 160** (`attrezzi/passi/zone.py`): 307 random walks out of 316 matched to the end, 101,498 steps. The other nine: eight start while Flynn raises the Gauntlet or inside a scene
  (1/2, 16/1, 20/4, 23/1), one crosses a passer-by that the test harness does not load (2/7). Only 5/99 and 17/99 are left out, because they have no floor. In addition, the twelve areas of the [world map](world-map.md).
- **The camera of a place** (`PlaceView`, `0x002D27F8`): four arenas, 25/3, 26/1, 27/1 and 28/1, have only one, from far and above (700 and 50 degrees of opening; 550 and 55 in the last one).
  There the D-pad changes nothing, walls do not bring the eye closer, and its height comes from a formula for each arena, depending on where Flynn is and which way it looks (`0x001F82AC`). In 10/8 the second distance is a bit lower.
- **The boxes around standing objects** start from the front side: at a corner, the first side that pushes decides where you end up.
  The same floor plane stops you, with a margin of 28.

## Floor zones

`FloorZones` reads `MapYukaTable`, table 0: boxes with width, depth, slope and rotation, five above the floor (`0x00277F9C`). The first one touched by a sphere of 45 around the feet counts (`0x0028075C`).

| Type | How many | What it does |
|---|---|---|
| 3 | 198 | the slope that the camera follows |
| 8 | 1324 | how dark it is for the figures, from −2 to 2: `FigureLights.Under`, a fifth of the way per step (`0x001E38F8`) |
| 1 | 85 | burns: see below |
| 2 | 24 | a snare: see below |
| 4 | 294 | numbers the floor of map 22, for its floating blocks: see below |
| 6, 7 | 180, 229 | world map only |

Measured in Pocky at Naraku 2: the nine boxes point by point, the eye at the top and at the bottom of the stairs, the colors of the three lights step by step.

### The floating blocks of map 22

`Isles` (`MapYukaTable`, table 1, 285 rows; `0x001E2C94`, set up by `0x002F3FC4`). The ground of that map is invisible and is always there. What you see are the blocks, which pop up in front of
Flynn and disappear behind him. Each block says from which numbered boxes it can be seen, at most eight. When Flynn steps on one, a neighbor closer than 300 is there at once. The others wait one step for every
hundred of distance, rise in 16 steps with a sound (265) and, once left, vanish in another 16. On entering an area, the blocks around the landing are already there. There are two models, landing and stairs (`m022_blk01` and `02`,
animations 00, 01, 02), in nine copies and three: a block that finds no free copy waits. Data converted by an older version must be converted again (`--solo luoghi`): without it you walk on nothing and the viewer says so. Read and
tested by us; not seen in Pocky.

### Floors that hurt

- **Burning** (`Scorch`, `Ordeal`, `0x001FB03C`, `0x00272A4C`): you pay as soon as you set foot on it and then every 500 units walked; outside, the count runs down as you walk. Flynn and the three in the party lose 3% of max
  HP, at least one point and never the last one (`0x0027F40C`), and with 15% chance they get poisoned unless they null, reflect or drain poison (`0x0027F228`). In 5/9 you pay every 1500 units, 5%, with 5% poison.
  Flynn stops for 11 steps. Footsteps on it sound like material 4. There are such pools in Naraku 4, in map 12 and in map 4.
- **Snares** (`0x00272754`): invisible until you walk over one, then red hands (`map/unit/u006`) hold Flynn for 120 steps. Each step with the stick tilted removes 2, each button pressed removes 3. The stick pushed straight up does not count:
  this is a bug of the original, kept. Meanwhile the enemies move and reach him. A snare that has fired does not fire again until the crystals of its map regrow (`0x001FC270`), and the save remembers it.
  The game remembers it by number and not by map, so it may disarm one elsewhere: this is kept too.
- **Poison** (`Playthrough.Ache`, `0x002565B0`): a poisoned character loses 5% every 1000 units, 3000 on the world map, and does not die. The screen shakes for 15 steps.

- **The two counters** start from 100 (burns) and 1000 (poison) every time you return to the map from another screen (`0x001D2B14`, row 8 of the mode table at `0x00446E00`): when loading, at the end of a battle, when leaving a town, a terminal, a shop or a room. Changing area, closing the menu and after a scene that plays on the map do not reset them. Seen in Pocky one by one; a bar was not seen (in our save states the door is closed).
  In this engine it is `Playthrough.Afoot`.
- **A character who burns or gets caught returns with the body where the figure is** (`0x00272A78`, `0x002727AC`): otherwise it would slide forward by about twenty more units. `Walker.Halt`.

Compared with Pocky step by step (`attrezzi/pericoli_pocky.py`): four burns in a row in 4/2 on the same steps and at the same points to the hundredth, the snare of 1/5 with the stick and the buttons. The first poison pain, after 1000 units, was checked only against the rule in the tests. The slow pool of 5/9 (1500) matched too: third burn at the same point. Not compared: the
poison caught from burning, and the world map. Of the buttons that free you from the snare, the game looks at four (numbers 0, 1, 9 and 10 of `0x002BFFBC`); we look at all the mapped ones.

## Roaming enemies

Every point of the area has its own enemy, hidden until Flynn is at the right distance. It pops out, wanders and looks around. If it sees Flynn it chases him
in one of three ways, depending on its shape, one at a time, with at most one change. After twelve seconds with nothing new it goes back in.

`Prowlers.Touch` says whom you fight and who starts (`Opening`): the party if it hits with the sword, the enemies if they come from behind, otherwise it is rolled. Enemies
placed by the story are `Sentry`: they stand still (or hunt, if `Watches`), with their own encounter. `Prowlers.Post` places them before the others (`0x001F9290`): one that has Flynn
closer than 200 starts hidden and pops out when he moves away. So a player who loses, pays Charon and reappears next to the sentry does not start again at once: the sentry
is not there, comes back as soon as you move, and getting closer than 60 starts the fight again. Read in the code and seen in Pocky with Orthrus. An enemy that chases and gives up goes back in with the
same encounter and waits 240 steps (`0x0020AED8`).

**Replayed step by step** (`attrezzi/nemici/angolo.py` and `prova.sh`): 7634 Pocky steps with an enemy set to hunt behind a wall: chasing, going around the corner, cutting off the path, charging, giving up.
Then 822 steps of ambushes (`MODO=99`): 363 of leaping, 235 of popping out, 170 of rallied enemies. All equal, apart from the steps where memory was written by hand. Five rules that are easy to get wrong:
- an enemy that **cuts off the path** aims at where Flynn will be only if Flynn is moving (real speed, 20 or 0, at `+0x20` of the manager); if he stands still, it goes straight at him;
- in a curve it slows down when turning to **both** sides (`0x0027F150` is an absolute value);
- an enemy **rallied** by an alarm (`+0x13D`, `Prowler.Rallied`) does not give up because it is far from home, does not look for the corner when a wall is in the way, starts running at once and goes from one to four faster (`0x00209E54`);
- an enemy that **leaps or pops out** has as its home the point it comes out of (`0x001F9258`, `0x001F90B0`);
- a rallied enemy takes its place according to the angle the camera has **on that step**, not the one from when the alarm fired.

The story decides which groups roam an area: `EncounterArea.Choose` takes the first row whose flag is set and whose
off flag is still clear (`0x002BA9D8`). After the row come 24 lists that the game would take in turn (`0x002C0C74`), but they are empty in all 330: nothing to rebuild.

The sentries of a quest (`Sentry.Mission`) each have their own flag, from 784 on, which is set by beating them and cleared when the quest changes (`0x001F9880`, `0x002741CC`).
They can have a script that starts on contact, before the battle, and one for after (`Ahead`, `Afterwards`, `0x002D2B2C`): the first one can ask for another battle in
place of theirs. This is how the seven corpses of Shinjuku are counted (quest 210, `e710_01`): the last one brings encounter 23, and then `e094`. Quest N has script 500 + N.

**Sentries taking turns** (`Sentry.Shifts`, byte 10 = 2: the eight of quest 129, in Naraku). Only one is around, the one nearest to Flynn (`0x00253DE0`); a hidden one counts 300 more. If another becomes closer,
the one outside vanishes in 15 steps and the other takes over. They do not go back in after twelve seconds, they see you even when not in view, and they chase without tiring and with no distance limit. Read in the code; covered by a test, not seen in Pocky.

### Ambushes

`Ambush` and `Ambushes` (`MapEnemyTable`, tables 2, 3 and 4: 147 rows in 27 maps). On entering an area a random roll decides which ones are there: almost always a hundred out of a hundred while their flag is off, then twenty or thirty.

| Type | When | What happens |
|---|---|---|
| `Alarm` (table 2, `0x002D29F4`) | you set foot in a box | all the ordinary enemies of the area notice Flynn. One that is out and sees him starts off (`0x0020C56C`); a hidden one pops out if it is within 1500, otherwise it appears around him, in a fan (`0x002DFAD4`) |
| `Burst` (table 3, `0x001F9020`) | you cross a line, in the right direction | one pops out at a written point, in twenty steps, and stays on guard (`0x0020CCC8`) |
| `Leap` (table 4, `0x001F90E4`) | you set foot in a box | one jumps down from one point to another, usually in twenty steps, and chases (`0x0020C974`). It uses animation 3 of the models |

A hidden enemy to move is always needed: if there is none, the ambush is lost. Sentries do not respond. In the game the ambushes still pending stay in the save; here, loading rolls them again.
An enemy that is summoned and finds no place goes back to being hidden here; in the game it stays among the idle ones with no figure.

**The Fiends** (`Playthrough.Haunt`, `0x0026FD14`). Seven demons that almost nobody meets: David, Trumpeter, the Horsemen and others. When a save is opened, each is rolled on its own,
one in 256, and its flag makes the script `msNN_majin` appear in a place; it warns twice and then fights (encounters 391-397). Whether you say yes or no, afterwards it is gone.
The one of the place where you saved is not rolled again. Maps 14, 3-8, 5-6, 7, 8, 12 and 13; the last one needs flag `0x648`. The flag after its own (`0x571`…) would keep it away forever, but we have not
found anything that sets it. The automatic player was made to meet them with the flag set by hand; not seen in Pocky.

**Empty areas** (table 1, `0x0021BFEC`): between two story flags, in 26 areas no ordinary enemy roams. Naraku, from flag 396 on, is one of these.

## People

`MapNpcTable`: who is there, between which flags, and what they say (`MapPerson`). One with a route (table 1) walks it at 4 units per step and, at the end, reappears
at the start (`Passerby`, `0x0021E128`). Flynn does not walk through people: he stays 70 away from a standing one and 50 from a walking one. With A you talk to the nearest one within 90, if you face them
(70 degrees on each side); on the world map it is enough to be within 200 (`0x001D3410`, `0x001FA75C`). The procedure is always in the script of the place, even if it is named like an
event: `e094_03` exists in `m001` and in `e094`, and the game uses the first. While someone talks the others disappear and the camera faces them, at 400 (`0x002712D4`).
Walkers' footsteps have three pairs of sounds, depending on distance (`226`-`22B`, `0x00274FF0`).

**Who is visible** (`Passerby.Seen`, `0x00274A08`): those within 50 degrees of where the camera looks; on the world map only the three nearest to Flynn. Those right against the camera (less than 85 horizontally, less than 250 below it; 130 for
figures 5 and 6, which are shorter) are not drawn, otherwise they would cover everything. With a script's fixed camera (`0D1`, mode 3) only props 16, 17 and 22 remain. Those not drawn still walk and can be heard. We replayed 13 passer-by routes
recorded in Pocky (`attrezzi/gente`, 15 people in six places): position and facing match on every step but one, a rounding difference; who is visible matches everywhere except on four steps with the angle right on the edge.
Nothing in the program raises the counter at `+0x34`, which above 15 would stop them.

## Passages

| Type | How you get through |
|---|---|
| border between areas | walking into it |
| door | A |
| crawlway, drop down | D-pad down, then A |
| ledge to climb | D-pad up, then A |
| the great gate of Naraku | A, goes back to town |
| exit of a place (`0A`) | walking into it, you end up on the world map |
| point of an event | walking on it, or with A if it has to be inspected |
| gates and barrier of a Domain | A, then a question |
| ramp between two floors (`27`) | walking into it: only the floor of the [minimap](minimap.md) changes |
| edge of a dream (`29`) | walking into it: a voice calls Flynn back |

A border counts when you cross it in its direction, wherever you look (`0x00281248`); for the others you must also look at it.

**Darkness**: it grows and fades by 16 out of 255 per step (`*(0x447A78)+0x34`, switched on by `0x00273A98`). From the A button it starts at step 2 for a door, 12 when climbing, 22 in a crawlway, 54 when falling into another area. After a door or a border
you are free at once, and the light comes back while you walk.

**If you already have ninety-nine**: an item from chests, lockers and fallen bodies with a random draw still comes out, but it stays there, and you are told so (`scr_takara_over`, `0x0021E888`, `0x001BC190`). The chest stays open. What you pick up goes through the bag of the playthrough, which marks it for the quests waiting for it (`0x00295CBC`).

**Cut content**: four doors that led from the ruined Tokyo and the infernal one back into Domains 6, 7, 9 and 10 (`02702001`, `02802001`, `03303001`, `03402001`) have no row that turns them on, so they never exist. The three scenes written in the program for
when they are no longer needed (`e522_01`, `e523_05`, `e528_02`; `0x001BEB94`, `0x001BDC08`) are silent with them. `scr_fuusa_0` and `scr_fuusa_1` also wait for table 5 of `MapHaichiTable`, which is empty.

**Sounds of passing and picking up**: when walking on foot into another area (`Along` doors, up and down, and Mikado's 13, `0x2A`) the floor you leave sounds one last time on the black screen, `207` `20C` `211` `216` `225` depending on the material (`0x00316E44`).
The barrier of a Domain plays `0BC` when crossed in either direction, `184` if the one holding it up is behind it (`0x001BC6C0`, `0x001BC714`). Picking up something plays `16D` and the rustle of clothes, then the lid `0A7` if it is a chest or a locker
(`0x00270D50`, `0x00270DDC`). `184` is also played when you touch a sentry, before its script; an encounter asked by a script starts silently (`0x001BB460`).

**Sounds and dust**: jumping or falling makes you hear the floor you leave (`21B` + 2 × material), the one you land on (`21C` + 2 × material), the voice (`23C`–`23F`) and the clothes, which depend on what Flynn is wearing (`0x0027FF10`,
table 1 of `MapSystemTable`). Dust (`Dust`, drawn by `Smoke`) is one puff per foot when running and nine on landing (`0x001F9008`, `0x0027FD54`).

**The weapon** (`0x002C8C90`, state 3 of Flynn; `Swing`): 27 steps for all, and from step 17 you can move. There are four, and the weapon you carry decides which one you get. The sword is measured in Pocky, frame by frame; the other three are
read in the code, with the same offsets.

| Weapon | Move | Advances | Cuts | Repeats from | Sounds | Shakes |
|---|---|---|---|---|---|---|
| 0 sword | 4 | 51 | 8–11 | 24 | `1F0`, `22C`–`22E` | 4 steps, 8 |
| 1 energy blade | 22 | 46 | 6–9 | 21 | `1F1`, `22F`–`231` | no |
| 2 spear | 23 | 112 | 9–14 | 26 | `1F2`, `232`–`234` | no |
| 3 mace | 24 | 0 | 8–12 | 26 | `1F3`, `235`–`237` | 6 steps, 20 |

**Ladders** (types `0x23` up and `0x24` down, 24 and 24; states 21 and 13, `0x002D47C8` and `0x002E9B20`; `Passage.Rungs`). The stance is that of a ledge. After A, on the second step Flynn is holding the nearest ladder
(`Ladder.Near`, `0x002C8B2C`: figures 2 and 10 of `MapObjTable`, or marker 102 where the ladder is already in the model; going up requires the top to be at least 20 above him): going up, 250 below the top and 25 out; going down, 142 below and 36 out. Then two units per
step, animations 15 and 16; darkness starts at step thirty. Sounds: `212` and `240` on the grab, then `212`-`215` on steps 11, 28 and 41 (plus 1 going down), always with the clothes. At the top you stand up as from a crawlway (state 25), at the bottom you are just
standing. The camera cuts: 200 behind when going up (`0x001F8C1C`), 350 above when going down (`0x0021B90C`), and then follows by half each step (`0x00282314`).
**Compared with Pocky** (map 1, area 5, up and down): stance, camera shots, darkness, sounds and timing match to the step. The grabbing move starts instantly, on the cut (`0x002D4BAC`).

**On arrival** (`0x001BF89C`, `0x001BF0D8`; measured in Pocky for crawlway, ledge, ladders, jumps): when you stand up you see the light from the second step and move at the nineteenth. Coming down a ladder you wait four steps, free, and the light rises
meanwhile. Changes of place: crawlway 59, ledge 30, ladders 50, gate 57, column 112. **Each move blends with the one before** over the number of steps that the state writes next to it (`+0x58`): 0 for ladders, standing up and landing, 2 for bending down to look, 3 for jumps, 5 for the rest (`Hero.Melts`).

**Treasures of map 22**: they are in mid-air. Flynn does not bend down: twenty steps standing, then move 14, and the camera looks from 80 higher (`0x00271930`, `0x003082EC`); compared with Pocky. Everywhere, once it has arrived, the camera turns ten more degrees over 450 steps.

**Columns of light** (type `0x25`, seven, map 29; state 35, `0x00272ED4`; `Passage.Lift`). A, and Flynn stands in the middle facing like the door; at step twelve the column lights up (`u015_m01`, sound `0C0`, `0x0021DE1C`) and he goes up:
98 numbers at `0x0040482C`, which are a climb of 977 units in 119 steps, gentle at both ends. The camera stays still at 600 and follows him with its gaze (`0x00307AEC`). Darkness from step ninety-five, and on the other side you are standing. **Compared with Pocky** (map 29, area 1): timing and camera match; the walls were not loaded there.

**Island gates** (type `0x26`, 29, map 22; state 36, `0x00272FE4`; `Passage.Pull`). They pull Flynn to the center by a tenth per step (sound `0C1` after eight steps, sixteen from area 3), then drag him upward, three more at
each step, with move 6 and voice `23B`. Darkness from step forty. **Areas 3 and 7 are upside down**: coming back from there, the camera rolls over by ten degrees per step while leaving (`0x00307B7C`); going there, you arrive upside down
and after thirty-five steps the world rights itself (state 24, `0x00271FF8`, `0x00307D20`). On arrival you always land as after a fall.

The camera is the walking one: its gaze stays on him, and the eye, high up, recovers a third of what is left at each step. **Compared with Pocky** (from area 2 to area 3), the upside-down arrival included; the return trip was not.

**Holes** (type `0x28`, twelve, all on map 21: the White ones; state 17, `0x002EA4C0`; `Passage.Plunge`). D-pad down, and the stance is that of a manhole but 110 from the center. After A Flynn jumps in: takeoff at
step twenty-one, up by 8 and then 2 less each time, forward by a fortieth; the sound of the void (`0E7`) twelve steps later (`0x002EAAC8`), and after thirty-five the curtain closes in ten. In the dark the hole's script starts. When the encounter ends you find
yourself outside, at 250 (`0x002706E8`). **Compared with Pocky** (map 21, area 2) up to the darkness: stance, takeoff, flight; the scene afterwards was not.

**Manhole** (`0x00280054`, 15 in all): it has no facing. D-pad down, and Flynn turns toward the hole from where he is. The game would like to take him 100 units from the side he comes from, 30 per step, but stops as soon as the push of the walls touches something (`0x0027F6FC`), and the floor is always there: **he takes a single step of 30**. If the hole is less than 60 away, the side is given by the direction he is looking, otherwise by the one he is turning to.
Box `action_manhole` on the hole, turned toward him (`0x001FA6BC`); the sign stands 90 beyond the hole along his gaze (`0x001E72B4`). Camera shot 10 (`0x00307DE4`): in 8 steps the eye goes to 120 and -110 degrees, 210 high, and looks 90 ahead, 75 high, all counted from where it was **before** the step; then over 300 steps it rises by 40, lowers its gaze by 10 and slides to where it is now, even after A.
**Compared with Pocky**: positions of Flynn and camera to a tenth of a unit, box, sign and move match.

**The stance** is the same in the seven passages that require it (`0x002E8BA0`, `0x00280054`, `0x002E8F9C`, `0x002E9B20`, `0x002EA100`, `0x002EA4C0`, `0x002D41A0`, `0x002D4838`): three steps, and from the fourth A and B are read. Meanwhile Flynn moves closer
by a third per step (a sixth in height) and turns by a third, and **does not stop if A is pressed halfway**. Measured in Pocky at the manhole, step by step.

**Markers during a passage** (`0x001E5D84`, `0x001E83F8`): two flags. `0x49FB46` hides the markers with an open sign: it is cleared on the first step after A, on the second on a ladder. `0x49FB45` keeps them alive: borders, doors and columns of light clear it, and then the marker you were
inspecting goes back to unknown; on ladders, jumps and gates it does not, and from the top of a ladder you already start inspecting the marker above (seen in Pocky). While passing, and for two more steps, they make no sound. The veil of each one follows only the distance. The yellow box sits on the point if you climb, 80 units further for a crawlway, 150 for a drop down.

Terminals open with A (type 8, see [terminals.md](terminals.md)).

The type is a byte of `MapHaichiTable`; `0x001B7EA0` decides what it does. A door with a matching row (`DoorwayRule`) does not let you through: it first runs its script
(`0x0027BFBC`).

The rows are in two tables, and the game looks first at the side quest one (number 4, 43 valid rows, `0x0027B980`): quest in progress, one flag set, one clear. So a point
can exist only during a quest, or start a quest scene instead of the story one. Then comes table 2, the story one.

**While a side quest is in progress the story is halted** (`DoorwayRule.Halted`, `0x0027BB48`; read in the code). It applies to the story rows with a scene number between 1 and 600 (`+0xA`). What happens is said by
`+0x1C`: 0 and 1, the point is not there; 2, everything as usual; 3 (boss), 4 and 5 (scenes), the point is there but instead of the scene `scr_sq_mq_hajiki` runs (a warning that another quest has already been accepted), and then with 5 you
find yourself in front of the point, at 250, with 4 elsewhere (`+0x1D`: map, area, landing). Three points are excluded in the code. In the same way you cannot pass through seven entrances, each until a flag of its own (`0x002817D4`), or beyond the
bottom of a story Domain (`0x001BA7C8`). The same in Mikado, for the 24 places where a story scene is waiting
(`CityPlace.Tells`, `+0x7C`, `0x003B9200`). The automatic player, turned back while doing the story, drops the quest.

A script without a number (`ksyometsu`, `akm_fuusa_1`, `ms027_keikoku`) is in the file of the current map: seven rows, among them the warnings of maps 27, 28 and 33.

**Burroughs's warning** (`Omen`, table 7, `0x00276840`): in 27 rows, an area or a whole Domain where something big is waiting. On arriving there, if no scene starts, Burroughs says so (`scr_boss_warning`).
Only once: it repeats it if in the meantime you passed through a place where it had nothing to say. Two rows, those of quest 211, have no flags and never apply.

The other types handled, from `Doorway.cs`:

| Type | What it does |
|---|---|
| `00` | like a border |
| `04` | elevator: A, and its procedure in `mapsys_scr` asks where to go (`Lift`) |
| `06` | an armory: `e504_03` asks for the password (`050` 2, `084`) and opens the counter that the door indicates (`0DB`, `0DC`) |
| `07`, `09`, `0D` | an item shop, a bar, a room with people: the number is in the place of the map. `City.tscn` shows them (`Story.Annex`), then you go back in front of the door |
| `10` | something to look at with A: usually a script. Two doors of the Ichigaya camp (map 20) after flag 258 open a room instead, 65 and 66: the matching row says which, at `+8` (`DoorwayRule.Room`, `0x0027C378`, `0x001BA488`) |
| `0C` | someone to talk to, with A |
| `0F` | a script that starts as you pass |
| `12` | a door that is always there (`0x0027BEBC`): its script if a row matches, otherwise you pass. The list of "sealed off" blocks is its own, and empty |
| `13`, `14` | a closed door: A says why |
| `15`, `16`, `17` | something to read, with a script of the map; the third one on its own |
| `1F` | manhole: the crawlway's move and darkness, its own stance (`0x00280054`) |
| `18` | a chest: the treasures already handle it |
| `22` | a gap to jump: A, 40 steps, 18 in flight (`0x001BE7DC`, `0x002C9AD8`); the animation says how high he goes. The camera stays behind him and turns by a fifth per step (`0x003079F0`) |
| `23`, `24` | ladders, up and down |
| `25` | a column of light, on map 29 |
| `26` | a gate that pulls you up, on map 22 |
| `28` | a hole with its script, on map 21 |
| `2A`, `2C` | exits to another map, the second one with A |

`27` (`DoorwayKind.Storey`, `0x001B97FC`) and `29` (`Doorway.Recall`, `0x001BAE78`) are not visible: the first changes the floor shown on the [minimap](minimap.md), the second is the edge of a dream (see Dreams). `2B` are three entrances of random Domains (see Domains).

### Arrival scenes

Eleven scenes start on their own as soon as you set foot in an area, without touching anything: they are in the last table of `MapHaichiTable` (map, area, required flag,
flag that turns them off, event) and `ArrivalScene` reads them (`0x0027D884`). The game checks them every time walking resumes: on arriving, on returning from a battle or
from town, after Hope's call (`0x001B92E4`). The same scene often also has a row among the door rules, with a point that does not exist: there it does nothing.

An exit with a map of 200 or more leads to a town: 201 is screen 1 (`0x001BEC58`). The question in front of a Domain's barrier is decided by the **answer given**, not by
the last command of the script, which afterwards looks at a flag (`0x0031D6D4`, `0x00297674`).

## Area noises

Torches, water and wind (`Ambience`, `0x001D35D0`) are heard from the camera, in the horizontal plane (`0x00119B48`), with the 3D sound of the 3DS library:

- **volume**: full up to 200, then halves every 800 (`0x00105EA0`);
- **side** (`Ambience.Side`, `0x00377638`): the angle counts. At 30 degrees it is already all on one side, up to 120; behind it returns to the middle. At most 0.9, less if the noise is closer than 250 or is high up;
- **from the side to the two speakers** (`Ambience.Sides`, `0x002A1884`): the square root, 256 levels (`0x00412D8C`). In the middle it is 0.707 per speaker, and this holds for every one-channel sound of the archive and for the voices; two-channel ones, music included, come out whole. Also, every wave sends part of itself to the spare outputs of the sound processor, which give it back 160 samples later (`SideReturn`): the reverb exists in the library (`0x0015E930`), but the game never turns it on.
  Only five two-channel waves (`184`, `1D4`, `1FC`, `201`, `202`) come out whole;
- **silence** (`0x00275A8C`, resume `0x00275984`): with script `0F3`, with the menu open, at the end of a quest. In battle the map is taken down (`0x001BFDD8`). The noises stop and later start again from the beginning.

**Sounds with a place, and sounds without.** The game has two ways to play a sound on the map, and who calls which was read caller by caller:

- **from a point** (`0x002920E4`, `Field.Ring`): it fades and pans with the camera like the noises above, and stays where it was born. Flynn is no exception: floor under his feet, ±20 (`0x0025BEB8`); clothes 140 up
  (`0x0027FF10`); voice 50 ahead and 150 up, 100 when he lands (`0x00271B44`, `0x00271CC8`); blade 150 ahead and 130 up, its cry 60 and 150 (`0x002C91C4`, `0x002C9220`); burns and poison at his feet. Then the map signs,
  the gate in front of a passage, whoever greets you on the world map, and the panel of what you find (sound `200`, 30 above Flynn, 27 steps before its first line: `0x001E5884`). Measured in Pocky: the same step gives
  0.325 left and 0.310 right, and the two change frame by frame as the camera moves;
- **full and centered** (`0x002BF9E8`, `0x002B91C4`): picking up, lids, doors, columns of light, island gates, the void, the veil of a Domain, touching an enemy, the cry when the menu opens.

On the world map distances are divided by three.

## Steam, mist and insects

`MapObjTable`, table 3 (`PlumeSpot`, `0x001FA408`): 39 spots on nine maps, each with the name of a file `effect_editor/*.EPL`. An area holds at most sixteen.

- **The format** (`PlumeSheet`): 640 bytes, and on the maps the game uses only two of twelve kinds. The name, type and position of every field are given by **Atlus's effect editor, left inside the program**: the P-SMOKE table at `0x0044FEB0`, the P-ATOM one at `0x00451BB8`. The tables for the other ten come after.
- **P-SMOKE** (`SM`, *smoke*; step `0x002DD100`): rises along a line, which the node can turn, and sways sideways wider and wider. Jets of steam from grates, mist over manholes.
- **P-ATOM** (`HA`, *hae*, fly; step `0x002D065C`): goes straight inside a sphere and bounces on its edge. Black flies on garbage bags and blood, white moths around lights.
- **The images** are fixed, `effect/tex/be_0001`–`0022` (`0x002FC16C`): the number in the file counts from zero. Smoke is 8, the insect is 9.
- The converter (`--solo luoghi`) puts files and images in `luoghi/effetti`; without them the viewer says so and carries on.

The spots match the scene (grate, manhole, bags). **Compared with Pocky** (steam in 6/5, flies in 2/7), reading the particles in memory and redrawing them on the screenshots: number, positions, ages and transparencies match. Note that the size is edge to edge,
the direction of the node's turn matters (the four facings of the jets), and the images rotate clockwise. The game draws these effects after the filter and the glow (priority `0x80`, `0x001FA594`): `Field.Puff` starts from the color that, once filtered, gives the one in the file.

## Shadows

A number, `shadow`, written next to each material, says who casts them and who receives them (`0x0014E9F4`, `0x002FB5C8`; `StageShader.Shadowed`): 0 receives it by half, 1 casts it (passers-by), 2 casts it and receives it by four tenths (Flynn and his weapon). This also applies to
transparent ones: 473 materials of the maps. Without a number, nothing. Data converted by an older version must be converted again (`--solo luoghi`): with the old models nobody casts a shadow.

- **The light** (`0x003085D0`, `ShadeLight`) is always at 50 degrees, at 200 from the center if the camera is closer than 200, otherwise at 300. The center is Flynn, 20 lower; if there are people in view within 1100, it is the average with them (never more than 400 from him) and the light goes to 450 plus that distance.
- **Only the silhouette counts**: whoever casts it is dark all over, and the shadow also falls on what is between them and the light, up to the ceiling. Measured in Pocky with `attrezzi/ombre_pocky.py`, which isolates it: equal to ours in 2/7 (two spots) and 6/5.
- **In the dream** (map 36) the game does not set them up if a scene, `0C7`, is waiting on arrival (`0x001B8608`). On the world map never.

## The noise of doors

Byte `0x11` of the row says which sound the door makes: `STRM_DOOR00` plus that number, `0x63` none. It starts four steps after A (`0x00273530`; at Naraku 2 `0B7`, heard in Pocky). Doors, counters, bars, rooms, terminals,
people and points to touch make it (`Doorway.Creaks`), and elevators on arrival. Points with a strong demon behind them, which therefore ask first (below), are silent.

## How long the darkness of a door lasts

Shops, terminals, bars and rooms fade out in **ten steps** (states `0x3A`-`0x3C`, `0x001BD228`, and `0x52`, `0x001BEAA8`); leaving or changing area takes sixteen (16/255 per step). **On return** the light comes back with both lamps together, 16/255 per step and a tenth per step, multiplied (`0x001B8FD4`; measured in Pocky leaving the Shinjuku terminal, equal here step by step: `Field._second`, `Story.Stepped`), and someone arriving from a terminal reads the name of the place (`0x001B8DEC`), unless a scene starts or the Gauntlet scan. **From bars and shops the name does not appear** (resuming from the previous point skips that line, `0x001B836C`) and you find yourself **at 250 in front of the door**, your back to the door and the camera behind: measured at the Shinjuku bar and in the shop of map 2, the function that applies the 250 was not found. Two doors of Tokyo
want fifteen steps, only at a certain flag (`0x02702001` with `0x148`, `0x02802001` with `0x291`): this is not needed,
because they are among the four cut ones (above, "Cut content"): they never turn on.

## Before a scene: the question and the darkness

- **The strong demon warning** (Burroughs asks whether you want to go on): table 6 (`Peril`, `0x00328D50`) lists 42 points to touch with the flags, or the quest taken, for which there is a boss behind them. In front of those, A does not open: `scr_boss_indoor` runs (state `0x34`, `0x001BCC98`), and only with a yes do you go on (`Field.Dreads`). Seen in Pocky with e183_01.
- **Meanwhile the camera goes over the shoulder** (`0x002735C8`, camera shot 1 of table `0x002DF584`: gaze 145, eye 165, distance 130, side 40): an eighth of the way at each step (`0x00277830`). With a no it goes back as it was. `FieldCamera.Hold`.
- **Then it gets dark in ten steps and only then does the scene start** (states `0x3C`-`0x3E` and `0x5D`-`0x5E`, `0x0029C660`), which opens on its own. This applies to all the points where you press A for a scene (`Doorway.Darkens`); scenes that start while walking do not go through darkness (state `0x1D`). There are no markers or signs in the meantime.

## The markers above points, the signs and who is standing

Every point that reacts to A has a marker (`BeaconLook`: picture, sign, position; tables `0x002EABF4` and `0x002526FC`). `Beacon` says what it does step by step (`0x001E5D84`, and seen in Pocky):

| State | What you see | Sound |
|---|---|---|
| never seen, within 700 | a diamond with a question mark | |
| never seen, within 300 | "Checking" for 31 steps, then it bursts into the real picture in 9 | `1FD`, then `1FE` |
| seen, within 2500 | the real picture | |
| in front of it, or in a stance for one who climbs or crouches | the sign with the button, which unrolls in 11 steps | `1FF` |

The sign stands 6 units lower than the picture (`0x0025A434`; compared on the world map and in four places on foot).

**Someone standing in front of them sees them rise by 55**, including markers that already have the sign drawn inside ("Enter", "Exit", "Ride" and the wide arrows: states `0xD` and `0xE`, `0x001E7EA0` and `0x001E7F98`), which rise all at once.
All types of point have been compared with Pocky (`attrezzi/vicino.py`).

**The yellow ring** is switched off by `0x49F934`, the same switch that stops markers, camera and grid when the controls are not the player's (`0x002745B0`, `0x001E5D9C`, `0x002D1E3C`, `0x002C884C`).

**Too close ones are not drawn** (`BeaconLook.Closest`, `0x001E85E4`): from the camera to the center of the picture, 210 for wide arrows, entrances, "Ride" and "Exit" (types 1–5 and 7), 165 for the others. They appear instantly. From behind they read mirrored, in the original too (compared at the Ginza stairs).
Chests, crystals and lockers have the same marker, but for the game they are always already seen (`0x00284AA8`): they show from 2500 without a question mark, 110 above the point (140 for lockers), and they disappear while being picked up.
**Hidden markers** (`0x001E602C`). Each marker has a group number, with the marker: doors `MapHaichiTable +0x1F`, treasures `ms_takara_Table +0xA`. Zero, it is always visible; above zero, only the nearest of the group; **-1, only if there is
no wall in between**, testing from Flynn + 50 to the marker + 50 (`0x0025B6E8`). The point is that of the marker, already raised: so the wall around a chest does not cover its own. These are seven doors and seven chests, all in map 18. Compared
with Pocky in three places: chest in view, elevator, chest behind a closed door.

Markers are behind whatever covers them, but the filter and the glow do not touch them: in all Pocky screenshots they have the exact color of the picture (measured), because the game draws them after everything else (`0x001E83FC`): here they take the last places, after `GlbScene.Last`. Here a second copy of the markers alone saves them
(`Signs.Alone`, `StageGlow.Spare`).

Seen ones stay in the save (`Playthrough.Spotted`): the number is the row of the door table, in the game a bit at `+0x7D4`. The wide arrows between areas are seen from 1100 and inspected from 800.

**The signs to read** (`Board`) are in table 0 of `MapObjTable`: figure `map/obj/obj_NN`, position, text. The game sets up the figure (`0x0021E3C0`), puts a wall around it (`0x0027B100`) and, if it is of type 6, 7, 9 or 11
and has a text, a point of type `1E` 60 in front, numbered `0x1000` plus the row (`0x00277E4C`). Rows with a type of 100 or more are not figures and the game skips them.

People on the map have no marker: see [People](#people).

### The golden grid of passages, and the plate under the feet

Two models of `map/all` that the game always keeps ready (`0x0020D54C`), compared with Pocky frame by frame (map 10, area 2):

- **`area_next`**: in front of what you cross by walking (types 0, 1, 2, `0xA`, `0x2A`) there is a second volume, as wide as the passage, from 200 below to 200 above its space and 800 deep
  (`0x0027C0EC`), which counts from whichever side you look. Someone inside it sees the grid (`0x00281770`, `0x002C8804`) and, when it lights up, hears `1FF`. It stays lit while you pass. Nine pictures: 300, 600,
  1200, 2200 and 4000 wide, plus two for going up and two for going down (`Doorway.Warning`). Here: `Doorways.Warned` and `Signs.Warn`. Domains do not have it: their gates are created by another function (`0x00284C14`).
- **`ar_hit`**: a plate on the floor, 10 above the point, as long as you are where you can jump, climb or lower yourself (types 5, `0x1F`-`0x21`, `0x23`, `0x24`; `0x002C8964`): 155 points. Here: `Signs.Tread`.
- **The lights**: the grid has no emission and takes the lights of the place, like the figures; without them it is at half. The same holds for layers `ar2` and `ar3` of the sheet the Gauntlet uses to scan a place, in all sheets.

## The glowing figure

The game draws Walter and Jonathan in the dream (`npc_22`) **before** the map: halos, body, then the rest. The body is 40% opaque but writes
depth, so it blends with the halos on the black background and never with the rock behind it. `Crowd.BeforeThePlace` gets the same with a black
silhouette underneath. Mean difference from Pocky in the desert: 7.6 levels out of 255 on the body, 3.7 on the picture above the window. That the halos do not stop at the ground
is measured; why was not read. Flynn comes after the figure, so he passes over it: here he marks his pixels in the stencil and the halos are not drawn there
(`Crowd.Shield`). Without this the halos cover his head while he runs toward Walter.

## Chests and crystals

**Chests and lockers are solid**, closed or open (`Treasure.Wall`, `0x0027B424`): chests are 80 by 36 and 70 high, lockers 60 by 36. You can walk through crystals, fallen bodies and things left by the story.

A chest is opened once, from the front. A crystal from any side, and only one glitters per area, drawn at random on entering the
map, if enough minutes of walking have passed since last time: twenty in Naraku, up to two hours elsewhere (`MapSystemTable` 2, `0x002F364C`). Each map has its own
clock. What has already been opened is in `HoardMemory`, which is part of the playthrough and goes into the save.

## Domains

Map 24 is not drawn: `Maze` assembles eleven floor plans of cells of 500 units with six corridor pieces and builds the walls separately. The numbered ones and the random ones have different pieces, air and backdrop: `mr02`, air 2,
`b001_11` for the first (ochre); `mr01`, air 1, `b001_07` for the others (dark green). `0x001B8718` and `0x001BFFE4` say so; measured in Pocky, mean colors within two hundredths.

**You can save inside**, in all of them: tested in Pocky, in number 1 and in a random one. You resume from the same point, and the dug floor plan stays the same, because it is in the playthrough block (`+0xA8C0`; `Playthrough.Den`).
The place is named after the Domain (`0x00250B4C`): "Naraku Domain", "Domain".
`Barrier` says when the entrance exists, where it leads and who is at the bottom. Only number 1 has been compared with the game; the other ten are read in the code.

**Number 0 is dug at random** every time you enter (`MazeDigger`, from `0x001ABCC8` and `0x00285560`): from cell (5, 5) it advances two cells at a time, sometimes forking. The dead ends, in the order
they come, give the entrance, the gate at the bottom (one of the farther half) and what there is to take. **Compared with Pocky** by giving it the random seed (`0x004651C0`): five floor plans out of five equal, cell by cell. Eleven entrances lead there (`StrayMaze`: `ms_kekai_Table`, table 1, 24 bytes): three inside places, type `2B`
(`0x001BAFE0`), eight on the world map, type `37` (`0x001D56B0`), each with its flags, the quest it may require, the size, the area the encounters come from, the master of the house and what it guards.
- What there is to take is not a chest but **a fallen body to search** (`map/unit/u002`, `0x002E0310`), always turned the same way (`0x002E02B8`). What it holds is a row of `TakaraTable` from 450 up, wider the further the story is (`0x001AC3EC`). `Hoard.Leave` holds it, because it is not in the tables.
- After beating the master of the house you go back out with what it guarded (`scr_randmaze_get_item`), and the Domain re-forms after its minutes of play, or never (`0x0027D850`, counters at `+0xBD8`; `Playthrough.Dens`, in the
  save). The entrance is always visible: if the Domain has not
  re-formed yet (`scr_randmaze_notinn`) or never will (`scr_fuusa_2`) two different lines say so (`0x001BAFE0`). The question on entering is that of Burroughs detecting a Domain (`ibutu_scr`, `0x001E5BA8`).
- The reward line comes when you are already outside: the check that runs on the map gives it (`0x001A9024`). Tested with the automatic player on number 3, from entering to leaving. In Pocky the inside was looked at; the fight at the bottom and the exit are only read in the code.

Domains 5 and 11 have no barrier: the story takes you there, and beyond the gate at the bottom there is a scene (`e163_01`, which starts as you pass, and `e146_01`, with A). The row of the Domain says so (`0x00447F40`, type at `+0x2C`,
name at `+0x34`; `0x00284C14` creates the points), in code `Maze.Beyond` and `Maze.Rules`. The entrance gate of number 5 has a scene in place of the question (`e515_01`).

## The sword and weak enemies

Flynn holds the model of the weapon he carries: sword, energy blade, spear or mace (`player_arms/arm00`–`arm03`; `MapSystemTable`, table 0, `0x0020D9AC`).
Each has its own swing (`Swing`).

- **A sword that connects** plays `0x185` one meter and ten above the enemy; `0x187` if it drives it away (`0x00253D84`). When they touch, the enemy groans (`0x002D2D18`).
- **The red cubes** (`Field.Burst`, model `map/all/damage.bam`): at the same point, turned toward Flynn, two steps after the hit a burst of cubes starts (`0x00253CFC`, `0x00274910`), and five steps later the battle begins. An enemy
  driven away has none, nor on the world map. Matches Pocky step by step.
- **Estoma Sword** (skill 140, 25 MP, from the menu: `0x0018A8C0`; the line is `camp.bf`, `SpSkillUse`) lasts 30,000 units of road (`0x001FAFC0`; on the world map the road counts half), then
  `scr_estma_off` says so. It is not saved (`0x001A1374`).
- While it lasts, a sword swing drives away anyone who is **not** from the story, has a shape from 1 to 10 and a level **lower** than Flynn's (`0x00253D3C`). The level is that of the demon that gives the shape
  (`0x0020AF30`). Seven steps, then all the ones hit vanish in fifteen steps, at double speed (`0x001D2E4C`, state 11). Touching them without the sword starts a fight.
- On the world map it is enough to touch them (`0x00396664`).
- To try it: `Field.tscn -- --estoma=1 --livello=20 --percorso=caccia:400`.

`0x00256780` is not an App that makes you run: it is the processor load in hundredths, measured in Pocky between 8 and 9. Above 100 it lengthens the steps so as not to slow down. Here the steps are already timed.
No App makes you run: the ones that mention walking heal.

The [minimap](minimap.md) has its own guide.

## Walls added by the story

Placed objects (`MapObjTable`, table 2) have a wall around them as long as they are there (`0x0027AF3C`, shape at `0x00267420`): width, height and depth by type, in `Fixture.Wall`. Type 12 is the barrier of a Domain, 600×350×160: Flynn
stops 140 from the center, in front and behind, where it was measured in Pocky. The other types do not stop you.

In two places a second collision file is added, `aNNN_99.col` (`0x001B8CEC`, `0x0027B524`): the landslide of 17-1 (flag 198 set and 264 clear) and the boulder of 5-1 (1817 clear). The game redoes them on entry and with command `0F2`
(`0x002FB1F8`); here `Field.Lay` does it at every flag change. Read and tested by us, not seen in Pocky.

## Piles to knock down

`Barricade` (`MapObjTable`, table 1, 86 rows; `0x002D3A74` places them, model `map/unit/u005`). The cobwebs that close a road until you cut them with the sword (`0x001A8BF0`): closer than 300, within
70 degrees, and only from the front, that is, from the side the pile is facing. The wall is 500 × 300 × 200 (`0x002D2E50`).

From the hit: sound 0x1FB, the ground shakes on the second step, the wall falls at the fortieth, the figure disappears at the sixtieth. It does not come back: the row stays in the save (`Playthrough.Broken`; in the game a bit at `+0x744`).
The automatic player counts as open a pile it reaches from the front (`Field.Trails`), and cuts it as it passes.

## Searching for relics

The points of type `0x18` (inside a place, `0x001B9CD0`) and `0x36` (on the world map, `0x001D55EC`) are old signboards: A, and you search there. Rules in `RummageYield`, places in `RummageSpot`, the rest in `Hoard`.

- **Where**: `ms_search_Table.tbb`, 197 places with their name ("Lumines", "Tokyo Tower"). They are always there: the door rules do not name them (`0x0027BE3C`).
- **What** (`0x001F8D04`): `SearchPointTable.tbb`. The number of things is rolled, then three specific items with their percentage, and the rest are pouches (951-1150) with the stars and kinds written in the row. The person at the counter opens them.
- **When they return**: once emptied they stay that way until the crystal clock of that map runs out (`0x002F36BC`).
- **The first time** ever, `e071_01` starts (flag 99), which explains what they are (`0x001E5524`).
- On the world map chests are opened too (rows 341-373), and from any side (`0x00270914`): the token does not bend down and the camera stays still.

**Panel of what you find** (`0x002CA048`, timings in `0x001E5448`; `LootPanel`, `Finding`): group 26 of `mapnavi` ("Relics Found", also for bodies and crystals) or 30 ("Treasure Found": chests and lockers). It slides in by 40 pixels per step; the first row after twenty steps,
the others every thirteen, two per row; thirteen steps after the last one A is accepted. When searching there is also the bar with the name of the place, from the left. NEW (twenty steps on, ten off) appears only when searching: for chests and crystals the game checks whether it is new after putting it in the bag. The relics are
compared with Pocky; a chest is not (map 2, used for the test, starts the Gauntlet scan).

**Place name** (`0x0021EE14`; `PlaceTitle`): the same bar, it slides in over ten steps already on the black screen, is dismissed when the light comes back, stays fifty more steps and leaves in ten. Compared with Pocky at Naraku. Here loading is short, so it enters while the light comes back.

Automatic player: `fruga N`. Saved in `Combed` and `Named`. A place already emptied keeps its marker, and Burroughs says it detects nothing (`0x0027BEA8`, `ibutu_scr`). After the first search the place has a marker on the minimap ([minimap.md](minimap.md)). The marker for things never obtained is **missing**. The second column of the panel is inferred.
Read and tested by us; not compared with Pocky.

## Dreams

Map 36, three areas. The game treats it separately:

- the menu does not open (`0x001BB32C`), the weapon is not raised (`0x001FA988`), poison does not bite (`0x001FAE88`), Burroughs announces no new Apps (`0x002DFF4C`);
- whoever walks away hears himself called back: 14 points of type `0x29` (`Doorway.Recall`, `0x001BAE78`), voices `002003`, `003003`, `401004` and `401096`, no text. Compared with Pocky in the first dream.

## Places never scanned

`Survey`, `Field.Survey.cs`. The game keeps, for each map, whether the Gauntlet has scanned it (`+0xE14`). Until it has:

- the name does not appear on arrival (`0x00277DCC`; the same function is always silent in the prologue dream, map 36, although it is called "Vision", and in the first Domain until it is scanned: entry 41 applies, `0x001BD774`), and there is no minimap, not even with the App (`0x003999A4`; seen in Pocky at 18-4). The place does have a name: it shows in the saves.
  "???" is only for the two ruined worlds (`0x00250B4C`);
- the first area has a track of its own, the one at `+0x14` of the area table (`0x0027D35C`, seventeen areas).

**Who scans it**: in seventeen places the Gauntlet does it on its own, as soon as you arrive (`0x001E266C`, state `0x41`: the same scene as `0E7`); in the others a script does (`0E7`: Naraku with `e029`, Shinjuku with `e070`...).
The three groups are in `0x002705F4`. The two ruined worlds do not say their names until flags 324 and 346 (`0x002891E0`). A save made before December 30, 2026 counts everything as scanned.

Each Domain has its own name, written in the program: `DomainNames`, `dominii.txt` (`0x00447550` the numbered ones, `0x00447580` the random ones: "Usetan", "Jujo Base"). Tested by entering Kasumigaseki; not compared with Pocky.

`0E7` with 1 leaves the screen black when it has finished (`0x00272E6C`): the script gives the light back. Nine story scenes do this; compared with Pocky on `e070_01`.
Before raising his arm Flynn stands still for 22 steps (`0x001BD728`). During those steps, if a script asks for the scan and the place is one of those that expect it (`0x002705F4`), someone who stepped on the point from 150 units or more away, or turned more
than 60 degrees, is put back on it with the camera behind (`0x001BD5F4`, `0x001BD6A8`; `Doorways.Astray`). Compared with Pocky on `e508_15`, from both sides.

## Sentries that move

Eleven sentries of four quests make a round of three stops (`ms_k_enemy_Table`, table 1: map, area, place, facing, minutes, backdrop). `Patrols` keeps which stop they are at, also in the save.
Minutes pass everywhere (`0x0010B510`, tail call from `0x00105338`: `+0xF28`, and at zero bit 8 of `+0xF20`); the stop changes while walking or on entering an area (`0x002F3BE0`), one at a time.
A sentry in view vanishes in 30 steps and pops out at the new place if it is in the same area, otherwise it leaves (states 18 and 19: `0x0020C2E0`, `0x0020C450`). One that is popping out or has just seen Flynn finishes first.
The place in the sentry's row does not count: the first stop does.
A sentry that leaves for another map starts over with its own counts: patience, directions, delay, and it is no longer rallied or summoned (`0x0020C40C`).
Replayed against Pocky (`attrezzi/nemici/angolo.py`, `MODO=18`): 1752 steps of vanishing ones, all equal; of those elsewhere 140 out of 168, and the 28 that differ are the step on which the test harness writes into memory.

Screenshots: `attrezzi/passi_foto.sh`, with `--senza=vaganti` to get only them. Play time is counted from frames (`Story.Elapse`), so it passes for the automatic player and for `--percorso` too.

## Memory in long playthroughs

- **The window lives for the whole game**: anyone who subscribes to one of its signals must unsubscribe when leaving. A single forgotten subscription (the window size, in `Field`)
  kept every visited map alive: after about eighty trips the game weighed 1.5 GB, after hours 4 GB and the system closed it.
- **Garbage is collected at every scene change** (`Memory.Sweep`, called by `Meter` on the black screen): images and models live in Godot's memory, which the .NET garbage collector does not see.
- **To measure it**: every five minutes of play the automatic player writes `[pilota] memoria ...`; with `--raccogli=1` it first throws everything away, and what remains is really held. With the fix above
  the same test stays at 430 MB. `dotnet-gcdump` says who holds what: as many copies as maps seen.
- **With graphics on it still grows, and it is not a leak** (measured on a desktop PC, pilot script `memoria`): 1.5 GB after a quarter of an hour, 1.8 after two hours, then it oscillates.
  Without a window the same game stays between 0.8 and 0.9. The graphics card driver keeps what we free: an empty project that creates and discards images stops at 340 MB more, one that
  creates inner windows (`SubViewport`) at 900. The line also reports video memory according to Godot (between 140 and 280 MB, steady) and, with `--raccogli`, the nodes detached from the tree by type.
- **A node created and not attached is never freed by anyone**: `GuestPane` lost one for each menu built. The "models kept aside" in the list are the stock of `GlbScene.Copy`, at most 64.
- **Stocks of announced things must make room**: enemy drawings (`EnemySprite.Begin`) were prepared for 32 enemies and, if you never met them, the slots stayed taken forever.

## When a quest stops the story

While a side quest is in progress the story scenes do not start (`0x0027BB48`, `DoorwayRule.Halted`): Burroughs warns, a panel explains, and you go back. Compared with Pocky at Naraku 4 (scene e023, quest 155):
once the lines are over it gets dark in 16 steps (`0x00273A98`), at black Flynn finds himself in front of the point, at 250, turned toward it, and after three more black steps the light comes back in 16 (`0x00276BA4`). Meanwhile there are no markers or ring, and the menu does not open.
To try it: `Field.tscn -- --mappa=10 --zona=4 --da=-2000,45,-1000 --bandiere=37 --in-corso=155`.

**Feet on the ground** (`0x002711E0`, `Ground.Rest`): every time the game places Flynn somewhere it looks for the floor, one unit higher and then fifteen lower, five times. If it does not find it, it leaves him at the bottom; we leave him where he was.

**Known without having got close** (`0x0027D67C`, `Field.Acquaint`). The question mark also disappears in other ways:

- going through a door makes it and its twin, where you come out, known (`0x002761FC`; the twin is the second word of the row, `Doorway.Twin`);
- a script says so with command `0E1`: elevators, the doors of map 18, about thirty scenes;
- three are taken as known as soon as you arrive: `81001401` on map 10, `81801401` on 18, `10101003` in Tokyo; the first two on the minimap too.

## Air that changes with the story

The air changes at once, as in the game. `0x001E4190` could fade it in over some steps, but its only two callers (`0x0027D760`, `0x0027D770`) ask for none; measured on three doors, the new one is whole on arrival.

`FieldLook.Instead`, `Field.Breathe`. The table at the bottom of `SKYNNN.TBL` gives the air of an area, with a single exception written in the code (`0x0027D700`): in 18-4 and 18-5, from flag `0D2`
(set by `e150_06`) to `0D4` (`e151_01`), row 6 applies, a crimson fog that no area asks for. The game checks it again on arrival, at the end of a scene (`0x001BF338`), on return from an encounter and from the menu
(`0x001BB6B4`). Compared with Pocky at 18-4: Flynn's jacket is (107, 32, 66) there and (101, 31, 61) here; with the flags clear it turns gray again on both sides. The backdrop does not: `altrove_pocky.py`
leaves the previous map drawn.

## Fog

`FogCurve`, `Field.Air`. The fog of an area grows between its start and its end along one of three curves (`0x0014AAC8`): straight (`0x0014AAEC`), exponential (`0x0014AAFC`), exponential of the square
(`0x0014AB14`). The converted shaders only know the straight one, so the other two are added when a shader is loaded. All 128 steps are the ones the original sends to the graphics chip in 18-6. Only 4-7, 4-8 and
18-6 ask for the exponential one, none asks for the third, and no door of the table and no map change of the scripts leads to any of the three: 4-7 and 4-8 have no model in the game's own files, 18-6 is a small
room with test textures. Opening a zone without a model with `--mappa` and `--zona` says "Place not found".

## Where the coloured edges come from

Measured in the original by turning off one cause at a time, in 39 zones and two battles, as the share of edge pixels whose colour cannot be explained by a colour correction of the whole screen. Median of the
zones: 24.6% with everything on, 19.8% without `MAPFILTER`, 0.8% without the glow. In the two battles 38% and 46%, and 0 without the glow. The cause is the glow (`0x001DD038` on foot, `0x001191E8` in battle): a reduced, tinted
copy of the screen, enlarged and added on top, which sticks out of every outline by 3 or 4 pixels. `MAPFILTER` darkens and tints, and hardly touches the edges. The ETC1 compression of the textures also leaves
steps of colour along its 4x4 blocks; how much of it shows on screen was not measured.

## The panel of someone who is poisoned

`Bane`, `Signs.Ail`. While Flynn is poisoned, the `poison` picture floats next to him (`0x0020F564`, called by `0x001E83FC`): 50 to the side relative to the camera, 100 up, half side 13, bobbing by 5. With the
closest zoom 30, 150, 8 and 2; on the world map 100 in front, 400 up, half side 100, wave 25, tilted by 45°. Four pictures, six steps each. When the poison bites it shakes with the ground and is red, and
turns white again in the last four steps. Put side by side with Pocky in a Domain and in the desert: same place and same size. It is not there for other ailments or for poisoned demons. For the screenshots: `--stati=32`.

## The carpet under the one who picks up

`Finding.Carpet`, `Trove.Glow` (`0x0020DC34`). Four equal squares, added to what they cover, turned like Flynn: the `scan_tex01` picture repeated six
times per side. Half side 10, 20, 90 and then 100, one step each; from the sixth step they rise, starting at 20, each by 1.5 per step more than the one below. Opacity 160 out of 255; after fifteen steps it falls along a sine to zero, and every
thirty-one it starts over. Pressing A turns it off at once. On the world map the picture is `lmap_scan`, only once: half side 150, 160, 170, 180, from 50 up, 4 per step, opacity 64. The counts were re-read in Pocky's
memory (`[0x4475B8]+0x3C`, `+0x40`, `+0x44`) and the screenshots put side by side on map 22; the step on which it lights up (the twenty-first) is measured, and the world map one is only read in the code.

**When loading a game** (measured in Pocky from the title screen, with the Naraku save; the function of the light was not found) the place name is there: it is already fully in place while the screen is still black, and starts to leave after 50 steps. The two lights are
multiplied as when leaving a terminal, but the second one rises by an eighth per step and starts two steps after the first. `Field` with `Story.Reopened`. Load from the camp menu does the same here: it was not measured in Pocky.
