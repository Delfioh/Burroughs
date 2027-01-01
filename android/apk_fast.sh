# apk_fast.sh APK FOLDER : from a freshly exported APK, makes one whose C# code is already compiled for arm64 (FOLDER/fast.apk). Linux, with clang, lld, llvm-strip, zipalign, apksigner.
# Godot loads the assemblies from the pck with the name "X.dll", and Mono looks for "X.dll.so" next to it with dlopen: it is enough to put them among the APK's libraries, uncompressed and aligned. If one is missing or does not match, Mono compiles while running.
# The compiler is the NuGet package Microsoft.NETCore.App.Runtime.AOT.linux-x64.Cross.android-arm64, of the SAME version as the Microsoft.NETCore.App.Runtime.Mono.android-arm64 used by the export (RUNTIME, 9.0.23 by default).
# --no-relax is necessary: without it lld merges adrp+add into an adr inside the PLT, and Mono stops at the first call (tramp-arm64.c, mono_arch_patch_plt_entry). Afterwards, try the result with run_without_phone.sh.
# Signing key: the same three GODOT_ANDROID_KEYSTORE_RELEASE_* variables as the export.
set -e; apk=$(realpath $1); d=$(realpath $2); V=${RUNTIME:-9.0.23}; cd $d; P=microsoft.netcore.app.runtime.aot.linux-x64.cross.android-arm64
[ -d aot ] || { curl -sL -o aot.zip https://api.nuget.org/v3-flatcontainer/$P/$V/$P.$V.nupkg; mkdir aot; unzip -qo aot.zip -d aot; chmod +x aot/tools/*; }
rm -rf dll so pack bin; mkdir -p dll so pack/lib/arm64-v8a bin
printf '#!/bin/bash\nexec clang --target=aarch64-linux-android30 -c -x assembler "$@"\n' > bin/as; printf '#!/bin/bash\nexec ld.lld -m aarch64linux --no-relax "$@"\n' > bin/ld; chmod +x bin/*
unzip -qoj $apk 'assets/.godot/mono/publish/arm64/*.dll' -d dll
export LD_LIBRARY_PATH=$d/aot/tools MONO_PATH=$d/dll
for f in $(ls dll/*.dll | grep -vE "Private.Xml|Data.Common|DataContract|VisualBasic|CSharp|Linq.Expressions|Net\.|Security|Metadata|CodePages|TypeConverter|Transactions|HttpUtility|Pipes|Packaging|Reflection.Emit"); do
  b=$(basename $f); mkdir -p tmp/$b; aot/tools/mono-aot-cross --aot=mtriple=aarch64-linux-android30,tool-prefix=$d/bin/,nodebug,temp-path=$d/tmp/$b,outfile=$d/so/$b.so $f > tmp/$b.log 2>&1 || { echo "does not compile: $b"; continue; }
  llvm-strip --strip-all so/$b.so -o pack/lib/arm64-v8a/$b.so; rm -rf tmp/$b
done
cp $apk v0.apk; zip -qd v0.apk 'META-INF/*' || true; (cd pack && zip -q -0 -r ../v0.apk lib); zipalign -f -p 4 v0.apk fast.apk; rm v0.apk
apksigner sign --ks "$GODOT_ANDROID_KEYSTORE_RELEASE_PATH" --ks-key-alias "$GODOT_ANDROID_KEYSTORE_RELEASE_USER" --ks-pass env:GODOT_ANDROID_KEYSTORE_RELEASE_PASSWORD fast.apk; ls -la fast.apk
