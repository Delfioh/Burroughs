# Importing a save of the original game

**Import 3DS Save**, on the title, takes a save of the original and puts it in one of the two slots. The reader is `Burroughs.Formats/OriginalSave.cs`, the conversion `Burroughs.Play/SaveImport.cs`, the page
`viewer/CampMenu.Import.cs`, the tests `SaveImportTests.cs`. The comment of each field carries the address of the function of the original it was read from.

## How to use it

1. Get the save **already decrypted**: `sdds4game1.sav` or `sdds4game2.sav`, 151,088 bytes. Save managers on the console export it this way; in an emulator it is in the folder of the title's save data.
2. Title, **Import 3DS Save**, choose the file (the system's own window: a mouse or a keyboard is needed).
3. Choose the slot. If there is something in it, it asks before writing over it.
4. Read the report: what came over, what does not add up, what is not imported. The same lines go to the log. Then the load page opens on the new save.

The file is opened for reading only. With `-- --importa-salvataggio=file` the entry takes that file without asking, and the automatic player has the command `import` with the keys to press, as in `menu`.
On Android the entry is grey: there the chosen file is not a path that can be opened, and this has not been written.

## The file

A header of 0x80 bytes (`0x002D8ED4`) and a block of 0x24DB0, which is a piece of the game's memory copied as it is (written by `0x001DB804`, read by `0x0021041C`). "B+" below counts from the start of the block.

| Where | What |
|---|---|
| header +0x00, +0x0C | `DDS4GAME`, size of the block |
| B+0x00 | summary shown by the load page: name, level, time, faces, difficulty (`0x001A1954`) |
| B+0x88, B+0x8A, B+0x8C | version (3), 1 under way or 2 finished, macca |
| B+0x90 | Flynn: equipment, stats, HP, MP, experience, skills and their levels, name, Law and Chaos, level (`0x002B66EC`) |
| B+0x11C | twenty-four demons of 0x604 bytes (`0x002A89E4`); then the order of the list and who fights |
| B+0x981E, B+0x9870 | Apps, App points |
| B+0x9874 | bag: counters by group of items (`0x00404378`), a bit for the relics that are unique, a bit for what has been had |
| B+0xA8C0 | place, chests, crystals, relic spots, snares, random Domains, overworld tiles (`0x002C2B1C`) |
| B+0xB9A4, B+0xBBA4, B+0xC1E4 | flags, quests, prey of the hunts |
| B+0xC1F8 | compendium, 0x34 bytes per demon (`0x0029C178`) |
| B+0x1C62C | minimap |
| B+0x1E9AC | terminals, offers of the shops, goods already seen, sorting, what Mido has said |
| B+0x1F4DC, +4, +8 | debt with Charon, time, Play Log |
| B+0x1F8E8, B+0x24BB0, B+0x24BC4, B+0x24C04 | terminal name, difficulty, skills seen, volumes |

Things that are not obvious:

- **HP and MP of Flynn in the file are those of level 1.** `0x0029960C` counts them again from the level, and so does the import, for the demons too (`0x0029C950`). The file also holds the totals: if ours come out different, the report says so.
- **What is worn is counted in the bag** in the original, and not here: one is taken away for each piece.
- **Relic spots** are written the other way round: a bit means that there is still something.
- **The time before crystals come back** has its own number for each map (`MapSystemTable`, +0x28) and for some maps is longer than an hour.

## What is refused

The original checks neither a signature nor a checksum: none was found in the functions that load. Here the file is believed only if its parts agree. It is refused, saying why, if it does not start with `DDS4GAME`, has another size or version, has
a name in Japanese characters, has a summary that does not match the rest, or has a level, demon, item, skill or place that cannot exist. A file with a few wrong bytes in a counter or a flag cannot be recognized.

Only saves of the English version for North America have been seen. One from another region with the same size, the same version and a Latin name would be accepted, and whether it means the same has not been verified.

## What is not imported

- StreetPass and Digital Devil Service.
- Stat points not assigned yet, and the number of defeats: no field was found for either.
- The filters of Mido's search.
- The steps left of Estoma. The original drops them on loading too.
- A few countdowns and bits whose meaning is not known: among them B+0xB71C (a countdown), a second row of App bits at B+0x9830, the byte +0x49 of each demon, B+0x108 and bit 0 of B+0x202, the values other than 3 in the bytes of the scanned maps.
  The report only says that there are some, without listing them.
- The numbers that the compendium holds for demons never registered.

Changed on the way, and said in the report when it happens:

- **Random Domains**: the plan is in the file (`0x001ABA94`), but not which chest was drawn. You start in front of the entrance.
- **In a town** you start from the list of places, while the original opens the room where you saved: our saves do not keep the room.
- **Extra HP and MP of a demon** (+0x58C, +0x601) go into its HP and MP, and are lost at its next level, because here they have no place of their own.
- A finished game becomes one ready to start over.

## How it was verified

- **Early saves made by the original in Pocky** (levels 2 and 6, 0 to 24 demons, Naraku and Mikado): every total of Flynn and of the demons equals the one in the file. Written back by a separate script, the save differs from the original only in the fields listed
  above and in those the game counts again by itself.
- **Middle and late ones were built, not played**: four games of the automatic player (levels 23 and 99, up to 400 flags and 42 quests, overworld, dungeons) written in the original's format, loaded and saved again by the original, and imported. What came back is what had
  gone in, apart from the fields above. Flynn's totals at level 99 are those that the original shows in Equip, and those of two demons at level 99 are those it counts after an incense.
- **On the map**: imported games load here in the same spot and with the same camera as in the original, and one can walk, enter places and fight.
- 4,500 saves with bytes changed at random were either refused or opened, with no error.

Not verified: a save made by a person late in the game, one from a console, a finished game, a random Domain, the facing in front of its entrance.
