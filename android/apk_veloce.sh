# apk_veloce.sh APK CARTELLA : da un apk appena esportato ne fa uno col codice C# già compilato per arm64 (CARTELLA/veloce.apk). Su Linux, con clang, lld, llvm-strip, zipalign, apksigner.
# Godot carica gli assembly dal pck col nome "X.dll", e Mono cerca accanto "X.dll.so" con dlopen: basta metterli, non compressi e allineati, fra le librerie dell'apk. Se uno manca o non è suo, si torna a compilare al volo.
# Il compilatore è il pacchetto NuGet Microsoft.NETCore.App.Runtime.AOT.linux-x64.Cross.android-arm64, della STESSA versione di Microsoft.NETCore.App.Runtime.Mono.android-arm64 usata dall'esportazione (9.0.23 il 31/12/2026).
# --no-relax è necessario: senza, lld fonde adrp+add in un adr dentro la PLT, e alla prima chiamata Mono si ferma (tramp-arm64.c, mono_arch_patch_plt_entry). Dopo, provarlo con androide.sh.
# Chiave di firma: le stesse tre variabili GODOT_ANDROID_KEYSTORE_RELEASE_* dell'esportazione.
set -e; apk=$(realpath $1); d=$(realpath $2); V=${VERSIONE:-9.0.23}; cd $d; P=microsoft.netcore.app.runtime.aot.linux-x64.cross.android-arm64
[ -d aot ] || { curl -sL -o aot.zip https://api.nuget.org/v3-flatcontainer/$P/$V/$P.$V.nupkg; mkdir aot; unzip -qo aot.zip -d aot; chmod +x aot/tools/*; }
rm -rf dll so pacco bin; mkdir -p dll so pacco/lib/arm64-v8a bin
printf '#!/bin/bash\nexec clang --target=aarch64-linux-android30 -c -x assembler "$@"\n' > bin/as; printf '#!/bin/bash\nexec ld.lld -m aarch64linux --no-relax "$@"\n' > bin/ld; chmod +x bin/*
unzip -qoj $apk 'assets/.godot/mono/publish/arm64/*.dll' -d dll
export LD_LIBRARY_PATH=$d/aot/tools MONO_PATH=$d/dll
for f in $(ls dll/*.dll | grep -vE "Private.Xml|Data.Common|DataContract|VisualBasic|CSharp|Linq.Expressions|Net\.|Security|Metadata|CodePages|TypeConverter|Transactions|HttpUtility|Pipes|Packaging|Reflection.Emit"); do
  b=$(basename $f); mkdir -p tmp/$b; aot/tools/mono-aot-cross --aot=mtriple=aarch64-linux-android30,tool-prefix=$d/bin/,nodebug,temp-path=$d/tmp/$b,outfile=$d/so/$b.so $f > tmp/$b.log 2>&1 || { echo "non compila: $b"; continue; }
  llvm-strip --strip-all so/$b.so -o pacco/lib/arm64-v8a/$b.so; rm -rf tmp/$b
done
cp $apk v0.apk; zip -qd v0.apk 'META-INF/*' || true; (cd pacco && zip -q -0 -r ../v0.apk lib); zipalign -f -p 4 v0.apk veloce.apk; rm v0.apk
apksigner sign --ks "$GODOT_ANDROID_KEYSTORE_RELEASE_PATH" --ks-key-alias "$GODOT_ANDROID_KEYSTORE_RELEASE_USER" --ks-pass env:GODOT_ANDROID_KEYSTORE_RELEASE_PASSWORD veloce.apk; ls -la veloce.apk
