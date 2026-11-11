// modrefcensus: lists the names compiled mod DLLs refer to in other assemblies (plan 1609).
// Reads only the mod DLLs' own metadata tables (System.Reflection.Metadata): it never loads them,
// never reads method bodies, and never opens the game's or Unity's assemblies.
// Usage: modrefcensus <GameData-path> <out-dir> [--exclude <top-folder>]...
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

if (args.Length < 2) { Console.Error.WriteLine("usage: modrefcensus <GameData> <out-dir> [--exclude <top-folder>]..."); return 1; }
var root = Path.GetFullPath(args[0]);
var outDir = args[1];
Directory.CreateDirectory(outDir);
var excl = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
for (int i = 2; i + 1 < args.Length; i++) if (args[i] == "--exclude") excl.Add(args[++i]);

var dlls = Directory.GetFiles(root, "*.dll", SearchOption.AllDirectories)
    .Where(p => !excl.Contains(Path.GetRelativePath(root, p).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0]))
    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
var modAsmNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
foreach (var p in dlls)
{
    using var pe = new PEReader(File.OpenRead(p));
    if (!pe.HasMetadata) continue;
    var m = pe.GetMetadataReader();
    modAsmNames.Add(m.GetString(m.GetAssemblyDefinition().Name));
}

string Cat(string asm)
{
    if (asm.StartsWith("UnityEngine", StringComparison.OrdinalIgnoreCase) || asm.StartsWith("Unity.", StringComparison.OrdinalIgnoreCase)) return "unity";
    if (asm is "mscorlib" or "netstandard" || asm.StartsWith("System", StringComparison.OrdinalIgnoreCase)
        || asm.StartsWith("Mono.", StringComparison.OrdinalIgnoreCase) || asm.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase)) return "bcl";
    if (modAsmNames.Contains(asm)) return "mod";
    if (asm.StartsWith("Assembly-CSharp", StringComparison.OrdinalIgnoreCase) || asm.StartsWith("KSP", StringComparison.OrdinalIgnoreCase)) return "game";
    return "other";
}

var memberMods = new Dictionary<string, HashSet<string>>(); // "cat|key" -> dlls
var perMod = new List<(string dll, string tfm, string corlib, Dictionary<string, HashSet<string>> refs, string flags, string other)>();
foreach (var p in dlls)
{
    var rel = Path.GetRelativePath(root, p).Replace('\\', '/');
    using var pe = new PEReader(File.OpenRead(p));
    if (!pe.HasMetadata) continue;
    var md = pe.GetMetadataReader();
    var refs = new Dictionary<string, HashSet<string>> { ["game"] = new(), ["unity"] = new(), ["mod"] = new(), ["other"] = new() };
    var asmRefNames = md.AssemblyReferences.Select(h => md.GetString(md.GetAssemblyReference(h).Name)).ToList();
    string corlib = md.AssemblyReferences.Select(h => md.GetAssemblyReference(h))
        .Where(r => md.GetString(r.Name) is "mscorlib" or "netstandard" or "System.Runtime")
        .Select(r => md.GetString(r.Name) + " " + r.Version).FirstOrDefault() ?? "?";

    (string? asm, string name) TypeRefInfo(TypeReferenceHandle h)
    {
        var tr = md.GetTypeReference(h);
        var ns = md.GetString(tr.Namespace);
        var name = (ns.Length > 0 ? ns + "." : "") + md.GetString(tr.Name);
        var scope = tr.ResolutionScope;
        if (scope.Kind == HandleKind.TypeReference)
        {
            var outer = TypeRefInfo((TypeReferenceHandle)scope);
            return (outer.asm, outer.name + "/" + md.GetString(tr.Name));
        }
        if (scope.Kind == HandleKind.AssemblyReference) return (md.GetString(md.GetAssemblyReference((AssemblyReferenceHandle)scope).Name), name);
        return (null, name);
    }
    (string? asm, string name) ParentType(EntityHandle parent)
    {
        if (parent.Kind == HandleKind.TypeReference) return TypeRefInfo((TypeReferenceHandle)parent);
        if (parent.Kind == HandleKind.TypeSpecification)
        {
            // Generic instantiation: 0x15 GENERICINST, CLASS/VALUETYPE byte, TypeDefOrRef coded index.
            var br = md.GetBlobReader(md.GetTypeSpecification((TypeSpecificationHandle)parent).Signature);
            if (br.ReadByte() == 0x15)
            {
                br.ReadByte();
                var t = br.ReadTypeHandle();
                if (t.Kind == HandleKind.TypeReference) return TypeRefInfo((TypeReferenceHandle)t);
            }
        }
        return (null, "");
    }
    void Add(string? asm, string key)
    {
        if (asm == null) return;
        var c = Cat(asm);
        if (c != "bcl") refs[c].Add(key);
    }

    foreach (var h in md.TypeReferences) { var (a, n) = TypeRefInfo(h); Add(a, "T:" + n); }
    foreach (var h in md.MemberReferences)
    {
        var mr = md.GetMemberReference(h);
        var (a, tn) = ParentType(mr.Parent);
        if (a == null) continue;
        var kind = md.GetBlobReader(mr.Signature).ReadByte() == 0x06 ? "F:" : "M:";
        Add(a, kind + tn + "::" + md.GetString(mr.Name));
    }
    foreach (var (c, set) in refs)
        foreach (var k in set)
        {
            var key = c + "|" + k;
            if (!memberMods.TryGetValue(key, out var s)) memberMods[key] = s = new();
            s.Add(rel);
        }

    string tfm = "(none)";
    foreach (var ch in md.GetAssemblyDefinition().GetCustomAttributes())
    {
        var ca = md.GetCustomAttribute(ch);
        if (ca.Constructor.Kind != HandleKind.MemberReference) continue;
        var (_, an) = ParentType(md.GetMemberReference((MemberReferenceHandle)ca.Constructor).Parent);
        if (an != "System.Runtime.Versioning.TargetFrameworkAttribute") continue;
        var br = md.GetBlobReader(ca.Value);
        br.ReadUInt16();
        tfm = br.ReadSerializedString() ?? "";
    }
    bool hasOnGui = md.MethodDefinitions.Any(m => md.GetString(md.GetMethodDefinition(m).Name) == "OnGUI");
    var all = refs["game"].Concat(refs["unity"]).ToHashSet();
    bool T(string n) => all.Contains("T:" + n);
    var flags = new List<string>();
    if (asmRefNames.Contains("0Harmony")) flags.Add("harmony");
    if (T("UnityEngine.Rigidbody") || all.Any(k => k.StartsWith("T:UnityEngine.") && k.EndsWith("Joint"))) flags.Add("physics");
    if (hasOnGui || T("UnityEngine.GUI") || T("UnityEngine.GUILayout") || all.Any(k => k.StartsWith("T:UnityEngine.UI."))) flags.Add("gui");
    if (T("KSPAddon") || T("ScenarioModule")) flags.Add("addon-or-scenario");
    if (T("PartModule")) flags.Add("partmodule");
    if (asmRefNames.Any(n => n.Contains("Emit"))) flags.Add("emit");
    perMod.Add((rel, tfm, corlib, refs, string.Join(",", flags), string.Join(",", asmRefNames.Where(n => Cat(n) == "other"))));
}

