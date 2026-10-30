// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>Plan 380: how many materials of a variant part's model carry a main texture, against the part's variant texture swaps. Prints; asserts only that data loaded.</summary>
[Trait("Tier", "Install")]
public class PartVariantsCensus380Tests
{
    private readonly ITestOutputHelper _out;
    public PartVariantsCensus380Tests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void ModelMaterialsAgainstTextureSwaps()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(gameData, "Squad", "Parts"));
        foreach (var def in catalogue.Parts.OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            var entry = PartVariantsData.ReadPart(def);
            if (entry is null) continue;
            var path = PartModelPathResolver.Resolve(def, gameData)?.Path;
            if (path is null || !File.Exists(path)) { _out.WriteLine(def.Name + ": no model"); continue; }
            var model = Periapsis.Data.Model.MuMeshExtractor.ExtractFile(path);
            var mats = model.Materials.Select(m => (m.Name ?? "?") + "=" + (model.MainTextureRef(m) ?? "-")).ToList();
            var tex = string.Join(",", entry.Variants.Select(v => v.Name));
            _out.WriteLine($"{def.Name}: materials [{string.Join("; ", mats)}] variants [{tex}]");
        }
    }
}
