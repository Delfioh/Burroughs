# Battle

All of it is in `Burroughs.Battle`, without Godot. The addresses in the original program are in the code comments; this guide explains how the pieces fit together. "Pocky" is the recompiled original, used as reference. Scripts and recordings named here as `attrezzi/…`, `laboratorio/…` or `registri/…` are test tools kept outside this repository; they are cited to say how something was checked.

| Type | Role |
|---|---|
| `Fighter` | a combatant: HP, stats, ailments, skills, equipment, growth |
| `Battlefield` | who is on the field, whose turn it is, the script flags, the random number generator |
| `BattleRules` | a single action: hit chance, damage, ailments, critical hits, Smirk, counterattacks, items, the start, escape |
| `TurnIcons` | the Press Turn icons and what each outcome costs |
| `Rounds` | the turn order, and the ailments between one action and the next |
| `EnemyMind`, `ScriptRunner` | the AI: runs the enemy's script |
| `Growth`, `Spoils`, `ResultCard`, `Allotment` | rewards, experience, levels, the results screen, points |
| `Banners` | the timing of the on-screen messages |
| `StagingBook`, `Staging` (in `Burroughs.Formats`) | the staging of each action: which effects, where, when, which sounds, what the camera does |

## A turn

1. `BattleRules.EnemiesBegin` decides who goes first; after a sword strike, `Ambush` wounds the enemies.
2. `Rounds.Begin` lines up the party, `BattleRules.IconsOf` gives the icons.
3. For each combatant: `Rounds.Current`, `Rounds.Wakes` (asleep? panicked?), then the action with `BattleRules.Perform`, `Use` or `Flee`.
4. The icons are spent with `TurnIcons.After` according to the **worst outcome** among all the hits; then `Rounds.Done` applies contagion and poison.
5. The counterattacks that were booked come next: `BattleRules.Answer`, in reverse order of booking.
6. When the icons run out, `Rounds.Finish`; the partner acts (`Rounds.Guest`), then the other side. Combatants that drain themselves lose their HP here.

| Outcome | Cost |
|---|---|
| normal, no effect | one icon, flashing ones first |
| weak point, critical hit | one full icon starts flashing |
| pass | half |
| miss, nullified | two |
| repelled, absorbed, failed escape | all |

## How an action is shown

The staging comes from `Skill2EffectData.bin`. The converter reduces it to `tabelle/regia.txt`, with one row per action and per side of the field: the second row is for what lands on the party, whoever did it (`0x003CF124`). Plain
attacks are in table 38, row style × 3 + (0 one target, 1 all, 2 random). Times are in steps of one thirtieth of a second from the start of the staging.

| Step, ours / theirs | What happens |
|---|---|
| 0 | the staging starts: `hatu_atc` on the actor (the enemy or the portrait), then the radial lines |
| 2 | the name label appears, and the camera moves to the target (measured in Pocky, `Banners.LabelComes`) |
| 10 / 18 | the effect of the action |
| 13 / 21 | the hit: numbers, sound, the falling enemy |
| 44 | the label goes away. The camera returns to its place only when the numbers have faded and the falls are over (`0x00345FB0`); if a script speaks after the action, the script decides where the camera goes, with a single fade (`Battle.Owes`) |

- **Effects** (`.eft`: `EffectFile` reads them, `EffectPlay` animates them): rectangles that run at **60** steps per second. An effect already makes two steps in the
  frame in which it is created. A `_53` or `_35` at the end of an image name is cut off. **All 968 effects were checked against Pocky**, rectangle by rectangle and with the game's real random rolls (`attrezzi/effetti_tutti.py`): same position, color and order.
  Sines and cosines come from the game's table (`0x00407FC0`), which is exactly zero at the quarter turns: with the C# functions, a spark at 90 degrees started from the wrong side. An effect ends at the duration written in its file (`0x00200B38`).
- **Camera on the target** (`BattleCamera.During`, `CameraAim`): the chest ends up in the middle of the screen, and the push-in of the encounter is already included (`0x003D704C`, mode 1; the branch at `0x003D8A60` is not used alone. Measured on the Centaur).
  Moving forward, the camera gets no closer than 26 (76 for the back row). On hordes it does not move forward and does not tilt, and only their height counts (`0x00344830`).
- **Where**: `EffectPlace`, twelve places (`0x003DD8AC`). On enemies, effects are scaled up 5.6 times; the drawing tells where the chest and the feet are (`NkdwFile.Heights`).
  On portraits one unit is 32 pixels, and what falls outside the piece of the lower screen that we show is not visible. Place 6 is in front of the camera, ten units beyond the enemies, and is
  scaled up too; places 7 and 12 are on the lower screen, that is, on the portraits. In a horde and in the front row the effect shrinks with distance (`0x002249C0`).
- **Scene tint** (`SceneTint`): it is at the end of the effect file, up to four colors with their times, taken from a table of fourteen (`0x00433A70`). It is the ambient light of the
  backdrop. Only the first effect of the action that has one counts (`0x003D9C18`), and at the end the light returns to normal in 10 steps (`0x00221B18`). `TONE` is something else: it lights up again the enemies left in dim light.
- **How effects are layered** (`Battle.Layers.cs`): over the glow (measured) and over every enemy, even one that is nearer. The game draws them without testing the depth, unless bit 3 of the layer's mark
  is on (`0x001AADE4`, mark at `0x150` in the file), and none of its 968 files has it: two of version 15 do, and it is cleared while loading (`0x0024A2E4`). Measured by switching the bit on in memory: only then
  slanted rays are cut along the plane of the figure. Until 02/01/2027 we hid them behind the nearest enemy, which was our own guess. The GPU discards transparent
  pixels (`0x001AA19C`): this only shows in mode 3, where the rest is solid, as with the rocks of Ragnarok. The images are sampled smoothed, not blocky.
- **Which side the camera looks from** (`BattleCamera.Beside`, `0x003D6870`): each party slot has its own (-12, -6, 6, 12), and the height depends on the size of the demon, small or large (`Demon.Build`). The camera stays on the actor's side
  until the hit. Afterwards it eases straight to the side of whoever acts next, or to the center if the enemies act next, also on victory (`Settle`). In auto-battle it does not move to the target, not even with two enemies. Measured in Pocky.
  The tilt is the target's offset in pixels divided by 150, at most one, taken while the camera is still to the side.
- **Camera**: in the menu each party slot has its own side, except in 73 story encounters (flag 26, `Formation.Centred`), where the camera stays in the center. During one of our single-target actions it looks at the target, moves closer and tilts
  toward the edge; during the enemies' actions it stays still. Commands 16, 17 and 18 turn the gaze without moving the camera: it looks at a point 44.5 units away. At the end the two views blend in 7 steps.
- **Numbers**: digits, `HP` and a word: red `DAMAGE`, yellow `RECOVERY`; purple and green are the MP colors, which we do not show yet. Each digit grows around
  its center, overshoots to 145% and settles in 7 steps; `HP` and the word slide in from the right. 25 steps in all, the last 7 fading out (`Banners`).
  **Where**: the enemy's chest, or the center of a horde (the first vector of its `arngmt` file), two units forward (`0x0023CE64`), offset by (−1.7, 2, 0) in the world (`0x00493560`).
  `Weak!` and `Critical!` go to the same place, `Block!` and `Miss!` have no offset (`0x00344F2C`).
  **When**: the staging has three steps: at +0x190 for HP and number (`0x002282A0`), at +0x192 for the word and the flinch (`0x00228244`, different in 242 rows out of 975; in `regia.txt` it is `?N`), and at +0x194 between one hit and the next.
  If the fall is of mode 1, the number also waits for the target (`0x003CD9B0`). The number shows 4 steps after its command, the word 7 (measured).
- **Bar and panel**: the HP bar jumps to the new value at once and leaves a trail, orange, or green for healing: it holds for 10 steps, then retracts in 10. At 20%
  of the maximum or less, bar and digits are red (`0x002BEAE4`). The panel of the combatant that is hit lights up in three colors in a row, seven steps each: the staging chooses them
  (`Staging.HuesAt`, `0x00257890`; `lampo` rows of `regia.txt`). To see it with Flynn down: `--caduto=1`.