var ranks = new Dictionary<string, Dictionary<string, int>>();
foreach (var c in new[] { "game", "unity" })
{
    var rows = memberMods.Where(kv => kv.Key.StartsWith(c + "|")).Select(kv => (key: kv.Key[(c.Length + 1)..], n: kv.Value.Count))
        .OrderByDescending(r => r.n).ThenBy(r => r.key, StringComparer.Ordinal).ToList();
    File.WriteAllLines(Path.Combine(outDir, $"members-{c}.tsv"), new[] { "dlls\tname" }.Concat(rows.Select(r => $"{r.n}\t{r.key}")));
    ranks[c] = rows.Select((r, i) => (r.key, i)).ToDictionary(x => x.key, x => x.i);
    var users = perMod.Where(m => m.refs[c].Count > 0).ToList();
    Console.WriteLine($"[{c}] distinct names {rows.Count} (types {rows.Count(r => r.key.StartsWith("T:"))}, used by 1 DLL only {rows.Count(r => r.n == 1)}); DLLs using {c}: {users.Count}");
    foreach (var n in new[] { 100, 200, 500, 1000, int.MaxValue })
        Console.WriteLine($"[{c}] top {(n == int.MaxValue ? "all" : n.ToString())}: {users.Count(m => m.refs[c].All(k => ranks[c][k] < n))} of {users.Count} fully covered");
}
foreach (var n in new[] { 100, 200, 500, 1000, int.MaxValue })
    Console.WriteLine($"[both] top {(n == int.MaxValue ? "all" : n.ToString())} of each: {perMod.Count(m => m.refs["game"].All(k => ranks["game"][k] < n) && m.refs["unity"].All(k => ranks["unity"][k] < n))} of {perMod.Count} DLLs fully covered");
File.WriteAllLines(Path.Combine(outDir, "per-dll.tsv"), new[] { "dll\ttfm\tcorlib\tgame\tunity\tmod\tflags\tother-asm-refs" }
    .Concat(perMod.Select(m => $"{m.dll}\t{m.tfm}\t{m.corlib}\t{m.refs["game"].Count}\t{m.refs["unity"].Count}\t{m.refs["mod"].Count}\t{m.flags}\t{m.other}")));
Console.WriteLine($"DLLs read: {perMod.Count}");
return 0;
