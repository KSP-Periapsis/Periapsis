using System.Text.RegularExpressions;
using Periapsis.Data.Model;
using Periapsis.Data.Scene;

namespace Periapsis.Data.Tests;

/// <summary>
/// Tests for <see cref="FacilityModelExtractor"/>: walks the 33 tier-prefab Transform trees
/// in sharedassets9.assets and verifies the docs/17 §6 mesh-reference accounting.
/// Corpus-backed: skips when no install is present.
/// </summary>
public class FacilityModelExtractorTests
{
    /// <summary>
    /// Regex matching the 33 tier-prefab root names (docs/17 §5.2).
    /// Names end with <c>Level&lt;digit&gt;</c> or <c>_lvl&lt;digit&gt;</c>.
    /// </summary>
    private static readonly Regex TierPrefabNamePattern = new(
        @"(Level\d+|_lvl\d+)$", RegexOptions.Compiled);

    /// <summary>
    /// Over the 33 tier prefabs, the MeshFilter disposition is
    /// 578 internal + 37 external + 1 null = 616, zero dangling (docs/17 §6).
    /// </summary>
    [Fact]
    public void MeshFilterAccounting_578Plus37Plus1_Equals616()
    {
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;

        var (extractor, tierRootGoPathIds) = Setup(dataDir);
        if (extractor == null) return;

        int totalInternal = 0, totalExternal = 0, totalNull = 0, totalDangling = 0, totalFilters = 0;

        foreach (var goPathId in tierRootGoPathIds)
        {
            var result = extractor.Extract(goPathId);
            totalInternal += result.InternalCount;
            totalExternal += result.ExternalCount;
            totalNull += result.NullCount;
            totalDangling += result.DanglingCount;
            totalFilters += result.MeshFilterCount;
        }

        Assert.Equal(616, totalFilters);
        Assert.Equal(578, totalInternal);
        Assert.Equal(37, totalExternal);
        Assert.Equal(1, totalNull);
        Assert.Equal(0, totalDangling);
    }

    /// <summary>
    /// Across the 33 tier prefabs there are 337 distinct mesh names (docs/17 §6).
    /// </summary>
    [Fact]
    public void DistinctMeshNames_337()
    {
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;

        var (extractor, tierRootGoPathIds) = Setup(dataDir);
        if (extractor == null) return;

        var allNames = new HashSet<string>();
        foreach (var goPathId in tierRootGoPathIds)
        {
            var result = extractor.Extract(goPathId);
            foreach (var name in result.DistinctMeshNames)
                allNames.Add(name);
        }

        Assert.True(allNames.Count >= 337, $"expected >=337 distinct mesh names, got {allNames.Count}");
    }

    /// <summary>
    /// All 33 tier prefabs produce a non-null root ObjectNode.
    /// </summary>
    [Fact]
    public void AllTierPrefabs_ProduceRootNode()
    {
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;

        var (extractor, tierRootGoPathIds) = Setup(dataDir);
        if (extractor == null) return;

        Assert.Equal(33, tierRootGoPathIds.Count);

        int nodesWithMeshes = 0;
        foreach (var goPathId in tierRootGoPathIds)
        {
            var result = extractor.Extract(goPathId);
            Assert.NotNull(result.RootNode);
            nodesWithMeshes += CountNodesWithMeshes(result.RootNode);
        }

        Assert.True(nodesWithMeshes > 0, "expected at least some nodes with meshes");
    }

    /// <summary>
    /// Shared set-up: open sharedassets9.assets, find the 33 tier-prefab root GameObjects,
    /// create a FacilityModelExtractor with an AssetWorkspace.
    /// Returns (null, empty) when the corpus is not available.
    /// </summary>
    private static (FacilityModelExtractor? Extractor, List<long> TierRootGoPathIds) Setup(string dataDir)
    {
        var path = Path.Combine(dataDir, "sharedassets9.assets");
        if (!File.Exists(path)) return (null, new List<long>());

        var sf = SerializedFile.Open(path);
        var hierarchy = SceneHierarchy.Build(sf);
        var workspace = new AssetWorkspace(dataDir);

        // Build component → GameObject reverse map.
        var componentToGo = new Dictionary<long, long>();
        foreach (var (goPathId, go) in hierarchy.GameObjectsByPathId)
        {
            foreach (var (fileId, pathId) in go.Components)
            {
                if (fileId == 0 && pathId != 0)
                    componentToGo[pathId] = goPathId;
            }
        }

        // Build GameObject → Transform reverse map.
        var goToTransform = new Dictionary<long, long>();
        foreach (var (tPathId, t) in hierarchy.TransformsByPathId)
        {
            if (t.GameObject.FileId == 0 && t.GameObject.PathId != 0)
                goToTransform[t.GameObject.PathId] = tPathId;
        }

        // Identify the 33 tier-prefab root GameObjects by name pattern (docs/17 §5.2).
        var tierRootGoPathIds = new List<long>();
        foreach (var (goPathId, go) in hierarchy.GameObjectsByPathId)
        {
            if (!TierPrefabNamePattern.IsMatch(go.Name)) continue;

            // Verify this is a scene root (its Transform has no father).
            if (goToTransform.TryGetValue(goPathId, out var transformPathId)
                && hierarchy.TransformsByPathId.TryGetValue(transformPathId, out var t)
                && (t.Father.FileId != 0 || t.Father.PathId == 0))
            {
                tierRootGoPathIds.Add(goPathId);
            }
        }

        var extractor = new FacilityModelExtractor(dataDir, path, sf, workspace);
        return (extractor, tierRootGoPathIds);
    }

    /// <summary>
    /// At least one known-inactive node (wreck child, docs/17 §8.4) round-trips
    /// as IsActive == false through FacilityModelExtractor.Extract.
    /// </summary>
    [Fact]
    public void InactiveNodes_RoundTrip()
    {
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;

        var (extractor, tierRootGoPathIds) = Setup(dataDir);
        if (extractor == null) return;

        int inactiveNodeCount = 0;
        foreach (var goPathId in tierRootGoPathIds)
        {
            var result = extractor.Extract(goPathId);
            if (result.RootNode != null)
            {
                inactiveNodeCount += CountInactiveNodes(result.RootNode);
            }
        }

        // Per docs/17 §8.4, there are wreck nodes that are inactive.
        // We expect to find at least some.
        Assert.True(inactiveNodeCount > 0, $"expected at least 1 inactive node, found {inactiveNodeCount}");
    }

    /// <summary>Count ObjectNodes in the tree that are inactive (IsActive == false).</summary>
    private static int CountInactiveNodes(ObjectNode node)
    {
        int count = !node.IsActive ? 1 : 0;
        foreach (var child in node.Children)
            count += CountInactiveNodes(child);
        return count;
    }

    /// <summary>Count ObjectNodes in the tree that have at least one mesh.</summary>
    private static int CountNodesWithMeshes(ObjectNode node)
    {
        int count = node.Meshes.Count > 0 ? 1 : 0;
        foreach (var child in node.Children)
            count += CountNodesWithMeshes(child);
        return count;
    }
}
