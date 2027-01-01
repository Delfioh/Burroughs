# apk_nativo.sh APK CARTELLA : da un apk appena esportato ne fa uno senza Mono, col codice C# compilato tutto prima con NativeAOT (CARTELLA/nativo.apk). Su Linux, con dotnet 9 o più nel PATH, le variabili GODOT_ANDROID_KEYSTORE_RELEASE_*, clang, lld, llvm-strip, zipalign, apksigner.
# SPERIMENTALE. Vuole circa 7 GB liberi e cinque minuti. Godot, se non trova libmonosgen, cerca "libBurroughs.Viewer.so" e ne chiama godotsharp_game_main_init (modules/mono/mono_gd/gd_mono.cpp).
# Niente NDK: gli oggetti d'avvio vengono dal pacchetto libero ndk-sysroot di Termux, le librerie da aosp-libs, i builtins da libcompiler-rt.
# Provato il 31/12/2026: compila, si carica nell'Android finto (come androide.sh) e consegna a un Godot finto le sue 37 funzioni. Lo stesso codice compilato per Linux gioca col Godot vero. Su un telefono no.
set -e; apk=$(realpath $1); d=$(realpath $2); q=$(dirname $(realpath $0)); cd $d; B=https://packages.termux.dev/apt/termux-main; U=data/data/com.termux/files/usr
if [ ! -d sys ]; then
  curl -s $B/dists/stable/main/binary-aarch64/Packages > Packages; mkdir -p sys bin
  for k in ndk-sysroot libcompiler-rt aosp-libs; do curl -s -o $k.deb $B/$(awk -v k="$k" '$0=="Package: "k{a=1} a&&/^Filename/{print $2; exit}' Packages); mkdir -p $k; dpkg-deb -x $k.deb $k; done
  cp ndk-sysroot/$U/lib/crt*.o sys/; cp aosp-libs/$U/opt/aosp/lib64/{libc,libm,libdl,liblog,libz}.so sys/; cp libcompiler-rt/$U/lib/clang/*/lib/linux/libclang_rt.builtins-aarch64-android.a sys/libbuiltins.a
fi
cat > bin/clang <<FINE
#!/bin/bash
[ "\$1" = "--version" ] && exec /usr/bin/clang --version
a=(); for x in "\$@"; do case "\$x" in --target=*|--sysroot=*|-fuse-ld=*|-lgcc*|-lc++*|-lstdc++|-lpthread|-lrt) ;; *) a+=("\$x");; esac; done
exec /usr/bin/clang --target=aarch64-linux-android30 -fuse-ld=lld -nostdlib -L$d/sys $d/sys/crtbegin_so.o "\${a[@]}" $d/sys/libbuiltins.a -lc -lm -ldl -llog -lz $d/sys/crtend_so.o -Wl,--undefined-version -Wl,-z,max-page-size=16384
FINE
# Se la memoria finisce a metà resta un oggetto vuoto, e il giro dopo lo crede buono: con un nome suo per volta non può.
o=$q/../viewer/.godot/mono/temp/obj/ExportRelease/linux-bionic-arm64/native/Burroughs.Viewer.o; [ ! -e $o ] || [ -s $o ] || mv $o $o.vuoto
chmod +x bin/clang; export PATH=$d/bin:$PATH DOTNET_GCConserveMemory=7
dotnet publish $q/../viewer/Burroughs.Viewer.csproj -c ExportRelease -p:Native=1 -r linux-bionic-arm64 -p:GodotTargetPlatform=android -p:CustomAfterMicrosoftCommonProps=$q/nativo.props -o $d/fuori
rm -rf pacco; mkdir -p pacco/lib/arm64-v8a; llvm-strip --strip-unneeded fuori/Burroughs.Viewer.so -o pacco/lib/arm64-v8a/libBurroughs.Viewer.so
# La cartella degli assembly deve esistere, se no Godot si ferma: restano i suoi file di testo.
cp $apk n0.apk; zip -qd n0.apk 'META-INF/*' 'assets/.godot/mono/*.dll' 'lib/arm64-v8a/libmono*' 'lib/arm64-v8a/libSystem.*'; (cd pacco && zip -q -6 -r ../n0.apk lib); zipalign -f -p 4 n0.apk nativo.apk; rm n0.apk
apksigner sign --ks "$GODOT_ANDROID_KEYSTORE_RELEASE_PATH" --ks-key-alias "$GODOT_ANDROID_KEYSTORE_RELEASE_USER" --ks-pass env:GODOT_ANDROID_KEYSTORE_RELEASE_PASSWORD nativo.apk; ls -la nativo.apk
