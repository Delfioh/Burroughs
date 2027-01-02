# The viewer

The Godot 4.7.2 .NET project in `viewer`, with the **GL Compatibility** renderer: it is the only one that blends transparency on the colors as they are written, as the 3DS does. The `.tscn` files contain only the node with its script; the code builds everything else.

## Scenes

| Scene | What |
|---|---|
| `Title.tscn` | notice, title, menu. **This is where the game starts**, and the scene that opens by default |
| `Event.tscn` | the story from the beginning |
| `Field.tscn` | a map on foot, with its battles |
| `City.tscn` | Mikado, the tavern, the shops |
| `Battle.tscn` | a battle by itself, with a test party |
| `Growing.tscn` | a demon's growth by itself: see [growth.md](growth.md) |
| `Terminal.tscn`, `Finale.tscn`, `Faces.tscn` | terminals, endings and credits, talking demons |
| `Viewer.tscn` | the converted models |

```
godot --path viewer Field.tscn -- --mappa=10 --arrivo=0 --seme=1
```

With `--seme=N` every draw starts from there (`Viewer.Luck`). Two runs of the automatic player with the same seed and the same save are identical line by line, so a fault can be repeated. Take a new generator from `Viewer.Luck`, never from the clock.

## Keys

| Where | Keys |
|---|---|
| story and menus | arrows, Enter confirms, Esc cancels and skips a movie |
| lists and shops | up and down, left and right by page; Q and E (L and R) change section; X sorts; Y, at the blacksmith and in Equip, shows what is being worn |
| on foot | arrows, WASD or stick; Q and E turn the camera, together or with Esc (B) they put it back behind Flynn; Page Up and Page Down change the distance; Space (Y) sword; M (X) camp menu |
| [minimap](minimap.md) | Tab (left stick pressed) enlarges it, if the Mapper App is installed; R and F change floor |
| map and towns | F5 (Start) quick save, F6 (Select) difficulty |
| `Battle.tscn` only | Page Up and Down change the group, Home and End the background, C the view, F wounds an enemy, N a new party |

In Equip, Save, Load and at the blacksmith the stick, or WASD, turns Flynn's figure and brings it closer, and Start, or V, makes it run, walk or stand.

**Menus that can be touched** (`Taps`, `Tapping`; also with the mouse). Whoever draws an entry marks where it is with `Taps.Put(transform, rectangle, kind, number)` at the same moment, so the place stays right wherever the screen is moved. The rules are the game's: the cursor goes where the finger lands, and only a short tap confirms. Touching the dialogue window counts as A, unless a question is open.

- **Scroll bars** (`Rail`, `0x0026ADCC`; measured in Pocky in the menu, in battle and in a shop). Touching the bar takes the list there, and it follows the finger. The entry is the height of the finger divided by that of the bar, times how many entries there are. The list moves and the cursor keeps its place in the window, until there is no more list to move (`Rolling.Jump`, `0x002892C0`).
- **List arrows.** A tap moves one row when the finger is lifted. Held, they move one row at every step from the tenth step on (`Tapping.Beats`).
- **Arrows beside "Stock"** (`0x001C4CC8`). A tap turns the page when the finger is lifted; held, they do nothing. With the buttons too, the new page comes in from that side in ten steps, with the offsets of the answer windows (`StageChoice.Comes`). Meanwhile the Stock has no cursor and buttons do nothing.
- **The party behind the command strips.** A short tap anywhere on it, from any of the seven strips, opens Status on whoever was looked at last, as choosing Status and then Party would; B goes back to those. Held, it does nothing. Measured in Pocky, function not found; its sound is that of the choice, and was not measured.
- Whatever is under the finger turns green. Ours: these places are a few points wider to the touch than they are drawn.

## Options

`Options`, `TitleMenu.Tweaks`. They are our additions, in the title screen. They can all be turned off, and they never touch steps, draws or timing. They are kept in `user://opzioni.cfg`. The automatic player and the comparisons do not use them.

**Frame Rate** (`Pace`). 60, 30, or the display's rate. The game's steps stay thirty a second, and what lies between two steps is drawn (`Field.Draw`, `Between`, `StageMotion`). `--fluido=1` turns it on for test videos.

