// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 101: which objects with a visual (non-collision) mesh have a renderer. An object's renderer is its tag-8
/// chunk (docs/02 §8.8.1); a tag-9 skinned mesh is its own renderer. This census decides whether "draw only objects
/// with a renderer" is safe. Corpus test: early-returns when no install is present.
/// </summary>
[Trait("Tier", "Install")]
public class RendererPresence101Tests
{
    private readonly ITestOutputHelper _out;
    public RendererPresence101Tests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void Census_of_objects_with_a_visual_mesh_by_renderer_presence()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }

        var files = Directory.GetFiles(Path.Combine(root, "GameData"), "*.mu", SearchOption.AllDirectories);
        var failures = new List<string>();
        int withVisual = 0, withTag8 = 0, skinnedOnly = 0, neither = 0;
        int neitherCol = 0, neitherNonCol = 0, neitherNonColExcluded = 0;
        var nonColByFile = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        var mixed = new List<string>();
        var rootLen = root.Length;

        foreach (var f in files)
        {
            ModelExtract extract;
            try { extract = MuMeshExtractor.ExtractFile(f); }
            catch (Exception ex) { failures.Add($"{f}: {ex.Message}"); continue; }
            if (extract.RootObject == null) continue;

            var rel = f.Substring(rootLen).TrimStart('\\', '/').Replace('\\', '/');
            var excluded = rel.Contains("Internal", StringComparison.Ordinal)
                           || rel.Contains("Spaces", StringComparison.Ordinal);

            var stack = new Stack<ObjectNode>();
            stack.Push(extract.RootObject);
            while (stack.Count > 0)
            {
                var node = stack.Pop();
                foreach (var c in node.Children) stack.Push(c);

                var visual = node.Meshes.Where(m => !m.IsCollision).ToList();
                if (visual.Count == 0) continue;
                withVisual++;

                if (node.MaterialIndices != null) { withTag8++; continue; }

                var anySkinned = visual.Any(m => m.IsSkinned);
                if (anySkinned)
                {
                    skinnedOnly++;
                    if (visual.Any(m => !m.IsSkinned))
                        mixed.Add($"{rel}: {node.Name}");
                    continue;
                }

                neither++;
                if (node.Name.Contains("col", StringComparison.OrdinalIgnoreCase)) { neitherCol++; continue; }
                neitherNonCol++;
                if (excluded) { neitherNonColExcluded++; continue; }
                if (!nonColByFile.TryGetValue(rel, out var list))
                    nonColByFile[rel] = list = new List<string>();
                list.Add(node.Name);
            }
        }

        _out.WriteLine($"{files.Length} .mu files, {files.Length - failures.Count} extracted");
        _out.WriteLine($"objects with a visual (non-collision) mesh: {withVisual}");
        _out.WriteLine($"  tag-8 renderer:                {withTag8}");
        _out.WriteLine($"  no tag 8, skinned (tag 9):     {skinnedOnly}");
        _out.WriteLine($"  neither:                       {neither}");
        _out.WriteLine($"    name contains 'col':         {neitherCol}");
        _out.WriteLine($"    other:                       {neitherNonCol} "
            + $"({neitherNonColExcluded} under Internal/Spaces, {neitherNonCol - neitherNonColExcluded} elsewhere)");
        _out.WriteLine($"no tag 8, skinned AND non-skinned visual mesh on one object: {mixed.Count}");
        foreach (var m in mixed) _out.WriteLine("  MIXED " + m);
        _out.WriteLine($"'neither', non-col, outside Internal/Spaces: {neitherNonCol - neitherNonColExcluded} objects in {nonColByFile.Count} files");
        foreach (var kv in nonColByFile)
            _out.WriteLine($"  {kv.Key} ({kv.Value.Count}): {string.Join(", ", kv.Value)}");

        Assert.True(failures.Count == 0, "extract failures: " + string.Join("; ", failures.Take(20)));
        Assert.Equal(withVisual, withTag8 + skinnedOnly + neither);
        Assert.Equal(neither, neitherCol + neitherNonCol);
    }
}
