# Fusion, compendium and Apps

From the camp menu: **Burroughs, App** to buy "Demon Fusion" (2 points; the question and its words in red come from `camp/gauntletApp.mbm`, with entry 405600), then **Mido**. The App appears when event `e013` sets flag 1313, that is, in Naraku. The flow is the game's: Mido's recommendations Scripts and recordings named here as `attrezzi/…`, `laboratorio/…` or `registri/…` are test tools kept outside this repository; they are cited to say how something was checked.
or Fusion, Search, result, pair, skills, status sheet, fusion.

| Where | What |
|---|---|
| `Burroughs.Formats/Fusion.cs` | the tables: pairs, conditions of each demon, skills that can be inherited, special fusions, accident numbers |
| `Burroughs.Formats/GauntletApp.cs` | the Apps: cost, level, required flags and Apps |
| `Burroughs.Play/Cathedral.cs` | the rules: who is born, why not, what gets added, recommendations, gift, accidents |
| `Burroughs.Play/Grimoire.cs` | the compendium: how much it costs to summon a demon again |
| `Burroughs.Play/Playthrough.cs` | `Ledger` (what is recorded in the compendium), `Summon`, `Register`, `Buy`, `Draft` (what the child is like before you decide), `Fuse` |
| `Burroughs.Formats/MidoTables.cs`, `Burroughs.Play/FusionSearch.cs` | the search conditions: the table and the checks |
| `viewer/CampMenu.Cathedral.cs`, `CampMenu.Compendium.cs`, `CampMenu.Mido.cs` | the pages |
| `Burroughs.Probe/RiteProbe.cs`, `viewer/Rite.cs` | the 3D ritual |

You need `UniteTbl.bin`, `UniteTable.tbb`, `InheritTable.tbb` and `BibleCalcTable.tbb` in `uscita/battaglia/tabelle`, and in `uscita/interfaccia` the folder `fusion`, `unite.mbm`, `GauntletAppTable.tbb` and `GauntletAppHelpMessage.tbb`. The converter copies them: with an `uscita` from an earlier version it must be run again (`--solo battaglia` and `--solo interfaccia`). Without them, App and Mido stay disabled; if only `BibleCalcTable.tbb` is missing, the compendium and special fusions stay disabled; if `SearchTable.tbb`
and `unite.bf` are missing, the search starts without conditions and Mido does not speak.

**Keys in skill selection**: A adds or removes, X fills in automatically (`0x00183774`), Y moves on (`0x00183878`), B removes the last one and then exits.

## The pages, as in Pocky

"Pocky" is the recompiled original, used as reference.

- **Focus**: on a recommendation, a pair or a special fusion, right and left move from the child to the parents, in a loop; the one in focus has green name and frame, and the help text gives its resistances. **L and R** open their status sheets (Profile, Skill, History).
  When you come back you start again from the child. "Change Skill" is only available from the sheet of a recommendation.
- **Results**: figures or list, Y switches, X sorts. **Conditions**: nested groups and a drop-down, with the entry in force in green.
- **A demon you do not know** (special fusions): face "?", name "???", real race and level (red if too strong), a silhouette in place of the portrait; the sheet has the skill marks without the names, a "?" in place of the story, no History; the help text is
  text 2 of `camp.mbm`.
- **Mido answers** before fusing (text 16) and says goodbye when you leave (7). Summon and Register ask right away, without going through the status sheet.

## The rules, from the game

- **Who is born** is not computed: `UniteTbl.bin` lists 90,525 pairs with their result (`0x00311D20`). Zero means nothing.
- **Whether it can be done** (`0x0029ED44`, `0x003C8FDC`): the sheet does not forbid it, its flag is set, and the requesting demon has been **defeated** at least once. Mido says that recruiting it is also enough, but the count only goes up when
  an enemy dies (`0x00227DF4`, `0x00223A34`). The search also shows demons that are too strong or already owned: the reason is told when you choose the pair (`0x00182EA0`).
- **Maximum level** (`0x0029E080`): Flynn's, plus 1, 2, 4, 6, 9, 12 or 15 according to the latest Booster; with Booster X there is no limit.
- **Skills** (`0x001E034C`, states 0x0F–0x12 of `0x0017FE9C`): you choose among the child's innate skills and those of the parents that can be inherited. An innate one can also be left out
  (`0x0018307C`, `0x00185B70`, `0x00183A00`); at least one is required. There are four slots, plus one for each App from 123 to 126 (`0x0029CB94`).
