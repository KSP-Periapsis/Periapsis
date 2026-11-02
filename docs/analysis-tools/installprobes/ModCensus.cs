// Instrument only (plan 1387). Census of the mod folders of a modded install copy: cfg parse, patch application, parts, modules, resources, models, textures.
//   dotnet run --project docs/analysis-tools/installprobes -- <install-root> mod-census
using System.Text;
using Periapsis.Data.Config;
using Periapsis.Data.Content;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Data.Patch.Dialect;

static class ModCensus
{
    static readonly string[] Stock = { "Squad", "SquadExpansion" };

    static string Top(string rel) { var i = rel.IndexOf('/'); return i < 0 ? "(root)" : rel[..i]; }

    public static void Run(string root)
    {
        var gd = Path.Combine(root, "GameData");
        var sb = new StringBuilder();
        void P(string s = "") { Console.WriteLine(s); }

        // 1. files
        var raw = ConfigDatabase.Build(gd, applyPatches: false);
        P("== cfg parse (unpatched read)");
        foreach (var g in raw.Files.GroupBy(f => Top(f.RelativePath)).OrderBy(g => g.Key))
            P($"{g.Key}: {g.Count()} cfg, {g.Count(f => f.Parsed)} parsed, {g.Count(f => !f.Parsed)} failed");
        foreach (var f in raw.FailedFiles)
            P($"  FAIL {f.RelativePath}: {f.Error}");

        // 2. patches
        var db = ConfigDatabase.Build(gd);
        var rep = db.PatchReport;
        P("== patch report");
        P(rep.Summary());
        P("mods present: " + string.Join(", ", rep.ModsPresent));
        P("skips by reason:");
        foreach (var kv in rep.SkipsByReason()) P($"  {kv.Value} x {kv.Key}");
        P("skips by folder: " + string.Join(", ", rep.Skips.GroupBy(s => Top(s.File)).Select(g => g.Key + " " + g.Count())));
        foreach (var s in rep.Skips.Take(80)) P("  skip " + s);
        P($"zero-match statements: {rep.ZeroMatchList.Count}");
        P("zero-match by folder: " + string.Join(", ", rep.ZeroMatchList.GroupBy(s => Top(s)).Select(g => g.Key + " " + g.Count())));
        foreach (var s in rep.ZeroMatchList.Take(40)) P("  zero " + s);
        P("== dialect census (mod folders, unpatched constructs)");
        var census = DialectCensus.Run(raw, f => !Stock.Contains(Top(f.RelativePath)));
        P(census.ToReport());

        // 3. parts, modules
        var (cat, errors) = PartCatalogue.FromDatabase(db);
        var mods = cat.Parts.Where(p => p.SourceNode.SourceFile is { } sf && sf.IndexOf('/') > 0 && !Stock.Contains(Top(sf))).ToList();
        P($"== parts: catalogue {cat.Parts.Count}, mod parts {mods.Count}, listed {cat.ListedParts.Count}, catalogue file errors {errors.Count}");
        foreach (var e in errors.Take(20)) P("  err " + e);
        foreach (var g in mods.GroupBy(p => Top(p.SourceNode.SourceFile!)).OrderBy(g => g.Key))
            P($"{g.Key}: {g.Count()} parts, {g.Count(p => p.UnsupportedModules.Count == 0)} with no unsupported module, {g.Count(p => p.B9Modules.Count > 0)} with B9 switch");
        var support = cat.Modules;
        P("== unsupported modules (name | parts | per folder | example)");
        var modNames = new SortedDictionary<string, List<PartDefinition>>(StringComparer.Ordinal);
        foreach (var p in mods)
            foreach (var m in p.SourceNode.Nodes.Where(n => n.Name == "MODULE"))
            {
                var name = m.GetValues("name").FirstOrDefault()?.Trim();
                if (string.IsNullOrEmpty(name)) continue;
                if (!modNames.TryGetValue(name, out var l)) modNames[name] = l = new();
                if (!l.Contains(p)) l.Add(p);
            }
        foreach (var (name, list) in modNames.OrderByDescending(k => k.Value.Count))
        {
            var known = support.KnownModules.Contains(name);
            P($"{(known ? "known  " : "UNSUPP ")}{name} | {list.Count} | {string.Join(", ", list.GroupBy(p => Top(p.SourceNode.SourceFile!)).Select(g => g.Key.Replace("NearFuture", "NF") + " " + g.Count()))} | {list[0].Name}");
        }
        {
            var (rawCat, _) = PartCatalogue.FromDatabase(raw);
            bool IsStock(PartDefinition p) => p.SourceNode.SourceFile is not { } sf || sf.IndexOf('/') <= 0 || Stock.Contains(Top(sf));
            var rawKnown = new HashSet<string>(rawCat.Parts.Where(IsStock).SelectMany(p => p.SourceNode.Nodes.Where(n => n.Name == "MODULE").Select(m => m.GetValues("name").FirstOrDefault()?.Trim() ?? "")));
            var viaPatch = new SortedDictionary<string, int>();
            foreach (var p in cat.Parts.Where(IsStock))
                foreach (var m in p.SourceNode.Nodes.Where(n => n.Name == "MODULE"))
                {
                    var nm = m.GetValues("name").FirstOrDefault()?.Trim() ?? "";
                    if (!rawKnown.Contains(nm) && !B9PartSwitch.ImplementedModules.Contains(nm)) viaPatch[nm] = viaPatch.GetValueOrDefault(nm) + 1;
                }
            P("== modules a patch adds to STOCK parts that no unpatched stock part has (counted as 'known' by ModuleSupport, plan 663 rule; wrongly): " + string.Join(", ", viaPatch.Select(k => k.Key + " " + k.Value)));
        }
        {
            var wrong = new[] { "ModuleAntennaFeed", "ModuleDataTransmitterFeedeable", "ModuleSystemHeat", "ModuleSystemHeatColorAnimator", "ModuleSystemHeatRadiator" };
            var cosmetic = new HashSet<string> { "FXModuleThrottleEffects", "ModuleAdvancedLookAtConstraint", "ModuleRCSEmissive", "ModuleB9DisableTransform", "ModuleAdvancedColorChanger", "WBIPropSpinner", "AnimatedIntake", "ModuleMultiStateEngine", "ModuleDeployableEngine", "ModuleDeployableReflector", "ModuleSystemHeatResourceAnimator", "ModuleSystemHeatColorAnimator" };
            P("== tiers (corrected unsupported = plan-663 set + patched-in plugin modules)");
            foreach (var g in mods.GroupBy(p => Top(p.SourceNode.SourceFile!)).OrderBy(g => g.Key))
            {
                int a = 0, b = 0, c = 0;
                foreach (var p in g)
                {
                    var u = p.UnsupportedModules.Concat(p.SourceNode.Nodes.Where(n => n.Name == "MODULE").Select(m => m.GetValues("name").FirstOrDefault()?.Trim() ?? "").Where(n => wrong.Contains(n))).Distinct().ToList();
                    if (u.Count == 0) a++; else if (u.All(cosmetic.Contains)) b++; else c++;
                }
                P($"{g.Key}: A works (no unsupported) {a}; B cosmetic-only loss {b}; C functional loss {c}; total {g.Count()}");
            }
        }
        P("== parts by number of unsupported modules");
        foreach (var g in mods.GroupBy(p => p.UnsupportedModules.Count).OrderBy(g => g.Key)) P($"{g.Key} unsupported: {g.Count()}");
        P("== parts whose ONLY unsupported modules are (sets)");
        foreach (var g in mods.Where(p => p.UnsupportedModules.Count > 0).GroupBy(p => string.Join("+", p.UnsupportedModules.OrderBy(x => x))).OrderByDescending(g => g.Count()).Take(40))
            P($"{g.Count()} | {g.Key}");

        // 4. resources
        var defs = new HashSet<string>(db.TopLevel("RESOURCE_DEFINITION").Select(n => n.Node.GetValues("name").FirstOrDefault()?.Trim() ?? ""), StringComparer.Ordinal);
        var used = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var p in mods)
            foreach (var r in p.SourceNode.Nodes.Where(n => n.Name == "RESOURCE"))
            {
                var n = r.GetValues("name").FirstOrDefault()?.Trim() ?? "";
                used[n] = used.GetValueOrDefault(n) + 1;
            }
        P($"== resources: {defs.Count} defined; used in mod part RESOURCE nodes: {used.Count}");
        foreach (var kv in used.OrderByDescending(k => k.Value)) P($"  {(defs.Contains(kv.Key) ? "def " : "MISSING ")}{kv.Key} x {kv.Value}");
        // resource names mentioned in module nodes (converters, engines): propellant / inputresource etc.
        var modRes = new SortedDictionary<string, int>(StringComparer.Ordinal);
        void Walk(ConfigNode n, bool inModule)
        {
            foreach (var pr in n.Pairs)
                if (inModule && (pr.Key is "ResourceName" or "resourceName" or "resource" or "name") && n.Name is "PROPELLANT" or "INPUT_RESOURCE" or "OUTPUT_RESOURCE" or "INPUT" or "OUTPUT" or "RESOURCE" or "PROPELLANT_RESOURCE" or "OUTPUT_RESOURCES" or "GENERATOR_RESOURCE")
                    modRes[pr.Value.Trim()] = modRes.GetValueOrDefault(pr.Value.Trim()) + 1;
            foreach (var c in n.Nodes) Walk(c, inModule || n.Name == "MODULE");
        }
        foreach (var p in mods) Walk(p.SourceNode, false);
        P("== resource names in module sub-nodes (PROPELLANT/INPUT/OUTPUT...) not in the definitions:");
        foreach (var kv in modRes.Where(k => !defs.Contains(k.Key))) P($"  MISSING {kv.Key} x {kv.Value}");

