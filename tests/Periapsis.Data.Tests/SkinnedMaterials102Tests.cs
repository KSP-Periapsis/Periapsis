// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 102: a tag-9 skinned mesh starts with a material count and that many material-table indices (docs/02 §8.12),
/// the same list tag 8 carries. Corpus test: early-returns when no install is present.
/// </summary>
[Trait("Tier", "Install")]
public class SkinnedMaterials102Tests
{
    private readonly ITestOutputHelper _out;
    public SkinnedMaterials102Tests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void Every_skinned_mesh_names_exactly_one_material_in_range()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }

        var files = Directory.GetFiles(Path.Combine(root, "GameData"), "*.mu", SearchOption.AllDirectories);
        var failures = new List<string>();
        var bad = new List<string>();
        var distribution = new SortedDictionary<int, int>();
        var total = 0;
        var rootLen = root.Length;

        foreach (var f in files)
        {
            ModelExtract extract;
            try { extract = MuMeshExtractor.ExtractFile(f); }
            catch (Exception ex) { failures.Add($"{f}: {ex.Message}"); continue; }
            if (extract.RootObject == null) continue;

            var rel = f.Substring(rootLen).TrimStart('\\', '/').Replace('\\', '/');
            var stack = new Stack<ObjectNode>();
            stack.Push(extract.RootObject);
            while (stack.Count > 0)
            {
                var node = stack.Pop();
                foreach (var c in node.Children) stack.Push(c);

                foreach (var mesh in node.Meshes.Where(m => m.IsSkinned))
                {
                    total++;
                    var idx = mesh.MaterialIndices;
                    if (idx == null || idx.Length != 1 || idx[0] < 0 || idx[0] >= extract.Materials.Count)
                    {
                        bad.Add($"{rel}: {node.Name}: [{(idx == null ? "null" : string.Join(",", idx))}] of {extract.Materials.Count} materials");
                        continue;
                    }
                    distribution[idx[0]] = distribution.GetValueOrDefault(idx[0]) + 1;
                    _out.WriteLine($"{rel} | {node.Name} | {idx[0]} | {extract.Materials[idx[0]].Name}");
                }
            }
        }

        _out.WriteLine($"{files.Length} .mu files, {files.Length - failures.Count} extracted; {total} skinned meshes, {total - bad.Count} in range with count 1");
        foreach (var kv in distribution) _out.WriteLine($"  index {kv.Key}: {kv.Value}");

        Assert.True(failures.Count == 0, "extract failures: " + string.Join("; ", failures.Take(20)));
        Assert.True(bad.Count == 0, "bad skinned material indices: " + string.Join("; ", bad.Take(20)));
        Assert.Equal(29, total);
    }
}
