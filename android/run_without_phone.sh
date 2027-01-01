# run_without_phone.sh APK FOLDER [start|tests|methods] : runs the C# code of an APK without a phone, in qemu, with Android's real C library (bionic, from Termux's free package aosp-libs) and the APK's own Mono.
# It loads the assemblies as Godot does (preload hook) and the libraries from inside the APK, as a phone does. It shows a crash and its message. It does not test graphics, sound or Java (so no SHA/MD5: the two test classes that use them are skipped).
# Needs qemu-user-static, clang, lld, .NET 9. "start" must print "result 7". "tests" is to be compared between the plain APK and the fast one: the failures must be the same (Mono gives enums to xunit as numbers, and this runner does not know params).
set -e; apk=$(realpath $1); d=$(realpath $2); q=$(dirname $(realpath $0)); cd $d; B=https://packages.termux.dev/apt/termux-main
if [ ! -d root ]; then
  f=$(curl -s $B/dists/stable/main/binary-aarch64/Packages | awk '/^Package: aosp-libs$/{a=1} a&&/^Filename/{print $2; exit}'); curl -s -o aosp.deb $B/$f; mkdir -p tmpdeb root/system log; dpkg-deb -x aosp.deb tmpdeb; cp -r tmpdeb/data/data/com.termux/files/usr/opt/aosp/{bin,lib64} root/system/; rm -r tmpdeb
fi
cat > h.c <<'END'
typedef unsigned long size_t; int printf(const char*,...); void*dlopen(const char*,int); void*dlsym(void*,const char*); char*dlerror(void); int snprintf(char*,size_t,const char*,...);
void*fopen(const char*,const char*); int fseek(void*,long,int); long ftell(void*); size_t fread(void*,size_t,size_t,void*); int fclose(void*); void*malloc(size_t); int strcmp(const char*,const char*); void exit(int); int setvbuf(void*,char*,int,size_t); char*getenv(const char*);
extern void*stdout;
static void*M; static const char*D;
static void*(*open_data)(char*,unsigned,int,int*,int,const char*); static void*(*load_from)(void*,const char*,int*,int); static const char*(*an)(void*);
static void*hook(void*aname,char**p,void*u){ const char*n=an(aname); char b[600],c[600]; snprintf(b,600,"%s/%s.dll",D,n); snprintf(c,600,"%s.dll",n); void*f=fopen(b,"rb"); if(!f){printf("[hook] missing %s\n",n);return 0;} fseek(f,0,2); long s=ftell(f); fseek(f,0,0); void*d=malloc(s); fread(d,1,s,f); fclose(f); int st=0; void*im=open_data(d,s,1,&st,0,c); if(!im){printf("img %d\n",st);return 0;} return load_from(im,c,&st,0);}
int main(int c,char**v){ setvbuf(stdout,0,2,0); D=v[1]; M=dlopen("libmonosgen-2.0.so",2); if(!M){printf("dl: %s\n",dlerror());return 1;}
 open_data=dlsym(M,"mono_image_open_from_data_with_name"); load_from=dlsym(M,"mono_assembly_load_from_full"); an=dlsym(M,"mono_assembly_name_get_name");
 void(*ih)(void*,void*)=dlsym(M,"mono_install_assembly_preload_hook"); int(*ini)(const char*,const char*,int,const char**,const char**,void**,unsigned*)=dlsym(M,"coreclr_initialize"); int(*cd)(void*,unsigned,const char*,const char*,const char*,void**)=dlsym(M,"coreclr_create_delegate");
 ih(hook,0); void*h=0; unsigned id=0; int rc=ini(0,0,0,0,0,&h,&id); printf("init %d\n",rc); if(rc)return 2; int(*f)(void)=0; rc=cd(h,id,v[2],v[3],v[4],(void**)&f); printf("delegate %x %p\n",rc,f); if(f)printf("result %d\n",f()); exit(0);}
END
cat > s.S <<'END'
.globl _start
_start: mov x29,#0
 mov x30,#0
 mov x0,sp
 mov x1,#0
 adrp x2,main
 add x2,x2,:lo12:main
 adrp x3,arr
 add x3,x3,:lo12:arr
 bl __libc_init
.data
.align 3
m: .quad 0
arr: .quad pa,ia,fa
pa: .quad -1,0
ia: .quad -1,0
fa: .quad -1,0
END
cat > l.c <<'END'
typedef __builtin_va_list va; int vsnprintf(char*,unsigned long,const char*,va); long write(int,const void*,unsigned long); unsigned long strlen(const char*);
static void o(const char*t,const char*m){ if(t){write(1,t,strlen(t));write(1,": ",2);} if(m)write(1,m,strlen(m)); write(1,"\n",1);}
int __android_log_write(int p,const char*t,const char*m){o(t,m);return 1;}
int __android_log_buf_write(int b,int p,const char*t,const char*m){o(t,m);return 1;}
int __android_log_print(int p,const char*t,const char*f,...){char b[2000];va a;__builtin_va_start(a,f);vsnprintf(b,2000,f,a);o(t,b);return 1;}
int __android_log_vprint(int p,const char*t,const char*f,va a){char b[2000];vsnprintf(b,2000,f,a);o(t,b);return 1;}
void __android_log_assert(const char*c,const char*t,const char*f,...){char b[2000];va a;__builtin_va_start(a,f);vsnprintf(b,2000,f,a);o(t,b);__builtin_trap();}
END
C="clang --target=aarch64-linux-android24 -fPIC -c -O1 -w -fno-stack-protector"; S=root/system/lib64
$C h.c -o h.o; $C s.S -o s.o; $C l.c -o l.o
ld.lld -m aarch64linux -pie -dynamic-linker /system/bin/linker64 s.o h.o $S/libc.so $S/libdl.so -o host --allow-shlib-undefined
ld.lld -m aarch64linux -shared -soname liblog.so l.o $S/libc.so -o log/liblog.so --allow-shlib-undefined
rm -rf dll; mkdir dll; unzip -qoj $apk 'assets/.godot/mono/publish/arm64/*.dll' -d dll
dotnet build -v q -c Release -o $d/harness $q/harness.csproj > harness.log; cp harness/Harness.dll dll/
case ${3:-start} in start) m="P Go";; methods) m="G Methods";; tests) m="G Tests"; dotnet build -v q -c Release -o $d/tb $q/../Burroughs.Tests/Burroughs.Tests.csproj > tb.log; for f in tb/*.dll; do [ -f dll/$(basename $f) ] || cp $f dll/; done;; esac
timeout ${T:-600} qemu-aarch64-static -L $d/root -E "LD_LIBRARY_PATH=$d/log:$apk!/lib/arm64-v8a:$d/$S" -E ANDROID_ROOT=/system -E ANDROID_DATA=/data -E TMPDIR=/tmp -E SKIP=MazeTests:WorldTests -E DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 ./host $d/dll Harness $m || echo "exit $?"
