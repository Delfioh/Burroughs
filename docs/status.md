# Status

As of 1 January 2027. In these guides **Pocky** is a native port of the original program, made by static recompilation and used as the reference: the same scene is run in both, from the same saved state, and the results are compared.

## Three measures

They answer different questions, and all three are weighted estimates except where a count is given.

| | | |
|---|---|---|
| How much of the original is present | about 97% | StreetPass, Digital Devil Service and downloadable content are left out |
| How much has been run at least once, by a person or by the automatic player | about 96% | 1,487 encounters out of 1,487, 114 side quests out of 114, every zone entered |
| How much has been compared with the original while it runs | about 83% | the rest was read in the original program and seen running only here |

| Part | Weight | Present | What is missing |
|---|---|---|---|
| Battle rules and enemy AI | 20 | 98% | all 86 AI commands are there; see the cases below |
| Negotiation and growth | 6 | 98% | |
| Events and dialogue | 15 | 97% | 375 script commands of the 387 that the game uses; the others belong to scenes that have their own code here |
| Field | 12 | 97% | the cases below |
| Towns, tavern, shops | 6 | 97% | customers of the Tokyo bars seen only here |
| Sound | 5 | 97% | StreetPass voices; the vibrato and width of a few sounds are set by ear |
| Camp menu, equipment, Apps, saves | 9 | 96% | |
| Skill effects | 8 | 96% | ten effects that the tables name and no file contains |
| Fusion | 6 | 98% | |
| Compendium | 3 | 95% | comparison with the running game |
| Terminals | 3 | 98% | Burroughs' gestures during the trip |
| Overworld | 5 | 98% | |
| Endings, credits, New Game+ | 2 | 97% | a second cycle has not been played to the end |

## What has been verified, and how

| Method | Parts |
|---|---|
| Number by number | 12,943 battle actions replayed one by one (two differ, and neither is a rule); weapons, passives, turn order, counterattacks, guests, growth, escape; walking and camera in every zone; roaming enemies on the maps and on the overworld; the commands of all 1,083 scenes and of 401 story battles; volumes |
| On pictures or on exact moments | 72 battle backgrounds, 968 skill effects, 908 scenes out of 909, title, endings, terminals, towns, battle timings |
| By eye only | Flynn's run, some close-ups, rooms, figures in battle events |

The automatic player has reached all four endings. One of them was reached from New Game at normal difficulty with no help, in about 66 hours of game time and with about 75 defeats; for the others the party was raised to a high level on the way. It resumed from autosaves when the player itself got stuck and had to be corrected.

**What this does not prove.** People have played only the first hours. The automatic player does not notice something that looks wrong. Most side quests were completed with a level 99 party, which tests their scripts and not their difficulty.

There are 1,512 automatic tests for the projects that do not depend on Godot. The viewer has none: it is exercised by the automatic player and by two tours that open every scene and every zone.

## Differences by choice

| What | Why |
|---|---|
| One screen | the lower screen's contents are placed on the main one, following the layout used for Pocky |
| Frame rate, Smooth Animation, Upscaling Filter, HD Textures, Clean Edges, 3D Resolution, right stick camera | additions, in Options; see [viewer.md](viewer.md). Comparisons are made with them off |
| Save files | our own format. There is an autosave and a quick save besides the game's two slots |
| Import 3DS Save, on the title | turns a decrypted save of the original into one of ours: see [save-import.md](save-import.md) |
| M for the camp menu, F5 and F6, Start and Select | shortcuts that the original does not have |
| On-screen controller | the 3DS did not need one |
| Names | the forbidden word list belongs to the 3DS system, not to the game: here any name is accepted |
| Load with no saves, unavailable entries in the title | shown in grey; in the original nothing is grey |
| Party and Stock panel over the world | a dark backing, because on one screen the slots would be too bright |
| The camp menu opens at once | in the original about fifteen steps pass |

## Known gaps

**Battle**
- Skills that summon or buy through Digital Devil Service (201 to 250, 387 to 398).
- Who covers whom among effects and enemies is decided from the center of each rectangle, not pixel by pixel. A very slanted one can cover everything or nothing.
- The order of transparent materials follows the file. In the original it can depend on the zone visited before.
- In the status window of a group of enemies, which of its faces is shown is measured on a single group.

**Menus**
- In Sort, closing with B was once seen to leave free slots grey in the original. Tried again in seven ways (commands, Summon with one chosen from either side, a free slot in the party, small boxes): it never came back, so nothing was redone.

**Imported saves**
- Unassigned stat points, the number of defeats, the plan of a random Domain and the room of a town do not come over; some fields of the original are not understood. The whole list is in [save-import.md](save-import.md).
- Tried on early saves of the original and on late ones built for the purpose, never on a late one played by a person or taken from a console.
- Not available on Android.

**Not included**
- StreetPass, Digital Devil Service, the shop and the download of extra content. Support for extra content in an optional folder is planned and not written.

## Measured, but the function was not found

These behave as the original does in the cases that were measured. Which function decides them is unknown, so other cases may differ.

| What | Where |
|---|---|
| the shadow is the plain outline seen from the light, without comparing depth | `StageShader.Shadow` |
| the targeted enemy flashes white, 15 steps up and 15 down | `Beats.Aimed` |
| the battle menu coming in, button by button and row by row | `Beats.Enters`, `BattleMenu.Begin` |
| the PLAYER and ENEMY strip sliding away | `Beats.RibbonOut` |
| the room's lights in the fusion rite and the distance of the newborn | `StageLight.Around`, `Rite.Reach` |
| a fusion's result goes to Stock even when a party slot is free | `Playthrough.Bring` |
| wrapping from one edge to the other in the camp menu | `CampMenu.Move`, `Step` |
| a fallen demon leaves its slot and goes to Stock, dead; Flynn stays on the ground | `Battle.Bury`, `Playthrough.Bury` |
| steps of Swap, Sabbatma and Invitation | `Beats.SeatDown`, `Battle.Crosses` |
| where the cursor can stop in the party panel | `CampMenu.Reachable` |

When something cannot be read or measured, it is left out and listed here rather than guessed.

## What comes next

1. A second cycle after an ending, and more seeds for the automatic player.
2. Comparing what has only been read.
3. People playing, on different phones and computers.
4. Later: an optional folder for high resolution textures, drawings and models, with the same names as the converted data.