- **Mido's order** (`0x0029B3CC`, `MidoOrder`): first what the party has least of, then the value; a passive goes with the attack it boosts, and what the child will learn by itself goes last. It determines the list, what
  X picks and what carries over in battle fusions.
- **Recommendations** (`0x001DE238`, `0x002626FC`): the first three different demons, among those that can be made right away, by level × 20 + stats + 5 × value of each inheritable skill.
- **Gift experience**: the **whole party** gets it, stock and newborn included, adjusted for how much stronger than the newborn each one is (`0x002CE234`, `Growth.Bestow`); in Pocky with Angel, +8 to everyone,
  and the same in our engine. Fusions made in battle are paid out at the end, with the rewards (`0x001F81EC`, `TakeGifts`). The amount (`0x0029C360`): the one on the status sheet times 1, 1.2, 1.5, 2 or 3 according to Apps 33–36. The game also raises it for each different ancestor, but the mark that tells them apart is zero on all status sheets: that part is constant.
- **Accident** (`0x003C8B18`, `0x003C94E0`): once in 64, twice as often with a Foul parent. A demon of higher level is born, sometimes a Slime or a Famed. The skills are not chosen (`0x001893FC`). **A fallen parent** halves the divisor, two bring it to a third (`0x0027F66C`, `0x003C8B18`: bit 1 of `+0x44`, which is the KO).
- **The newborn goes to the stock**, even if there is an empty slot next to Flynn (measured in Pocky).
- **The demon Apps**: more party slots, from 8 to 24 (73–88, `0x0033522C`); one MP less per skill, never below one (12–15, `0x0029ABC0`); one more stat point at each level (7–11, `0x003C26D0`). The negotiation Apps
  are in [battle.md](battle.md).
- **Buying an App** (`0x00282C44`, `0x0026E690`): level, flags and required Apps first; then the points count.

## Special fusions

- **68 recipes**, of two to four exact ingredients. The result is never born from a pair.
- **Which ones are shown** (`0x0029FCAC`): the result can be made (flag, demon defeated) and you own or have owned at least one ingredient. Until you have had them all, the result is "???".
- **The ingredients** (`0x0029BA58`, `0x00215C6C`): those in the party go by themselves, the missing ones come from the compendium and are paid for. For those you have never had, race and level are shown, not the name.
- **Why not** (`0x0018588C`), in this order: an ingredient is missing, not enough macca, level too high, already owned, party full (it does not count if an ingredient frees a slot).
- The skills are chosen among those of **all** the ingredients. **No accidents**: only the normal fusion calls them (`0x001893FC`).

## The search and Mido's small talk

- **The conditions** are rows of `SearchTable.tbb` (table 0, 144 bytes: kind, name at `+4`, explanation at `+64`). Three rows open and close the ones that follow.
- **What passes**: demon or race of the child, only demons never owned, ingredients that must be there and that must not be there (two at most), no Element (race `0x26`) (`0x003C8FDC`). A chosen demon counts more than the race.
- **Skill, group, resistance** (`0x003C997C`): the innate ones and those of the parents, if inheritable, are looked at together. For a resistance it is enough that the child is neither normal nor weak, or has a passive that grants it: from 401 on,
  four per element, 427–428 light, 425–426 dark.
- **What can be chosen** (`0x002A043C`): demons that can be made and that have already been seen; skills that can be inherited and that one of our demons has had at least once
  (`0x001A14E4`, `Playthrough.Skilled`: by joining the party, being born, transforming or learning them, `0x0029C084`), only one at a time. All three drop-downs, opened in Pocky: same entries, same order.
