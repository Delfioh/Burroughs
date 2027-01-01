# SPICA

Library from https://github.com/gdkchan/SPICA, commit `82acbd6`, only the `SPICA/` folder (no windows and no rendering). Public domain (Unlicense, see `SPICA/LICENSE.txt`). It reads the CGFX models.

The sources are the original ones except for six changes:

1. `Formats/CtrGfx/Animation/GfxAnimVector.cs` read tracks with a single value and then lost them, because it assigned them to a local variable.
2. `Formats/CtrGfx/Animation/GfxAnimation.cs` discarded the cameras' field of view (`ProjectionUpdater.Fovy`).
3. `Formats/CtrGfx/Animation/GfxAnimBoolean.cs` read one bit less, so parts that an animation shows or hides never changed. In the game's files the change is always on the last bit, in 700 tracks out of 700.
4. `GfxAnimation.cs` also discarded visibilities written by part number, `Meshes[12].IsVisible`, which the game uses in 847 files.
5. `Formats/CtrGfx/Gfx.cs` did not report which constant each color stage uses (`Constant0Assignment` to `Constant5Assignment`).
6. `Gfx.cs` also discarded the numbers written next to the materials. The game looks for `shadow`, for the shadows.

Textures go through `H3DTexture.ToRGBA`, which does not use `System.Drawing` and therefore also works outside Windows.
