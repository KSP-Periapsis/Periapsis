// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 103 (docs/02 §8.9): object-chunk tag 6 is a box collider, size then centre. Corpus test: early-returns when no
/// install is present.
/// </summary>
[Trait("Tier", "Install")]
public class BoxColliderTag6_103Tests
{
    private readonly ITestOutputHelper _out;
    public BoxColliderTag6_103Tests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void Tag6_census_and_radial_decoupler_extracts_whole()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }

        var files = Directory.GetFiles(Path.Combine(root, "GameData"), "*.mu", SearchOption.AllDirectories);
        var failures = new List<string>();
        var recovered = 0;
        var tag6Files = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var tag6Versions = new SortedDictionary<uint, int>();
        ModelExtract? decoupler = null;

        foreach (var f in files)
        {
            ModelExtract extract;
            try { extract = MuMeshExtractor.ExtractFile(f); }
            catch (Exception ex) { failures.Add($"{f}: {ex.Message}"); continue; }
            recovered += extract.RecoveredObjectHeaders;

            var rel = f.Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/');
            if (rel.EndsWith("decouplerRadialHDM/model.mu", StringComparison.Ordinal))
                decoupler = extract;

            if (extract.RootObject == null) continue;
            var n = 0;
            var stack = new Stack<ObjectNode>();
            stack.Push(extract.RootObject);
            while (stack.Count > 0)
            {
                var node = stack.Pop();
                foreach (var c in node.Children) stack.Push(c);
                if (node.BoxCollider != null) n++;
            }
            if (n > 0)
            {
                tag6Files[rel] = n;
                tag6Versions[extract.Version] = tag6Versions.GetValueOrDefault(extract.Version) + n;
            }
        }

        _out.WriteLine($"{files.Length} .mu files, {files.Length - failures.Count} extracted, {recovered} header recoveries");
        _out.WriteLine($"tag-6 chunks: {tag6Files.Values.Sum()} in {tag6Files.Count} of {files.Length} files");
        foreach (var kv in tag6Versions) _out.WriteLine($"  format version {kv.Key}: {kv.Value} chunks");
        foreach (var kv in tag6Files) _out.WriteLine($"  {kv.Key} ({kv.Value})");

        Assert.True(failures.Count == 0, "extract failures: " + string.Join("; ", failures.Take(20)));
        Assert.Equal(0, recovered);

        Assert.NotNull(decoupler);
        Assert.NotEmpty(decoupler!.Materials);
        var baseNode = Find(decoupler.RootObject!, "base");
        Assert.NotNull(baseNode);
        Assert.Contains(baseNode!.Meshes, m => !m.IsCollision);
        Assert.NotNull(baseNode.BoxCollider);
        var b = baseNode.BoxCollider!.Value;
        Assert.InRange(b.SizeX, 0.039f, 0.041f);
        Assert.InRange(b.SizeY, 0.839f, 0.841f);
        Assert.InRange(b.SizeZ, 1.795f, 1.797f);
    }

    private static ObjectNode? Find(ObjectNode node, string name)
    {
        if (node.Name == name) return node;
        foreach (var c in node.Children)
        {
            var hit = Find(c, name);
            if (hit != null) return hit;
        }
        return null;
    }
}
