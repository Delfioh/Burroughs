# Third-party code

The MIT license in [LICENSE](LICENSE) covers the code written for Burroughs. It gives no rights over Shin Megami Tensei IV, which belongs to ATLUS and SEGA, nor over the following works, which keep their own licenses.

| What | Where | License |
|---|---|---|
| [SPICA](https://github.com/gdkchan/SPICA), by gdkchan, with six changes listed in [third_party/README.md](third_party/README.md) | `third_party/SPICA`, used only by the converter | Unlicense (public domain) |
| The extractor of smt4-recomp | `tools/extract`, reduced to the two outputs Burroughs needs | MIT, Copyright (c) 2026 felip |
| The single-screen layout of smt4-recomp | `config/hud_layouts.txt` | MIT, Copyright (c) 2026 felip |
| [Zakuro](https://github.com/fearkov/zakuro) (`zakuro-fs`) | fetched by Cargo when `tools/extract` is built, not included here | MIT, Copyright (c) 2026 fearkov |
| [CityHash](https://github.com/google/cityhash), rewritten in C# | `Burroughs.Formats/CityHash.cs` | MIT, Copyright (c) 2011 Google, Inc. |
| [Godot Engine](https://godotengine.org) | not included; needed to build and run | MIT |
| [ffmpeg](https://ffmpeg.org) | not included; optional, converts the movies | LGPL/GPL |

The full text of the license of smt4-recomp; CityHash has the same one, with its own copyright line:

> MIT License. Copyright (c) 2026 felip
>
> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
