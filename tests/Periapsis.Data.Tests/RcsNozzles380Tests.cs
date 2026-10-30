// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>Plan 380: an RCS part's nozzle set follows the active variant, and a duplicate transform is one nozzle. Counts per stock RCS part, before (every transform) and after (the active variant).</summary>
[Trait("Tier", "Install")]
public class RcsNozzles380Tests
{
    private readonly ITestOutputHelper _out;
    public RcsNozzles380Tests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void Nozzles_per_stock_rcs_part_before_and_after()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData"));
        var entries = RcsData.ResolveDirections(RcsData.BuildByPartName(catalogue.Parts), root);
        var anyChanged = 0;
        foreach (var pair in entries.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var entry = pair.Value;
            var total = entry.ResolvedDirections.Count;
            if (total == 0 || !catalogue.TryGet(entry.PartName, out var def))
                continue;
            var variants = def!.Variants;
            var perVariant = variants is null
                ? ""
                : string.Join(", ", variants.Options.Select(v => v.Name + "=" + entry.ActiveNozzles(def, v.Name).Count));
            var dflt = entry.ActiveNozzles(def, null).Count;
            if (dflt != total)
                anyChanged++;
            _out.WriteLine($"{entry.PartName}: before {total}, after (default) {dflt}" + (perVariant.Length > 0 ? "; per variant " + perVariant : ""));
            Assert.True(dflt >= 1, entry.PartName + " keeps at least one nozzle");
        }
        _out.WriteLine("parts whose default nozzle set shrank: " + anyChanged);
    }
}
