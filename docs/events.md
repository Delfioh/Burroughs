# Events, towns, quests

The rules are in `Burroughs.Events`; `viewer/Director.cs` puts them on screen.

"Pocky" in this guide means the recompiled original, used as a reference to compare against. Scripts and recordings named here as `attrezzi/…`, `laboratorio/…` or `registri/…` are test tools kept outside this repository; they are cited to say how something was checked.

## The script machine

`Script` runs a procedure of a `.bf` file, thirty times a second. It goes on until a native command answers "I have not finished"; on the
next step that command is called again, and `Script.Elapsed` tells it how long it has been waiting. **Commands that take time use `Elapsed` as their
clock**, and set up their things when it is zero.

- `Script.Int(0)` is the **last** argument pushed on the stack, that is, the first of the command. `Answer` replies.
- The game's table says how many arguments each command takes off (`CommandTable`, `eventi/comandi.txt`).
- The variables shared by all scripts are in `Shared`.
- The AI uses a separate runner, `ScriptRunner`, because it decides in one go.

## Who answers the commands

`EventStage.Run` receives everything. During a negotiation it goes through `Negotiation` first; in battle whatever it does not know goes to `BattleCues`.
What is left **does nothing**, ends up in `EventStage.Unknown` and the script carries on. The viewer logs it with the script, the procedure and the instruction (`Trouble.Puzzle`).