- **A demon that falls** (measured in Pocky): a cross and a darkened portrait 33 steps after the hit, then the panel fades away over twenty steps, then EMPTY. The demon goes to the stock dead, and stays there even after the victory. The automatic player fills the slot with Swap. Tests: `--tasti=cade:1` (the first one falls), `fragili` (everyone at 1 HP), `flynn` (the others pass until it is Flynn's turn).
- **Reviving** (Recarm, Samarecarm, Revival Bead) opens the party window: the cursor is on the first fallen member, the living ones are greyed out; whoever is revived stays in the stock. Recarmdra only applies to those on the field (`0x0028D5C4`).
- **Screen shake**: 10 steps when one of ours is hit, 3 at the arrival of each enemy.
- **From the field** (`viewer/Melt.cs`; counters at `0x00109FD4`, drawing at `0x00113708`): the last image stays frozen and two additive patterns grow over it, `common/enc_01` (lines) and `enc_02`
  (dots). From step `n` = 3 after the contact: lines `7·(n−6)`, dots `64·(1−cos(90°·(n−8)/40))`, out of 255. They grow until the battle is ready; then at each step the image loses 18, the lines 10, the dots 4.
  The first sound always comes 25 steps after the contact. If the enemies are already on the field, the game waits until they are ready, and the field image dissolves one step after the sound. If they have yet to arrive, it dissolves **earlier**: six steps, nine in story encounters (`0x0023F78C`, `Battle.ReadyAt`; measured in Pocky on the same contact both ways, and in encounters 2 and 5).
- **From black** (`Melt(Color)`): if the script closed the screen without freezing the image (neither `030` nor `275`: eight scenes), the field does not come back. The screen stays black, with no patterns, and when the battle is ready it brightens in ten steps (`0x0023F884`; measured in Pocky by removing `030` from the script of a Fiend).
- **The entrance, step by step** (measured in Pocky; steps counted from the contact). If we go first: party panels at 28 (or 11 after the dissolve starts, if the enemies are already there), icons two steps later, first vortex at 35, menu 24 steps after the panels; it is the same with 1, 2, 3 or 5 enemies. If they go first: the cry of the one who starts at 24, panels at 30, message and icons at 32, hit 16 steps later. An opening scene starts with the panels, without waiting for the enemies.
- **Icons and strip at the start of a turn** (`0x00206204`, `0x001F52E8`, `Beats.IconEnters`): one icon every two steps, a growing diamond, an additive glow, a figure that is still and then moving. The PLAYER or ENEMY strip comes in diagonally in four steps. If they go first, the icons come in with the message; if we go first, two steps after the panels; if there is a scene, after it. At the end of a turn the strip leaves seven steps before the new icons (measured).
- **Enemies already on the field or arriving**: in story encounters they arrive one at a time as in the others, except with flag 5 (129 encounters) or when they go first (`0x00338F38`). In those cases they are already there, and instead
  of `0x1D4` and `0x1D0` only `0x17B` is heard (`0x0023F78C`, `0x0023FD6C`; `Battle.Posed`). The music always starts 8 steps after the contact. In a later wave they always arrive one at a time, whatever the flag and whoever starts (`0x0023FD5C`, `Battle.Relieve`; times read in table `0x00439A20`).
  Measured in Pocky (encounters 2 and 3): the notice that reinforcements have appeared starts as soon as the action is over, the hole opens 10 steps later (`WaveLoads`), and a speaker waits
  until all have come in: one every 4 steps, the figures of a horde one per step (`Battle.Queue`). When a hit ends a wave, our turn strip leaves 6 steps earlier than in Pocky.
- **Arrival**: `Move_on_c`, one enemy every 4 steps. A **horde** arrives one figure per step, starting from the one nearest the middle, with `Move_onG_c`, which is faster and has no screen shake (`0x0023FD38`, table `0x00439A20`, order `0x0019D6CC`; `Horde.Coming`). **Fall** after a plain attack: black from the step of the hit, fades out in 15. The other falls are described below.
- **How an enemy dies** is decided by the **skill**, not by the enemy (`Skill.Death`, byte `+0x57`, `0x003D3B70`): 0 fades to black; 2 to 14 use a model from `battle/dead_effect` with the
  demon's drawing on it (`viewer/Battle.Falls.cs`). The converter puts them in `battaglia/morti/NN.glb`. Trembling, duration and sound: `caduta` rows of `regia.txt`.
  The square is centered on the middle of the figure, except for the 29 drawings listed in `battle/devil/DeadEffectOffset.tbb` (`centri.tbb`): the number of the drawing, not of the demon, and the point to put in the middle; 0 means halfway. The square is widened as much as needed (`0x00340A08`, `0x00340C30`, `BossDeath.Around`). The file is loaded by the table list at `0x0049382C`, entry 59. Without it, Arachne burst off center, on the edge of the square.
  The model starts 2 steps after the sound, because it waits for the portrait of the figure (`0x0034417C`).
- **Staying on their feet** (flag 6, encounters 75, 77, 78 and 79: `Formation.Lingers`): whoever falls stays still where they are and disappears abruptly when the results come up, so that the script can still make them speak (`0x003CF6B0`, `0x00240820`; seen in Pocky by setting the flag in another encounter).
- **No rewards** (flag 8, `Formation.Unpaid`: encounters 7, 60, 75, 77, 78 and 79): once the battle is won the game goes straight to the scene, with no results, experience, macca or items (`0x001FD7E0`; seen in Pocky). In those six the script ends the battle anyway.
- **Missing procedures**: encounters 180 and 186 register a procedure that does not exist in their script. The game does not find it and carries on (`0x00291018`, `0x002971E4`), so the engine must ignore it too, or it gets stuck at the victory.
- **Instant death** outside Light and Dark (guns, 18, 177, 262, 270): first a roll is made against the Death's Door percentage of the target (`+0x216`, `0x003BDB68`): 100 for Flynn, 100 or 0 for demons and enemies. Bosses are at zero: they never die this way.
- **An ailment that does not stick here**: encounter 261 (training 2) takes a hundred points off ailment 5 (`Formation.Tilt`).
- **Hordes** (`Horde`): the figures fall one at a time, each with its own model and delay, counted over all the figures on the field (`0x0023E688`) with the `DEAD_LEGION` row, or `DEAD` if that is missing (`0x00228060`); in
  mode 5 with 40 figures or more there is no delay. Only one sound per step. A killing blow takes them all (`0x003DE10C`). If the horde survives, the surplus figures leave (`0x002553EC`): with `m = max(3, figure / 10)`,
  `max(m, (figure + m) · PV / PVmax)` remain (`0x002555AC`), the farthest from the center leaving first (`0x001920C8`), never the leader (`0x002556CC`). The leader is the one in the front row with the smallest |x| (`0x003348AC`).
  To see them: `attrezzi/orda.sh 3 Agi 300 "758 764 770 776 782"`.
- **Bosses** have their own death (`BossDeath`, `BossDying`, `viewer/Battle.Boss.cs`): the hit gives a white flash and leaves them standing; then the **script** asks for the death with `0x249` (boss number, demon), says
  its piece, lets the death finish with `0x24A` and waits with `0x24B`. Three models per file (`dead_effect15` for those taller than 512 points, `16` for the others, `19` for four endings), one after the other: entrance, loop, exit.
  Times, backdrop tint, trembling of figure and camera, flashes, the camera pulling back: one row of **156** bytes of `battle/BossDeadTable.tbb`, which declares 124. The converter puts them in `battaglia/morti/NN_1..3.glb` and `boss.tbb`.
  The Minotaur was measured in Pocky step by step: entrance 58, loop 45, exit 104, identical. To see one: `attrezzi/muore.sh 8 "230 334 500 606 720"`.
- **A boss that speaks and then does not ask for `0x249`** (24 encounters) falls after the script like any enemy: one step, sound `188`, black and fade, 34 steps before moving on. Measured in Pocky (`attrezzi/cade_pocky.py 57 821`).
  The turn strip removed with `21D` comes back together with the fall if a living enemy remains; after a won battle it does not come back.
- **Beware of boss save states** (`incontro.py`): the encounter row is written by hand, so the battle does not know its number, the camera stays on the legs and the death row is not found. This does not happen in a real game.
- **Veils** (`ScreenFilter`, `FILTER00`–`10`, factory `0x002467B0`): an image from `interface/BtlFilter` in front of the whole field, even over the glow. The one for
  slashes (8) inverts the colors of what is under it. A veil is never fully opaque: the fade stops rising one step earlier (`0x00340958`).
- **Splashes** (`Staging.Spills`): cells 12–15 of the staging apply only if the action knocks somebody down (`0x003D4D0C`). They hold `DEAD`, the veils and, in 21 skills, `Dead_12` or `Dead_13`.
- **Enemies that fall together fall in turn**: `DEAD` gives the step, order and interval (`StagedFall.Waits`, `0x0023E688`).
- To see them: `--tasti=1,deboli,noi:Agi,0.9,x20/4` casts a skill on enemies at 1 HP and takes twenty screenshots, one every four frames.

The drawing code is in `viewer/Battle.Effects.cs`.

### Draining, and weighing on an alignment

- Life Drain, Spirit Drain, Energy Drain and the like (+0x3E and +0x3F of the row, how much comes back out of a hundred): the damage is a third of the usual, at most 100, to HP,
  to MP, or to both with one roll each (`0x003BDCD8`, `0x003BE55C`). Spirit Drain takes no HP. No more MP can be taken than the target has left. For HP
  the limit is the target's maximum, so the attacker can get back more than the target had.
- What comes back (`0x003CEBA8`) arrives when the volley is over. Nullified, absorbed or repelled: nothing. With ailment 3 only one point comes back.
- Strange Ray and Enigmatic Ray take away half of the remaining MP, with no roll and no damage.
- Macca Beam takes away a fifth of Flynn's macca, Wastrel Beam half, with no damage, whoever uses them (`0x003BCE40`, `0x003D43BC`); if there is nothing to
  take, a message says so.
- One downloadable content skill (317) does 333 for each element that the target nullifies, repels or absorbs, up to 999 (`0x003BDFE8`).
- The message saying that no more can be drained (1002) is in the table of phrases, but no action ever produces that outcome: stats already at the bottom (`0x003CEAF8`) and macca already
  at zero (`0x003D4468`) are the only two (`0x00228AC4`). The game never shows it, and neither do we.
- Panic Caster (117) raises magic by a quarter (`0x0022A9BC`) for the current turn and the two after it (`0x003BFF78`, `0x001FCEDC`), and panics its user. On each of the user's turns phrase 31 is shown, unless there is something worse to say.
- The boss wall (272-275, `0x003C0118`) repels every element but one (`0x002464F0`); that one breaks it, but not if the hit is a critical (`0x002291B0`). Phrases 35 and 34. In Pocky, with the wall given to the party: all hits were sent back except those of its element.
- Stolen macca (73 leaves 80%, 74 leaves 50%, `0x003BCE40`): the macca panel takes the place of the damage number, counts down over ten steps, and when it leaves a message says that some macca is gone (`0x003DDC4C`, times measured). In our auto-battle it shows the same way; not checked in Pocky.
- Two factors of the damage are in the original and not here, because nothing can switch them on: a tripled blow (`0x0022A9E4`, set by bits `0x80` and `0x100` of +0x38, which none of the 400 skills has) and a bonus against one kind of enemy (`0x003BE898`, from
  passives 468, 469 and 470, which are all called "Dummy" and which nobody has).
- Doping (138) raises maximum HP to 130% for the battle, only once and without healing (`0x003C0154`); after the battle the values on the status sheet return (`0x003C1224`).
- **Reinforcements**: Gaki, Mouryo and one boss call another demon (141, `0x003D1600`). The script first says whom (`14D`), then uses the skill: it costs an icon like any other.
  In Pocky, with two Preta facing Flynn: the caller spends an icon, the newcomer stands at -6.752 (the others at -2.251 and 2.251) and acts right away. If it takes the slot of a dead enemy
  it does not take that enemy's position: five calls out of five went to the first gap on the left. The game appears to have an earlier case, using the positions from the file, which never triggered there.
  The newcomer takes the first gap from the left (`0x0033AA2C`, `Arrangement.Gap`; on the right the game's count is wrong and nobody ever goes there), appears seven steps after the hit
  and **already acts in this turn**, after the current actor and according to Agility (`0x0033B3E0`).
- Skill 127 puts back on the field the three highest-level demons among all those standing; on a tie, the race with the lowest number wins (`0x003D0F48`, `0x0032B580`). It can be chosen only if there is someone in the stock (`0x0033FE88`).
- Trafuri (137) always escapes, is greyed out where escape is impossible (`0x0023D99C`) and counts among the escapes in the Play Log. All icons disappear, as with Flee.
- **Where escape is impossible** (310 story encounters out of 401) Flee can still be chosen, showing a 0% chance of escape (`0x003BF424`): the menu closes, after 12 steps a message says that you cannot escape from this battle (`0x003CA724`), and after 56 the same combatant chooses again, without spending icons. Measured in Pocky. In encounters 260-269 (flag 24) escape always succeeds (`0x003BF430`).
- Skill 321 gives three more icons, already flashing, up to nine in all (`0x0026C2F4`); it is greyed out from eight up. Skill 318 raises its user's stats to the maximum, whatever happens to the other side
  (`0x003D5350`). Skill 139 cannot be used on a combatant that already has an ailment (`0x0023D9F4`), and shows only one notice, with the name of
  the receiver (`0x00345AF0`): the usual Smirk notice is silent (`0x003CB91C`).
- Death's Door (77) leaves one HP to a sick target, with the probability written on its status sheet (+0x33 for demons, +0x6B for enemies, eight bits from +0x08 for partners; Flynn always, `0x00337B00`; the roll is at `0x00228F44`); otherwise it takes just one HP (`0x003BE40C`).
- Skill 266, Lucifer's, sends a party demon back to the stock without damaging it (`0x003D4214`); if it picks Flynn it has missed. The slot stays empty.
- Ailments are rolled even for skills that hit nobody (`0x003CCD84`): these are only 117 and 139, which gives Smirk.
- A combatant that pierces a real defense announces it (37, `0x003BD4B4`, `0x00345A80`), even with the normal attack, in place of the skill's phrase.
- **MP go down when the label appears**, not at the hit (measured in Pocky with Zan, Sabbatma and Invitation: not yet two and a half steps before, done by the fourth): the game does the accounting at the start of the action. **HP paid as a cost instead go down at the hit** (measured with Blood Ritual, 123: about forty frames after the icon).
- **Skills paid with HP**: Blood Ritual (123) leaves its user one point, Recarmdra (95) kills the user, who gets no benefit from it (+0x38, bits `0x400` and `0x200`: `0x003D5410`, `0x003D54AC`,
  `0x00218598`). While choosing, the HP bar shows the price, as the MP bar does.
- Sophia's Sword and Longinus do 30% more to those of Law and of Chaos respectively (items, table 2, `+6D`–`+6F`; `0x003BF020`).
- Judgement, Holy Wrath and Sea of Chaos do one and a half times the damage to one alignment only (+0x40, `0x003BED18`): a demon's alignment is in byte +5 of its status sheet,
  Flynn's comes from how far it leans, from 9 up or from -9 down (`0x00247344`).
- On screen (measured in Pocky): HP in red, 12 steps later the MP in purple in their place, 10 steps later the HP in yellow on the drainer, and 12 later the MP in green.

### The notices in the "info" strip

The strip rises from below in eight steps, stays for thirty and goes down in four (`InfoStrip`, `0x0011B1BC`, motions at `0x00403AA8`).

`BattleNotices` chooses the phrase, `BattleBanner.Info` queues them: one at a time, 45 steps each, none in auto-battle (`0x0022A76C`, `0x001B5398`). The texts are the game's: `common.mbm`, `SkillInfoMess.mbm`, and the third table of `SkillHelpMess.tbb`, which has three for each skill.

- **Start of turn** (`0x003D30CC`): asleep, immobilized, chattering, panicked. A combatant that acts anyway says only one of these: mark, sickness, poison (`0x003C06AC`).
- **End of a skill** (`0x003459E0`): the target that fared best is what counts. An attack that lowers stats says that they cannot go any lower only if they were all at the bottom; Tarukaja says that the stat went up even when it did not. The game is like that.
- **Afterwards**: who did not fall, who is smirking (if all four are, a single phrase), who was carried off by the wind, who got sick (`0x003CB610`).
- When the enemies go first, the message is not among the game's texts but in the program (`0x003AE4B4`): `0x003AE354` shows it for 40 steps, together with the red border and the icons. The converter copies it to `interfaccia/comincia_nemico.txt`.

**Attacks that shift stats** (`0x003CE8BC`): Jihad, the aimed blows, several boss skills. Only if the hit lands; if it is repelled, the attacker suffers the shift. It applies from the next action.

## Swap and auto-battle

Read in the original, tested in Burroughs, and both compared with Pocky.

- **Swap** (command 9, `0x003D49C4`, `0x0026C120`) sends a demon from the stock onto the field in place of a standing or fallen one, and costs as much as passing. The newcomer takes the
  old one's place in the turn order (`Rounds.Relieve`, `Battlefield.Relieve`). The entry appears with flag 1025; Flynn cannot be swapped. The window is the party window, and it opens
  even if nobody is in the stock. Key by key, in Pocky:
  - Flynn asks for it: the cursor starts on the first of his demons; once the first one is chosen it jumps to the other side and from there moves only in that half, empty slots included; B returns to the first;
  - **a demon** asks for it: the demon is already selected and can only have itself replaced or go back to the stock (the help text says to select yourself for that), and B exits;
  - a demon that goes to the stock leaves its slot **empty**, showing EMPTY: the others do not move (`BattleMenu.Slot`);
  - the fallen are greyed out.
  **What it looks like** (measured): label "Summon", or "Return" if the slot stays empty; the icon is spent at the fourth step; at the 23rd the leaving demon sinks over six steps; 21 later the circle opens (`summon_on`) and the newcomer rises into it; the turn passes 32 steps later. On a slot that is already empty the circle opens at the 12th.
- **Sabbatma** (124) and **Invitation** (125, also from item 28) are a Swap that costs a whole action, with the same timing. With Invitation a fallen demon can also be chosen, and comes in with full HP; a wounded living one comes in with the HP it has. The label is the name of the skill. A demon that casts them can swap anyone except itself and Flynn (greyed out, A plays 16E), and the cursor starts on the first that can be chosen; choosing twice a demon that is on the field sends it back to the stock and leaves EMPTY (all measured in Pocky, `attrezzi/invita_pocky.py`). They are greyed out only if you own no demon (`0x0033FD64`).
  In the camp menu Summon does the same, but the cursor starts on the stock.
- On a greyed-out entry the game says nothing and stays put, with the sound of going back (16E), here as in the camp menu. With the commands in view, **B takes you back to Skill**; there it does nothing else. The service lines at the top left (`_choices`) show only in test battles.
- **Encounters with flag 24** (`+0x44A0`, bit `0x40000`): no chance. Every attack hits (`0x00228834`), there are no critical hits (`0x00228FDC`), damage does not vary (`0x003BDF18`) and difficulty does not affect it (`0x003BECA8`, `0x003BEFDC`),
  volleys are the longest possible (`0x003CF830`), an ailment always sticks if the target is not immune (the game rolls only the variation and throws it away: `0x003BD9F0`, `0x003BDB80`), the wind carries nobody off but makes its roll, whoever can counter always does (`0x003BD3CC`, `0x003BF10C`), no skills are cast in panic (`0x003CF480`), Smirk does not change, the turn order goes by Agility and there is no Talk. In Pocky, with the bit set in another battle: 11 random rolls against 159.
- **While choosing an ally** the command buttons stay. With a skill or an item for everybody, only those who need it light up green. The HP bar (the MP bar, with an
  item) shows in green how much would come back: `0x00259018` and `0x00232CFC` called as a dry run, `BattleRules.Gain`. An item that casts a skill shows nothing.
- **The Party and Stock slots** (`0x0021243C`, `0x00251FD8`): the background is **added** to what is underneath, grey, or green if under the cursor or selected, empty slots included. Those that cannot be chosen are drawn at half strength piece
  by piece, and the face of a demon already in the party at 0.32. For empty slots: when summoning a demon they are greyed out in the stock and lit next to Flynn; when fusing, all are greyed out; when healing, those in the stock follow Flynn
  (the game uses -1 both for "nobody" and for him). In battle our version has the world behind: under the slots goes the grey background piece of the lower screen (ours, for the single screen).
- **The small digits** (`0x002BE16C`): series 1 is plain 5x10 (clip 54), series 2 has a black border (66). HP, MP, the Stock count, prices and quantities in battle are in series 2.
- **The list during a turn** (`0x0025D4xx`-`0x0025F088`), compared with Pocky on all sixty items:
  - items are listed in **their own order** (`Item.Shelf`, byte `+0x6F`, `0x00219510`), not by number and not in the order chosen in the menu;
  - the quantity has a "×" in front and sits four positions farther on than the MP (positions 135-138, 164-167, 298-301 of `battlelow`);
  - the plain attack shows a **written cost of 0 MP**, is called "Attack" or **"Shoot"** (the gun, and demons that attack with that element: 87, 88 and 233), and its icon is that of the element of the sword, bullets or demon (`0x00245060`);
  - beyond six rows there are arrows and a scroll bar (`0x00290C38`), along with the selected row; the target bar has at its end the small square to close it (`0x002F173C`), which can be touched.
  - Ours: the sixth row is fully visible. Pocky in single-screen mode cuts it and redraws its background, small, under the buttons.
  - Nobody uses the positions with the macca symbol (120-122, 141-149, 159, 170-178): development leftovers.
- **Touch** (`Tapping`, `BattleMenu.Touch`; `0x00107CCC`, read and measured in Pocky). Every touchable position has a number (`0x0029E2F4`); putting a finger down moves the cursor there, and **the choice is made only
  by lifting it right away**: within ten steps and without moving it by nine points. Held or dragged, it only moves from one entry to another (`0x00230AE8`, `0x0029F878`). The list arrows move one
  row when a tap is lifted and, held, one row at every step from the tenth on; the bar follows the finger (`0x0026ADCC`, see [viewer](viewer.md)). Commands, rows, arrows, party panels (if the effect is for everybody, any one confirms: `0x0019C7F4`) and the small square can be touched. With the mouse too.
  - Ours: enemies are touched where they stand, because their grid does not exist on a single screen; with the list open you can touch another command, or the list's own command to close it.
  - To test: `--tocchi=0.5:0.7:90:4` puts a finger at 50% and 70% of the window, from frame 90, for four frames.
  - For the other menus that can be touched, see [viewer](viewer.md).
- **The bag in battle is Flynn's.** A demon has the Item command only with a specific skill (`0x00292BB8`), and finds there only items of that kind (`0x00394FAC`): 471 for remedies, 475 for stones and gases. The kind is in the four high bits of byte `+0x6E` of the item.
- **Auto-battle** (`0x001B5054`, `0x003CA184`): one button starts it with normal attacks only, another with **Auto-Pinpoint** (App 16, `0x003D0910`), B stops it.
  A swap also turns it off. R is the one with normal attacks only, L the one with the App (keys 8 and 7, tried in Pocky). With flag 1317 it is not available (`0x003ADCD8`).
- In auto-battle actions are **short** (`+0x44A0` bits 0x140, sequences with 0x80; `Banners.Brief…`): no effect, label, numbers or close-up, only one sound per hit (1A0, `0x00255A54`; a repelling, absorbing or nullifying target plays its own first), 21 steps each, also on the enemies' turn.
  The rest depends on the outcome (`0x003CD654`–`0x003CD950`; measured by changing the Minotaur's resistances): nullified plays `1EA` and adds 20 steps (17 if the partner is acting); repelled plays `1CD` together with `1A0`, 3 more; absorbed plays `1CE` and `1C1`, 2 more;
  a miss is silent, one less (no `1EA` on a miss). The **partner** in auto-battle has no veil and no portrait: the whole party is dimmed, the partner's small window stays lit with a green halo until the end of the turn; the hit comes
  after 9 steps and the action closes after 12 (`Banners.BriefGuestWaits`, measured with Walter). How much longer an enemy action nullified by us lasts has not been isolated: we use the same number.
- **A combatant that repels or absorbs has its own sphere**, `ef_e_ref` (`1CD`) and `ef_e_abs` (`1CE`) (names at `0x004006B0`, entry 9 of queue `0x00345738`, queued at `0x003CD21C`), which starts at the hit. The effect and sound of the attack do not start on that target, and
  "Block!" does not appear: it is only for nullifying. The number is on whoever loses or gains, and a target that absorbs at full HP shows the amount all the same. Seen identical in Pocky with one target; not measured with an action on all where only one repels.
- **Extra icons lost** (miss, nullified, repelled, absorbed): 5 steps after the hit `175` plays (`0x0026C22C`, `0x0026C2B4`), whoever loses them; not in auto-battle and not for the partner. It also applies to what negotiation costs.
- **Skill 126** (`SkillData` `+0x35` bit 4) sets bit `0x400` of `+0x44A0` (`0x003C014C`): from then on, missing and being nullified cost **three** icons instead of two (`0x0026C234`), for both sides. What clears it was not found. In Pocky, set by hand,
  it is still there after four turns, so it lasts until the end (`Battlefield.Dearer`). The skill being cast for real was not seen in Pocky.
- **In auto-battle**, whoever falls disappears abruptly; a boss dies in its own way. Measured in Pocky, 42 frames between one outcome and the next on both sides.
  Smirk in auto-battle has no message and no sound: ten steps after the hit the portrait changes color. The spent icon starts from the hit as in manual play. The mark in Pocky: `+0x1C6` of the status sheet, bit `0x10`.
- **An icon that becomes a half plays `173`**, six steps after the hit, in manual and in auto: only if the number of halves increases (`0x00338294`, `0x001E0CDC`, `TurnIcons.Halved`).
- Auto-Pinpoint only considers enemies whose affinities are known, starting from the one with the least HP. In order: normal attack on a weak point, cheapest skill on a weak point, normal attack
  that nothing stops, skill that nothing stops. If it knows someone and there is nothing good, it passes; if it knows nobody, one attack on one target, even with a weapon that hits them all (`0x003D0CDC`).
  A combatant with Smirk has no weak points, and ailment skills look at ailment resistances. A passive in the middle of the list stops the cost comparison: with 20, 450, 19 it casts 20, the more expensive one (seen in Pocky). Rules in `AutoPlay`, tests in `AutoPlayTests`.

## Fusion in the middle of a battle

With the **Demon Fusion Lite** App (27; the menu entry also requires flag 1037). Read in the original (state machine `0x001C3ED4`; `0x001C5A58`, `0x0026CC2C`, `0x001D1728`) and compared with Pocky step by
step, with `attrezzi/fondi_pocky.py`.

- **Choice**: two demons, on the field or in the stock, fallen ones included. The chosen one is green in both lists; the same species twice is not allowed (`0x0026CC2C` looks at the species). L and R open the status sheets, X the sort order, Y the zoom. B removes the last choice.
- **A pair that produces nothing**, or a child not yet unlocked (`0x001D1728`, `0x002626F0`): Mido says so, and you stay there.
- **Sheet of the child**: "Result", with the inherited skills in green; right and left move to the two parents, L and R to Profile and History. If it is too strong, or already with you, the sheet is shown anyway (shaded if too
  strong, `0x001C7018`) and Mido says so when you confirm (`0x001C7078`).
- **Slot**: the parents are labeled "Fuse". Choose one of the three slots, and whoever is there goes back to the stock; or choose the entry of a parent in the Stock: **the child stays in the stock and the parents' slots stay empty**.
- **How it goes** (steps from the choice of slot, in `Beats.Melt…`): label "Demon Fusion" at 2, the panel darkens, at the eighth a green circle in two layers on the first parent in the Stock, with sound `0x1E1` (`0x001C7764`) (motions 3 and 4 of `0x00402AA0`:
  it grows in 8, fades in 24), icon spent at 13, panel closed at 45, the parents fade from 47 with the sound of the fallen (`0x0019CE30`). Then label "Summon", the slot empties, and 18 steps later the summoning
  circle opens. In the stock there is no "Summon": the turn passes at 94.
- The child also takes the turn of whoever was in its slot; a slot left empty loses the turn.
- The parents' skills carry over by themselves, in the order of `Cathedral.Choices`, as long as there is room. No accidents. The gift experience is the usual one. It costs a full icon (`0x003D49AC`).
- **Ours, for the single screen**: in the original, Mido's line about the slot is on the other screen and blocks nothing; here it covers the panel, and the first key press removes it and also does its normal job. While the two demons merge, the sheet disappears and the field shows again.

Code: `Playthrough.Foretell` and `Merge`, `CampMenu.Squad.cs` (`Merge`, `Present`, `Lodge`, `Fulfil`), `Battle.Swap.cs` (`Merges`).

**Merkabah and Lucifer** (partners 92 and 93) join Flynn at the end of the Law route and of the Chaos route: command `07A` calls them (`0x00245414`, in `e250` and `e260`). In `GuestParamData` they have
a single row, valid at any level (`0x002B6D94`).

## Escorts: who must be kept safe

Eleven quests give Flynn someone to protect: a person, a sarcophagus, the lit candle of Tsukiji Hongwanji. It is a partner, but with its own rules (`Escort`, third part of `SubQuestData.tbb`: the table declares
8 bytes per row and the game reads 16, `0x0022A0C4`). HP carry over from one battle to the next (`QuestLog.Escorted`, in the save file), and the escort leaves when the quest ends or is dropped (`0x00290374`).

| Field | Rule |
|---|---|
| `+2` | enemies do not target it (`0x003C8608`) |
| `+3` | it does not act (`0x00245DE4`) |
| `+4`, bit 0 | Flynn does not get ailments (`0x0023DE18`) |
| `+6` | how much of the hits taken by Flynn it also feels, in hundredths (`0x003CE230`) |
| `+10`, `+14` | how many HP it loses by itself, and every how many turns (`0x003CBCB0`): 100 per turn for the candle, which has 2,000 |

- **If it falls** the battle ends at once (`Ending.Bereft`, `0x001FB418`) and the script written in the quest row runs (`+0x128`, `Quest.Mourns`). Dropping the quest from the menu runs the one at `+0x138` (`Quits`).
  The game also has a fallback script, `scr_sbq_sysbtl` (`0x001A8FFC`, exit 3), for a quest without one: all eleven have one, so it is never used and we do not have it.
- **Tried with the automatic player**: the candle trial was won with 500 HP left; with the candle almost spent, it goes out against the guardian, the man asks whether to try again and lights another one.
- **Its small window** (`GuestPane`): face, name and HP; below one fifth the bar changes color (`0x002BEAE4`). **It does not show while walking**: it belongs to the menu, bottom right, and comes in and out with the money panel (`0x002993D4`, `0x0026A7C4`:
  only the menu pages call them; seen in Pocky page by page). It slides by 320 points in eight steps, motions at `0x00403A08`; the first layer is added to the scene, the name is black. Clips 201-218 of `messagewindow` (`0x0011A9B4`).
- **In battle** it is the same window, from `battlelow` 94-112 (inside `0x0025F8F0`, from `0x002619D0`): under the portraits, at half brightness while choosing. This also applies to story partners, whose face is in their row (`GuestParamData` `+0x5A`). Pocky in single-screen mode
  gives it no place: putting it under the four party members is our choice.
- **While it is the partner's turn** the lower screen goes dark, except the small window, which pulses green: a 50.7% black that comes down in four steps, stays and goes back up (`Beats.Hush`). For a story partner a portrait goes by: it comes in from the right slowing down, and leaves to the
  left by 80 points per step (motion 6 of `0x003AD98C`); it is `st_bu_en` with the number of the face (`0x00262288`). The veil lasts 39 steps both with Walter's attack and with the candle: **measured, function not found**, and not tested with a longer action.
  The single-screen portrait stands next to the party column, smaller: the position is ours.
- **The candle burning down**: the message at the eighth step, the HP at the twenty-third with the purple flash and the poison sound (color 11, `185`, `0x003D0624`), then thirty steps (`0x003CBD60`). Lost HP stay orange as on the party panels. If an enemy
  hits the escort, effect and flash open on the small window; the number does not (seen in Pocky).
- To test it: `--scorta=671,900` (who, how many HP), in Field with `--estoma=1` to have the party, and in Battle. In Pocky, `attrezzi/scorta_pocky.py`.
- **What the "info" strip says** (`event/quest/SubQuestGuest.mbm`): that it cannot move (`+4`, without bit 0), that it got hurt too (`+8`), that it is burning down (`+12`, `0x003C8AA8`). The burning candle was seen in Pocky; the other two were only read.
- The other ten quests have not been played.

## The status screens in battle

In the middle of a turn, without spending it (`0x0019AA60`), from the command strip or from a list:

- **X, Effects** (key 9), always: for each combatant on the field, AT, DF, HT from -3 to +3, PR "Yes" if it has Tetraja, and three ailments at a time: with two or more they rotate, twenty steps still and four sliding, and the one at the head tints the face. The enemies stand in a row as on the field, 76 pixels apart. `EffectsPanel`, times and positions in `EffectsMotion` (0x0033CEB8, 0x0033C960, 0x0033D324). To test it: `effetti` among the `--tasti`, and `--stati=744` gives everyone five ailments.
- **Y, Analyze** (key 10), only with the **Demon Analyze** App (127): a "Status" window lets you choose between "Enemy" and "Demon" (rows 10 and 9 of `SortMenuTable`).
  - **Demon** opens the whole Party and Stock, always starting from Flynn: L Equip or Profile, R Skill, X Sort, no A; the cursor also goes on empty slots, where L and R do nothing. B returns to the commands.
  - **Enemy** opens the "Analyze" window (`0x002F150C`) with the figures in the positions of `FoeWindow` (`0x00198FCC`, order `0x001D1C34`): one row, or two if they are not all at the same distance. L and R cycle through
    All, Skill and Profile, right and left change enemy on every page, and the one being looked at blinks on the field. A horde is a single strip with five faces.

What you can see of an enemy
(`0x001A3110`, `0x0032BE34`):

- level, race, name and figure: always;
- HP and MP: never, "??" is written;
- affinities, stats and skills: only if you have owned or defeated it (`Playthrough.Knows`), otherwise "?", "??" and "???".

Code in `Battle.Study.cs` (the choice), `CampMenu.Foes.cs` (the panel and the window), `StatusSheet.Foe`. In battle the panel opens without the panel sound, also for Swap and Fusion (measured). To test it: `--tasti=6,schede,…` or `nemici`, then arrows, `l`, `r`, `x`, `cancel`.

### Who is acting and who is selected
The combatant whose turn it is has a pulsing halo (clips `74-77`, `0x0025F538`) and the others are half veiled, also while that combatant hits the enemies; if the move is for the companions, the veil drops (`0x001E0924`).
When choosing a companion, the actor has the static frame `86-89` and the target turns green, `459`, with the same halo (`0x0025CEE4`). With "all", only those who need it are tinted and receive the effect
(`0x0033FF9C`); with "one", the cursor also passes over the healthy ones, but A does nothing there (`0x0019C5DC`). On a single screen the panel clips cut off almost all of the halo: it is the same in Pocky.

### Escape

`Getaway` (`0x003CA6DC`), identical to Pocky both when it succeeds and when it fails: "Escaping...", the camera pulls back and the enemies turn black (they fade over 66 steps, or come back after 44), speed lines at step 32 and a message at 37 if the escape fails.
The others stay veiled the whole time and the one who flees has no halo (`BattleMenu.Leaving`, seen in Pocky).
If it succeeds, the results screen shows all zeros, with the victory music, and then you are back walking where you were. The automatic player tests it with `--fugge=N`: it flees the first N times it can.

### Smirk and ailments on the panels

`SmirkMark` (`0x0019CEDC`, `0x0019E130`): the portrait darkens in 8 steps, the word arrives from four times its size in 4, a burst spins behind it, at step 41 it moves and shrinks
to where its icon is; from 47 on the portrait lights up yellow, thirty steps per cycle, as long as the state lasts. An enemy only has the word and the burst, on the chest: it is the point of `0x0023CE64`, with no offset (`0x003461F8`, `0x003AE638`),
the same as Block! and Miss!, the targeting mark and the line of its name plate (`0x00229308`, `0x00229490`). Every other ailment tints the portrait (`0x002B0788`), in turn
every 24 steps if there is more than one, and has its icon in the column (`0x002889F8`).

## Rules not to break

- The order of the random rolls matters as much as the formulas. Some wasted rolls are intentional: the second one for damage, the critical roll against a target with Smirk.
- No stat of the target reduces damage. "Resist" with 50 in the table means **a quarter**.
- Number of hits, accuracy and critical of a volley are rolled only once; only the first hit is critical.
- "Random" skills choose one target per hit.
- Smirk is a state, bit 4: it lasts until the combatant's own action, whatever it is (`0x003CADC8`, `0x0022AA5C`, rule in `BattleRules.Acted`): standing still, passing, swapping, fleeing and a
  talk that costs take it away like a hit does. All measured in Pocky; for the fusion it is only read. A talk that costs nothing leaves it, and a demon that goes back to the stock loses it.
- **Four Smirks at once** (`0x003CBDA4`): when the action is over, each of the four gets back half of maximum HP and MP, only one point with ailment 3 (`0x003CA558`), and a message says that everyone has regained composure. Sound `1C1` only once (`0x0027E468`), then the bars rise one at a time: the first after six steps, the others every five. Measured in Pocky.
  It happens only once as long as all four keep it. It applies to the party only. The effect `ef_d_niyari` runs across the portraits five steps apart (`BattleRules.Compose`, `Battle.Compose`; compared with Pocky).
- In panic some skills do nothing and a message says there was no effect (29, `0x00228448`): types 7, 9 and 11, targeting 7 and 8, whatever gives Smirk. They are 92, 93, 123, 124, 126, 138, 140, 144 and 145 (`Skill.Vain`).
- Instant death that is neither Light nor Dark is announced with a message (32, `0x003CE1B0`), but not if the damage was already enough.
- Endure and Enduring Soul are recorded **per species**, not per combatant.
- An enemy never lacks MP: if it does not have enough it casts anyway (the script's choice goes into battle unchecked, `0x003CB470`; it pays the full price, `0x003D5574`). Omoikane (27), below one fifth of HP, casts Diarahan every time: either you finish it in one turn, or you start over.
- `BattleRules.Steady`: the guided battle (encounter 10) leaves nothing to chance.
- Flag 24 (`+0x44A0`, bit `0x40000`, story encounters 0 and 260-269): Smirk is not gained from hits and whoever has it does not lose it (`0x0022AA5C`), turn order without random rolls, no wind (`BattleRules.Rooted`).
- Ailments add up: a sleeping combatant can also be poisoned (`0x003BD0EC`).

## Difficulty

Row 0 is Prentice, 1 Fellow, 2 Master. The multipliers are in `Difficulty`; 1 and 2 also have their own rules for who goes first and for escaping. The
story starts at 0. With flag 1367, which the jailers set, you can move to Fellow and back; Master requires 1365 (`0x0018BE84`).
It is changed from Difficulty, in the camp menu, or with F6.

## After the battle

`Spoils.Of` adds up what the fallen leave behind, `Growth.Reward` distributes it, `Fighter.Leave` removes ailments.

- A quarter of the experience each, adjusted for the level of the strongest enemy; those on the bench get three tenths, the fallen nothing.
- **The tally fills when an enemy falls** (`0x003BE9F8`), not at the victory: if you flee after knocking one down you keep experience, macca and items. Skills that heal after a won battle, instead, work only when you win (`0x003389D0`).
- **Further enemy groups** (`0x003BF2CC`, rules in `Reinforcements`): after beating a field group, another one from the same area may arrive. The probability is in the group (`EncountData` 2, `+0x18`: 5 in 888 groups out of 979), plus 3 points for every time the turn passed in that wave (`+0x44B5`), at most three times (`+0x44B7`). They do not arrive if all the enemies left by talking. The draw (`0x00253634`) removes groups with a horde from the sum but not from the list. From the second wave on, items drop with 50 points more. Seen in Pocky; test them with `--rinforzi=100`.
- Whoever levels up is fully healed. Flynn places five points wherever he wants, a demon places them at random according to its tendencies.
- A demon learns the skills on its status sheet between the old level and the new one. With all slots full they stay in `Fighter.Waiting`.
- The screen is `Rewards`: the party with its points, then Flynn's sheet if he leveled up, then the App points. **A completed quest uses it
  too**, with other titles, as in the game (`0x0018CE7C`).
- A fallen Flynn comes back with 1 HP if the others win; a fallen demon stays out until revived: items, skills, the bed in the barracks or the healing in Tokyo's establishments.

**Those who stay in the stock** get three tenths, rounded down: measured in Pocky (Napaea sent back to the Stock with Return: 2, the three on the field 7).

### The results screen

`ResultCourse` says what happens at each step, `ResultCard` counts one combatant's experience, `BattleResult` draws (`0x0018BFEC`, motions and objects `0x003B7D78`, top screen `0x003B35A8`, bottom `0x003B6150`). It is the
same after a battle, a quest and a fusion. In steps of one thirtieth, from the first in which the panel is still outside; checked in Pocky with `attrezzi/risultati_pocky.py`:

- **2-6** the panel comes in, **1-11** the money box. **17-25** the digits of the gain grow, **41-48** they fade.
- **17, 27, 37…** the items come in, ten steps each; on arrival, a sound (`174`) and a flash. NEW blinks only on what you never had before (`0x0025B920`).
- **40** the money counts up, in ten steps. **50** the experience count starts: one sixtieth of the gain per step, the remainder at the sixty-first.
- **At every level** that card's count stops for 31 steps, and what is left is counted again in sixtieths of the gain. `17E` plays, but not if a flash is already in progress.
- **A only works from step 50**: it finishes the count, and the second time it closes. When hurrying, `17E` is heard only once, and only if it had not been heard yet.
- **Who leveled up** is said by the "info" strip, one at a time every 90 steps, stock included (`0x002961F8`); the last one stays. Those who level up because you hurried are not announced.

`attrezzi/risultati.sh NOME PASSI` takes screenshots of our version at the requested steps (`Growing.tscn --premi=…`).

## AI

Each enemy has a script in `battle/AI`; one without it uses `tmp.bf`. `EnemyMind` runs its commands and returns a decision. The same
scripts drive the partners.

## Negotiations

`Negotiation` (in `Burroughs.Events`) runs `talk.bf`. Everything the negotiation asks of the battle goes through the `IParley` interface, which
the viewer implements in `Battle.Parley.cs` and the tests with a fake. The icon cost is `ParleyCost`.

**Six approaches, each with its App** (`0x0025E02C`: 46 plus the number of the approach): Scout, Negotiate, Chitchat, Plead, Fundraise, Trade. The rules are all in the script, which itself asks which other Apps you have (command
127). At the beginning there is none: Talk appears when `e012` sets flag 1034, and **Scout is bought** (one point), as Burroughs says in the game. A save made by an earlier version already has it. What the approaches do outside the script:

- **Negotiate**: the battle ends, without spending icons (`0x003CFC28`), and you take what is in the tally, as after an escape.
- **Experience gained by talking** (command `215`) is kept in a separate tally (`+0x1B4`), with the highest level among those talked to (`0x003CFB78`), and it is **not divided by four** like that of the fallen (`0x00223268` versus `0x0021446C`). Measured in Pocky: 1000 in the tally, 1000 to Flynn. The test flags of the debug menu can zero it, the game does not.
- **Chitchat**: the listener loses one or two turns (`0x003001E8`, `0x003D30CC`), and the icon is spent as for a normal action.
- **Asking for a companion**: `213` (`0x00318A34`) picks one at random from the stock, or from the field if nobody is there; never one of the enemy's own kind. Accepting costs the companion its life: `10A` (`0x002176EC`) leaves it at zero HP (a message says the enemy takes its life). It is in `Tribute`. It shows at once, with the line: flash on the panel, red veil, screen shake, sound 0x178; 25 steps later the cross, then EMPTY. If it is taken from the stock, only veil and shake.
- **Asking for HP or MP**: number and flash on Flynn's panel, sounds 0x185 and 0x1B5 (`0x002F7948`, `0x002F7A90`); never below 1 HP. Healing plays 0x1C1, one every five steps, and a marked combatant gets back only one point (`0x002F12EC`, `0x002F7F18`).
- **The party is visible** while talking, 28 points higher, dimmed except Flynn; the turn icons are not; the answers are on the right. To test a request: `--variabili=13=5,12=1,6=1` (13: 3 HP, 4 MP, 5 a companion).
- **What you give it is not lost**: `217` and `218` record it on the demon, six things and the money, and when it falls it returns them (`0x003C10F8`).
- **Anger**: even before talking it can refuse, 5, 15, 25, 40 or 50 times out of a hundred depending on how many actions have hit it (`23C`, `begin_ChkAngry`).
- **App 55**: a demon that joins learns a skill of the rank of its best one, if it has an empty slot (`10C`, `0x0033BB94`).

No script command is left without code (25,240 simulated negotiations, 0 stuck). The money and item panels are there. The App that is helping is named by the action label (`13A`, `0x0033B2E0`), for as many steps as the script asks.

The script uses **Demolingual** (App 72) by itself. Demons with tone 12, 13 or 14 cannot be understood: without the App the script sets flag 1120, which puts the App on sale, and closes; with the App
the demon takes the other tone on its status sheet and the negotiation goes on. Tried with Zaccoum (group 101, `--app=46,72 --solo-flynn=1`).

## Story battles

The flags at the start of the encounter row (`0x003BC470`, `Formation.ReadEvent`): 0 and 1 who goes first, 3 escape allowed, 4 no recruiting, 5 enemies already on the field, 6 the fallen stay standing, 7 the dead fade to black, 8 no rewards, 10 no random rolls, 24 turn order by Agility only, no
stray demons and no Trafuri, 25 the wave is not announced, 26 fixed camera, 27 whoever starts makes no cry. No encounter uses 2, 9, 13 or 23.

An encounter of `EventEncountData` can have a script `BtlEventNNN` and a table that says when to call it: `BattleHook` and `BattleMoment`
(start, our turn, their turn, after an action, a fallen combatant, victory). `BattleCues` is what these scripts read and command. An
encounter can have another one behind it (`Formation.Next`): the two waves of the hooded man. The next wave is announced (with a notice that reinforcements have appeared, `0x001B638C`, unless flag 25 is set),
and if the encounter does not say who goes first, the enemies do three times out of ten, however they are made (`0x00338FA4`).

What a script does to the combatants goes through `IArena` (in the viewer, `Battle.Arena.cs`). A **slot** is what `22E` answers; -1 is Flynn, -2 the whole party.

| What | Commands |
|---|---|
| turn, icons, health, slots | `195`, `1FE`, `1A5`, `22E`, `22C`, `102` (Flynn's HP: when he is down nobody speaks), `104`, `23C` (how many actions hit the target with no weakness or critical, `0x003CDEC4`) |
| marks that persist between one call and the next | `21A`–`21C` |
| HP and MP, never down to zero | `103`, `106`, `227`, `228` (percentage of the maximum, of the current amount, or a number), `229` |
| stat boosts: 0 attack, 1 defense, 2 agility, 3 all | `223` Flynn, `224` the party, `225` an enemy |
| ailments, with or without resistance | `220` Flynn, `221` the party |
| icons given or taken; the enemies give up | `21F`; `243` |
| turn strip and icons hidden, and put back; the portraits stay (seen in Pocky with the Minotaur) | `21D`, `21E` |
| close-up of the speaker, darkened scene, hidden enemies | `146`, `147`, `236`, `238` |
| **enemies come in when the script says**: they come out of the vortex one every four steps, with the sound, and the waiting script resumes after the last one (23 steps with one, 35 with four; `0x00336E20`, `0x003369F8`). Until then they are hidden, but only if a procedure tied to the start asks for it: the script of encounter 24 has one that its table never calls, and there the enemy is on the field at once (measured in Pocky) | `241`, `242` |
| colored veil, effect in the middle of the scene | `246`, `247`; `24C`–`24E` |
| an enemy that cannot fall, and what happens when it gets there | `239`, `27D` |
| one that leaves; the battle closed by the script | `139`; `231` (for us it counts as won, without rewards) |

**Hordes** (`Horde`) are a single enemy drawn as many figures, which thin out with HP. **They talk** (`HordeTalk`, `battle/Legion`): at the start, if they do not go first, with an arrival line or,
if surprised, a different one (`0x001B5A04`); and when instead of acting they argue or quarrel (skills 144 and 145, `+0x45`, `0x003D454C`). The lines are per demon, twenty rows of `LegionMsgTable`. Seen on screen in our version, not in Pocky.

**The moments of a battle script** (`ProTable_*.tbb`, `BattleMoment`; dispatched by `0x0027E668`): 0 the start, 1 and 2 the turns, 4 the end of an action, 5 a fallen enemy, 6 a successful escape, 8 the victory, **9 the opening**
(`0x00334C58`): before anything else, once the field image has faded, in front of the empty backdrop. Ten encounters have it (6, 13, 48, 52, 58, 74, 76, 86, 93, 98). In six (13, 48, 52, 58, 86, 93) there is talk during it, as with Kuebiko in 13: while the speaker talks the party is not visible, then the panels and the start scene come in together, and the figures last (seen in Pocky); in the others only a drawing is prepared. Moments 4 and 5 can apply to one demon only
(`+1` set to 1 and the number at `+2`). Nobody uses 3 and 7. Scripts can ask everything that enemies ask (`EnemyMind.Answer`): "self" is whoever has just acted. `041` closes the open window and waits (`0x002ED50C`).

**The training battles** (*Training Battle* 1-10, quests 221-230, encounters 260-269): see [events](events.md). With flag 24 in the row, party and bag go back to how they were, won or lost (`0x001B6604`, `Playthrough.Rehearse`), and the loser does not
die: the outcome is 4, challenge failed (`Battle.Ending.Failed`). The scripts are `Systematic_001`-`010`.
You do not fight with your own party: `battle/Systematic.tbb` (`DrillSheet`, `0x0033B02C`; the encounter names the row at `+4`) gives Flynn level, clothes, HP, MP, stats and skills, lends the demons and the bag, and counts the time.
When the turn has passed as many times as the limit says minus one, with enemies still standing, the battle is lost (`0x001FD358`): the second challenge has a single turn. The converter must be run again (`battaglia`): without the file you fight with your own party and with no limit.

**How the battle screen is left** (`Parting`, story encounters, byte `+0B`; `0x001FD804`, `0x001B6504`): usually black in ten steps; 3 cuts and nothing else (six encounters followed by a scene, and 43); 1 runs
`battle/Common/btlfade.bf`, a sound and white smoke over 101 steps, and the field resurfaces from the white. There are twelve such encounters (12, 15, 16, 27, 32, 38, 40, 49, 50, 51, 98, 99), not only the Domain lords in the dreams. The white is in the battle window, which goes to sleep just before the field: `BattleTale.Uncover` removes it, and the field opens from there. The converter must be run again (`battaglia`): without the
file the battle closes as usual.

**Xi Wangmu's barrier** (encounter 31): `245` raises and removes it. While it is up, every hit on an enemy is worth 1, of HP and of MP (`0x003CD430`, `BattleRules.Warded`); at the third hit the scene
in which it falls starts, and at the end `25D` restarts the turn: all the icons it had at the start, and the order rebuilt (`0x00327D24`).
Compared with Pocky: the two Gaians are drawn over the glow (drawing 111, `0x0030A0B8`), otherwise they wash out; the `24E` effects open in front of the camera (place 6, `0x00282A90`, `0x003DDA68`), not in the middle of the field;
and with `24F`, as in script moments that are not turns, the side view goes back to the front (`0x002E4008`, `0x003C7988`). One difference remains: in the game the scene starts before the camera returns from the action, with a single fade, while we do two in a row.

**The chorus** (`Choir`, `0x0028DF98`, `0x00116954`): a Horde does not talk in a dialogue window. Each line of the phrase is a speech bubble of its own, in one of five places on the top screen, shuffled every time, and
arrives with a random delay of up to ten steps. There are five voices while 70% of the horde remains, four down to 40%, then three (`0x0024BB80`). Compared with Pocky in encounter 33: same places, widths and letters; the font is size 14 (measured; where the game chooses it was not found). It is requested by `25B` (`LegionScr`), `123` (group negotiations) and
**`235`**, which in story battles is not a music command: without it the Lilim of encounter 33, the pack of quests 148–152 and others are mute.

### The close-up of the speaker moves

**Compared in Pocky**: Thunderbird, Ometeotl and Inferno: same position, same colors, same sum of the lights; Ometeotl rotates clockwise, with the head going to the right.

**Several drawings name the same clip** of the table (167 out of 613 in `devbu`, 165 out of 614 in `stbustup`): the number is looked up inside the sheet (`0x002BF6D0`, `SpriteTable.Numbered`), never by walking through the clips. A reader that assigns each clip to only one sheet leaves Aniel, Cu Chulainn, Orthrus, Asmodeus, Lucifer and others with neither bust portrait nor portrait.

The large drawing (`tex/devbu.ttd`) is not still: it floats by four points, sixteen steps down and twenty-four up, plus one at each turnaround, by whole points (`asr #12` in `0x002BEF70` and `0x003883C0`); before that it appears in eight steps. The trace is identical to Pocky step by step (`e614_01`, `e697_02`). About thirty demons have a behavior of their own, written in their row (`NKMBaseTable` 1, `+0xA2`): the lightning of Thunderbird, the halo of
Vidofnir and of Amaterasu, the heart of Virtue, the eye of Slime, and Ometeotl, which every eight seconds flips over and shows its other face. Rules in `TalkerPose`: which pieces `0x0032C630`, which motion `0x00199700`, the steps `0x002063C4`, in what order and
which ones are additive `0x00330068`. Sheets with several pieces must not be drawn whole (spare pieces would show) and need the transparency of the clip (Raiju 90%, Inferno 75%).

The motions are packs inside the program: segments (from, to, in how many steps) and, for each motion, the lists of segments for position, transparency and size, each running on its own (`MotionPack`, `SpriteMover`; `0x002BF030`, `0x002BF9F0`). Finishing a segment costs one
extra step. **All menus use the same format**: what today is measured by eye or in Pocky can be read from there; it is enough to find the pack (whoever prepares it calls `0x002C32F8`). To look at all of them: `Faces.tscn -- --demoni=50,169 --foto-in=CARTELLA
--ai-passi=40,140`. The converter is needed, battle part (`parlanti/ritagli.ttd`, `parlanti/moti.bin`); without it the drawings stay still.

## The stray demon

The wind can carry off a party demon (`Ailment.Lost`, ailment 10, probability 1). It has not fallen: it keeps its HP and MP, but it does not fight, gains no experience and no healing brings it back, not even the terminal (`0x00249D6C`).
The game removes this ailment from enemies and from Flynn right away (`0x003BD164`).

At the start of every battle, the fact that it went missing is counted (`0x003BF140`); then, if it is not a story battle, a roll is made (`0x003BF1B8`): 25%, 75, 90 and then 99. If it comes back, it shows up **in place of the enemies**: `stray_Main` of `talk.bf`, with its
lines, its cry, "return" and one time in two an item. There is no fight. Rules in `Straying`, scene in `Battle.Welcome`. Test it with `Battle.tscn -- --smarrito=9 --legge=1`.
Not read: what happens on the field to the enemy that had been touched (we treat it as after an escape), and the bit of `+0x44A8` that makes stray demons always return.

## The voices of Flynn's companions

`btlGuestVoceTable.tbb`, rows of 80 bytes (it declares 76): partner, demon to protect, three groups of six voice clips (`GuestVoices`). One of the group is picked at random, never the same as the previous one (`0x00245BE8`).

- **At the start** (`0x00338E6C`): 24 steps after sound `1D4`. Measured in Pocky with Walter, `800202`. Silent if a stray demon is returning, against a horde, and if the battle begins with a scene.
- **When the partner's turn comes** (`0x003091D8`), if no other voice is playing. Measured in Pocky, `800208`.
- **The third is never heard.** `0x00338938` asks for it when the partner is put back on its feet (event `0x33`: bit `0x800` of the result for those from position 54 up, `0x00339310`; bit `0x80`, which only revival sets at `0x003BD2EC`).
  But `0x003BCFD8`, which sets and removes ailments, skips those with mark `0x20`, and that mark is the partner: measured in Pocky, Flynn has `7` and Walter `0x21`. With Flynn knocked down next to Walter: no voice.

Test them with `--ospite=4 --traccia=1`; the one at the start only happens when coming from the field, so with the automatic player.

## Demon cries

`devilVoceTable.tbb`: for each race four groups of voice clips, of 8, 8, 5 and 3 places (`DemonVoices`). One is picked between the first and the last filled place (`0x002954CC`). The randomness of the cries is separate from that of the rules.

- **The enemies go first** (`0x0023F65C`): the first to act speaks, group 3, shortly before the field image dissolves. Measured in Pocky: five seeds out of five. If the party goes first, silence.
- **Command `252`** (`0x00312B8C`): the herald of the encounter, group 3, only if the enemies did not go first. That the herald is at byte 6 of the row is inferred: 79 of the 81 encounters with that command have it.
- **Command `255`** (`0x0030BB60`): the script names demon and group. Negotiations, story encounters, growth (there command `070` gives the demon).
- **Mutation of a skill**: group 3 once it is done (`0x0018EB4C`).

## Where enemies stand

- **The group file** (`battle/pos_arrange`, `0x0033A250`): enemy by enemy, and only the X. An enemy that is not named, or is named with a different drawing, keeps the default position.
- **Default positions** (`0x0023F8F8`, `Arrangement.Abreast`): side by side, 2.5 pixels between one figure and the next, the row centered; if it is wider than 35 it starts at the left edge
  and overflows on the right. Next to a horde the row stands farther forward (15) and is 20 wide. They are needed by 41 groups without a file that have more than one enemy, and by those whose file speaks of other demons.
- Measured in Pocky with group 17, four figures of different width: -7.980, -1.374, 4.297, 8.974; we get the same numbers (`attrezzi/fila.py`).

**What a script does to the party can be seen and heard.** `103` and `106`: the number on the portrait and the sound of a hit (`0x185`, `0x1B5` for MP; `0x002F7948`). `227` and `228`: one after the other, 8 steps each,
a single sound (`0x00300538`). `229`: number, sound `0x1C1`, and if the **third digit** is greater than zero, poison, panic, sleep, immobilization and sickness go away (`0x002F1330`, mask `0x3E0`; seven scripts use it, and `107` of negotiations does the same). `220` and `221`: when the ailment sticks,
`0x1BD`; when resisted, the word "Block!" and `0x1EA` (`0x003003F4`). `223`–`225`: the staging `commonUp` or `commonDw`, only once even when the digit is 3; with zero, nothing (`0x0030B840`). The purple effect on Flynn with the Minotaur was seen side by side with Pocky; the others were read.

## All story encounters next to Pocky

All 401 were started in Pocky (`battaglie_pocky.py`) and in our engine (`incontri.sh`, with `--traccia=1`): who is there, music, phrases, script commands. **389 are identical in everything**; the 12 that remain are not defects: three are the first encounter of one of our batches (the
previous music was different), four (226-229) reach the second wave in our run because the battle is won, and five are training battles and bosses with flags that depend on how the battle goes.
**What the enemies do**: `attrezzi/repertorio` plays every encounter three hundred times without graphics and writes down all the skills the enemies can choose. Of the 986 encounter-skill pairs seen in Pocky, 983 also occur in our engine; the other three are a
partner and training battle 262, where the game lends the party and the tool does not.
The comparison also checks the entrance of enemies called by `241`/`242` (eight encounters: vortex and sound at the right time) and the prelude of the script.
It says nothing yet about images, about damage in those encounters, or about how often each skill is chosen.

## Every hit replayed

From the Pocky logs of the full encounter runs (401 story encounters and 1,142 random groups), `confronta.sh registri/battaglie` and `confronta.sh registri/battaglie-caso` take every action, give `BattleRules` the same state and the same seed, and check outcome, damage and **final seed**.

- **Story: 2854 actions out of 2856. Random: 10,087 out of 10,087.** Earlier targeted logs (weapons, passives, counterattacks): 2416 out of 2417. The two story differences are not rules: Flynn with the prologue sword, which the log does not mention, and a companion that counters without ever having been seen.
- Rows that the tool does not replay: 123 "perse" (lost) and 71 "non lette" (not read), that is, logs that end in the middle of an action and passed turns.
- **Rules that only this replay showed**:
  - the game multiplies by 1/3 and by 0.01 where a division would seem natural, and combines the two stat boosts first (`0x003BEB40`, `0x003BEDD0`). When the exact result is an integer, the game's value stays a hair below it and truncation loses one point: dividing instead gives damage **one point higher** (179 hits). After a critical hit, the following hits of a volley are worth ×1.5×0.66667, not ×1 (`0x00228B14`);
  - passives that protect from ailments apply **before** the "never below half" limit (`0x003BDABC`), not after: applied after, they protect too much;
  - with flag 24, the ailment roll (above).
- **Who is there**: in all the random groups the enemies are those requested. **Status sheets**: 642 species seen in Pocky, identical to ours in HP, MP, stats and resistances. **Choices**: 3643 encounter-skill pairs seen in the game, all possible in our engine too.
- **Development leftovers**, not to be reimplemented: a ×3 on damage if `+0x92` (physical) or `+0x94` (magic) are set, but the game only ever zeroes them (`0x003D4850`, `0x003D48AC`; nothing else writes them with `0x002553C0`); passives 467, 468 and 469, which multiply by 1.5, 2 and 2.5 against those with mark `0x100`, are named "Dummy".

## Healing numbers

The number says **how much the healing is worth**, not how much was missing: Dia on someone who lost 3 HP writes 70, Healing Water 50, Recarmdra the maximum HP. Someone already full gets no number, except when the four Smirks give back half of everything
(`0x003CA558`, `0x0027E1A0`: there nobody checks whether it is needed). The HP price of Recarmdra and Blood Ritual has no number. Measured in Pocky with the HP written into the combatants' status sheets (`0x086F8100` + 0x288 per slot: HP at `+0x1A2` and `+0x1B4`,
maximums at `+0x1A4` and `+0x1B6`; MP two places further). It is enough that **one thing** is needed and all are written: Soma on someone with full HP writes "75 HP" and then "52 MP". Whoever sacrifices themselves loses the HP at the step of the last camera move
of their staging row (`Staging.Pays`, `$N` in `regia.txt`; 120 if there is none: `0x003D50D8`, `0x003D531C`, `0x003D5564`): 14 steps after the hit with Recarmdra, then falls 25 later (`0x003D5548`).

## Actions on several targets: one at a time

The game never hits everyone at once. It builds a queue of targets (`0x003CF724`) and goes through it one by one (`0x003D3F1C`); at each position the staging adds its step `=N` (+0x194).

- **What waits for its position**: effect and sound on the target (`0x003D45B4`), number, HP and MP, word, panel flash, screen shake, healing (`0x003CE7AC`). The number also waits for the hits already taken (`0x003CD9B8`): `BattleRules.Places`, `Staging.NumberWaits`.
- **Mode 4 falls** (147 actions, Maragion among them) also wait for the position (`0x003CDD00`, `Staging.FallWaits`).
- **The icons** are spent with the last of the queue; the panel changes the HP one step before the number appears (both measured with Maragion on four).
- **Who is skipped**: healing (type 3) skips those who do not need it; a stat boost does not, even if already at maximum; an attack does not open its effect on a target that repels or absorbs, which has its own sphere.
- **Random**: each hit is a position of its own (`0x003D4750`). To know in advance who will be hit, `BattleRules.Line` tries the action on copies of the combatants and restores the random rolls.
- In **auto-battle** the waits are zero (`0x002934D4`).
- Measured: Media 5 steps each, Maragion 8, Tarukaja 5. Splashes (cells 12-15) instead open only once, outside the queue (`0x003D4D0C`).

**Items that cast a skill**, tried in Pocky (`oggetti.py`): Attack Mirror, Magic Mirror and Tetraja Stone work like the skill, cost a full icon and one item. Dekaja, Dekunda and Summon Stone do not fire when they would be useless:
it is the same rule as for greyed-out skills (`BattleRules.Idle`). None of the three reviving items (13, 14 and 22) has MP in the table, so the question does not arise.

### The entrance, step by step

Counted from the first visible vortex, in Pocky and in our engine, with hordes 686, 687, 688, 693, 698, 681 and 703 and with a pair of enemies (group 121).

- **The figures take shape** 4 steps after the vortex, in 5; those of a horde 3 after, in 4 (`0x0023FD38`, table `0x00439A20`), plus the two that the vortex takes to open.
- **How big the vortex is**: 5.6 times the distance of the figure from the camera, divided by the distance of the camera from the center (`0x002249C0`). It is not a constant: a constant happens to match on the far rows, but on the near ones it is almost double. On
  single enemies of the front row the rule was read, not compared.
- **The chorus**: the first voice always starts at once (`0x0028E93C` resets its delay), the others up to ten steps later. The bubble grows large in 4 steps and is fully visible in 8, the text comes out at the ninth; when leaving it stays whole for one step,
  already without text, then two thirds, one third, nothing. The first voice shows 26 steps after the first vortex, with 8, 12 or 19 figures: measured, the work that causes the wait was not found.
- **A horde that has nothing to say** (not in `LegionMsgTable`: 681, 703-722) behaves like other enemies: the PLAYER icons come in with the vortices.
- Hordes 703-722 (groups 50-69) are leftovers: no area draws them. They have no portrait of their own, so a horde must be judged by its figures, or the battle crashes.

**To redo it**: `sh attrezzi/pilota.sh schiera.txt 42 --gruppo=31`. `--gruppo=N` also forces the group on field encounters, and in the pilot script `scatti 1 lotta` takes screenshots only while fighting.
The first line of the pilot log says which of our enhancements are on: in comparisons they must all be off ("animazioni fluide no, filtro Off, 3D al 100%", that is, no smooth animation, no filter, 3D at 100%), and this happens automatically with the automatic player, scripted keys and screenshots.

### After a dialogue

Measured with the Minotaur, encounter 8, Flynn alone. Counted from the step in which the text disappears. Once the scene is closed (`0x003C7988`) the game redoes from the start the pause that follows every action; what counts the steps was not found.

| | Game and Burroughs |
|---|---|
| Dialogue in mid-battle, icons left: the menu comes back | 15 |
| The same, icons used up: the enemy icons come in | 20 |
| and the PLAYER strip | comes back and goes away |
| Opening dialogue: from the first icon to the menu | 5 |

Not measured: a dialogue after an enemy's action, where the same numbers are applied.

**To redo it**: in Pocky, `mino.py` (encounter 8 with the boss's HP written at 79%); in our engine, `Battle.tscn -- --evento=8 --demoni=0` and `pv2140` among the keys. `--demoni=N` is how many demons the test party has.

### Touch, measured

With `touch x y [to x y] hold n` in Pocky scripts, on the Attack row of encounter 8.

- **It selects up to ten steps included**: 20 frames yes, 22 no. **The distance is truncated to an integer** (`0x00107E3C`), so it remains a tap up to nine points excluded, not eight.
- While the finger is down, **the row under the entry is green** instead of red (piece 155 of sheet `battlelow`; 154 is the red one).
- On the commands at the bottom it is enough to put the finger down: the cursor goes there and the list changes at once.

### The music of a normal encounter

The opening sting `03A` plays until someone acts; the theme is started by `0x00246E5C`: one step after the target is confirmed (`0x003CC89C`, measured), or when the action of a combatant that does not go through the menu begins (`0x003D3DB8`; measured in auto-battle
and with enemies going first: then the theme starts 30 steps after the sting, 9 before the label, `Banners.TuneWarns`). The game compares with its own last theme, not with what is playing: music started by a script stays. Starting the theme with the action label is wrong: **with auto-battle on from the first turn it would never start**.