**Right stick camera** (`FieldCamera.Glide`). It turns up to 150 degrees a second (105 on the overworld) and tilts between 20 degrees below and 45 above. It starts and stops gradually, and for two seconds afterwards it does not go back behind Flynn by itself. "Camera: Classic (L / R)" returns to the game's scheme; when the stick is not used, the camera is the game's own.

**Smooth Animation** (`Options.Fluid`, `Morph`, `NkdwFile.Tween`). The game draws a wing or an arm again in another position and swaps it, about every five sixtieths of a second. When a drawing is opened, a background task looks for which piece of a pose becomes which piece of the next one, by likeness, because the layer number is sometimes only an order, and where each of its points went. `EnemySprite.Fold` then draws the two pieces on a mesh of triangles, bent towards each other, and blends them. Pieces with no likeness, such as lightning and flames, are swapped as before. Meanwhile they go along with what is under them, so a jewel does not stay behind when the chest moves. On 120 drawings: 1,424 pieces bent, 6,224 that keep their drawing, 362 swapped, 495 that come or go. Menus and battle read their curves between two steps as well (`Fluent`), and letters take shape in three steps.

**Large bodies are joined first** (`NkdwJoin`). The game stores a large figure as two or four tiles side by side, sometimes cut in different places from one pose to the next. Each tile used to bend by itself, and the filter rounded every cut, so bodies came apart along thin lines: the Minotaur was the clearest case, and 234 drawings of 600 have such tiles. With either enhancement on, tiles of one layer that touch become one piece when the drawing is opened, and every piece gets an empty margin in the picture. With both off, the file is drawn as it is.

