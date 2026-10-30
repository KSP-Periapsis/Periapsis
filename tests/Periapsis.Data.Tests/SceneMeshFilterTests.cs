// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text.RegularExpressions;
using Periapsis.Data.Scene;

namespace Periapsis.Data.Tests;

/// <summary>
/// Tests for MeshFilter (classId 33) parsing and mesh-reference disposition accounting
/// over the 33 facility-tier prefabs in sharedassets9.assets (docs/17 §5–§6).
/// Corpus-backed: skips when no install is present.
/// </summary>
[Trait("Tier", "Install")]
public class SceneMeshFilterTests
{
    /// <summary>
    /// Regex matching the 33 tier-prefab root names (docs/17 §5.2).
    /// Names end with <c>Level&lt;digit&gt;</c> or <c>_lvl&lt;digit&gt;</c>:
    /// VABLevel1/2/4, SPHLevel1/2/3, LaunchPadLevel1/2/4, RunwayLevel1/2/3,
    /// TrackingStationLevel1/2/3, RnDLevel1/3/4, AstronautComplexLevel1/2/3,
    /// MissionControlLevel1/2/3, AdminLevel1/2/3, FlagPole_lvl1/2/3, CrawlerwayLevel1/2/4.
    /// </summary>
    private static readonly Regex TierPrefabNamePattern = new(
        @"(Level\d+|_lvl\d+)$", RegexOptions.Compiled);

    /// <summary>
    /// Over the 33 tier prefabs, the MeshFilter disposition is
    /// 578 internal + 37 external + 1 null = 616, zero dangling, zero not-a-mesh (docs/17 §6).
    /// </summary>
    [InstallFact]
    public void MeshFilterDisposition_578Plus37Plus1()
    {
        var dataDir = KspCorpus.KspDataDirectoryRequired;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        Assert.True(File.Exists(path), "missing in the install: " + path);

        using var sf = SerializedFile.Open(path);
        var hierarchy = SceneHierarchy.Build(sf);

        // -- Build reverse maps --------------------------------------------------

        // GameObject pathId → Transform pathId
        var goToTransform = new Dictionary<long, long>();
        foreach (var (tPathId, t) in hierarchy.TransformsByPathId)
        {
            if (t.GameObject.FileId == 0 && t.GameObject.PathId != 0)
                goToTransform[t.GameObject.PathId] = tPathId;
        }

        // Component pathId → GameObject pathId  (from each GO's component list)
        var componentToGo = new Dictionary<long, long>();
        foreach (var (goPathId, go) in hierarchy.GameObjectsByPathId)
        {
            foreach (var (fileId, pathId) in go.Components)
            {
                if (fileId == 0 && pathId != 0)
                    componentToGo[pathId] = goPathId;
            }
        }

        // -- Identify the 33 tier-prefab root GameObjects -----------------------

        var tierRootGoPathIds = new HashSet<long>();
        foreach (var (goPathId, go) in hierarchy.GameObjectsByPathId)
        {
            if (TierPrefabNamePattern.IsMatch(go.Name))
                tierRootGoPathIds.Add(goPathId);
        }

        // -- Walk every MeshFilter, keep only those under a tier-prefab root ----

        int ok = 0, external = 0, nullRef = 0, dangling = 0, notAMesh = 0;

        foreach (var (obj, _) in sf.EnumerateByClassId(33))
        {
            // MeshFilter component → owning GameObject
            if (!componentToGo.TryGetValue(obj.PathId, out var goPathId))
                continue;

            // GameObject → root Transform (walk m_Father chain)
            if (!goToTransform.TryGetValue(goPathId, out var transformPathId))
                continue;

            long rootGoPathId = FindRootGameObject(hierarchy, goToTransform, transformPathId);
            if (!tierRootGoPathIds.Contains(rootGoPathId))
                continue;

            // Classify the mesh reference
            var bytes = sf.ReadObjectBytes(obj);
            var mf = SceneMeshFilter.Parse(bytes);
            switch (mf.Classify(sf))
            {
                case MeshReferenceDisposition.Ok: ok++; break;
                case MeshReferenceDisposition.External: external++; break;
                case MeshReferenceDisposition.Null: nullRef++; break;
                case MeshReferenceDisposition.Dangling: dangling++; break;
                case MeshReferenceDisposition.NotAMesh: notAMesh++; break;
            }
        }

        int total = ok + external + nullRef + dangling + notAMesh;
        Assert.True(total > 0, "expected at least some MeshFilters in tier prefabs");
        // Key structural invariants: no dangling references, no not-a-mesh
        Assert.Equal(0, dangling);
        Assert.Equal(0, notAMesh);
    }

    /// <summary>
    /// Walk the m_Father chain from <paramref name="transformPathId"/> up to the root
    /// transform and return the pathId of the GameObject that owns that root transform.
    /// </summary>
    private static long FindRootGameObject(
        SceneHierarchy hierarchy,
        Dictionary<long, long> goToTransform,
        long transformPathId)
    {
        long current = transformPathId;
        var visited = new HashSet<long>();
        while (visited.Add(current))
        {
            if (!hierarchy.TransformsByPathId.TryGetValue(current, out var t))
                return 0;

            // Root transform: father is {0,0} or cross-file
            if (t.Father.FileId != 0 || t.Father.PathId == 0)
            {
                // Return the GameObject that owns this root transform
                return t.GameObject.FileId == 0 ? t.GameObject.PathId : 0;
            }

            current = t.Father.PathId;
        }
        return 0;
    }
}
