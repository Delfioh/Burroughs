# Burroughs on Android

The APK contains the engine and **no game files**. The data is prepared on a computer from your own copy, copied to the phone as a single zip, and imported by the app.

It needs Android 11 or later, a 64-bit phone (`arm64`), and about 3 GB free during the import; half of that once the zip is deleted. It has been tested on one phone, a Realme P3 5G.

## Installing and importing

1. **Prepare the data on the computer**, as in steps 1 and 2 of the [README](../README.md#building). If the game already runs there, the `uscita` folder is ready.
2. **Make the zip.** Run `prepare_phone.bat`: it writes `burroughs-dati.zip`. It contains files of the game, so it goes to your own phone and nowhere else.
3. **Copy** the APK and the zip to the phone's **Download** folder.
4. **Install** the APK from the file manager. Android asks to allow apps from that source, and Play Protect may say that it does not know the developer.
5. **Import.** Open Burroughs, give it access to the files on the page that Android opens, go back, and choose Import. At the end the title starts. The zip can then be deleted and the permission removed.

To update the data, copy a new zip to Download: the app offers it the next time it starts. Saves are kept.

**Saves are inside the app.** Uninstalling it or clearing its data deletes them. Installing a new APK on top keeps them, as long as it is signed with the same key.

Start and Select together show the frame rate, the version and the options in use. If the app closes by itself, `adb logcat -s godot` from a computer says why.

## Which APK

| | How C# runs | Size |
|---|---|---|
| plain export | Mono compiles while playing: short pauses the first time something happens | about 103 MB |
| `apk_fast.sh` | Mono, with the code compiled ahead of time for arm64 | about 164 MB |
| `apk_native.sh` | NativeAOT: one native library, no Mono | about 36 MB |

They play the same. With the same save and the same seed, the log of the automatic player is identical line by line.

## Building

The plain export comes first, and the other two scripts start from it.

**Needed**: the export templates of Godot 4.7.2 .NET, JDK 21, `apksigner` and `adb`, the .NET SDK 9, and a signing key kept **outside the repository**. Google's SDK is not required: on Linux, the free packages `apksigner` and `adb` are enough, placed in a folder shaped like the SDK (`build-tools/36.0.0/apksigner`, `platform-tools/adb`).

Put path, name and password of the key in `GODOT_ANDROID_KEYSTORE_RELEASE_PATH`, `GODOT_ANDROID_KEYSTORE_RELEASE_USER` and `GODOT_ANDROID_KEYSTORE_RELEASE_PASSWORD`, then:

```
godot --headless --path viewer --import
godot --headless --path viewer --export-release Android Burroughs.apk
```

**Ahead of time with Mono** (Linux, with clang, lld, llvm-strip, zipalign):

```
bash android/apk_fast.sh Burroughs.apk out
```

**NativeAOT** (Linux, with the .NET SDK 10 and the Android NDK's or a free `bionic` toolchain, as explained at the top of the script):

```
bash android/apk_native.sh Burroughs.apk out
```

.NET 10 is used only here, through `-p:Native=1`. Its `UseSizeOptimizedLinq` avoids about 464,000 generated methods, with which the compiler ran out of memory or exceeded the size of a table.

`android/run_without_phone.sh` runs the C# code of an APK without a phone, in qemu with Android's own C library. It shows a crash and its message; it does not test graphics, sound or anything in Java.

## Rules that keep the native build working

- No reflection, no `JsonSerializer` without a context, no `Reflection.Emit`. `dotnet build viewer -p:IsAotCompatible=true` must give no warnings. Saves use a reader generated at compile time (`SavedJson`).
- Godot looks up the field `NativeName` by name in each of its classes. `native.xml` keeps the compiler from removing it; without it no script is attached.
- **Keep an object alive during a long call.** If the last thing done with a Godot object created here is a call, .NET may collect it while Godot is still working on it. Use `GC.KeepAlive` after the call, as `GlbScene.Load` does.
- Nodes that are kept outside the tree must be freed on exit (`GlbScene.Clear`).
- Materials, textures and nodes are always created on the main thread. Only files and pictures are read in the background.

## How it works

- `viewer/Importer.cs` looks in Download and Documents (and in `smt4` inside them) for a `.zip` with an `uscita` folder. It unpacks it in a temporary folder and only at the end puts it in place of the old one. To try it on a computer: `Title.tscn -- --importa=folder`.
- `viewer/Where.cs` also looks for the data in `Documents/smt4/uscita`, for those who prefer to unpack it by hand.
