// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary><see cref="AblatorData"/> over the reference install (plan 118 §1).</summary>
[Trait("Tier", "Install")]
public class AblatorDataTests
{
    private readonly ITestOutputHelper _out;
    public AblatorDataTests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void Empty_part_list_gives_no_entries() =>
        Assert.Empty(AblatorData.BuildByPartName(System.Array.Empty<PartDefinition>()));

    [InstallFact]
    public void Absent_keys_take_the_census_values()
    {
        var cat = PartCatalogue.FromText("""
            PART
            {
                name = t.shield
                MODULE
                {
                    name = ModuleAblator
                    lossConst = 0.25
                }
            }
            PART
            {
                name = t.plain
            }
            """);
        var map = AblatorData.BuildByPartName(cat.Parts);
        var e = Assert.Single(map).Value;
        Assert.Equal(0.25, e.LossConst, 12);
        Assert.Equal("Ablator", e.ResourceName);
        Assert.Equal(-7500, e.LossExp, 12);
        Assert.Equal(6000, e.PyrolysisLossFactor, 12);
    }

    [InstallFact]
    public void Corpus_every_ModuleAblator_block_carries_the_census_values()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var partsPath = System.IO.Path.Combine(root, "GameData", "Squad", "Parts");
        if (!System.IO.Directory.Exists(partsPath)) { _out.WriteLine("no parts dir"); return; }

        // The census spans the base parts and the Making History expansion (4 shields + 3 pods + the 1.5 m shield).
        var (catalogue, _) = InstallCache.PartCatalogueFrom(partsPath);
        var parts = catalogue.Parts.ToList();
        var expansionPath = System.IO.Path.Combine(root, "GameData", "SquadExpansion", "MakingHistory", "Parts");
        if (System.IO.Directory.Exists(expansionPath))
            parts.AddRange(InstallCache.PartCatalogueFrom(expansionPath).Item1.Parts);
        var map = AblatorData.BuildByPartName(parts);

        // Denominator: every part carrying a ModuleAblator block at all, parsed or not.
        var withModule = parts.Count(p => p.SourceNode.Nodes.Any(n =>
            n.Name == AblatorData.ModuleNodeName
            && n.GetValues("name") is { Count: > 0 } names
            && names[0].Trim() == AblatorData.ModuleName));
        _out.WriteLine($"ModuleAblator: {map.Count} of {withModule} parts parsed ({parts.Count} parts read)");
        foreach (var e in map.Values)
            _out.WriteLine($"  {e.PartName}: {e.ResourceName} exp={e.LossExp} const={e.LossConst} "
                + $"pyro={e.PyrolysisLossFactor} cond={e.ReentryConductivity} thresh={e.AblationTempThresh}");

        Assert.Equal(8, withModule);
        Assert.Equal(withModule, map.Count);
        foreach (var e in map.Values)
        {
            Assert.Equal("Ablator", e.ResourceName);
            Assert.Equal(-7500, e.LossExp, 9);
            Assert.Equal(0.1, e.LossConst, 9);
            Assert.Equal(6000, e.PyrolysisLossFactor, 9);
            Assert.Equal(0.01, e.ReentryConductivity, 9);
            Assert.Equal(500, e.AblationTempThresh, 9);
        }
    }
}
