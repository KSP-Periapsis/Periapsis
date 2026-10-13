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
    /// Over the 33 tier prefabs, the raw corpus accounting is 578 internal + 37 external
    /// + 1 null = 616 MeshFilters (docs/17 §6). This extractor is a loader, so it applies
    /// §7.19.8's consequence — iterate renderers, not filters — and, per the current
    /// rendering milestone, excludes GOs named with "decal" (they draw opaque over the
    /// real terrain and z-fight). Plan 042 now also includes collider-only GOs (MeshFilter +
    /// MeshCollider, no MeshRenderer) flagged as collision, adding 9 filters beyond the
    /// rendered set: 566 internal + 34 external + 1 null = 601 total.
    /// </summary>
    [Fact]
    public void MeshFilterAccounting_566Plus34Plus1_Equals601()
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

        Assert.Equal(601, totalFilters);
        Assert.Equal(566, totalInternal);
        Assert.Equal(34, totalExternal);
        Assert.Equal(1, totalNull);
        Assert.Equal(0, totalDangling);
    }

    /// <summary>
    /// Across the 33 tier prefabs there are 330 distinct mesh names once "decal"-named GOs
    /// are excluded (docs/17 §6 corpus is 337). Plan 042 adds collider-only GOs, contributing
    /// one additional distinct mesh name beyond the 329 rendered set.
    /// </summary>
    [Fact]
    public void DistinctMeshNames_330()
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

        Assert.Equal(330, allNames.Count);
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

    /// <summary>
    /// Materials from SceneMeshRenderer.m_Materials are parsed and stored in
    /// FacilityModelResult.MaterialsByGoName. At least some tier prefabs yield materials
    /// (the VAB has a multi-material renderer with _MainTex / _BumpMap etc.).
    /// </summary>
    [Fact]
    public void MaterialsCollected_FromMeshRendererComponents()
    {
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;

        var (extractor, tierRootGoPathIds) = Setup(dataDir);
        if (extractor == null) return;

        int totalMaterials = 0;
        int gosWithMaterials = 0;

        foreach (var goPathId in tierRootGoPathIds)
        {
            var result = extractor.Extract(goPathId);
            Assert.NotNull(result.MaterialsByGoName);
            if (result.MaterialsByGoName.Count > 0)
                gosWithMaterials++;
            foreach (var (_, matArray) in result.MaterialsByGoName)
                totalMaterials += matArray.Length;
        }

        // The tier prefabs contain MeshRenderer components with real Material PPtrs.
        Assert.True(gosWithMaterials > 0, $"expected >0 GameObjects with materials, got {gosWithMaterials}");
        Assert.True(totalMaterials >= 5, $"expected >=5 total material entries, got {totalMaterials}");
    }

    /// <summary>
    /// Plan 218: materials keep the shader they name, as (file, path id), and a good share of them resolve to a Shader
    /// object in the install's player files (the ones the shader bundle packs). Reads the player files' object tables only.
    /// </summary>
    [Fact]
    public void MaterialShaderSources_ResolveToPlayerShaderObjects()
    {
        var dataDir = KspCorpus.KspDataDirectory;
        var root = KspCorpus.InstallRoot;
        if (dataDir == null || root == null) return;

        var (extractor, tierRootGoPathIds) = Setup(dataDir);
        if (extractor == null) return;

        var shaderObjects = new HashSet<(string, long)>();
        var identity = Periapsis.Data.Shaders.ShaderBundleBuilder.ReadPlayerShaderIdentity(root);
        foreach (var pf in identity.ShaderFiles)
        {
            var sf = Periapsis.Data.Shaders.SerializedFileReader.ReadMetadata(pf, Periapsis.Data.Shaders.CommonStringTable.Empty);
            foreach (var o in sf.Objects)
                if (sf.ClassOf(o) == Periapsis.Data.Shaders.ShaderBundleBuilder.ShaderClassId)
                    shaderObjects.Add((sf.Name.ToLowerInvariant(), o.PathId));
        }
        Assert.NotEmpty(shaderObjects);

        int total = 0, withSource = 0, inPlayerShaders = 0;
        foreach (var goPathId in tierRootGoPathIds)
        {
            foreach (var (_, mats) in extractor.Extract(goPathId).MaterialsByGoName)
            {
                foreach (var m in mats)
                {
                    total++;
                    if (m.ShaderSource is not { } src) continue;
                    withSource++;
                    if (shaderObjects.Contains((src.File.ToLowerInvariant(), src.PathId))) inPlayerShaders++;
                }
            }
        }
        Assert.True(total > 0);
        Assert.True(withSource > 0, $"no material resolved a shader source ({total} materials)");
        Assert.True(inPlayerShaders > 0, $"no material's shader is a player-file Shader object ({withSource} of {total} have a source)");
    }
}
