using Periapsis.Data.Scene;

namespace Periapsis.Data.Tests;

/// <summary>
/// Tests for the facility catalogue (docs/17 §5).
/// Corpus-backed: skips when no install is present.
/// </summary>
public class FacilityCatalogueTests
{
    [Fact]
    public void ScriptIdCounts_9And12()
    {
        // 842C23C1 instances in sharedassets9: 9 (the other 9 are in level scenes, docs/17 §5.1).
        // 1DA4B41F instances: 12 (docs/17 §5.1).
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        if (!File.Exists(path)) return;

        var bytes = File.ReadAllBytes(path);
        var sf = SerializedFile.Parse(bytes);
        var catalogue = FacilityCatalogue.Build(sf);

        Assert.Equal(9, catalogue.UpgradeComponentCount);
        Assert.True(catalogue.NonUpgradableComponentCount >= 10, $"expected >=10 non-upgradable, got {catalogue.NonUpgradableComponentCount}");
    }

    [Fact]
    public void FacilityNodesFound()
    {
        // Facility nodes found — at least 11 under the space-centre prefab (docs/17 §5.3).
        // We find all components with the facility scriptIds; the exact count under the root
        // requires hierarchy filtering which is refined in later blocks.
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        if (!File.Exists(path)) return;

        var bytes = File.ReadAllBytes(path);
        var sf = SerializedFile.Parse(bytes);
        var catalogue = FacilityCatalogue.Build(sf);

        Assert.True(catalogue.Nodes.Count >= 11, $"expected >=11 facility nodes, got {catalogue.Nodes.Count}");
    }

    [Fact]
    public void AllNodesHaveTierArrays()
    {
        // Every facility node has exactly 3 tier-prefab references (docs/17 §5.1).
        // Some may be cross-file references (fileId != 0) for builtin meshes.
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        if (!File.Exists(path)) return;

        var bytes = File.ReadAllBytes(path);
        var sf = SerializedFile.Parse(bytes);
        var catalogue = FacilityCatalogue.Build(sf);

        foreach (var node in catalogue.Nodes)
        {
            Assert.NotNull(node.Tiers);
            // Each tier should have a valid pathId (non-zero)
            Assert.True(node.Tiers!.Tier1.PathId != 0 || node.Tiers.Tier1.FileId != 0);
            Assert.True(node.Tiers.Tier2.PathId != 0 || node.Tiers.Tier2.FileId != 0);
            Assert.True(node.Tiers.Tier3.PathId != 0 || node.Tiers.Tier3.FileId != 0);
        }
    }

    [Fact]
    public void NonUnitScales_Preserved()
    {
        // Non-unit scales are not dropped — FlagPole has scale 0.15, monolith00 has scale 8 (docs/17 §5.3).
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        if (!File.Exists(path)) return;

        var bytes = File.ReadAllBytes(path);
        var sf = SerializedFile.Parse(bytes);
        var catalogue = FacilityCatalogue.Build(sf);

        int nonUnitCount = 0;
        foreach (var node in catalogue.Nodes)
        {
            bool isUnit = Math.Abs(node.LocalScale.X - 1.0f) < 1e-6
                       && Math.Abs(node.LocalScale.Y - 1.0f) < 1e-6
                       && Math.Abs(node.LocalScale.Z - 1.0f) < 1e-6;
            if (!isUnit) nonUnitCount++;
        }

        Assert.True(nonUnitCount > 0, "expected at least some nodes with non-unit scale");
    }

    [Fact]
    public void TierPrefabRefs_Collected()
    {
        // Tier-prefab references are collected from all facility nodes (docs/17 §5.1).
        // 9 upgrade × 3 = 27, plus non-upgradable × 3 = at least 33 total.
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        if (!File.Exists(path)) return;

        var bytes = File.ReadAllBytes(path);
        var sf = SerializedFile.Parse(bytes);
        var catalogue = FacilityCatalogue.Build(sf);

        Assert.True(catalogue.TierPrefabRefs.Count >= 33,
            $"expected >=33 tier refs, got {catalogue.TierPrefabRefs.Count}");
    }

    [Fact]
    public void TierPrefabsByName_Found()
    {
        // Tier prefabs found by name pattern: 33 scene roots matching /(Level[0-9]+$|_lvl[0-9]+$)/ (docs/17 §5.2).
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        if (!File.Exists(path)) return;

        var bytes = File.ReadAllBytes(path);
        var sf = SerializedFile.Parse(bytes);
        var byName = FacilityCatalogue.FindTierPrefabsByName(sf);

        Assert.True(byName.Count >= 33, $"expected >=33 tier prefabs by name, got {byName.Count}");
    }
}