| Group | Commands |
|---|---|
| flags, waiting | `000`–`002`, `00C` |
| messages, narrator, questions | `003`–`006`, `020`, `021`, `026`, `043`, `051`, `27A`, `27B` |
| curtain, veils, smoke, waking up | `007`, `008`, `024`, `025`, `046`–`049`, `04C`, `04D`, `052`, `053`, `056` |
| music, effects, voices | `036`, `038`, `03B`–`03E`, `082`, `083`, `0DD`, `0DE` |
| movies, name or password, Gauntlet to touch | `044`, `050`, `084`, `05E` |
| next event | `04A`, `057`, `0C6`, `0C7` |
| quests, tavern | `02C`, `02D`, `031`–`033`, `059`, `060`–`065`, `067` (drop it), `06A`, `276`, `0FD`, `0FE` |
| close-ups | `085`–`08E`, `0AE`, `0AF`; `09D` and `27C` bring one forward (position A) and move the other back (B), `090` frees the positions; `0A7` speed lines (veil 10 of the actions, for N steps) |
| battle effects in a scene | `0BB` sets up the effects, `081` loads `EV_NNN.eft`, `0BD` puts it on screen, `0BE` waits for it to finish, `0BC` removes everything: e202, e250, e259, e685. Camera fixed at (0, 0, 5), field of view 60° (`SceneFlares`) |
| white flash | `01B`: rises to 0.8 in ten steps, from the ninth it fades out in twelve, then waits for the twenty-first |
| pictures and figures | `094`–`09B`, `09F`, `0A1`–`0A6`, `0A8`–`0AC`, `0B0`, `0B3`–`0B7` |
| the end: credits, and back to the title | `01D` |
| map: travel, camera shots, poses, scan | `0C1`, `0CA`, `0CD`, `0F4`, `0D1`, `0D9`, `0DA`, `0E2`–`0E5`, `0E7` |
| town, terminals, armories | `0F7`–`0FA`, `055`, `0DB`, `0DC` |
| money, bag, party, Flynn's alignment | `017`, `207`, `209`, `20C`, `20D`, `05B`, `05F`, `035`, `1FF`, `200`, `07C`–`07F` |
| the ground shakes: steps, strength | `0EF` (`Tremor`, `0x00287C44` and `0x00276D70`) |
| battles and companions | `045`, `04B`, `076`, `077`, `078`, `079`, `0C4`, `0CF`, `0D0`, `0D6` |
| inside a battle | see [battle.md](battle.md#story-battles) |
| negotiations | from `100` up, in `Negotiation`; `041`, `123`, `143`, `144`, `149` in `EventStage` |

**The people of Tokyo.** Whoever buys items on the street pays three times what a shop pays (`272`) and then wants nothing else for 15 minutes of play (`0ED`, `0EE`; the game takes one off its counters every 1,801 frames, `0x00105338`). In `m003` the one who tests Flynn looks at one of his stats, which must reach 100 (`258`).

**How many are missing.** `laboratorio/attrezzi/manca.py` counts them. Of the 354 `eNNN` scripts up to `e8xx`, four use missing commands, and none of them blocks anything; among story battles and bars
none are missing.

| Command | Where | What is known |
|---|---|---|
| `02B`, `091`, `279` | one or a few each | partly read: nothing that blocks the story |

**Accepted with no effect**, because there is nothing to do here:

- `010`, `011`: developers' test text.
- `22F`, `230`: they prepare and free the memory of the talking bust of `063`, `146` and `148` (`0x002959C4`, `0x00252630`).
- `0F1`, `24F`: they change the six buttons of the bottom screen (`0x002B8B78`, layouts `90` and `DD`).
- `030` (`0x002FB4C0`) and `275` (`0x00316FFC`): before a battle a still picture covers everything and a pattern grows over it (`0x0027605C`, `0x0031EC60`); underneath, the script darkens and takes the figures away, and it is that picture that dissolves into the battlefield: `Field.Weave`. **`030` freezes the map only**, with whoever is on it but without backdrop, busts and windows: in a scene with a backdrop you return abruptly to the map. **`275` freezes everything visible.** The difference is the bit at `+0xF99`: `0x0010A340` copies the screen before the scene is drawn, `0x0010B1B4` after. Seen in Pocky on `e263_06` and `e226_01`; the picture appears on the first step and the pattern counts from the start of the command (measured on `e213_01`). Of the 126 scenes that end in battle, 66 use `030`, 52 `275`, 8 neither. A scene that closes the screen without them goes to battle from black: see [battle](battle.md).
- `03A`, `093`, `0C0`, `0C5`, `0D4`, `0D8`, `20B`, `0E1`, `0C9`: read, nothing to do here.
- `0D0`, `0D6` and `0CF`: an encounter wanted by a script that started from a point of the map. Afterwards Flynn is put in front of that point, at 250: always with `0D0` (`0x002EB59C`), only if he did not win with the other two (`0x002EB634`; `0x001B8260` puts him back). `EventStage.Footing`. Measured in Pocky: the sentry of `e014_02` (`0D6`) and the hooded man of `e023_01` (`0D0`); after a defeat with Charon they coincide. Winning with `0D6`, which leaves you on the spot, is only read in the code.
- In battle `261` removes the marker from whoever is acting (`0x003253D8`); when the script ends the marker returns (`0x003C7A20`, seen in Pocky with the Minotaur).
- In battle `240` (loads the drawings of those about to arrive), `256` (the backdrop), `257` (which track to return to). `Negotiation` also has a few silent ones, marked in the code.

**The shaking ground** (`0EF`) moves only the point the camera looks at: the map and whoever stands on it move, not the messages, the busts or Burroughs's panel. With strength 50 it is 5 units up and down and 2 sideways. Measured in Pocky on e272_01. It is the same shake used by sword, falls, walls and poison.

**The shaking scene** (`080` for pictures and figures, `092` for close-ups): `SceneTremor`. **The place's music** comes back in the middle of a scene with `0F0`, in fourteen events.

## What scripts put on screen

`EventStage` holds only state: `StageMessage`, `StageChoice`, `StageFigure`, `StagePicture`, `CloseStage` (close-ups, 28 ready-made camera shots),
`StageScan`, `StageEngage`, `Waking`, `SmokeFade`. What concerns the world it asks from its host, through functions: is the scene
ready? has the camera shot finished? Anyone who does not answer leaves the default value.

Texts have codes that say who is speaking, with what face and with which voice (`Dialogue`). `CastTable` knows which picture goes with each. The voice starts when the window
begins to type; pressing A with the text finished moves on and cuts it (`0x0010EDD4`), and so does answering a choice (`0x00114E0C`).
Where sound reaches the speakers late (Android: about a tenth of a second, estimated) the voice is sent that much earlier, and on a page turn the letters wait: `EventStage.Leads`, ours, not in the original, zero in the
comparisons. All the voices of a text are prepared as soon as it opens (`Foresees`, `Sounds.Foresee`).

## Reading messages

A goes on; L switches auto mode on and off (Q on the keyboard), holding X or down fast-forwards, holding R (E) hides the window and the answers: with them hidden A does not answer, B and the arrows do (`0x00114B80`, `0x001158D4`; seen in Pocky). It is in `viewer/Reading.cs`, a single one for events, battle and menus. At the terminal, and only there, B also goes on (`0x001D9F24`).
Auto mode waits 105 steps after the text is finished, or 8 if there was a voice, after it has stopped (`0x00115AE8`); it stays on from one dialogue to the next, and it does not press past instructions. Turning a page plays 16C, finishing typing is silent.
You can try it with the automatic player: `parla.txt` with `--parla=auto`, `scorre` or `nasconde`.

## The story, as far as it goes

| Stretch | Events | Tested |
|---|---|---|
| prologue, dream, desert, beach | from `e001_01` | straight through; up to the first movie against Pocky's log, 54 commands out of 54 |
| waking up, square, town, Gauntlet, companions | `e004_01`, `e004_02`, `e005_01` onward | straight through |
| Naraku, two guided battles | `e010_01`–`e012_01` | the first straight through with the event before and after; the second from the map |
| third quest, sentry, chest, return | `e014_01`–`e017_02` | in pieces |
| tavern, three quests, Orthrus | `e021_01`, `e022_02` | in pieces |
| hooded man, two waves | `e023`–`e029` | straight through, at real levels |
| Alraune's Domain | `e029_02`–`e033_01` | straight through, at level 10 |
| Mikado, map 13, encounters 5, 6 and 7, map 36 | `e034`–`e043`, flags 52–81 | straight through, by the automatic player (`dopo-alraune.txt`) |
| Naraku again: Minotaur, terminal, encounter 9 | `e060`–`e068`, flags 82–96 | straight through, by the automatic player at its own levels (the Minotaur at 18) |
| the elevator and the first steps in Tokyo | `e069`, `e079`, flags 97 and 110 | by the automatic player, with raised levels (`alza`) |

Nobody calls `e011_02` and `e012_02`: development leftovers. After the Minotaur (`e062_01`) come the terminal
that you give a name to (`e064_01`, command `050` with number 1: the name stays in `Playthrough.TerminalName`) and the elevator to Tokyo. Nothing after Alraune has been compared with Pocky.

## Quests

`Quest` is the sheet, `QuestLog` is the progress: delivered, in progress, conditions met, done, concluded. The tavern closes deliveries,
and the map script closes hunts on return from the battle. `QuestSheet` and `QuestEnd` are the sheet and the COMPLETE banner.

**The COMPLETE banner** (`0x0026A02C`, `0x001955BC`, `0x00186948`; motions at `0x00402E54`): it opens in six steps, the lettering arrives tripled and tightens, a flash runs over everything, then it **waits for A** with seven
gold lines moving up and down. A counts only from step 41; before that it is ignored. It leaves to the left in five steps. Lines, halos and flash are added to what they cover: this is why `QuestView.End` draws
five layers. While the banner and the tally are up all figures disappear at once, including the demon that talks up close (`EventStage.Cleared`; `0x00221C60`, `0x002D652C`, `0x00295780`). The same in the tavern.

**Whether everything is there** (`QuestLog.Fulfills`, `0x00251100`) is asked by scripts with `064(incarico, 5)`, by the tavern and by `063` before closing. A hunt counts the prey beaten; in the others a
requested demon must be with us (quests 121 and 136); a transport or an escort only wants the companion to be there and alive; a quest that asks for nothing is always fine.

**`063` closes only if it can** (`0x00213B24`, `EventStage.Conclude`). If something is missing it answers 0 and the quest stays open. Deliveries made to someone, and transports, go through
a question for each thing (whether to hand it over, messages 8, 9 and 10 of `questsys.mbm`): with a no it answers 2 and nothing is touched; with all yeses the items are removed, the demons leave and you read who
delivered (58 and 59). Then the reward, the rival quests are discarded if this was the one taken (16), and it answers 1.
Dropping one (`067`, `0x00223090`) is reported with line 2. Quests 210 and 211 run their giving-up script only after another one has allowed it (`018`, `QuestLog.Quitting`, `0x002904EC`).
Whoever wakes Flynn after a heal (`06B`, `0x002F6038`) is chosen at random among those walking beside him, or Burroughs.
In the tavern a lost demon cannot be handed over (line 110). Line 109, for a demon entrusted to the online service, is not there: that service does not exist here.

After the banner comes the same results screen as a battle (`EventStage.Tally`, `Rewards`). Experience is a percentage of Flynn's level:
in full to those on the field, three tenths on the bench, nothing to the fallen; passives count for demons (`Growth.Study`, `0x002CDE7C`). If Flynn levels up, he distributes
the points here too. From 99 up the measure is that of 98 (`Growth.Measure`, `0x00333F9C`). Money and items arrive when you close.

**Hunts are taken from the camp menu**, Quest, Challenge: K only tells you about them. One is held at a time (`QuestLog.Active`); taking another first drops the
previous one, with the ABANDONED banner (`0x00196204`, `0x00196710`). Deliveries are not taken. `QuestLog.Talks` says which lines and which questions, and in what order; what can be
taken also depends on Flynn's alignment and on the flags (`QuestTerms`). Some can be redone. NEW goes away by staying on the line for more than two steps and then moving, or leaving
(`0x001AFCA4`, `0x002542F8`). The sort orders of X are in `QuestLog.Sorted` (`0x0032ACB8`).

**Rewards** (`QuestPay`, `0x00333DA8`): an item, money, or a draw (`QuestLot`): three to eight draws on the same list, six items at most. Whoever redoes a
quest takes the second reward, if there is one: 28 have it; if it is money it is a tenth of the first. In 20 a draw can be won.

**The task** on the sheet is written in the row, or is a line of `QuestSys.mbm` chosen according to how many things it asks for (`Quest.Phrase`, `0x00333910`). Codes 72, 73 and 78
of the texts are the item, the demon and how many (`Quest.Word`, `0x0028EFE0`). Any sheet can be opened with `City.tscn --taverna=1 --scheda=102`.

**A quest that moves forward** (`06A` by one stage, `276` to a given stage; about forty event files, about eighty points) opens its sheet on Burroughs's new note, and the script waits for it to be closed
(`0x002231FC`, `0x0031C418`, `0x00215BD8`, state `1D` of `0x001955BC`): L and R turn the tabs, A or B close (`0x00196B08`). `QuestSheet.Leaves`, `EventStage.Present`.
The `0x90` that is passed there to `0x002B8B78` is not a sound: it is the button strip at the bottom. The same for the `3C` of Challenge Quests. Seen on screen here, still to be checked in Pocky.

**Challenge Quests** (type 6, `QuestKind.Challenge`: *Training Battle* 1-10, numbers 221-230) are not offered by any board. On entering K or an association, if 900 seconds of play have passed since the last check
(`0x003492A4`), all the ones the story allows arrive on their own (`0x003491C8`, `QuestLog.Challenged`): `qc_sysque_add` and then the usual greeting. The flags that open them are set on arriving at a place (1740, 1746,
1751), at 147 and at 1608. Once one is taken from the menu, as soon as you close it you fight the encounter written at `+0x148` (field `0x001D8F44`, world map `0x001C00C4`, town `0x003B96FC`, counter `0x003837CC`); when it ends, `scr_sbq_sysbtl` asks `064`
with question 5, which for a Challenge Quest looks only at how it went (`0x0025116C`): won, it concludes it (`063`) and pays, otherwise `067` drops it, and you can take it again. After the yes and the sound Burroughs warns that
you fight at once (line 50, `0x00195CB4`); a no leaves everything as it was. After the "accepted" message, and the lesson if any, the menu closes on its own (`0x0019603C`). At the counter you wait seven steps with the bar in front,
`184` plays, and the battle dissolves from there (`0x0038379C`, `City.Muster`); when it ends, you are in the square. Taken in an association you go back to the map, and `scr_sbq_sysbtl` starts from there. Tested next to Pocky with 221: same
questions, same loaned party, the first lettering of the challenge falls on the same step (62 after the sound). Type 9, which leads elsewhere (lines 57, 60, 63-65), exists only in the downloaded quests.
**The procedures of a bar** are looked for first in its file and then in `qc_common` (`0x002356EC`): K has no `qc_sysque_add`. Pilot script `sfida-banco`; automatic player: `sfida N`;
`incontro N` makes it fight any encounter.

## Losing

Whoever loses ends up at the river: `gameover.bf`, and the second time `level_event.bf`, where the two jailers revive for free and unlock the
easy difficulty. The script decides whether you return (`EventStage.Verdict`). The battle music leaves in fifteen
steps as soon as `Dead_eyes` begins (`0x001FD528`): `gameover.bf` then plays its own (track 2), `level_event.bf` does not, and the scene stays silent. A player who has lost skips
nothing. `Charon.Price` sets the price (`0x003BF674`). You go back to the
snapshot from before (see [architecture](architecture.md)), and Charon collects right away, on the map: if the money is not enough the debt remains
(`Charon.Collects`), and with a debt open the next defeat is the last one. He collects it at the bottom of the first results screen
that finds enough Macca, after everyone's levels (`0x0018F0CC`, `Charon.Settles`, `Rewards.Settle`): after a battle, a quest or a fusion. Seen in Pocky.

A command we do not know does not stop the script, but the first encounter with each one ends up in the log with script, procedure and instruction.

## Town and tavern

`Town` is the town's state machine: you choose a place or a person, and `TownExit` says where you go. What is in the list depends
on the flags. `Tavern` does the same for K's tavern and for the hunters' associations: board, ranking, chat, deliveries. For the rankings see below.

The bars are of four kinds (`Tavern.SceneOf`, table at `0x00405958`): K, the hunters, and the two worlds of Law and Chaos, each with its scene in `uscita/taverna`. Outside Mikado the first entry is healing: 100 Macca for the whole party, tally and darkness
included, and the others move down by one. If a scene takes place in a bar but starts from the map (command `032`, Ueno), `Barroom` shows it, in front of the place where you walk.

**The drinkers** (`viewer/Drinkers.cs`): six figures per bar, each on a bone of the scene, still, in shadow. Their animation goes from shadow to light and back in 60 steps, but the game does not let it run: speed zero at step 0, only
the one you talk to lights up (step 30, full) and once the talk is over it goes back into shadow (`0x00384E00`, states 1-4). While you choose whom to talk to, a second model, `_add1`, pulses on the one under the cursor (a thirty-step loop, `0x00385028`).
In Tokyo each seat has two figures, a man and a woman, and only one is visible: the person there says which (`Patron.Kind`, `+0x64` of the row); seats with nobody roll it on entry (`0x00383650`). Looked at next to Pocky, at K, step by step: once one is chosen, that figure turns four steps before speaking (`Tavern.Loads`); the camera stays on them
even when they have finished, and the cursor returns to their name (`EventStage.Met`, `+0xFC0`). The glow must be drawn after the figure, otherwise it is not visible. Ours is a bit whiter: in Pocky blue is at 70%, and the reason was not found. Tokyo was not looked at.

**The tail of the speech bubble** (`EventStage.Tail`): the `7A` tag of the text decides it (`0x00108018`). If it names someone in the scene it points toward them, if it names someone not visible there is no tail, if it is 0 it goes back to the middle. **It stays so for the following messages too**, which
name nobody; if nobody has ever said it, it is in the middle (`0x001AA144`). This covers about 300 texts without a tag in events, 140 on maps and all the customers of the bars. In Tokyo bars (`27A`, `27B`) the sixth seat has it on the right (`0x003823C8`).

In a room with several people the question uses the common window (`StageChoice`), opened by `Town.Ask`: while it is moving nobody answers.
In the barracks you sleep (`ones_room`): the party is whole again, fallen included. The terminal has its own page: [terminals.md](terminals.md).

Deliveries are chosen from the Quest screen, even with only one ready (`0x00189C00` which ones, `0x003823E8` the loop): A gives it, then the screen reopens as long as there is another. Y at K's counter opens the Challenge Quests to
read, even if there are none. In code `Tavern.Ready` and `Tavern.Pick`, on screen `CampMenu.Deliver`.

`Counter` is the shop counter. You get there from town or with `0F7` (number, type), which closes the first visit from Q and B. The price lists are in `shop/ShopTable.tbb`
(`Shop.cs`), the lines in `shop_*.mbm` with the numbers used by `shop.bf`: 25 greeting, 26 return, 27 goodbye, 28 and 29 confirm, 30 thanks, 31 wearing it, 32 and 33 the lists, 23 and 24 the relics.

## Rankings on the board

`Rankings` (`RankingTable.tbb`) and `Slates`; `Tavern.Rank` puts them in order. The bar says which board there is (`0x00384318`).

| Bar | Line | What is there |
|---|---|---|
| 1, Mikado | `qc_LookBoard` | the samurai: one of the four subjects |
| 2-8, Tokyo, usually | `qc_LookBoard`, then `qc_RankOut_Hunter` if Flynn is not on it | the hunters: the same four subjects |
| 2-8, Tokyo, during the tournament | `qc_N_Route`, then `qc_N_RouteReAct` | the champions' tournament |
| 9 and 10-13, the other two worlds | `qc_L_Tokyo`, `qc_C_Tokyo` | just the poster, then the new quests |

- The rows are drawn at random (`0x003816E4`): each one's points depend on **how far the story is** (table at `0x0044DB62`), not on the subject.
- **Flynn among the samurai**: from the sixth place with flag 37, from the first with 85. He tries each free place, with a probability that comes from the quests finished and from what he has done in that subject
  (encounters, fusions, recruits, relics: the same numbers as the Play Log), 80 out of 100 at most. If he is on it, K does not comment.
- **Flynn among the hunters**: from the sixth place with flag 108, from the first with 124 (`0x00382C1C`); there nobody is first by right.
- **When the tournament is on** (`0x002355AC`): from the cup (565) until Flynn has won it (448 and 1060) and the result does not expire, a quarter of an hour later. The Mikado and Tokyo rankings are kept separately.
- **Flynn in the tournament**: hope decides the place (`0x00287790`). Below 1% twelfth to fourteenth, below 20 seventh to eleventh, below 50 fourth or fifth, then third, second, and at 100 first: the title changes and 1060 is set.
- His name changes color every fifteen steps. A ranking stays the same for a quarter of an hour of play, even if you leave.

Compared with Pocky: hunters and tournament in Shinjuku, Mikado, and the two alternate worlds (one with only Kenji, one empty). Equal, including the bartender's comment and the color-changing name.

## The Gauntlet to touch

`05E`, only once in the whole story (`e007_06`). The states are those of `0x00221214` (`StageEngage`), the drawing of `0x002ED5D0` (`EngageSheet`), with the clips of `tex/event`:

- it opens in five phases of eight steps: the bar at the top, the band growing from the middle, the side panels (two and two), the icon with the lettering;
- while waiting, the icon trembles (fifteen steps, `0x0043DC48`) and lights up (twenty up, forty down);
- once touched, "Engaging" slides in from the right with eight dots turning every five steps (`0x0043DC2C`); then it closes, "Engaged" opens, flashes and the screen whitens.

The prompt asking to touch the icon is in the program (`0x002D7CC4`): the converter puts it in `interfaccia/guanto.txt`.

## The window of the searching Gauntlet

`SearchWindow`, commands `022` (opens: 0 "Receiving data...", 1 "Searching...") and `023` (closes, and waits for it to leave): `0x001C2980`, `0x002008B4`, step `0x001AD07C`, drawing `0x001ACCD4`. It enters from the right at 55, 50, 45...
pixels per step; it leaves by 330 in four steps, fading. The lettering uses the size-16 font at full size: the `0,5664` passed to it is the depth, not the scale. The lit squares are two opposite ones and turn every five steps. About ten events from `e063` on use it, and so does the first arrival in Tokyo.

## The tag at the top right

`SideTag`, a single one for events, negotiations and tavern: how much money you have (`208`, drawing `0x00124C48`), with below it how much is coming in (`017`, `01C`), or how many of an item (`20E`, drawing `0x0010AAD4`). The money one is not drawn while flag 1026 is clear (`0x00124C50`; `e008_02` sets it); the second line has a sign and is green if money is coming in, red if going out, gray at zero (`0x002BDEB8`). Compared with Pocky in `e098_03`, bottom screen, with that flag set.
It enters with the offsets of the answer window and leaves to the left by 80 per step (`209`, `20F`; motions 6 and 7 at `0x00403D8C`). If the figure changes (`207`, `20D`) money runs in ten steps and
items jump (`0x001144A0`); `20B` and `210` wait for it to finish. `209` waits for the tag to have left, five steps, only if it still has a second line to pay (`0x0029CEE4`; in Pocky 60 cases out of 60); `20F` never. At a delivery it appears with "Deliver" and disappears abruptly when the window has left: compared with Pocky step by step.
On a single screen Pocky cuts off the bottom screen and does not show it; here it is in the same corner as on the top one.

`0x002BE548` (`LootPanel.IconOf`) chooses the icon of an item: the 48 quest items have the cart, given by a byte of theirs (`+0x53`), relics have the stars.

## Entrance scenes at K and the cup of hope

On entering K, before K speaks, three scenes take K's place (`0x0044DBB0`, `0x001A9A74`; `Tavern.Entrances`): `e022_02` in Mikado with the three quests done, and in Tokyo `e270_02` (flags 445-446) and `e271_01` (529-448).

The second one gives the **cup** (565). From there on, on entering a Tokyo bar or after a delivery, the game counts how many concluded quests are among those that give hope (bit `0x80` at `+7`, `Quest.Hopes`; `0x002C60EC`)
and sets the percentage flags (`0x00287790`): `0x535` always, `0x534` above zero, `0x533` from 20, 531 from 50, 530 from 80, 529 at a hundred, which opens `e271_01`. The lines about how full it is (`qc_N_Route`, `qc_N_RouteReAct`) and those of the other two paths (`qc_L_Tokyo`, `qc_C_Tokyo`; `0x00385658`)
are heard in front of the board: see the rankings.

## After the last scene

Command `01D` (`0x002CD85C`) opens `Finale` (viewer), in three phases.

- **Credits** (`Credits`, `0x002CABCC` and `0x0030947C`): twelve 512-wide plates one below the other, one pixel per step. Sixty steps to fade in, 165 held at the end, sixty to fade out. A button closes them only if they have
  already been seen (flag `0x565`). On the 3DS they go from the bottom screen to the top one; here the path is a single screen, so it lasts nine seconds less.
- **How to start over** (`clear_save`, `0x001B0FE0`): "Reincarnation Restart", "New Life Restart", or the explanation again. Then you choose the save slot; whoever backs out can return to the title or change their mind.
- **What carries over** (`Playthrough.Reborn`, `0x001C35D8`):

| Always | Only when reincarnating |
|---|---|
| compendium, analyzed demons, Play Log, play time, name | Flynn's level, stats, skills and equipment |
| Apps from `0x77` to `0x7E` (Skill Expansion, Demon Skill+) | Macca and App points |
| flags: allowed fusions, endings seen, `0x800`-`0xA1F` | items up to number 830: after those come the key items and the relics |
| | the affection of each demon |

Demons never carry over, except the one entrusted to the DDS, which we do not have. An ending sets `0x555` and `0x556`: Master can be chosen from the start (`0x0018B878`, `Playthrough.Grades`).
The save has no place (`Cleared`): reopening it starts from the prologue and the cycle goes up by one (`0x002CECD8`). In the slot there is one star per ending (flags `0x67A`, `0x67B`, `0x679`, `0x678`) and "Clear Data", then "Cycle".

On their own: `res://Finale.tscn` with `--titoli=no`, `--passo=`, `--premi=`, `--foto=`. `attrezzi/finale.sh` takes a screenshot of it. **Compared with Pocky** (`attrezzi/comando_pocky.py`): credits, positions, speed and texts equal. Behind the question is backdrop
131 (`0x001E1318`); the line that explains each answer is on the bottom screen in the game, here just above the message. Skills already seen in Mido's search start again from zero. Twenty bytes at `0x24B1C` and `0x24B9C` are not understood.

## Burroughs teaches how to take quests

The first time in town after K (`mNNN_MapIn`, flags 36 and 532) Burroughs asks whether to explain Challenge Quests. If yes, command `0C5` (`0x002EEB2C`) opens the menu: there, once Quest and Challenge are chosen, `e899_02` continues (flag 533, `0x00195890`),
and once a quest is taken `e899_03` finishes (534, `0x001AFB08`). In code `EventStage.Camps`.

**Lessons hold the menu still.** Each command of `CampComTable` has five flags (`+0x5A`): if one is set the command is off (`0x00198E7C`). The lessons are 533 (quests), `0x520` (Scout),
`0x521` (Demon Fusion), `0x527` (Mapper); `0x526` belongs to a script that nobody calls. While there is one, B does nothing (`0x00332E5C`), the cursor skips the disabled commands, the App list shows only the one
indicated and buying it closes everything (`0x00329BBC`). In Pocky it looks like this. Ours, not in the original: if the App cannot be bought, or nothing is enabled, B works: in the game you would be stuck inside. Also ours: two lessons on
at once, which never happens in the game, come from a game saved before the lessons existed, and they are switched off when the menu is opened (`Playthrough.Unteach`).

## Burroughs talks on the map

Without stopping anyone (`0x0019DB00`, `IdleTalk`, `Remarks`): a line to someone standing still for nine hundred steps, counted only once 3600 have passed since the last one (`0x001FA840`; at the start the rest is already charged, `0x001A1360`),
and the notice of a new App on returning to the map. The strip opens eight steps after the voice, the lettering enters from the right, and after 90 steps it leaves (`0x001E813C`). Compared with Pocky step by step.

**How far a quest is** (`0x001A8FFC`, `QuestLog.Count`, `Tally`): each enemy of the taken hunt (`0x00348E68`) and each thing wanted by a started delivery (`0x003490E0`) is recorded, and as soon as you are
on the map Burroughs says how many are left, how many kinds, or that everything is there. Here the strip comes out together with the voice, without the eight steps. About a finished hunt Burroughs says nothing: its script speaks. With a complete delivery
Flynn stands still, and the menu does not open, until the strip is gone. In the other cases the menu does not interrupt it. Compared with Pocky for the delivery; the hunt is only read in the code.

## Demons in scenes, silhouettes, and what stays between one script and the next

Found by putting the scene of Lucifer and Walter (e259_02, then e260) next to Pocky: no automatic tour saw them, because nothing stops, you just see the wrong thing.

- **`0A0` stands a demon up** (`0x00221F28`, `0x002523D0`), with the drawing it has in battle; `097` a character (`0x001AB7E8`). Position and step are the same. In texts a demon is its number with a minus sign, in sixteen bits
  (`StageFigure.Name`): this is needed to know who is speaking, and therefore who stays lit and where the bubble's tail comes from. Demons 873, 874 and 875 are never darkened (`0x002B7510`).
- **`0A8` and `09F` also apply to close-ups** (`0x002A8AB0` cases 8 and 9, step `0x001CE3A4`): the first makes the plate appear all black and leaves it black, the second brings it into the light. This is how the biggest demons enter, in 18 scenes.
- **At the end of each script** the game takes everything away, even if another one follows (`0x0019F608`): close-ups, figures, pictures, veil, fall; the window closes. The curtain remains. Here `EventStage.Sweep`.
- To look at them: `Event.tscn -- --evento=e259_02 --bandiere=416 --premi=sempre` (`--premi` also works without `--passo`).

**A line with a question** (`004`, `020`, `021`, `051`; state 4 of `0x00286928`): the command ends as soon as the line is fully typed, without waiting for A; `005` is what waits, and it opens the answers with sound `0x183` (`0x001150D4`). It shows only if there is something else between the two: in
`e508_03` and `e508_04` the Macca bag (`208`) enters while the question has just been typed, in `e007_06` the Gauntlet (`05E`) appears without pressing anything. Measured in `e029_03`: 49 steps, 48 here.

## All the scenes side by side with Pocky

All 1083 event scenes were started in Pocky (`scene_pocky.py`, without drawing) and their commands compared with ours: same order, same arguments, same waits within one step, same voices, same sounds.
**1037 reached the end, 1023 equal in everything; 46 closed before the end, 45 equal up to there. Equal commands 30539 out of 30658.** The 15 that remain:

- eight (`e172_01`, `e173`, `e175`, `e176`, `e179_01`) forget an argument, and in the game every number from there on is 0; here the written ones apply. No row makes them start: `e18x` replaced them;
- `e508_03` and `e508_04`: in Pocky the Macca in the pocket were different, and the path changes; `e514_03`, `e269_01`, `e064_01`: there the player stayed still on the name keyboard or on the time; `e185_02`: a voice heard while the scene was closing; `e94_01`: a battle script.

What the comparison fixed: lines that carry a question (`005` does not wait for the line), `209`, and the scene that asks for another one. **A scene that calls `057` or `0C6` still has three steps**, then it is cut, even in the middle of
a command (measured in `e159_01` and `e169_02`, function not found; `Director.Yields`): the rest of its script is never seen.

**The pictures.** A screenshot at the second-to-last step of each wait (`00C`), here and in Pocky, top screen only: **3352 compared, 3168 valid in 906 scenes, plus two recorded by hand (`e115_01`, `e167_01`)** (184 are over the map, which our tour does not have; the four endings and the scenes after a movie are included). Mean difference
below 2 out of 255 in 2609, below 4 in 2815. The 149 scenes added last were checked by eye from the most distant screenshots downward, because after a movie Pocky mixes the two views in stripes and the difference rises on its own. The causes for those above 4 are these:

- the map behind, missing in the screenshot tour: 41, plus about fifteen with the Gauntlet in front (`e711_02`, `e230_01`, `e128_01`);
- the **phase** of things that move on their own, floating busts and demons at rest: it counts steps from when they appear, and between appearing and the screenshot there are lines that the one pressing makes last differently. About forty. The motion itself is equal step by step;
- `e271_01`, `e270_02`, `e022_02`: in Pocky the dirty screen of the save state they start from remains; `e250_05`: the game waits for the disc two steps; `e684_00`: the shake caught at a different instant;
- `e711_11` and `e711_12`: in Pocky the battle has already begun.

What they fixed: 165 demons without portrait or bust, the picture that freezes before a battle (`030` and `275`), "Searching…" too small, **who is behind a talking bust and must go dark** (`0x00118E3C`, `e695_03`), the bust that
appears in eight steps and not seven, the Gauntlet in front of the busts, busts that move by whole pixels (`0x002BEF70`). Pocky's screen is two steps behind the log: `foto_pocky.py` takes this into account.

The waits of `0BF`, `063`, `085`, `0B6`, `044`, `033`, `0E7`, `0D9`, `249` and `24D` are not compared: they wait for the disc, a movie or the one pressing.

**Who relights the busts.** After a line, those who are silent stay dark. Only the narrated texts said with `006` and `04E` relight them all (`0x00201040`, `0x00220458`: nobody else calls them), not `021`, `026` and `051` (seen in Pocky on `e185_02`). A level
gained with a quest reward (`063`) says its lines with a `006` of `Result.bf`, so on return they are lit (`e203_01`).

**Open: `e202_01`.** It is the only one of the 50 scenes screenshotted with `275` in which Pocky freezes a black picture and we freeze the demon (in 3D, `0BD`). The copy (`0x0010B1B4`) has no different conditions: it is not known whether it is the game or Pocky.

### The town list sliding in

Measured in Pocky at Aquila Statue Plaza, loading a game (`attrezzi/titolo_pocky.py`, two frames per step); function not looked for. In code `Town.Row`, `Town.Aside`, `Town.Tall`, `Town.Strip`.

| What | Steps from when the light comes back |
|---|---|
| rows | one per step, each in four steps |
| photo | from step 4, starts at 40 pixels per step and brakes by 5; still at 10 |
| text panel | opens from the middle in three steps, empty |
| selected row | at 11; the text one step later |
| question | the "info" strip (`InfoStrip`, the same as in battles) opens at 12, the lettering is still at 31 |

The selected entry is **white**; it turns green only after pressing. The strip starts to go down three steps after the choice. Here the photo enters from the left, because the list is on the left of the same screen, and the list
disappears when the camera shot starts (in the game it stays, but on the other screen): both ours, not in the original. There is only one strip: if Burroughs is talking, the question takes its place. **Not measured**: how Burroughs's line goes away when you choose
(here instantly).

### The light of a room

A town room does not light up in ten steps: as soon as it is loaded the game asks for a fade lasting **one step** (`0x001941D4`, `0x001941E0`), which overrides the one already started. In Pocky, Mikado castle: 0.18 and then
full; from the next step figures and list enter, together. In code `Town.Lights`. The Barracks are not a room but a script, `onesRoom_00`: there the light takes the ten steps of its `008`, and Burroughs enters with it (`09B` just before).
Both compared; pilot scripts `stanza` and `stanza-due`. How long the black lasts before depends on loading: it is not compared.

**Leaving a room with B**: the list slides away (80 per step), then the band and the light go out **together**, the band in four steps and the light in ten. When choosing a person, instead, first the band goes out and then the talk starts. Both measured in Pocky
at Mikado castle (`Town.Answer`).

## The glow on the one you select, in bars

It is amber, not white. The `_add1` model has an emission (1; 0.74; 0.28) and is in the first light group, that of the figures: in the `.bcenv` of the bars only `Light_Player2` is on there, a spotlight with its own table. Giving it the full light
of the second group turns it white, to (1; 1.01; 0.99). Measured in Pocky in K's tavern: (1; 0.95; 0.72) is added; here (1; 1.01; 0.77). The surrounding scene is back to matching (mean difference 2.3 out of 255). It lives in the converter
(`CityProbe`): an `uscita` made before January 1, 2027 needs that step run again, `--solo "10. CITT"`, half a minute. Without it, the glow just stays white.

**Nobody calls `e514_03`**: it is not in `MapHaichiTable`, no script calls it, and the code names it only in the list that gives each scene the number of its file (`0x0043E3D8`, 1052 rows of 16 bytes). Started on its own
it stays black in Pocky, because it neither opens the curtain nor chooses a backdrop. It was the only one of the 909 without a comparison: there is nothing to compare.

In the same list there are eight names with no script among the events, from `e507_04` to `e507_11`. Two are in the map script (`m004.bf`: `e507_08` and `e507_10`, voices of two passers-by) and run here; the other six are not in any `.bf` file.