Bands that fade one after the other toward the ground, each with its own transparency, are joined too: the picture takes the difference in. Where one piece begins right where another ends, the margin repeats the edge instead of
staying empty, or a hairline would show between them. Pieces of different layers cannot be joined, because something else may go between them, and each looked for its own way: where they touch, a line opened from side to side. So on a shared
edge the nodes of the two meshes now move alike (`MorphWeld`), and on the move each piece sticks out by a little more than a point under its neighbor, where the margin repeats the edge (`NkdwPart.Reaching`).
Counted on all 600 drawings, halfway between two poses: 17,581 thin gaps with no joining, 8,295 with plain tiles only, 5,666 with bands and margins, 3,197 with shared edges that move alike, 2,762 with margins that hold what begins beyond them, 2,500 now that pieces also stick out where they touch at a step, inside the rectangle of the other (Demiurge's wings), and loose bits from 130 to 25. The count is a little high: it takes smoke for backdrop, and draws lines on the rows of a bent mesh that the graphics card does not show. In the worst ones
that are left no cut is visible in pictures: they are fingers, feathers and legs that cross.

**Upscaling Filter** (`Options.Redraws`, `Upscale`). Off, 2D, 2D + 3D. It is a shader that works while drawing, so there are no enlarged pictures in memory and no loading. For each pixel it reads the nine neighbors in the picture. If they are equal it stops there. Otherwise colors flow between similar neighbors, and a diagonal edge is rebuilt at 45, 30 or 60 degrees, following the published xBR method with our own code. Letters are rebuilt from their shape (`Upscale.Letters`). For models, `Upscale.Staged` rewrites the shaders when they load: a texture seen from closer than its own resolution is read with a Catmull-Rom curve in five reads; from very close, small steps, which are compression blocks, are flattened with a B-spline while strong edges stay. Edges are not rebuilt there, because rock and walls looked like oil painting. `--ingrandisci=0`, `1` or `2` forces a value.

**HD Textures** (`HdPack`, `TexturePack`, `CityHash`). Large pictures in place of the game's own. Packs made for Citra and Azahar are understood as they are, from a folder or a zip. They name each file by the original texture, `tex1_{width}x{height}_{hash}_{format}.png`, and the hash is CityHash64 of the decoded texture, last row first; the formats 0 to 4 of the 3DS are hashed as they are in memory. The first time, every converted picture of a size that the pack has is hashed in the background, and the list is kept in `user://packs`. Sheets of letters are looked for when they are needed. On the pack that was tried, 1,425 of 1,575 names find a converted picture and 5 more a sheet of letters; 45 more are inside models: the title screen, Mikado, the taverns, some signs. There the card chooses among reduced versions of the picture, and where the pack is transparent the colors of the original stay, because some shaders read them (the clouds over Mikado).

- A pack goes in a folder called `packs` next to `uscita`, or in the app's own folder. On a phone its zip can stay in Download. `--pacchetto=path` uses one for once, `--pacchetto=0` none.
- A new pack can use the path of each picture among the converted data instead of hashes: `interfaccia/status/status_up001.png`.
- A large texture declares the size of the original (`SetSizeOverride`), so places and cutouts stay in the game's points. With a pack on, pictures are read with mipmaps, and what the pack lacks goes through the upscaling filter.
- Packs that use the emulators' newer hash (`use_new_hash` in `pack.json`) are not recognized: it is computed on compressed data, which the converter does not keep.
- On the pack that was tried, almost everything replaced is portraits, event pictures and menu faces; of the enemies in battle it has six pictures. Video memory in a full tour of the menus goes from 110 to 384 MB.
- No pack is included, and none may be added to the repository.

**Clean Edges** (`Options.Clean`, `StageGlow`). The original adds to the screen a reduced, blurred and tinted copy of itself, and that copy leaves colored, blurry edges around every figure (see [field.md](field.md)). With this on, the same tint and strength are applied to each point instead of the copy: light and color stay, the edges go. Off by default. `--contorni=1` turns it on for once. It also saves reads of the screen. Measured on a desktop card in eight areas: the share of outline points with a color that no correction of the whole screen explains goes from 49.6 to 9.7 (median), and from 24.6 to 2.3 on a battle backdrop; average light within 1.2 levels of 255. Not measured on battle figures, which do not hold still between two photos.

**3D Resolution** (`Relief`, arithmetic in `Burroughs.Field.Sharpness`). In automatic mode, when 60 frames a second are not reached, the 3D world alone goes down to 85, 70, 60 or 50%. At the bottom it tries the full size once, and stays there if the time is the same. It goes up again when there is room. What each place could sustain is remembered.

## Anti-aliasing and two limits on Android

4x MSAA at full size, 2x below it.

- **Not below 100% on Android and on the web.** Godot 4.7.2 (`render_scene_buffers_gles3.cpp`, `_check_render_buffers`) creates a framebuffer at every frame and never frees it, because it checks `msaa3d.color`, which stays zero on that path; the main branch checks `msaa3d.fbo`. When the graphics card has no more to give, the world is drawn small in a corner. To be reviewed with a newer Godot. If the sheet is refused anyway, `Watch.Cramped` returns to the full size.
- **Not in the dream, on Android** (`Relief.Marked`). The stencil of `Crowd.Shield` forces a depth pass that Adreno cards otherwise avoid, and the card reloads an old depth: Flynn of a few seconds earlier stayed there, black. This was deduced from the source and from a picture, and not reproduced on a computer.

## Screens wider than the 3DS

- The game does not draw what is more than 40 degrees to the side, because it frames 36. Here enemies and signs go further (`Herd`, `Signs`).
- The model of Mikado ends before the screen does: beyond a width of 2.04 heights the camera comes closer (`City.Widest`).
- Illustrations, movies and the title get side panels made from the same picture, blurred (`Wings`, `LiveMist`).
- In the fall through the clouds, each distant strip gets a copy on both sides (`Event.Stretch`).

## Speed

`F3`, or Start and Select together, shows the frame rate and how each frame is divided among our code, the engine and waiting. `--misure=file` writes every frame above 20 ms.

- **Glow** (`StageGlow`) was most of a frame on a phone. It now takes at most seven reads per pixel from reduced levels, with the same average light.
- **A sheet drawn through a frame** must set `SpriteSheet.Frame`, which skips what the frame hides. Without it a single-screen menu drew everything ten times over.
- **Models needed soon are read in the background** (`GlbAhead`): the battle background on entering a zone, the next zone when its door is less than 1,200 units away, all the enemy shapes of a zone (`Herd.Warm`). Small models that come back everywhere are opened once: `GlbScene.Copy` keeps the last 64 and gives each caller a copy with its own materials. Shapes and animations are shared and must not be changed.
- Only files and pictures are read in the background. **Materials, textures and nodes are always created on the main thread**, or the engine's identifiers get mixed up.

## Where the data is

Only `Where.cs` knows: `uscita` next to `viewer` or next to the executable, in `Documents/smt4`, or in the app's folder; `--dati=folder` says it by hand. Where there is no command line, arguments are written in `argomenti.txt` next to `uscita`.

## The on-screen controller

`viewer/touch` has two files with nothing of this game in them. Copy the folder into another Godot C# project and add `TouchPad` to the autoloads. `TouchBoard.cs` is the logic, does not know Godot and has its tests. `TouchPad.cs` draws and sends the events of joypad 0, so the rest of the program does not notice.

- It appears at the first touch, which presses nothing, and disappears with a keyboard or a real controller.
- `--touch=1` turns it on with the mouse, `--touch-mostra=1` shows it from the start, `--touch-grande=1.2` and `--touch-chiaro=0.4` change size and opacity. On a phone the last two are in `user://touch.cfg`, section `[touch]`, `size` and `opacity`.
- `Fingers.cs` says which parts to show on each screen.

## Arguments for tests

They go after `--`, as `--name=value`. The explained list is at the top of `Battle.cs`, `Field.cs`, `City.cs` and `Event.cs`. Names are still in Italian and will be changed all at once.

| Scene | Arguments |
|---|---|
| Battle | `riserva` `app` `gruppo` `evento` `livello` `difficolta` `seme` `ospite` `vesti` `comincia` `demoni` `solo-flynn` `fondale` `senza` `fotogramma` `tasti` `legge` `fermo` `caduto` `foto` `battaglia` `disposizione` |
| Field | `mappa` `zona` `arrivo` `da` `verso` `camera` `percorso` `giri` `nemici` `seme` `vesti` `evento` `senza` `aria` `tasti` `foto` `luoghi` |
| City | `citta` `negozio` `taverna` `scheda` `evento` `tasti` `premi` `passo` `foto` |
| Event | `evento` `passo` `premi` `attesa` `foto` `eventi` |
| Title | `titolo` `passo` `foto`, and `--avvia`, which presses A by itself |
| where the story is | `bandiere` `demoni` `compagni` `borsa` `soldi` `incarichi` `fatti` `nome` |

- `--foto=file.png` saves a picture and quits.
- `--tastiera=W:30:10,V:60:2` presses real keys: which, from which frame, for how many. `--tocchi=0.5:0.7:90:4` puts a finger down: where in the window, from which frame, for how many. With two more numbers (`0.9:0.2:90:30:0.9:0.8`) it is dragged there meanwhile. `--col-mouse=1` does the same with the mouse, which does not bring up the on-screen controller.
- `--traccia=1` writes every script command with the step it took, the voices and, in battle, turns and hits.
- `--guasto=battaglia` causes an error on purpose. Errors appear in red at the top of the screen and in the log (`Trouble`).

## The developer menu

`DevMenu.cs`, only in builds made with `Developer=1` (`dotnet build -p:Developer=1`, or the variable in the environment when Godot exports). Normal builds do not contain it. It opens with F8, or with the DEV button: on the title screen, with the frame counter on (Start and Select together), and in whatever was started from it.

It opens ready-made saves, random and story battles (with a test party of a chosen level or with the current one), any place and any scene. It can also heal the party, raise levels, add money and App points, raise and lower flags, leave the enemies with 1 HP and take the enemies off the maps.

What is started from it saves in `user://dev/saves`, so the player's saves are not touched. The ready-made saves are `*.json` files in `viewer/developer`, which git ignores: whoever makes the build adds their own, and `developer/*.json` to the include filter of the export.

A battle started from it ends with a choice: A plays it again, B goes back to the menu. The open game is put back as it was before the battle, won or lost.

For tests: `--dev=save:3`, `battle:20`, `story:8`, `place:10/2/1`, `scene:e001_01`. `who:Merkabah` lists the battles where someone is; `figure:Merkabah/2.9/640/1400` shows an enemy by itself on a plain color, so many times larger, where seams show at once.

## Saves

The game's two slots are written and read from the camp menu, Burroughs, Save and Load. There are two more files in `uscita/salvataggi`, or where `--salvataggi=folder` says: `automatico`, written on entering every place if the party is standing (`Playthrough.Fit`), and `salvataggio`, the quick save. Load Game in the title lists the game's slots first and then these two. A file that cannot be read is reported and not opened. Volumes are part of a save, as in the game. Domains and events do not allow saving.

## The automatic player

`--pilota=file` plays by itself from the title, following a list of lines: it presses keys, finds its way (`Footpaths`), fights, negotiates, rests, and reopens the save when it loses. The lines it understands are at the top of `Pilot.cs`. With `--headless --fixed-fps 30 --disable-vsync` a playthrough from New Game to Alraune takes less than ten minutes.

**How it fights** (`Burroughs.Battle/Tactician.cs`). It is a test player, not a rule of the game. For each move it counts the HP taken and the icons left, and the icons are worth what those next in line could do with them. The forecasts use the formulas of a real action without drawing numbers (`BattleRules.Foresee`). It knows everyone's resistances from the start, like someone who plays with a guide open. It does not know what the enemies will do, does not choose demons for the next boss and does not use Swap.

Useful options: `--senza-aiuti=1` keeps it from raising the party's level after ten defeats; `--dita=1` with `--touch=1` makes it play with fake fingers on the controller; `--ripresa` plays calmly through the menus, for filming; `--persona` adds irregular timing and choices that are not always the best.

## Automatic tours

They open what the player never meets. They end with a `FINE` line, and with exit code 1 if something broke.

| Tour | Command | What it does |
|---|---|---|
| scenes (`SceneTour`) | `Event.tscn -- --giro=eventi --volte=40 --seme=3`, then `luoghi`, `taverna`, `citta` | starts every procedure of every script with random answers, flags, quests and bag, until its commands have all run |
| triggers (`Field.Cues`) | `Field.tscn -- --giro-inneschi=tutti` | for every row that ties a script to a point, puts Flynn in front of it and checks that the right one starts |
| places (`Field.Tour`) | `Field.tscn -- --giro-luoghi=tutti --passi=300` | enters every zone from every entrance three times, walks at random, and reports falls, errors and doors that cannot be reached |
| Domains | the same with `--giro-luoghi=domini` | random layouts; checks that exit, chest and marked cells can be reached |
| side quests | `compi N` in a list for the automatic player | takes the quest and visits each of its scenes until it is complete |

## Who draws what

| File | What |
|---|---|
| `GlbScene`, `StageMotion`, `StageBoards` | load the GLB files and use their `extras`: shaders, lights, scrolling textures, bones that face the camera |
| `StageGlow` | glow and screen filter |
| `Shade` | shadows |
| `EnemySprite` | animated 2D figures |
| `Hero`, `Herd`, `Crowd`, `Fixtures`, `Trove`, `Signs`, `Alarm` | what stands on a map |
| `BattleMenu`, `BattleBanner`, `BattleResult` | battle menu, captions and results screen |
| `CampMenu`, `SkillBook` | camp menu; names, help and icons of the skills |
| `Battle.Effects.cs`, `Battle.Sounds.cs` | effects, camera, music and sounds of the battle |
| `BattleTale`, `Battle.Parley.cs`, `Battle.Results.cs` | battle scripts, negotiation, end of the battle |
| `EventView`, `QuestView`, `FilmedScene`, `NameEntry`, `PlaceTitle` | what the events put on stage |
| `Talkers` | the demons that talk from up close, Charon included |
| `Sounds`, and `Ambience` in `Burroughs.Field` | effects, voices, music; sounds placed on the maps |
| `Sprites` | pieces and fonts of the interface |

## Menus on one screen

Menus are drawn in the coordinates of the 3DS's lower screen and moved according to `config/hud_layouts.txt` (`HudLayout`).

## A Godot fault to know about

Without a screen, thousands of frames pass every second while the audio thread is still reading the volumes, and Godot crashed inside `AudioServer`. In runs without a screen volumes therefore do not move (`Sounds.Slide`, `Source.Turn`), and when playing they are touched only if they really change.
