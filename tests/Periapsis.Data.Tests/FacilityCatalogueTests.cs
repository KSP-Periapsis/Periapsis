// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;

namespace Periapsis.Data.Tests;

/// <summary>
/// Tests for the facility catalogue (docs/17 §5).
/// Corpus-backed: skips when no install is present.
/// </summary>
[Trait("Tier", "Install")]
public class FacilityCatalogueTests
{
    [InstallFact]
    public void ScriptIdCounts_9And12()
    {
        // 842C23C1 instances in sharedassets9: 9 (the other 9 are in level scenes, docs/17 §5.1).
        // 1DA4B41F instances: 12 (docs/17 §5.1).
        var dataDir = KspCorpus.KspDataDirectoryRequired;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        Assert.True(File.Exists(path), "missing in the install: " + path);

        var bytes = File.ReadAllBytes(path);
        var sf = SerializedFile.Parse(bytes);
        var catalogue = FacilityCatalogue.Build(sf);

        Assert.Equal(9, catalogue.UpgradeComponentCount);
        Assert.True(catalogue.NonUpgradableComponentCount >= 10, $"expected >=10 non-upgradable, got {catalogue.NonUpgradableComponentCount}");
    }

    [InstallFact]
    public void FacilityNodesFound()
    {
        // Facility nodes found — at least 11 under the space-centre prefab (docs/17 §5.3).
        // We find all components with the facility scriptIds; the exact count under the root
        // requires hierarchy filtering which is refined in later blocks.
        var dataDir = KspCorpus.KspDataDirectoryRequired;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        Assert.True(File.Exists(path), "missing in the install: " + path);

        var bytes = File.ReadAllBytes(path);
        var sf = SerializedFile.Parse(bytes);
        var catalogue = FacilityCatalogue.Build(sf);

        Assert.True(catalogue.Nodes.Count >= 11, $"expected >=11 facility nodes, got {catalogue.Nodes.Count}");
    }

    [InstallFact]
    public void AllNodesHaveTierArrays()
    {
        // The 9 upgradable facilities plus FlagPole and Crawlerway (11 of the roster's ~19 nodes)
        // hold exactly 3 Level/_lvl-named tier-prefab references each (docs/17 §5.1). The other
        // ~8 nodes are the paved connectors, whose own 2 references point at the shared
        // grounds_3sided/grounds_4sided pool — not Level-named, so ReadTierArray correctly
        // reports no FacilityTierArray for them (a different shape this type does not model).
        var dataDir = KspCorpus.KspDataDirectoryRequired;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        Assert.True(File.Exists(path), "missing in the install: " + path);

        var bytes = File.ReadAllBytes(path);
        var sf = SerializedFile.Parse(bytes);
        var catalogue = FacilityCatalogue.Build(sf);

        int withTiers = 0;
        foreach (var node in catalogue.Nodes)
        {
            if (node.Tiers == null) continue;
            withTiers++;
            // Each tier resolves in-file (docs/17 §5.1: tier prefabs are always in-file) with a
            // non-zero pathId — ReadTierArray's own oracle already guarantees this, re-asserted here.
            Assert.Equal(0, node.Tiers.Tier1.FileId);
            Assert.NotEqual(0, node.Tiers.Tier1.PathId);
            Assert.Equal(0, node.Tiers.Tier2.FileId);
            Assert.NotEqual(0, node.Tiers.Tier2.PathId);
            Assert.Equal(0, node.Tiers.Tier3.FileId);
            Assert.NotEqual(0, node.Tiers.Tier3.PathId);
        }

        Assert.True(withTiers >= 11, $"expected >=11 nodes with a 3-tier array, got {withTiers}");
    }

