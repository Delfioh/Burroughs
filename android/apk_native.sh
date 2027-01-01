# apk_native.sh APK FOLDER : from a freshly exported APK, makes one without Mono, with all the C# code compiled ahead of time by NativeAOT (FOLDER/native.apk). Linux, with the .NET SDK 10 in PATH, the GODOT_ANDROID_KEYSTORE_RELEASE_* variables, clang, lld, llvm-strip, zipalign, apksigner.
# When Godot does not find libmonosgen it looks for "libBurroughs.Viewer.so" and calls its godotsharp_game_main_init (modules/mono/mono_gd/gd_mono.cpp).
# No NDK: the startup objects come from Termux's free package ndk-sysroot, the libraries from aosp-libs, the builtins from libcompiler-rt.
set -e; apk=$(realpath $1); d=$(realpath $2); q=$(dirname $(realpath $0)); cd $d; B=https://packages.termux.dev/apt/termux-main; U=data/data/com.termux/files/usr
if [ ! -d sys ]; then
  curl -s $B/dists/stable/main/binary-aarch64/Packages > Packages; mkdir -p sys bin
  for k in ndk-sysroot libcompiler-rt aosp-libs; do curl -s -o $k.deb $B/$(awk -v k="$k" '$0=="Package: "k{a=1} a&&/^Filename/{print $2; exit}' Packages); mkdir -p $k; dpkg-deb -x $k.deb $k; done
  cp ndk-sysroot/$U/lib/crt*.o sys/; cp aosp-libs/$U/opt/aosp/lib64/{libc,libm,libdl,liblog,libz}.so sys/; cp libcompiler-rt/$U/lib/clang/*/lib/linux/libclang_rt.builtins-aarch64-android.a sys/libbuiltins.a
fi
cat > bin/clang <<END
#!/bin/bash
[ "\$1" = "--version" ] && exec /usr/bin/clang --version
a=(); for x in "\$@"; do case "\$x" in --target=*|--sysroot=*|-fuse-ld=*|-lgcc*|-lc++*|-lstdc++|-lpthread|-lrt) ;; *) a+=("\$x");; esac; done
exec /usr/bin/clang --target=aarch64-linux-android30 -fuse-ld=lld -nostdlib -L$d/sys $d/sys/crtbegin_so.o "\${a[@]}" $d/sys/libbuiltins.a -lc -lm -ldl -llog -lz $d/sys/crtend_so.o -Wl,--undefined-version -Wl,-z,max-page-size=16384
END
# If memory runs out halfway an empty object is left, and the next run would take it as good: move it aside.
o=$q/../viewer/.godot/mono/temp/obj/ExportRelease/linux-bionic-arm64/native/Burroughs.Viewer.o; [ ! -e $o ] || [ -s $o ] || mv $o $o.empty
chmod +x bin/clang; export PATH=$d/bin:$PATH DOTNET_GCConserveMemory=7
dotnet publish $q/../viewer/Burroughs.Viewer.csproj -c ExportRelease -p:Native=1 -r linux-bionic-arm64 -p:GodotTargetPlatform=android -p:CustomAfterMicrosoftCommonProps=$q/native.props -o $d/out
rm -rf pack; mkdir -p pack/lib/arm64-v8a; llvm-strip --strip-unneeded out/Burroughs.Viewer.so -o pack/lib/arm64-v8a/libBurroughs.Viewer.so
# The folder of the assemblies must exist, or Godot stops: its text files stay.
cp $apk n0.apk; zip -qd n0.apk 'META-INF/*' 'assets/.godot/mono/*.dll' 'lib/arm64-v8a/libmono*' 'lib/arm64-v8a/libSystem.*'; (cd pack && zip -q -6 -r ../n0.apk lib); zipalign -f -p 4 n0.apk native.apk; rm n0.apk
apksigner sign --ks "$GODOT_ANDROID_KEYSTORE_RELEASE_PATH" --ks-key-alias "$GODOT_ANDROID_KEYSTORE_RELEASE_USER" --ks-pass env:GODOT_ANDROID_KEYSTORE_RELEASE_PASSWORD native.apk; ls -la native.apk
