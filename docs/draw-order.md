# The order in which the game draws

Every screen registers its drawings with a number (`0x002C4C00`, second argument), and higher numbers are on top. Numbers up to 133 belong to the left eye of the upper screen, those from 204 to 224 to the right eye (the same, plus 94 or 95), and those from 229 up to the lower screen. The table helps when two things overlap and it is unclear which one is in front.

| Number | What |
|---|---|
| 101 | background of the Status screens, shops, `clearSave` |
| 107–109 | glow and focus (`HDRDL`, `ZanDL`, `ZanCL`) |
| 111 | map, posed passages (`MIF3DL`), tavern, **close-ups** (`BustupCutAnimDraw`), standing figures of the scripts (`0x0030A0B8`), enemies (`btlUnit`), compendium |
| 112 | 3D battle effects (`EffectDrawUp3D`), overworld |
| 113 | veils of the actions (`Filter DrawUp`), speed lines (`EffectLineDraw`) |
| 115 | battle, map signs (`SEARCH2D`, `MAPIF U`) |
| 117–118 | event effects (`EventEplEffect`), terminal, title |
| 119–121 | blended transitions (`XFADE`) |
| 122 | menus, name entry, character rooms, credits, battle interface, game over |
| 124 | darkness of the menus (`UIFade`) |
| 125 | pictures and figures of the events (`EVE_2dTexDraw`), busts (`TalkBustUp`), quests, the swirl of Whisper Events |
| 127 | saving |
| 128 | darkness of the battle, veil under the messages (`EventMessUnderFade`), results |
| 129 | **messages**, eyelids (`BlinkFade`), smoke (`SmokeFade`), strips, place name |
| 132 | battle effects inside a scene (`EffectDrawDown2D` with parameter 1) |
| 133 | **curtain** (`DrawUFadeProc`, `MAP FADE`): covers everything, messages included |