- **Too many results** (`0x001DE238`): over 300 pairs, or 2,000 with the compendium, you are asked to narrow the search. With the compendium only sheets from ten levels below the maximum upward are looked at. Demons taken from the compendium are paid for.
- **TOP 10**: the ten different demons with the highest score, the same score as the recommendations (`0x002626FC`).
- **The Talk page**, "Details" (`0x00203554`): ten rows with a bullet, and NEW on what has not been heard yet: one bit per topic, in the save file (`0x00200410`, `0x002D7804`; `Playthrough.Heard`). It was compared with Pocky: the bar is clip 31 and the phrase of the Talk command stays below.
- **Whose sheet it is**: when you open with L and R the sheet of the child or of its parents, at the top there is an orange band with "Result", "1st", "2nd", "3rd", "4th" and the arrows (`0x0029EB30`, `0x001A327C`; `StatusSheet.Turn`), in black with the small font. Opened with A, the child's sheet has "Result" with no arrows. Identical to Pocky point by point.
- When choosing what to inherit, a demon that will learn nothing more by leveling up shows "None" in place of the marks (`0x001F1164`).
- **Talk**: the titles are in table 1 (64 bytes: number, flag, procedure of `unite.bf`, title at `+8`).
- **On entering**, procedure 0 always runs. The first time Mido introduces himself (flag 1048). Then, with command `0FB` (`0x0031172C`), he announces, once only, the demons with a condition that has just been met (table 9 of
  `UniteTable`, 65) and the special recipes whose ingredients you have all had (`0x0029BA58`): `Playthrough.News`, `Told`.

## The 3D ritual

`Rite` shows the game's scene (`camp/jakyou_union2`, `3`, `4`, and `union2_ac` if it goes wrong; `0x001EE99C`). What happens, step by step, is in `Burroughs.Play/RiteCourse.cs` (`0x00329DA4`, tests in `RiteCourseTests`):

| | Two demons | Three or four |
|---|---|---|
| start sound | 0AA | 0AB, 0AC |
| flash, and from the next step you see who is born | 654 | 785 |
| the same if it goes wrong | 800 | 885 |

Music 6B, sound 0AD at the flash, 0AE if it goes wrong. **X or down** skips to the flash; if it goes wrong you skip twice. A and B do nothing. Then the `_loop` scene stays with a still camera, the newborn fades over 20 steps, introduces
itself with its portrait (`ProcNkmResult` of `DevilLvUp.bf`), ten steps to go dark and ten to brighten, and in the room without Mido "Fusion Result" arrives with music 3C: the whole party in its place, with the points
gained. Nobody transforms there (`0x0018DD84`). If it goes wrong everything turns red, and before the demon Mido apologizes, with nobody in front (`ProcUniteAccident`). Compared with Pocky, accident included:
`attrezzi/storto.py` rigs the random roll (byte 1 of table 0 of `UniteTable`).

- **The red** is the only material in the game that subtracts instead of adding (`FuncReverseSubtract`); only one multiplies, the mural in `m002_09`, looked at in our engine and not in Pocky. Drawing the former as additive, or the latter as opaque, is wrong.

- **Lights**: Mido and the demons take the full ambient light, the room none: only its emission. Measured in Pocky (ropes (16,125,248), ours (17,138,255)); the file would put the lights in the groups the other way around, and what assigns them was not found
  (`StageLight.Around`). The group of each material (`+0x294` from MTOB) is read by SPICA but not reported: `CgfxFile` provides it.
- **Where the newborn stands**: 7.5 below the aim point, 94 from the camera (`Rite.Reach`). Measured, give or take 3: the game takes the distance from `+0x52C` of the camera manager (`0x002A0DE8`); what writes it was not found.
- `271`, which in `DevilLvUp.bf` gives the phrases the number of the newborn, is inferred from where it sits: the function was not read.
- Without the `rito` folder only the "Fusing" bar remains. The game never loads `jakyou_in`, `jakyou_out` and `jakyou`.

## Mido's room

`Hall`: the room (`jakyou_all`) and Mido (`jakyou_all_mido`), which on the 3DS fill the top screen while you are with him (`0x001F2F58`). The camera goes around from the start every 510 steps and the two models move together
(`0x0026C7E8`). Here it sits under the menu, in place of the world: at the sides of the pages, and whole when Mido speaks. Seen on screen. The music is 67; after each fusion it changes to 68, to 69, and starts over
(`0x00184858`). When you leave, the music of the place returns.

## The compendium

- **It is written by itself only once**, when you get a demon for the first time, recruited or fused (`0x0029C178`). Then it stays as it was until you rewrite it by hand (Book, Overwrite): it is free. In green what is better than
  what is written, in red what is worse (`0x0022D33C`).
- **What it costs** (`0x0029D100`, `BibleCalcTable`): HP, MP and stats; resistances by level; the innate skills; the highest among the added ones. Times the multiplier on the status sheet, times 3 at difficulty 2, and with the
  best discount among Apps 42–45 (5, 10, 20, 50%).
