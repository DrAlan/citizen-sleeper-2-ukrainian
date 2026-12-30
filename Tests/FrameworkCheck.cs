using System;
using System.IO;
using Mono.Cecil;
using System.Collections.Generic;
using System.Linq;
class FixedResolver : IAssemblyResolver
{
    string root;
    Dictionary<string,AssemblyDefinition> cache=new Dictionary<string,AssemblyDefinition>();
    public FixedResolver(string directory){root=Path.GetFullPath(directory);}
    public AssemblyDefinition Resolve(AssemblyNameReference a) {return Resolve(a,new ReaderParameters());}
    public AssemblyDefinition Resolve(AssemblyNameReference a,ReaderParameters unused)
    {
        if(!cache.ContainsKey(a.Name))
        {
           string path=Path.Combine(root,a.Name+".dll");
           if(!File.Exists(path)) throw new AssemblyResolutionException(a);
           cache[a.Name]=AssemblyDefinition.ReadAssembly(path,new ReaderParameters{AssemblyResolver=this});
        }
        return cache[a.Name];
    }
    public void Dispose() {foreach(var a in cache.Values)a.Dispose();}
}
class Scan
{
    static IEnumerable<TypeDefinition> All(IEnumerable<TypeDefinition> types)
    {
        foreach (var t in types){yield return t;foreach (var n in All(t.NestedTypes))yield return n;}
    }
    static void Main(string[] args)
    {
        using(var fixedResolver=new FixedResolver(args[0]))
        foreach (string arg in args.Skip(1)) 
        {
            int all=0,missing=0,totalTypes=0;
            using (var asm=AssemblyDefinition.ReadAssembly(arg,new ReaderParameters{AssemblyResolver=fixedResolver}))
            {
                var module=asm.MainModule;
                Console.WriteLine(arg+" -> "+string.Join(",",module.AssemblyReferences.Select(a=>a.Name)));
                bool onlyBcl=arg.EndsWith(".dll");
                foreach (var t in module.GetTypeReferences())
                {
                    if(onlyBcl && t.Scope.Name!="mscorlib" && !t.Scope.Name.StartsWith("System"))continue;
                    totalTypes++;
                    if(t.Resolve()==null){Console.WriteLine("missing type "+t.FullName);missing++;}
                }
                foreach(var m in module.GetMemberReferences())
                {
                    if(onlyBcl && m.DeclaringType.Scope.Name!="mscorlib" && !m.DeclaringType.Scope.Name.StartsWith("System"))continue;
                    all++;
                    if (m.Resolve()!=null)continue;
                    Console.WriteLine("MISSING "+m.FullName);
                    foreach (var type in All(module.Types))
                    foreach (var method in type.Methods)
                    if(method.HasBody && method.Body.Instructions.Any(i=>i.Operand==m)) Console.WriteLine("  in "+type.Name+"."+method.Name);
                    missing++;
                }
                Console.WriteLine("types "+totalTypes+" members "+all+" missing "+missing);
                if (missing>0) Environment.ExitCode=1;
            }
        }
    }
}
