// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 244 census: every distinct drag-cube label set in <c>PartDatabase.cfg</c>, with counts and examples, and
/// whether an earlier plan already drives it (re-measure for the <c>deployed-drag-cubes</c> stub). Returns early
/// without an install.
/// </summary>
public class DragCubeLabelCensus244Tests
{
    private readonly ITestOutputHelper _out;

    public DragCubeLabelCensus244Tests(ITestOutputHelper output) => _out = output;

    /// <summary>Label sets an earlier plan already handles (sorted, '|'-joined).</summary>
    private static readonly HashSet<string> Handled = new(StringComparer.Ordinal)
    {
        "Default",
        "PACKED|SEMIDEPLOYED|DEPLOYED",       // plan 050, chutes
        "Deployed|Retracted",                  // plan 111, gear
        "EXTENDED_A|EXTENDED_B|RETRACTED",     // plan 111, extendables
        "EXTENDED|RETRACTED",                  // plan 111
        "fullDeflectionNeg|fullDeflectionPos|neutral", // plan 125
        "A|B",                                 // plan 193
        "DEPLOY_A|DEPLOY_B",                   // plan 208
        "Clean|Fairing",                       // fairings
    };

    [Fact]
    public void Census()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var cubesPath = Path.Combine(root, "PartDatabase.cfg");
        if (!File.Exists(cubesPath)) { _out.WriteLine("no PartDatabase.cfg"); return; }
        var cubes = DragCubeSet.ParseFile(cubesPath);

        var sets = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var part in cubes.Parts)
        {
            var labels = part.Cubes.Select(c => c.Label).Distinct().OrderBy(l => l, StringComparer.Ordinal);
            var key = string.Join("|", labels);
            if (!sets.TryGetValue(key, out var list)) sets[key] = list = new List<string>();
            list.Add(part.Url);
        }

        var multi = sets.Where(kv => kv.Key.Contains('|')).Sum(kv => kv.Value.Count);
        var open = sets.Where(kv => kv.Key.Contains('|') && !Handled.Contains(kv.Key)).ToList();
        _out.WriteLine($"part entries {cubes.Parts.Count}; with more than one label {multi}; label sets {sets.Count}");
        foreach (var kv in sets.OrderByDescending(kv => kv.Value.Count))
        {
            var mark = !kv.Key.Contains('|') ? "single" : Handled.Contains(kv.Key) ? "handled" : "OPEN";
            _out.WriteLine($"{kv.Value.Count,4}  {mark,-7}  {kv.Key}   e.g. {string.Join(", ", kv.Value.Take(3))}");
        }
        _out.WriteLine($"OPEN: {open.Sum(kv => kv.Value.Count)} entries in {open.Count} sets");
    }
}
