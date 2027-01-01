using Mono.Cecil; using Mono.Cecil.Cil; using Mono.Cecil.Rocks;
// copre CARTELLA_BIN ELENCO.txt : ogni riga di codice segna quando ci si passa
string dir=args[0]; int n=0; var list=new List<string>();
var res=new DefaultAssemblyResolver(); res.AddSearchDirectory(dir); res.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
var bytes=Directory.GetFiles(dir,"*.dll").Where(f=>Path.GetFileName(f).StartsWith("Burroughs")||Path.GetFileName(f).StartsWith("viewer",true,null)).ToArray();
foreach(var f in bytes){
  if(!File.Exists(Path.ChangeExtension(f,"pdb"))){Console.WriteLine("senza pdb "+f);continue;}
  using var a=AssemblyDefinition.ReadAssembly(f,new ReaderParameters{ReadSymbols=true,InMemory=true,AssemblyResolver=res});
  var fm=AssemblyDefinition.ReadAssembly(Path.Combine(dir,"Burroughs.Formats.dll"),new ReaderParameters{InMemory=true,AssemblyResolver=res});
  var m=a.MainModule.Name=="Burroughs.Formats.dll"?a.MainModule.Types.First(t=>t.Name=="Passed").Methods.First(x=>x.Name=="Hit"):fm.MainModule.Types.First(t=>t.Name=="Passed").Methods.First(x=>x.Name=="Hit");
  var hit=a.MainModule.ImportReference(m); int before=n;
  foreach(var t in a.MainModule.GetTypes()){ if(t.Name=="Passed"||t.FullName.Contains("Passed")) continue;
    foreach(var me in t.Methods.Where(x=>x.HasBody)){
      var sp=me.DebugInformation.SequencePoints.Where(s=>!s.IsHidden&&!s.Document.Url.Replace('\\', '/').Contains("/obj/")&&!s.Document.Url.Contains("SourceGen")).ToArray(); if(sp.Length==0) continue;
      var by=me.Body.Instructions.ToDictionary(i=>i.Offset); me.Body.SimplifyMacros(); var il=me.Body.GetILProcessor();
      foreach(var s in sp){ if(!by.TryGetValue(s.Offset,out var i)) continue;
        if(i.Previous!=null&&i.Previous.OpCode.OpCodeType==OpCodeType.Prefix) continue;
        var c=il.Create(OpCodes.Nop); c.OpCode=i.OpCode; c.Operand=i.Operand; var call=il.Create(OpCodes.Call,hit);
        i.OpCode=OpCodes.Ldc_I4; i.Operand=n; il.InsertAfter(i,call); il.InsertAfter(call,c);
        list.Add($"{n}\t{s.Document.Url}\t{s.StartLine}\t{s.EndLine}\t{t.FullName}::{me.Name}"); n++; }
      me.Body.OptimizeMacros(); } }
  a.Write(f+".n",new WriterParameters()); Console.WriteLine($"{Path.GetFileName(f)} {n-before}");
}
foreach(var f in bytes) if(File.Exists(f+".n")) File.Move(f+".n",f,true);
File.WriteAllLines(args[1],list);
