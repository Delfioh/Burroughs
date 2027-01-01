# How demons grow, and what they teach Flynn

Leveling up does not give only points: a demon learns, a skill may mutate, the demon may bring a gift, teach Flynn (the "Whisper") or turn into another one.
The rules were read in the program and the numbers come from its tables; each demon says the texts in its own way of speaking.

"Pocky" in this guide is the recompiled original, used as reference.

## Where it is

| File | Contents |
|---|---|
| `Burroughs.Formats/GrowEvents.cs` | `GrowEventTable`: by how much a mutating skill changes in value, and the lists of gifts |
| `Burroughs.Formats/GameTables.cs` | in `Demon`: what it turns into and when, mutation and gift probability; in `Skill`: the improvements at each level |
| `Burroughs.Battle/Maturing.cs` | what happens to whoever levels up (`Omens`), mutations, gifts |
| `Burroughs.Battle/Fighter.cs` | the levels of Flynn's skills (`Ranks`, `Hear`, `Bonus`) |
| `Burroughs.Play/Playthrough.cs` | `Foresee`, `Mutation`, `Present`, `Evolve`, `Lessons`, `Whisper` |
| `viewer/Ripening.cs` | the sequence, with the game's scripts |
| `viewer/DemonPage.cs` | the three pages: card, skills, whispers |
| `Burroughs.Play/Whispering.cs`, `WhisperStorm.cs`, `Metamorphosis.cs` | what is chosen in a Whisper; the vortex; the light of the transformation |
| `viewer/Storm.cs`, `Becoming.cs` | their drawing |

The converter copies `battle/GrowEventTable.tbb`, `battle/DevilLvUp.bf` and `battle/DevilMsg/*.mbm` (into `battaglia/risultati/demoni`). Without them everything works as before: skills are learned and nothing else.

## The order

After the battle results comes Flynn, then the demons that leveled up, first those who were on the field (`0x00217590`). For each one (`0x0018BFEC`):

1. the card with what has changed;
2. what it learns. If there is no room, you choose what to give up: the cursor starts from the first skill it knows, and the new one is given up with Y ("End"). B does nothing;
3. the mutation;
4. the Whisper;
5. the transformation, or the notice that it is near;
6. the gift.

What will happen is decided all at once as soon as the level is gained, before showing it (`0x0018D2A0`).

## The rules

- **Affinity** (`0x003C27C4`, `Playthrough.Cherish`). Fifty points for every level gained, up to 9999, given **before** deciding what happens. Measured in Pocky: from 2 to 6, 200 points. It also grows by talking
  (command `112`). It is lost only by starting over with "New Life Restart".
- **Mutation** (`0x0033BA6C`, `0x0033C0C4`). At each level gained: the percentage on the card, plus affinity / 500, plus 30 with the Skill Augment App. It needs a skill that can mutate
  (`InheritTable`, bit `0x40`). The new one has a value close to the old one, from two less to two more according to `GrowEventTable`; with the App, one more. Never one that the demon knows or will learn.
  It can be refused. **A quirk of the original, kept**: it rolls from zero to the count minus one and then counts from one, so zero finds nothing and the last in the list never comes out.
- **Gift** (`0x0033B9D4`, `0x0033BB28`). At each level: the percentage on the card, plus affinity / 400, plus 40 with Gift Augment. One of twelve items; one time in fourteen (two with the App) one of the twelve rare ones.
- **Whisper** (`0x003C2254`, `0x001CE98C`; `Whispering`). When a demon has nothing left to learn, only once: one that transforms starts again. The skills that Flynn already knows and that the demon teaches
  (`0x0026A9FC`) go up one level **by themselves**, with a strip that says so; the others are put one by one into Flynn's slots. Nothing counts until Y is pressed: B undoes the last move (`0x001C897C`), and
  at the final question you can go back to choosing. The cursor goes to the first empty slot.
- **The Whisper vortex** (`WhisperEffect`: setup `0x002F6734`, step `0x00203B98`, drawing `0x0022404C`; `WhisperStorm` and `Storm`). Two rings of trembling words and three veils are **behind** the demon,
  five groups of words **in front** (seen in Pocky). The numbers were read twice independently: the two readings agreed except on three, which were settled against the original. The track becomes `0x8A` + the demon's voice type (`+0x32`).
  At the end the track fades out in 15 steps, the vortex vanishes in 13, and the victory music returns, `0x3C` (`0x001CFEC0`). In scripts `01E` turns it on and `01F` turns it off, but only the Atlus test `e903` uses them.