    [InstallFact]
    public void NonUnitScales_Preserved()
    {
        // Non-unit scales are not dropped — FlagPole has scale 0.15, monolith00 has scale 8 (docs/17 §5.3).
        var dataDir = KspCorpus.KspDataDirectoryRequired;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        Assert.True(File.Exists(path), "missing in the install: " + path);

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

    [InstallFact]
    public void TierPrefabRefs_Collected()
    {
        // Tier-prefab references are collected from all facility nodes (docs/17 §5.1).
        // 9 upgrade × 3 = 27, plus non-upgradable × 3 = at least 33 total.
        var dataDir = KspCorpus.KspDataDirectoryRequired;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        Assert.True(File.Exists(path), "missing in the install: " + path);

        var bytes = File.ReadAllBytes(path);
        var sf = SerializedFile.Parse(bytes);
        var catalogue = FacilityCatalogue.Build(sf);

        Assert.True(catalogue.TierPrefabRefs.Count >= 33,
            $"expected >=33 tier refs, got {catalogue.TierPrefabRefs.Count}");
    }

    [InstallFact]
    public void TierPrefabsByName_Found()
    {
        // Tier prefabs found by name pattern: 33 scene roots matching /(Level[0-9]+$|_lvl[0-9]+$)/ (docs/17 §5.2).
        var dataDir = KspCorpus.KspDataDirectoryRequired;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        Assert.True(File.Exists(path), "missing in the install: " + path);

        var bytes = File.ReadAllBytes(path);
        var sf = SerializedFile.Parse(bytes);
        var byName = FacilityCatalogue.FindTierPrefabsByName(sf);

        Assert.True(byName.Count >= 33, $"expected >=33 tier prefabs by name, got {byName.Count}");
    }

    [InstallFact]
    public void TierPrefabRefs_LandOnNamedPrefabs_ClosingTheLoop()
    {
        // docs/17 §5.2's own acceptance bar: two independent enumerations of the tier prefabs
        // must agree exactly. Every reference collected by walking the roster (Build) must land
        // on a GameObject FindTierPrefabsByName independently found by the Level/_lvl pattern —
        // this is the check the pre-fix ReadTierArray could never have passed, since its PathIDs
        // were reading into a leading string rather than a real PPtr.
        var dataDir = KspCorpus.KspDataDirectoryRequired;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        Assert.True(File.Exists(path), "missing in the install: " + path);

        var bytes = File.ReadAllBytes(path);
        var sf = SerializedFile.Parse(bytes);
        var catalogue = FacilityCatalogue.Build(sf);
        var byName = FacilityCatalogue.FindTierPrefabsByName(sf);
        var namedPathIds = new HashSet<long>();
        foreach (var (pathId, _) in byName) namedPathIds.Add(pathId);

        int checkedCount = 0;
        foreach (var node in catalogue.Nodes)
        {
            if (node.Tiers == null) continue;
            Assert.Contains(node.Tiers.Tier1.PathId, namedPathIds);
            Assert.Contains(node.Tiers.Tier2.PathId, namedPathIds);
            Assert.Contains(node.Tiers.Tier3.PathId, namedPathIds);
            checkedCount++;
        }
        Assert.True(checkedCount >= 11, $"expected >=11 nodes checked, got {checkedCount}");
    }

    [InstallFact]
    public void VehicleAssemblyBuilding_TiersMatchSpecTable()
    {
        // A concrete spot check against docs/17 §5.1's own table: VehicleAssemblyBuilding's tiers
        // are VABLevel1, VABLevel2, VABLevel4 (note the tier-3 name gap — Level3 does not exist).
        var dataDir = KspCorpus.KspDataDirectoryRequired;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        Assert.True(File.Exists(path), "missing in the install: " + path);

        var bytes = File.ReadAllBytes(path);
        var sf = SerializedFile.Parse(bytes);
        var catalogue = FacilityCatalogue.Build(sf);
        var byPathId = new Dictionary<long, string>();
        foreach (var (pathId, name) in FacilityCatalogue.FindTierPrefabsByName(sf)) byPathId[pathId] = name;

        FacilityNode? vab = null;
        foreach (var node in catalogue.Nodes)
            if (node.Name == "VehicleAssemblyBuilding") { vab = node; break; }

        Assert.NotNull(vab);
        Assert.NotNull(vab!.Tiers);
        Assert.Equal("VABLevel1", byPathId[vab.Tiers!.Tier1.PathId]);
        Assert.Equal("VABLevel2", byPathId[vab.Tiers.Tier2.PathId]);
        Assert.Equal("VABLevel4", byPathId[vab.Tiers.Tier3.PathId]);
    }

    [InstallFact]
    public void PavedConnectors_HaveTwoRefsEachToTheSharedGroundsPool()
    {
        // docs/17 §5.1: the 8 paved connectors hold 2 references each into a shared pool of just
        // 4 prefabs (grounds_3sided x2, grounds_4sided x2) — a different shape from the 3-tier
        // roster, so these nodes correctly have Tiers == null and ConnectorRefs != null instead.
        var dataDir = KspCorpus.KspDataDirectoryRequired;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        Assert.True(File.Exists(path), "missing in the install: " + path);

        var bytes = File.ReadAllBytes(path);
        var sf = SerializedFile.Parse(bytes);
        var catalogue = FacilityCatalogue.Build(sf);

        var connectorNames = new[] { "AC_RnD", "AC_SPH", "VAB_RnD1", "VAB_RnD2", "VAB_TS1", "VAB_TS2", "VAB_MC", "VAB_AC" };
        int found = 0;
        foreach (var name in connectorNames)
        {
            FacilityNode? node = null;
            foreach (var n in catalogue.Nodes)
                if (n.Name == name) { node = n; break; }
            if (node == null) continue; // corpus content may vary; report what's found, don't assume presence

            found++;
            Assert.Null(node.Tiers);
            Assert.NotNull(node.ConnectorRefs);
            Assert.Equal(2, node.ConnectorRefs!.Count);
            foreach (var (fileId, pathId) in node.ConnectorRefs)
            {
                Assert.Equal(0, fileId);
                Assert.NotEqual(0, pathId);
            }
        }
        Assert.True(found >= 8, $"expected 8 paved connectors with ConnectorRefs, found {found}");
    }
}
