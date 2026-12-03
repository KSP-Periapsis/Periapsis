// modsigs: the binding surface one compiled mod DLL needs from other assemblies (plan 1610).
// Reads only the DLL's own metadata tables (System.Reflection.Metadata): assembly references (name, version, key token),
// type references, member references with decoded signatures, and the DLL's own type definitions (base type, interfaces,
// method names with signatures). It never reads a method body, never loads the DLL, and never opens the game's or the
// engine's assemblies. Usage: modsigs <mod.dll> [--only <assembly-prefix>]...
using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

if (args.Length < 1) { Console.Error.WriteLine("usage: modsigs <mod.dll> [--only <assembly-prefix>]..."); return 1; }
var only = new List<string>();
for (int i = 1; i + 1 < args.Length; i++) if (args[i] == "--only") only.Add(args[++i]);
using var pe = new PEReader(File.OpenRead(args[0]));
var md = pe.GetMetadataReader();
var prov = new Names(md);

Console.WriteLine("# assembly references");
foreach (var h in md.AssemblyReferences)
{
    var r = md.GetAssemblyReference(h);
    var key = md.GetBlobBytes(r.PublicKeyOrToken);
    Console.WriteLine($"A\t{md.GetString(r.Name)}\t{r.Version}\t{(key.Length == 0 ? "null" : Convert.ToHexString(key))}\t{r.Flags}");
}
bool Keep(string? asm) => asm != null && (only.Count == 0 || only.Any(o => asm.StartsWith(o, StringComparison.OrdinalIgnoreCase)));

Console.WriteLine("# type references");
foreach (var h in md.TypeReferences)
{
    var (asm, n) = prov.RefInfo(h);
    if (Keep(asm)) Console.WriteLine($"T\t{asm}\t{n}");
}
Console.WriteLine("# member references");
var lines = new SortedSet<string>(StringComparer.Ordinal);
foreach (var h in md.MemberReferences)
{
    var mr = md.GetMemberReference(h);
    string? asm; string parent;
    if (mr.Parent.Kind == HandleKind.TypeReference) (asm, parent) = prov.RefInfo((TypeReferenceHandle)mr.Parent);
    else if (mr.Parent.Kind == HandleKind.TypeSpecification)
    {
        parent = md.GetTypeSpecification((TypeSpecificationHandle)mr.Parent).DecodeSignature(prov, null);
        asm = prov.LastAsm(md.GetTypeSpecification((TypeSpecificationHandle)mr.Parent));
    }
    else continue;
    if (!Keep(asm)) continue;
    var name = md.GetString(mr.Name);
    if (mr.GetKind() == MemberReferenceKind.Field)
        lines.Add($"F\t{parent}\t{mr.DecodeFieldSignature(prov, null)} {name}");
    else
    {
        var s = mr.DecodeMethodSignature(prov, null);
        lines.Add($"M\t{parent}\t{(s.Header.IsInstance ? "" : "static ")}{s.ReturnType} {name}{(s.GenericParameterCount > 0 ? "<" + s.GenericParameterCount + ">" : "")}({string.Join(", ", s.ParameterTypes)})");
    }
}
foreach (var l in lines) Console.WriteLine(l);
// Plan 1634: generic method instantiations (which type a generic game method is called with: GetPrefab<T>, GetComponent<T>), from the MethodSpec table.
Console.WriteLine("# method instantiations");
var specs = new SortedSet<string>(StringComparer.Ordinal);
for (var row = 1; row <= md.GetTableRowCount(TableIndex.MethodSpec); row++)
{
    var ms = md.GetMethodSpecification(MetadataTokens.MethodSpecificationHandle(row));
    if (ms.Method.Kind != HandleKind.MemberReference) continue;
    var mr = md.GetMemberReference((MemberReferenceHandle)ms.Method);
    if (mr.Parent.Kind != HandleKind.TypeReference) continue;
    var (asm, parent) = prov.RefInfo((TypeReferenceHandle)mr.Parent);
    if (!Keep(asm)) continue;
    specs.Add($"G\t{parent}\t{md.GetString(mr.Name)}<{string.Join(", ", ms.DecodeSignature(prov, null))}>");
}
foreach (var l in specs) Console.WriteLine(l);
// Plan 1634: the user-string heap (literals: object, transform and prefab names a mod looks up), one per line. A metadata heap, not a method body.
Console.WriteLine("# user strings");
for (var us = MetadataTokens.UserStringHandle(1); !us.IsNil; us = md.GetNextHandle(us))
    Console.WriteLine("S\t" + md.GetUserString(us).Replace("\n", "\\n"));
