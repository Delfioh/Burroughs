// What runs inside the fake Android of run_without_phone.sh: P.Go (startup), G.Tests (the automatic tests), G.Methods (loads every method of the engine, of the viewer and of GodotSharp, with a fake Godot).
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

public static class P { [UnmanagedCallersOnly] public static int Go(){ try{ Console.WriteLine("hello "+Environment.Version);
 var d=new Dictionary<string,int>(); for(int i=0;i<20000;i++) d["k"+i%997]=i; Console.WriteLine(d.Values.OrderBy(x=>x).Take(5).Sum());
 Console.WriteLine(JsonSerializer.Serialize(d.Take(3).ToDictionary(x=>x.Key,x=>x.Value)));
 var t=Enumerable.Range(0,8).Select(i=>Task.Run(()=>{ var l=new List<byte[]>(); for(int k=0;k<3000;k++) l.Add(new byte[1000]); return l.Count;})).ToArray(); Task.WaitAll(t); GC.Collect(); Console.WriteLine(t.Sum(x=>x.Result));
 try{ throw new InvalidOperationException("test"); }catch(Exception e){ Console.WriteLine(e.Message);} 
 Console.WriteLine("jit "+System.Runtime.JitInfo.GetCompiledMethodCount()); return 7; }catch(Exception e){ Console.WriteLine(e); return -1; } } }
public static class G {
 static Assembly L(string n)=>Assembly.Load(n);
 [UnmanagedCallersOnly] public static int Tests(){ int ok=0,ko=0; 
  var a=L("Burroughs.Tests"); long j0=System.Runtime.JitInfo.GetCompiledMethodCount();
  foreach(var t in a.GetTypes()) foreach(var m in t.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly)){
   object[] at; try{ at=m.GetCustomAttributes(true);}catch{continue;}
   if(!at.Any(x=>x.GetType().Name is "FactAttribute" or "TheoryAttribute")) continue;
   if((Environment.GetEnvironmentVariable("SKIP")??"").Split(":").Contains(t.Name)) continue;
   var rows=new List<object[]>(); if(at.Any(x=>x.GetType().Name=="TheoryAttribute")) foreach(var x in at.Where(x=>x.GetType().Name=="InlineDataAttribute")) rows.Add(((IEnumerable<object[]>)x.GetType().GetMethod("GetData")!.Invoke(x,new object[]{m})).First()); else rows.Add(null);
   foreach(var r in rows){ try{ var o=m.IsStatic?null:Activator.CreateInstance(t); var ps=m.GetParameters(); object[] ar=r; if(r!=null){ ar=(object[])r.Clone(); for(int i=0;i<ar.Length;i++){ var pt=ps[i].ParameterType; if(ar[i]!=null&&!pt.IsInstanceOfType(ar[i])&&!pt.IsEnum&&pt.IsPrimitive) ar[i]=Convert.ChangeType(ar[i],pt);} }
     var res=m.Invoke(o,ar); if(res is Task k) k.Wait(); (o as IDisposable)?.Dispose(); ok++; }
    catch(Exception e){ ko++; var q=e.InnerException??e; if(ko<200) Console.WriteLine("KO "+t.Name+"."+m.Name+": "+q.GetType().Name+" "+q.Message); } } }
  Console.WriteLine($"tests passed {ok}, failed {ko}, compiled while running {System.Runtime.JitInfo.GetCompiledMethodCount()-j0}"); return ko; }
 [UnmanagedCallersOnly] public static int Methods(){ int bad=0; try{ Z.Fake(); }catch(Exception e){Console.WriteLine(e);}
  foreach(var n in (Environment.GetEnvironmentVariable("ASMS")??"Burroughs.Formats,Burroughs.Battle,Burroughs.Field,Burroughs.Events,Burroughs.Models,Burroughs.Play,Burroughs.Viewer,GodotSharp").Split(',')){ long j0=System.Runtime.JitInfo.GetCompiledMethodCount(); int c=0,g=0,e=0; Assembly a; try{a=L(n);}catch(Exception x){Console.WriteLine(n+" "+x.Message);continue;} Type[] ts; try{ts=a.GetTypes();}catch(ReflectionTypeLoadException x){ts=x.Types.Where(z=>z!=null).ToArray();Console.WriteLine(x.LoaderExceptions[0].Message);}
   foreach(var t in ts){ if(t.ContainsGenericParameters){g++;continue;} foreach(MethodBase m in t.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly).Cast<MethodBase>().Concat(t.GetConstructors(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance))){ if(m.IsAbstract||m.ContainsGenericParameters||(m.Attributes&MethodAttributes.PinvokeImpl)!=0) continue; try{ m.MethodHandle.GetFunctionPointer(); c++; }catch(Exception x){ e++; if(e<4)Console.WriteLine("  "+t+"."+m.Name+": "+x.Message);} } }
   Console.WriteLine($"{n}: methods {c}, errors {e}, compiled while running {System.Runtime.JitInfo.GetCompiledMethodCount()-j0}"); bad+=e; } return bad; }
}
public static unsafe class Z { [UnmanagedCallersOnly] static long Zero()=>(long)(nint)(delegate* unmanaged<long>)&Zero;
 public static void Fake(){ var a=Assembly.Load("GodotSharp"); var t=a.GetType("Godot.NativeInterop.NativeFuncs"); var m=t.GetMethod("Initialize",BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public); var st=a.GetTypes().First(x=>x.Name.StartsWith("UnmanagedCallbacks")&&x.DeclaringType==null||x.Name=="UnmanagedCallbacks"); 
  int n=(int)((IEnumerable<FieldInfo>)t.GetFields(BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance)).Count(); int s=Marshal.SizeOf(st); var p=(nint*)NativeMemory.AllocZeroed((nuint)s); for(int i=0;i<s/8;i++) p[i]=(nint)(delegate* unmanaged<long>)&Zero; Console.WriteLine($"finto Godot: {s/8} funzioni"); m.Invoke(null,new object[]{(IntPtr)p,s}); } }