        // 5. DLLs
        P("== plugin DLLs");
        foreach (var dll in Directory.EnumerateFiles(gd, "*.dll", SearchOption.AllDirectories)) P("  " + Path.GetRelativePath(gd, dll).Replace('\\', '/'));

        // 6. models and textures
        P("== models (.mu) and textures, per top folder");
        var allBad = new List<string>();
        var all = Directory.EnumerateFiles(gd, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(gd, f).Replace('\\', '/')).Where(r => !Stock.Contains(Top(r))).ToList();
        foreach (var g in all.GroupBy(Top).OrderBy(g => g.Key))
        {
            var mu = g.Where(r => r.EndsWith(".mu", StringComparison.OrdinalIgnoreCase)).ToList();
            int ok = 0; var bad = new List<string>();
            foreach (var r in mu)
            {
                try
                {
                    var res = MuReader.ReadFile(Path.Combine(gd, r));
                    if (res.ByteExact && res.Error == null) ok++; else bad.Add($"{r} err={res.Error} unconsumed={res.Unconsumed} stop={res.StopTag}");
                }
                catch (Exception ex) { bad.Add(r + " EXC " + ex.Message); }
            }
            var tex = g.Where(r => new[] { ".dds", ".png", ".tga", ".jpg", ".mbm" }.Contains(Path.GetExtension(r).ToLowerInvariant())).ToList();
            int texOk = 0; var texBad = new List<string>();
            foreach (var r in tex)
            {
                var b = new byte[4]; using (var fs = File.OpenRead(Path.Combine(gd, r))) fs.ReadExactly(b, 0, (int)Math.Min(4, fs.Length));
                var ext = Path.GetExtension(r).ToLowerInvariant();
                var good = ext switch { ".dds" => b[0] == 'D' && b[1] == 'D' && b[2] == 'S', ".png" => b[1] == 'P' && b[2] == 'N' && b[3] == 'G', ".jpg" => b[0] == 0xFF && b[1] == 0xD8, _ => true };
                if (good) texOk++; else texBad.Add(r);
            }
            var exts = string.Join(" ", tex.GroupBy(r => Path.GetExtension(r).ToLowerInvariant()).Select(x => x.Key + ":" + x.Count()));
            var other = g.Where(r => !r.EndsWith(".cfg") && !r.EndsWith(".mu") && !tex.Contains(r)).GroupBy(r => Path.GetExtension(r).ToLowerInvariant()).Select(x => x.Key + ":" + x.Count());
            P($"{g.Key}: mu {ok}/{mu.Count} byte-exact; textures {texOk}/{tex.Count} header ok ({exts}); other files {string.Join(" ", other)}");
            foreach (var b in bad) { allBad.Add(b); }
            foreach (var b in bad.Take(3)) P("   MU FAIL " + b);
            foreach (var b in texBad.Take(10)) P("   TEX BAD " + b);
        }
        P($"== all failing .mu: {allBad.Count}");
        P("by kind: " + string.Join("; ", allBad.GroupBy(b => b.Contains("nesting") ? "object nesting depth exceeded" : b.Contains("unrecognised file-level token") ? "unrecognised file-level token after the objects" : "other").Select(g => g.Key + " " + g.Count())));
        P("by folder FX vs other: FX " + allBad.Count(b => b.Contains("/FX/")) + ", not FX " + allBad.Count(b => !b.Contains("/FX/")));
        foreach (var b in allBad.Where(b => !b.Contains("/FX/") && !b.Contains("unrecognised"))) P("   non-FX/other: " + b);
        var failPaths = new HashSet<string>(allBad.Select(b => b.Split(' ')[0].Replace(".mu", "")), StringComparer.OrdinalIgnoreCase);
        // parts using a failing model through MODEL nodes, and effects naming a failing model
        var partsBadModel = new List<string>(); var partsBadFx = new HashSet<string>();
        foreach (var p in mods)
        {
            foreach (var m in p.SourceNode.Nodes.Where(n => n.Name == "MODEL"))
                if (m.GetValues("model").FirstOrDefault()?.Trim() is { } mp && failPaths.Contains(mp + "")) partsBadModel.Add(p.Name);
            void W(ConfigNode n) { foreach (var pr in n.Pairs) if (pr.Key == "modelName" && failPaths.Contains(pr.Value.Trim())) partsBadFx.Add(p.Name); foreach (var c in n.Nodes) W(c); }
            W(p.SourceNode);
        }
        P($"parts whose MODEL is a failing .mu: {partsBadModel.Count} ({string.Join(", ", partsBadModel.Take(10))}); parts with an effect (modelName) naming a failing .mu: {partsBadFx.Count}");
        // 7. model refs from mod parts resolving to files
        int mref = 0, mmiss = 0; var miss = new List<string>();
        foreach (var p in mods)
        {
            foreach (var m in p.SourceNode.Nodes.Where(n => n.Name == "MODEL"))
            {
                var path = m.GetValues("model").FirstOrDefault()?.Trim();
                if (path == null) continue;
                mref++;
                if (!File.Exists(Path.Combine(gd, path + ".mu"))) { mmiss++; miss.Add($"{p.Name}: {path}"); }
            }
        }
        P($"== explicit MODEL nodes in mod parts: {mref}, model file missing: {mmiss}");
        foreach (var m in miss.Take(15)) P("   " + m);
        int multi = mods.Count(p => p.SourceNode.Nodes.Count(n => n.Name == "MODEL") > 1);
        P($"parts with several MODEL nodes: {multi}");
    }
}