Attrs.Print(md, prov, Keep);
Console.WriteLine("# own types");
foreach (var th in md.TypeDefinitions)
{
    var td = md.GetTypeDefinition(th);
    var ns = md.GetString(td.Namespace);
    var bt = td.BaseType.IsNil ? "" : prov.Any(td.BaseType);
    var ifs = string.Join(", ", td.GetInterfaceImplementations().Select(i => prov.Any(md.GetInterfaceImplementation(i).Interface)));
    Console.WriteLine($"D\t{ns}.{md.GetString(td.Name)}\t: {bt}\t[{ifs}]");
    foreach (var mh in td.GetMethods())
    {
        var m = md.GetMethodDefinition(mh);
        var s = m.DecodeSignature(prov, null);
        Console.WriteLine($"  m\t{m.Attributes}\t{s.ReturnType} {md.GetString(m.Name)}({string.Join(", ", s.ParameterTypes)})");
    }
    foreach (var fh in td.GetFields())
    {
        var f = md.GetFieldDefinition(fh);
        Console.WriteLine($"  f\t{f.Attributes}\t{f.DecodeSignature(prov, null)} {md.GetString(f.Name)}");
    }
}
return 0;

sealed class Names : ISignatureTypeProvider<string, object?>
{
    private readonly MetadataReader _md;
    private string? _last;
    public Names(MetadataReader md) => _md = md;
    public (string? asm, string name) RefInfo(TypeReferenceHandle h)
    {
        var tr = _md.GetTypeReference(h);
        var ns = _md.GetString(tr.Namespace);
        var name = (ns.Length > 0 ? ns + "." : "") + _md.GetString(tr.Name);
        if (tr.ResolutionScope.Kind == HandleKind.TypeReference)
        {
            var o = RefInfo((TypeReferenceHandle)tr.ResolutionScope);
            return (o.asm, o.name + "/" + _md.GetString(tr.Name));
        }
        if (tr.ResolutionScope.Kind == HandleKind.AssemblyReference)
            return (_md.GetString(_md.GetAssemblyReference((AssemblyReferenceHandle)tr.ResolutionScope).Name), name);
        return (null, name);
    }
    public string? LastAsm(TypeSpecification ts) { _last = null; ts.DecodeSignature(this, null); return _last; }
    public string Any(EntityHandle h) => h.Kind switch
    {
        HandleKind.TypeReference => GetTypeFromReference(_md, (TypeReferenceHandle)h, 0),
        HandleKind.TypeDefinition => GetTypeFromDefinition(_md, (TypeDefinitionHandle)h, 0),
        HandleKind.TypeSpecification => _md.GetTypeSpecification((TypeSpecificationHandle)h).DecodeSignature(this, null),
        _ => "?",
    };
    public string GetArrayType(string e, ArrayShape s) => e + "[" + new string(',', s.Rank - 1) + "]";
    public string GetByReferenceType(string e) => e + "&";
    public string GetFunctionPointerType(MethodSignature<string> s) => "fnptr";
    public string GetGenericInstantiation(string g, ImmutableArray<string> a) => g + "<" + string.Join(",", a) + ">";
    public string GetGenericMethodParameter(object? c, int i) => "!!" + i;
    public string GetGenericTypeParameter(object? c, int i) => "!" + i;
    public string GetModifiedType(string m, string u, bool r) => u;
    public string GetPinnedType(string e) => e;
    public string GetPointerType(string e) => e + "*";
    public string GetPrimitiveType(PrimitiveTypeCode t) => t.ToString();
    public string GetSZArrayType(string e) => e + "[]";
    public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte k)
    {
        var d = r.GetTypeDefinition(h);
        var ns = r.GetString(d.Namespace);
        return "[self]" + (ns.Length > 0 ? ns + "." : "") + r.GetString(d.Name);
    }
    public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte k)
    {
        var (asm, n) = RefInfo(h);
        if (asm != null && !asm.StartsWith("mscorlib") && !asm.StartsWith("System")) _last ??= asm;
        return (k == 0x11 ? "valuetype " : "") + "[" + asm + "]" + n;
    }
    public string GetTypeFromSpecification(MetadataReader r, object? c, TypeSpecificationHandle h, byte k) => r.GetTypeSpecification(h).DecodeSignature(this, c);
}
