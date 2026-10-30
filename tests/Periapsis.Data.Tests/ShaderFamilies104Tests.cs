// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 104: census of materials by shader name and the family each gets. Shader names are data literals the loader
/// must match. Corpus test: early-returns when no install is present.
/// </summary>
[Trait("Tier", "Install")]
public class ShaderFamilies104Tests
{
    private readonly ITestOutputHelper _out;
    public ShaderFamilies104Tests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void Shader_names_map_to_the_expected_families()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }

        var files = Directory.GetFiles(Path.Combine(root, "GameData"), "*.mu", SearchOption.AllDirectories);
        var failures = new List<string>();
        var table = new SortedDictionary<string, Dictionary<MaterialFamily, int>>(StringComparer.Ordinal);

        foreach (var f in files)
        {
            ModelExtract extract;
            try { extract = MuMeshExtractor.ExtractFile(f); }
            catch (Exception ex) { failures.Add($"{f}: {ex.Message}"); continue; }

            foreach (var m in extract.Materials)
            {
                if (m.ShaderName == null) continue;
                if (!table.TryGetValue(m.ShaderName, out var byFamily))
                    table[m.ShaderName] = byFamily = new Dictionary<MaterialFamily, int>();
                byFamily[m.Family] = byFamily.GetValueOrDefault(m.Family) + 1;
            }
        }

        _out.WriteLine($"{files.Length} .mu files, {files.Length - failures.Count} extracted");
        _out.WriteLine("shader name -> family (materials)");
        foreach (var kv in table)
            _out.WriteLine($"  {kv.Key} -> "
                + string.Join(", ", kv.Value.OrderBy(x => x.Key).Select(x => $"{x.Key} ({x.Value})")));

        Assert.True(failures.Count == 0, "extract failures: " + string.Join("; ", failures.Take(20)));

        AssertRow(table, "KSP/Alpha/Translucent Additive", 13, MaterialFamily.Additive);
        AssertRow(table, "DepthMask", 28, MaterialFamily.DepthMask);
        AssertRow(table, "KSP/Particles/Alpha Blended", 4, MaterialFamily.Transparent);

        foreach (var kv in table)
            if (kv.Key.Contains("Additive", StringComparison.Ordinal))
                Assert.True(kv.Value.Keys.All(k => k == MaterialFamily.Additive),
                    $"'{kv.Key}' has a non-additive family");
    }

    private static void AssertRow(
        SortedDictionary<string, Dictionary<MaterialFamily, int>> table, string shader, int count, MaterialFamily family)
    {
        Assert.True(table.TryGetValue(shader, out var byFamily), $"no materials with shader '{shader}'");
        Assert.Equal(count, byFamily!.Values.Sum());
        Assert.Equal(count, byFamily.GetValueOrDefault(family));
    }
}
