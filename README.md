<h1>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/logo-dark.svg">
    <img src="docs/images/logo-light.svg" alt="Burroughs" width="420">
  </picture>
</h1>

> **Development in progress.** The story can be played from the title screen to all four endings, but this is not a finished release: see [Status](#status) for what has been verified and what has not.

Burroughs is a game engine written in C# on top of [Godot](https://godotengine.org) that plays **Shin Megami Tensei IV** (Nintendo 3DS, 2013) from a copy of the game you own. It reads the original data files and runs the original scripts; battle rules, field movement, menus, rendering and sound are code of this project.

It runs on Windows, Linux and Android.

**No game content is included.** Story, dialogue, tables, maps, models, pictures, music, voices and movies stay in your own dump, and without one the engine has nothing to show. Please do not ask for game files, and do not post them in issues.

This is an unofficial, non-commercial project. It is not affiliated with, endorsed by or connected to ATLUS or SEGA. Shin Megami Tensei is a trademark of its owners.

## What it does

| Area | Contents |
|---|---|
| Battle | Press Turn order, damage, ailments, passives, counterattacks, negotiation, the enemies' own AI scripts, guests, reinforcements, auto-battle |
| Field | movement and collisions on the original maps, camera, roaming enemies, ladders, holes and passages, chests, relics, Domains, the Tokyo overworld |
| Story | an interpreter for the game's script files, dialogue with voices, Challenge Quests, towns, tavern, shops, the four endings and New Game+ |
| Demons | fusion, compendium, skill inheritance, level-up gifts and evolutions |
| Presentation | the original models, effects, 2D demon animation, screen filters and glow, music and movies |

Differences from the 3DS version:

- **One screen.** The contents of the lower screen are placed on the main one.
- **Frame rate, smoothing, upscaling, high-resolution textures and resolution.** See [Picture and performance](#picture-and-performance).
- **Input.** Keyboard, controller and touch screen. Menus can be touched directly, and the right stick can turn the camera.
- **Wide screens.** The view is wider rather than stretched.
- **Not included:** StreetPass, Digital Devil Service and downloadable content.

## Picture and performance

These features are not in the original game. They are in the Options menu of the title screen. With the frame rate at 30 and the other picture options off, motion and 2D art are as on the 3DS.

| Option | Values | Default |
|---|---|---|
| Frame Rate | 60, 30, or the display's rate | 60 |
| Smooth Animation | on, off | on |
| Upscaling Filter | off, 2D, 2D + 3D | 2D |
| HD Textures | off, or one of the packs found | off |
| Clean Edges | on, off | off |
| 3D Resolution | auto, 100%, 75%, 50% | auto |

**Frame rate.** The rules, the scripts and the random numbers always advance 30 times a second, as on the 3DS, so a higher frame rate does not change how the game plays. The frames in between show characters, camera and effects part of the way from one step to the next.

**Smooth Animation** extends this to what the original draws as separate pictures:

- The demons in battle are 2D drawings made of layered pieces, with a limited number of poses. When a drawing is opened, the engine works out in the background which piece of one pose becomes which piece of the next, and where its points go. Both pieces are then bent towards each other on a mesh of triangles and blended. Pieces with no match, such as flames and lightning, switch as they do in the original.
- Menus, gauges, damage numbers, turn icons and notices also move between steps, and dialogue letters fade in.

**Upscaling Filter.** The original art was made for a 400x240 screen. The filter is a shader that runs while drawing, so it needs no enlarged textures in memory and adds no loading time.

- *2D*: portraits, demons, menus and text. Colors blend between similar neighbors, and diagonal edges are rebuilt at 30, 45 or 60 degrees, following the published xBR method with code written for this project. Letters are rebuilt from their shape.
- *3D*: textures seen from closer than their own resolution are sampled with a Catmull-Rom curve instead of the graphics card's linear filter, which keeps them sharper. Very close up, the small squares left by texture compression are smoothed out while strong edges stay.

**HD Textures.** High-resolution texture packs made for the Citra and Azahar emulators work as they are, from a folder or a zip. Put the pack in a folder called `packs` next to `uscita`; on a phone, leave its zip in Download. The first time, the engine matches the pack with the converted data in the background. Packs replace portraits, demons in conversation, backgrounds, menus, maps and lettering, but not yet the textures of 3D models. No pack is included.

**Clean Edges.** The original adds a blurred, tinted copy of the screen to itself, which leaves colored, slightly blurry edges around figures. This option keeps its light and color without the blur.

**3D Resolution.** The world is drawn at the display's resolution, while menus, text and demons always stay at full resolution. In automatic mode the engine measures the frame time and, when it cannot hold 60 frames a second, lowers only the 3D world to 85, 70, 60 or 50%. It goes back up when there is room, and it remembers what each place could sustain.

**Anti-aliasing.** 4x MSAA at full 3D resolution and 2x below it. On Android it is off below 100%, because of a bug in Godot 4.7.2, and in one scene.

**Wide screens.** Illustrations and movies, which are narrower than a modern display, get side panels made from a blurred copy of the same picture.

Start and Select together (F3 on a keyboard) show the frame rate and how each frame's time is spent.

## Status

Estimates as of 1 January 2027, explained part by part in [docs/status.md](docs/status.md):

| | |
|---|---|
| Features of the original that are present | about 97% |
| Code that has been exercised in play, by a person or by the automatic player | about 96% |
| Behaviour compared with the original game while it runs | about 83% |

- All 1,487 enemy encounters and all 114 side quests have been completed by the automatic player, and it has reached all four endings.
- 12,941 of 12,943 recorded battle actions give the same result as the original, random numbers included.
- People have played only the first hours so far. Expect defects beyond that point, especially visual ones, which the automatic player cannot see.
- The Android build is tested on one phone.

## How it was made

The behaviour was worked out by reading the original program and by running it side by side with this engine. Comments cite the addresses of the functions that were read (USA version 1.0.0), so that every rule can be checked. **This is not a clean-room reimplementation**: the same people and tools that read the original wrote this code.

**The project is AI-assisted.** Much of the code, the tests and the documentation was written with Claude, an AI model by Anthropic. The project's creator is its lead developer: he decides what is built and how, reviews the code, and tests the builds on real hardware.

## Building

You need:

- your own decrypted dump of Shin Megami Tensei IV, **USA version** (`.3ds`, `.cci` or `.cxi`);
- the [.NET SDK](https://dotnet.microsoft.com/download) 8 or later (10 for the native Android build);
- [Godot 4.7.2, .NET edition](https://godotengine.org/download);
- [Rust](https://rustup.rs), for the extractor;
- [ffmpeg](https://ffmpeg.org), optional: without it the movies are skipped;
- about 6 GB of free space.

### 1. Unpack the dump

```
cd tools/extract
cargo run --release -- "path/to/your dump.3ds" path/to/game
cd ../..
```

This writes the game's files in `romfs/` and its program in `exefs/`.

### 2. Convert the data

```
dotnet run --project Burroughs.Probe -c Release -- path/to/game --ffmpeg path/to/ffmpeg
```

It takes several minutes and writes everything in the `uscita` folder, which git ignores. At the end, look for the words `PROVA INTERROTTA` in `uscita/rapporto.txt`: they mark a step that failed. One step can be repeated by itself with `--solo` and a word of its title. Formats and folders are described in [docs/data.md](docs/data.md).

### 3. Build and run

```
dotnet build viewer
godot --path viewer
```

On Windows, `play.bat` does both. Set the `GODOT` variable to the path of the Godot executable. If you also set `GAME` to the folder written in step 1, it converts again when a newer version needs more data.

### 4. Tests

```
dotnet test Burroughs.Tests
```

The tests use made-up data and need no game files.

### Android

1. Convert the data on a computer, then run `prepare_phone.bat`, or zip the `uscita` folder yourself.
2. Copy the zip and the APK to the phone's **Download** folder and install the APK.
3. Open Burroughs, give it access to the files and choose Import. Afterwards the zip can be deleted.

Android 11 or later and a 64-bit phone are required. Building the APK, and the version compiled ahead of time with NativeAOT, are described in [docs/android.md](docs/android.md).

**The zip contains files of the game. It is for your own phone only.**

## Controls

| | Keyboard | Controller |
|---|---|---|
| Move | arrows or WASD | left stick |
| Confirm / cancel | Enter / Esc | A / B |
| Turn the camera | Q, E | L, R, or the right stick |
| Sword | Space | Y |
| Camp menu | M | X |
| Enlarge the map (needs the Mapper app) | Tab | press the left stick |
| Quick save | F5 | Start |
| Difficulty, once the story allows it | F6 | Select |

On a phone the controls appear at the first touch.

## Where things are

| Folder | Contents |
|---|---|
| `Burroughs.Formats` | readers for the game's file formats |
| `Burroughs.Models` | conversion of models and materials to glTF and Godot shaders |
| `Burroughs.Battle` | battle rules and enemy AI, without any dependency on Godot |
| `Burroughs.Field` | movement, collisions, roaming enemies, the map |
| `Burroughs.Events` | the script interpreter, dialogue, towns, menus' logic |
| `Burroughs.Play` | the state of a playthrough and the save files |
| `Burroughs.Probe` | the converter |
| `viewer` | the Godot project: scenes, drawing, sound, input |
| `Burroughs.Tests` | automatic tests |
| `tools/extract` | the unpacker |
| `config` | where the lower screen goes on a single screen |
| `android`, `coverage` | build scripts for Android; line coverage |
| `docs` | guides, starting from [docs/architecture.md](docs/architecture.md) |

## License

The code is under the [MIT License](LICENSE). Third-party code keeps its own licenses: see [THIRD-PARTY.md](THIRD-PARTY.md). The license covers this project's code only and gives no rights over the game.