- **Skill levels** (`0x0033428C`, `0x0028412C`). Flynn only. Hearing again a skill he knows raises it by one, up to the number of improvements it has plus one. Each level gives what the table says: power, healing,
  ailment probability or one MP less. Power is added to the already computed damage, after the division by hits (`0x003BEDD0`, `0x003BEB40`). Passives stay at the first level.
- **Transformation** (`0x0033C074`, `0x0033BDC8`). From the level written on the card, if there is not already such a demon; two levels earlier it gives notice. It can be refused, and it asks again at the next level. The new one is born at **its own**
  starting level, takes the place of the old one and keeps the skills as long as they fit; for the others you choose. It does not happen after a fusion (`0x0018DD84`).
- **The light of the transformation** (`0x00216D68`, drawing `0x001A1640`; `Metamorphosis`, `Becoming`). A green wave rises in eight steps, then everything turns white; at the sixteenth, under the white, the demon changes.
  58 steps in all, the same as Pocky. Sound `115`.
- **The speaker is close**: once the card is removed, the demon stays in half-length view as long as it has something to say, shifted to the side if its list is next to it. The name on the name plate is the text code `F871`.
- **Skill slots**: four, plus the Skill Expansion Apps for Flynn (119–122, `0x0029AD98`) and Demon Skill+ for demons (123–126).

## What is ours, not in the original

- The position of the lists is the one of Pocky in single-screen layout (`newskill` and `whisper` in `config/hud_layouts.txt`).
- The demon moves to the side in a fifth of a second instead of jumping there: on the 3DS the lists are on the other screen.
- If an empty slot remains in the middle of Flynn's skills, we close the gap; the original leaves it empty.

## The level of Flynn's skills

`+N` on the skill's icon (`0x002B6F74`): green, gold when it can rise no further. It is in the Skill list of the menu (`0x001AEC14`), in battle in the rows, in the choice bar and in the sign (`0x0025D3FC`,
`0x002F150C`, `0x0011A8E4`), on the card and in the Whisper. Seen in Pocky in the menu and in battle, sign included; on the card only read in the code. Here it is `SkillBook.Grade`.

## What is missing

- The direction in which the rings turn: read in the code, not measured. From one frame to the next they cannot be told apart well enough.
- Whisper and transformation were compared with Pocky with one demon each (Mokoi, Angel); the gift with Mokoi.

## What was measured in Pocky

Save state `demone-sale`, Mokoi from 2 to 6; its skills are at `0x8291D50`, where one writes to fill its slots. Steps, thirty per second:

| | what | sound |
|---|---|---|
| learns | under "Learnable Skills" the icon with the `?` pulses; once the message is closed it leaves to the left by 8 per step; from step 10 the name comes in from the right, 320 × (1 − n/11)²; at 21 the flash; at 52 the cursor is on it, and one step earlier, if there is nothing else to learn, "None" | `179` |
| in place of another | first it says the line it says when learning, then it asks. After "Yes", from step 12, the old one leaves by 40 per step and the "New Skill" box by 24; the new one comes in from 19 and the rest is the same. At 26 the cry (`0x001CB158`) | `17A` at 17 |
| gives up (Y) | at 9 the happy cry, group 3 (`0x001CAFBC`); from 12 the box leaves by 24 per step and the cursor is gone; at 20 "None" or whatever remains; at 22 it goes on (`DemonPage.Refuse`) | |
| mutates | the cry comes when it answers (`0x0018EA74`), or when one refuses (`0x0018EB4C`); then the same, with the entrance at step 10, in green; from 3 the "Changed Skill" strip leaves by 40 per step, and the help stays that of the new one. No line afterwards: `ProcSkillChangeResult` is in the script and does not run | `17A` at once |

The flash uses the game's colors (clips `4ED` and group 28 of `status`), but how much it grows was judged by eye on the frames.

## Trying it

`Growing.tscn` shows the growth of a demon without having to wait for it:

    godot --path viewer Growing.tscn -- --demone=78 --livello=5 --cresce=muta,sussurra

`--cresce=` takes `muta` (mutation), `sussurra` (Whisper), `vicino` (transformation near), `cambia` (transformation), `dono` (gift); `--sa=` and `--flynn=` give the starting skills; `--figlio=1` treats it as just fused; `--menu=1` opens the camp menu.
To let it run by itself, `--tasti=` (a, b, s up, g down, a dot waits, f takes a screenshot) with `--foto=file.png`. The rules are tested in `MaturingTests`, the transformation in `PlaythroughTests`.
