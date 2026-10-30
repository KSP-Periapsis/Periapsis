// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 124 M1 (docs/02 §8.8.3): census and falsification of the tag-23 chunk as a light. Corpus test: early-returns
/// when no install is present. The census prints; the assertions are the falsification tests that earn the labels.
/// </summary>
[Trait("Tier", "Install")]
public class LightTag23CensusTests
{
    private readonly ITestOutputHelper _out;
    public LightTag23CensusTests(ITestOutputHelper o) => _out = o;

    private static float F(uint w) => BitConverter.Int32BitsToSingle(unchecked((int)w));

    private sealed record Hit(string Rel, RawLightChunk Chunk, uint Version);

    private static (int files, int extracted, List<Hit> hits) Collect(string root)
    {
        var files = Directory.GetFiles(Path.Combine(root, "GameData"), "*.mu", SearchOption.AllDirectories);
        var hits = new List<Hit>();
        var ok = 0;
        foreach (var f in files)
        {
            ModelExtract e;
            try { e = MuMeshExtractor.ExtractFile(f); }
            catch { continue; }
            ok++;
            var rel = f.Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/');
            foreach (var c in e.LightChunks) hits.Add(new Hit(rel, c, e.Version));
        }
        return (files.Length, ok, hits);
    }

    private void Dist(string label, IEnumerable<string> values, int total)
    {
        var groups = values.GroupBy(v => v).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).ToList();
        _out.WriteLine($"  {label}: {groups.Count} distinct of {total}");
        foreach (var g in groups.Take(12)) _out.WriteLine($"      {g.Key,-14} {g.Count()} of {total}");
    }

    [InstallFact]
    public void Tag23_census_and_light_hypothesis()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }

        var (nFiles, nOk, hits) = Collect(root);
        var n = hits.Count;
        Assert.Equal(nFiles, nOk);
        Assert.True(n > 0);
        _out.WriteLine($"{nFiles} .mu files, {nOk} extracted; tag-23 chunks: {n} in {hits.Select(h => h.Rel).Distinct().Count()} files");
        _out.WriteLine($"  every chunk is 40 bytes incl. tag by construction; sentinel word 7 == 0xFFFFFFFF: {hits.Count(h => h.Chunk.Words[7] == 0xFFFFFFFFu)} of {n}");

        Dist("w0 (uint32)", hits.Select(h => h.Chunk.Words[0].ToString(CultureInfo.InvariantCulture)), n);
        for (var i = 1; i <= 6; i++)
        {
            var k = i;
            var vals = hits.Select(h => F(h.Chunk.Words[k])).ToList();
            _out.WriteLine($"  w{k} (float) min {vals.Min():G6} max {vals.Max():G6} finite {vals.Count(float.IsFinite)} of {n}");
            Dist($"w{k} values", vals.Select(v => v.ToString("G6", CultureInfo.InvariantCulture)), n);
        }
        Dist("w7 (hex)", hits.Select(h => h.Chunk.Words[7].ToString("X8")), n);
        var w8 = hits.Select(h => F(h.Chunk.Words[8])).ToList();
        _out.WriteLine($"  w8 (float) min {w8.Min():G6} max {w8.Max():G6}");
        Dist("w8 values", w8.Select(v => v.ToString("G6", CultureInfo.InvariantCulture)), n);
        Dist("format version of the file", hits.Select(h => h.Version.ToString(CultureInfo.InvariantCulture)), n);
        Dist("w8 denormal (uint32 1) by version", hits.Where(h => h.Chunk.Words[8] == 1u).Select(h => h.Version.ToString(CultureInfo.InvariantCulture)), n);
        Dist("w7 by version", hits.Select(h => $"v{h.Version}:{h.Chunk.Words[7]:X8}"), n);
        Dist("type by owner-name class", hits.Select(h => $"t{h.Chunk.Words[0]}:{(h.Chunk.Owner.Contains("oint", StringComparison.OrdinalIgnoreCase) ? "name has 'oint'" : h.Chunk.Owner.Contains("potlight", StringComparison.OrdinalIgnoreCase) ? "name has 'potlight'" : "other")}"), n);
        Dist("owner names", hits.Select(h => h.Chunk.Owner), n);

        foreach (var h in hits)
            _out.WriteLine($"  {h.Rel} [{h.Chunk.Owner}] t={h.Chunk.Words[0]} " +
                string.Join(' ', Enumerable.Range(1, 6).Select(i => F(h.Chunk.Words[i]).ToString("G6", CultureInfo.InvariantCulture))) +
                $" {h.Chunk.Words[7]:X8} {F(h.Chunk.Words[8]).ToString("G6", CultureInfo.InvariantCulture)}");

        // Falsification (b)-(d), plan 124 M1 section 2.
        var walkerExact = hits.Select(h => h.Rel).Distinct().Count(r => MuReader.ReadFile(Path.Combine(root, r)).ByteExact);
        _out.WriteLine($"files with tag 23 that the structural walker consumes byte-exact (40-byte chunk): {walkerExact} of {hits.Select(h => h.Rel).Distinct().Count()}");
        Assert.Equal(hits.Select(h => h.Rel).Distinct().Count(), walkerExact);
        Assert.All(hits, h => Assert.Contains(h.Chunk.Words[0], new uint[] { 0, 1, 2 }));                      // (b)
        Assert.All(hits, h => { for (var i = 3; i <= 5; i++) Assert.InRange(F(h.Chunk.Words[i]), 0f, 1f); });  // (c)
        Assert.All(hits, h => Assert.InRange(F(h.Chunk.Words[6]), 0.999f, 1.001f));                           // (c) alpha
        Assert.All(hits, h => Assert.True(F(h.Chunk.Words[2]) > 0f && F(h.Chunk.Words[1]) >= 0f));            // (d)
        Assert.All(hits.Where(h => h.Chunk.Words[0] == 0), h => Assert.InRange(F(h.Chunk.Words[8]), 1f, 180f)); // (d)
        Assert.All(hits.Where(h => h.Version != 1), h => Assert.InRange(F(h.Chunk.Words[8]), 1f, 180f));
        Assert.All(hits.Where(h => h.Version == 1), h => Assert.Equal(1u, h.Chunk.Words[8]));

        // Animation curves that name a light-owning object's component (cross-check on which word is which).
        foreach (var rel in hits.Select(h => h.Rel).Distinct())
        {
            var e = MuMeshExtractor.ExtractFile(Path.Combine(root, rel));
            var owners = e.LightChunks.Select(c => c.Owner).ToHashSet(StringComparer.Ordinal);
            foreach (var curve in e.Animations.SelectMany(a => a.Clips.SelectMany(c => c.Curves.Select(k => (clip: c.Name, k)))))
            {
                var seg = curve.k.TargetPath.Split('/').LastOrDefault() ?? "";
                if (!owners.Contains(seg) || curve.k.Kind == AnimationCurveKind.Transform) continue;
                _out.WriteLine($"  anim {rel} clip={curve.clip} path={curve.k.TargetPath} prop={curve.k.Property} kind={curve.k.Kind} keys=" +
                    string.Join(' ', curve.k.Keys.Select(x => $"({x.Time:G4},{x.Value:G6})")));
            }
        }

        // (e) Oracle independent of the chunk: every animation curve on a Light property (m_Intensity, m_Enabled, m_Range,
        // m_SpotAngle, m_Color.*) targets an object that owns a tag-23 chunk.
        int lightCurves = 0, lightCurvesOnOwner = 0, lightCurvesDangling = 0;
        foreach (var f in Directory.GetFiles(Path.Combine(root, "GameData"), "*.mu", SearchOption.AllDirectories))
        {
            var e = MuMeshExtractor.ExtractFile(f);
            var owners = e.LightChunks.Select(c => c.Owner).ToHashSet(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.Ordinal);
            var stack = new Stack<ObjectNode>();
            if (e.RootObject != null) stack.Push(e.RootObject);
            while (stack.Count > 0) { var nd = stack.Pop(); names.Add(nd.Name); foreach (var ch in nd.Children) stack.Push(ch); }
            foreach (var k in e.Animations.SelectMany(a => a.Clips.SelectMany(c => c.Curves)))
            {
                if (k.Kind != AnimationCurveKind.Component) continue;
                var prop = k.Property;
                if (!(prop == "m_Intensity" || prop == "m_Range" || prop == "m_SpotAngle" || prop.StartsWith("m_Color.", StringComparison.Ordinal))) continue;
                lightCurves++;
                var target = k.TargetPath.Split('/').Last();
                if (owners.Contains(target)) lightCurvesOnOwner++;
                else if (!names.Contains(target)) { lightCurvesDangling++; _out.WriteLine($"  dangling light-property curve (no such object in file) {Path.GetFileName(f)} {k.TargetPath} {prop}"); }
                else _out.WriteLine($"  NON-OWNER light-property curve {Path.GetFileName(f)} {k.TargetPath} {prop}");
            }
        }
        _out.WriteLine($"light-property curves (m_Intensity/m_Range/m_SpotAngle/m_Color.*): {lightCurves}; targeting a tag-23 owner: {lightCurvesOnOwner}; targeting an object absent from the file: {lightCurvesDangling}");

        // Join with ModuleLight parts.
        var gameData = Path.Combine(root, "GameData");
        var byRel = hits.GroupBy(h => h.Rel).ToDictionary(g => g.Key, g => g.Select(x => x.Chunk.Owner).ToList());
        int parts = 0, named = 0, modelFound = 0, ownerMatch = 0;
        foreach (var cfg in Directory.EnumerateFiles(gameData, "*.cfg", SearchOption.AllDirectories))
        {
            string text;
            try { text = File.ReadAllText(cfg); } catch { continue; }
            if (!text.Contains("ModuleLight", StringComparison.Ordinal)) continue;
            var parsed = ConfigParser.ParseFile(cfg);
            if (!parsed.Success || parsed.File == null) continue;
            foreach (var part in PartCatalogue.FromConfigFile(parsed.File).Parts)
            {
                var lightNames = part.SourceNode.Nodes
                    .Where(m => m.Name == "MODULE" && m.GetValues("name").FirstOrDefault() == "ModuleLight")
                    .Select(m => m.GetValues("lightName").FirstOrDefault())
                    .ToList();
                if (lightNames.Count == 0) continue;
                parts++;
                var model = ResolveModel(part.SourceNode, cfg, root);
                var owners = model != null && byRel.TryGetValue(model, out var o) ? o : null;
                if (model != null && File.Exists(Path.Combine(root, model))) modelFound++;
                var allMatch = owners != null && lightNames.All(l => l != null && owners.Contains(l, StringComparer.Ordinal));
                if (lightNames.All(l => l != null)) named++;
                if (allMatch) ownerMatch++;
                foreach (var mod in part.SourceNode.Nodes.Where(m => m.Name == "MODULE" && m.GetValues("name").FirstOrDefault() == "ModuleLight"))
                    _out.WriteLine($"    cfg {part.Name}: " + string.Join("; ", mod.Pairs.Select(p => $"{p.Key}={p.Value}")));
                var extractNode = model != null ? FindNode(MuMeshExtractor.ExtractFile(Path.Combine(root, model)).RootObject, lightNames[0]!) : null;
                _out.WriteLine($"    tree node '{lightNames[0]}' has Light: {extractNode?.Light != null}");
                Assert.NotNull(extractNode?.Light);
                _out.WriteLine($"  join {part.Name}: lightName={string.Join(",", lightNames)} model={model} tag23 owners=[{(owners == null ? "none" : string.Join(",", owners))}] match={allMatch}");
            }
        }
        _out.WriteLine($"ModuleLight parts {parts}; with lightName {named}; model file found {modelFound}; lightName names a tag-23 owner in its model {ownerMatch}");
        Assert.Equal(parts, ownerMatch);
        Assert.Equal(lightCurves, lightCurvesOnOwner + lightCurvesDangling);
        Assert.True(parts > 0 && lightCurves > 0);
    }


    /// <summary>
    /// Plan 124 M2: lit intensity per ModuleLight part, and how many parts carry a model light but no ModuleLight
    /// (those stay off, so the count is the cost of that rule).
    /// </summary>
    [InstallFact]
    public void Lit_intensity_and_non_module_light_parts()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }

        int moduleParts = 0, curveResolved = 0, storedFallback = 0;
        var nonModule = new List<string>();
        foreach (var cfg in Directory.EnumerateFiles(Path.Combine(root, "GameData"), "*.cfg", SearchOption.AllDirectories))
        {
            string text;
            try { text = File.ReadAllText(cfg); } catch { continue; }
            if (!text.Contains("PART", StringComparison.Ordinal)) continue;
            var parsed = ConfigParser.ParseFile(cfg);
            if (!parsed.Success || parsed.File == null) continue;
            foreach (var part in PartCatalogue.FromConfigFile(parsed.File).Parts)
            {
                var model = ResolveModel(part.SourceNode, cfg, root);
                if (model == null || !File.Exists(Path.Combine(root, model))) continue;
                var e = MuMeshExtractor.ExtractFile(Path.Combine(root, model));
                if (e.LightChunks.Count == 0) continue;
                var spec = ModuleLightSpec.TryRead(part);
                if (spec is null) { nonModule.Add($"{part.Name} ({e.LightChunks.Count} light(s) in {model})"); continue; }

                moduleParts++;
                var node = FindNode(e.RootObject, spec.Value.LightName)!;
                var lit = ModelLights.LitIntensity(e, node.Name, spec.Value.AnimationName, node.Light!.Intensity);
                var resolved = Math.Abs(lit - node.Light.Intensity) > 1e-6f || e.Animations.Any(a => a.Clips.Any(c => c.Name == spec.Value.AnimationName
                    && c.Curves.Any(k => k.Property == ModelLights.IntensityProperty)));
                if (resolved) curveResolved++; else storedFallback++;
                _out.WriteLine($"  {part.Name}: stored {node.Light.Intensity:G4}, clip '{spec.Value.AnimationName}', lit {lit:G4}, via {(resolved ? "curve" : "stored")}");
                if (resolved) Assert.InRange(lit, 0.999f, 1.001f);
                else Assert.InRange(lit, 0.6f, 0.85f);
            }
        }
        _out.WriteLine($"ModuleLight parts {moduleParts}: lit intensity from the animation curve {curveResolved}, from the stored field {storedFallback}");
        _out.WriteLine($"parts with a model light but no ModuleLight (stay off): {nonModule.Count}");
        foreach (var x in nonModule) _out.WriteLine("    " + x);
        Assert.Equal(14, moduleParts);
        Assert.Equal(10, curveResolved);
        Assert.Equal(4, storedFallback);
    }

    private static ObjectNode? FindNode(ObjectNode? node, string name)
    {
        if (node == null) return null;
        if (node.Name == name) return node;
        foreach (var c in node.Children)
        {
            var hit = FindNode(c, name);
            if (hit != null) return hit;
        }
        return null;
    }

    private static string? ResolveModel(ConfigNode part, string cfgPath, string root)
    {
        string? m = part.GetValues("model").FirstOrDefault();
        m ??= part.Nodes.Where(c => c.Name == "MODEL").Select(c => c.GetValues("model").FirstOrDefault()).FirstOrDefault(x => !string.IsNullOrEmpty(x));
        string full;
        if (!string.IsNullOrEmpty(m))
            full = Path.Combine(root, "GameData", m!.Replace('/', Path.DirectorySeparatorChar) + ".mu");
        else
        {
            var mesh = part.GetValues("mesh").FirstOrDefault();
            if (string.IsNullOrEmpty(mesh)) return null;
            full = Path.Combine(Path.GetDirectoryName(cfgPath)!, mesh!.Replace('/', Path.DirectorySeparatorChar));
        }
        return full.Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/');
    }
}