- **Why not** (`0x003A80E8`): the macca, already owned, party full.
- **Sort** (key X, `0x0022D5C8`): race and then from the strongest, level on the sheet, name, from the most expensive. Reversed, everything flips, ties included. The choice is kept in the save file (list 15).
- Saves from earlier versions have no compendium: it then holds the party of that moment as it was, and the other demons already owned as they are at birth.

## Tested

Tried on the real tables with the automatic player's parties, 3,000 fusions each: one accident every 65. Pages, keys, sounds and ritual were compared with Pocky one key at a time, and tried in play, in the field and in town
(scripts `mido`, `mido-libro`, `mido-registra`, `mido-riscrivi`, `rito`, `rito-citta`). `--rito=3`, `4` or `storto` shows that ritual
whatever the fusion is. The one with three and four demons was looked at in our engine, not in Pocky.
The status sheets and the search are tested by `mido-schede` and `mido-cerca`.

## What is ours

- The child's status sheet and the "Fusing" bar are on a single screen: the bar at the bottom of the ritual (in the game it is on the lower screen).
- In the compendium list the green bullet marks who is already in the party: the clip is the game's, the meaning is our reading.
- A stock with more than eight demons scrolls two rows at a time, following the cursor: how the game shows it was not looked at.
- Only the Apps that do something in our engine are sold (`CampMenu.Working`): these are all the ones in the table that have a name.

## The green frame

In the results (`0x002D9F5C`) and in the ritual (`0x002413F0`) the frame of the selected figure, group 13, is added to what it covers: yellow on the orange band, light green on grey. "New", the rising line and the arrow
come after it and cover it. In our engine these are two layers above the menu, `_gleam` and `_above` (`CampMenu.Fusion.cs`); the sort window is also on the second.

## With a full party and compendium

The same game state in both (`attrezzi/pieno.py`), same keys, screenshots side by side (`attrezzi/menu_coppie.py`). Content, order and pages of Results, Combination, Select Skill, Special, View, Overwrite match Pocky; the compendium prices, 27 demons
as they were and 12 one level lower, all come out to the digit (`0x0029D100`).

- **The three recommendations** can also be reached from the rows of Fusion and of Book, not only from the first one; B with a recommendation lit returns to the row, and from the sheet of a recommendation you return to the row you started from.
- **The background** of Recommended, Conditions and Select Skill is the grey one of the menus (`commonbg`), with no white sheet on top. In Conditions right and left do nothing.
- **The MP** are those that the demon being looked at would pay, with the App discounts (`0x0029ABC0`), on status sheets and in Select Skill; passives show 0. In Analyze the price is the full one (type 6, `0x0029AB24`).
- **Overwrite**: the sheet of how the demon is now is colored against how it is written (numbers, level, NextEXP and differences, `0x001A4030`–`0x001A41D4`); Y switches from NEW to OLD even with the sheet open. In OLD the game also puts a "Compendium" name plate on the top screen: we do not.
- **Special**: the title is "Result" as in Search, and a demon that is "???" is not greyed out.
- "MW Off" (R) hides Mido's window on the top screen: we do not have that window, nor the key.

## What is missing

- **The ritual panels** are still and small, at the top right: in the game they are on the lower screen. The word "Scanned" rises by twenty points in eight steps, and repeats the motion when it turns red (`0x00403494`, `0x0032A528`). The times are those of tables `0x403404`, `0x403414`, `0x403424`.
- Mido's phrases that in the game stay on the top screen while you browse (such as the one asking which demon you wish to create, texts 8–14): we have no place for them.
- The phrase that says how many pairs there are is ours. The yellow of "Run Search" is measured. Ties among passives (`0x002C6C54`) keep the order they were in: up to ten entries the game's sort (`0x002B7F0A`) does not swap them.
- **Recovery** (100 to 107): while walking, every 1500 units Flynn recovers 2% or 5% of HP and MP, and with the two party Apps the demons on the field do too (`Playthrough.Stroll`,
  `0x003A68E0`, `0x003A6BA4`). Earrings 678 and 683 give 2% more, skills 454 and 455 give 2% to the demon that has them. On the world map the distance counts half.
- All the Apps have their system. **Demon Fusion Lite** (27) is in [battle.md](battle.md).
- **The figures** of the results and of the ritual have the 91x145 portrait placed at clip 218 and cut by the panel (`0x002D9BE8`, `0x00241118`).
