// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Spawn-marker and MarkerAnchor discovery across the 33 tier prefabs (docs/17 §7.1).
/// Walks each tier prefab's Transform tree for descendants named <c>*_spawn</c> or <c>SpawnPoint</c>,
/// composes their offsets through the hierarchy (rotation and scale, not just translation),
/// and excludes the prefab root's own residual transform.
/// </summary>
public sealed class FacilitySpawnMarkers
{
    /// <summary>
    /// Spawn-marker or MarkerAnchor data for one tier prefab.
    /// </summary>
    public sealed class TierSpawnData
    {
        public string PrefabName { get; init; } = "";
        public long RootTransformPathId { get; init; }
        public IReadOnlyList<SpawnMarkerInfo> Markers { get; init; } = Array.Empty<SpawnMarkerInfo>();
        public bool HasMarkerAnchor { get; init; }
        public (long PathId, string Name)? MarkerAnchor { get; init; }
    }

    /// <summary>
    /// One spawn marker descendant with its offset in the prefab-root frame.
    /// </summary>
    public sealed class SpawnMarkerInfo
    {
        public string Name { get; init; } = "";
        public long TransformPathId { get; init; }

        /// <summary>
        /// Position relative to the prefab root, with the root's own residual transform excluded
        /// (rotation and scale composed through the hierarchy — docs/17 §7.1 table heading).
        /// </summary>
        public Vec3d RelativePosition { get; init; }

        /// <summary>Name of the marker's immediate parent Transform's GameObject (e.g. End09, End27).</summary>
        public string? ParentName { get; init; }
    }

    /// <summary>
    /// Walk every tier prefab and collect spawn markers and MarkerAnchor nodes (docs/17 §7.1).
    /// </summary>
    /// <param name="hierarchy">The scene hierarchy index.</param>
    /// <param name="tierPrefabGameObjectPathIds">
    /// GameObject pathIds of the 33 tier prefab roots, e.g. from
    /// <see cref="FacilityCatalogue.FindTierPrefabsByName"/>.
    /// </param>
    public static IReadOnlyList<TierSpawnData> FindAll(
        SceneHierarchy hierarchy,
        IReadOnlyList<(long PathId, string Name)> tierPrefabGameObjectPathIds)
    {
        if (hierarchy == null) return Array.Empty<TierSpawnData>();
        if (tierPrefabGameObjectPathIds == null) return Array.Empty<TierSpawnData>();

        // Map each tier-prefab GameObject pathId to its root Transform pathId.
        var rootTransformByGoPathId = new Dictionary<long, long>();
        foreach (var (tPathId, t) in hierarchy.TransformsByPathId)
        {
            if (t.Father.FileId != 0 || t.Father.PathId != 0) continue; // must be a scene root
            if (t.GameObject.FileId == 0)
            {
                foreach (var (goPathId, _) in tierPrefabGameObjectPathIds)
                {
                    if (t.GameObject.PathId == goPathId)
                        rootTransformByGoPathId[goPathId] = tPathId;
                }
            }
        }

        var result = new List<TierSpawnData>();

        foreach (var (goPathId, prefabName) in tierPrefabGameObjectPathIds)
        {
            if (!rootTransformByGoPathId.TryGetValue(goPathId, out var rootTransformPathId))
                continue;

            var descendants = CollectDescendants(hierarchy, rootTransformPathId);

            // ── Spawn markers: descendants named *_spawn or SpawnPoint ──
            var markers = new List<SpawnMarkerInfo>();
            foreach (var descPathId in descendants)
            {
                if (descPathId == rootTransformPathId) continue; // exclude the root itself

                if (!TryGetGameObjectName(hierarchy, descPathId, out var name))
                    continue;

                if (!IsSpawnMarkerName(name)) continue;

                var markerWorld = hierarchy.ComposeWorldTRS(descPathId);
                var rootWorld = hierarchy.ComposeWorldTRS(rootTransformPathId);
                var relative = ComputeRelativePosition(markerWorld, rootWorld);
                var parentName = FindMarkerParentName(hierarchy, descPathId);

                markers.Add(new SpawnMarkerInfo
                {
                    Name = name,
                    TransformPathId = descPathId,
                    RelativePosition = relative,
                    ParentName = parentName,
                });
            }

            // ── MarkerAnchor: a Transform-only child named MarkerAnchor ──
            var anchor = FindMarkerAnchor(hierarchy, descendants, rootTransformPathId);

            if (markers.Count > 0 || anchor != null)
            {
                result.Add(new TierSpawnData
                {
                    PrefabName = prefabName,
                    RootTransformPathId = rootTransformPathId,
                    Markers = markers,
                    HasMarkerAnchor = anchor != null,
                    MarkerAnchor = anchor,
                });
            }
        }

        return result;
    }

    #region Helpers

    private static bool IsSpawnMarkerName(string name)
    {
        if (name == "SpawnPoint") return true;
        return name.EndsWith("_spawn", StringComparison.Ordinal);
    }

    /// <summary>
    /// Compute the marker's position relative to the prefab root, excluding the root's
    /// own residual transform. Inverts the root's composed world TRS and applies it to
    /// the marker's world position: relative = rootScale⁻¹ * rootRot⁻¹ * (marker − root).
    /// </summary>
    private static Vec3d ComputeRelativePosition(
        (Vec3d Position, Quaterniond Rotation, Vec3d Scale) markerWorld,
        (Vec3d Position, Quaterniond Rotation, Vec3d Scale) rootWorld)
    {
        var delta = markerWorld.Position - rootWorld.Position;
        var unrotated = rootWorld.Rotation.Inverse * delta;
        var invScale = new Vec3d(
            Math.Abs(rootWorld.Scale.X) > 1e-30 ? 1.0 / rootWorld.Scale.X : 0,
            Math.Abs(rootWorld.Scale.Y) > 1e-30 ? 1.0 / rootWorld.Scale.Y : 0,
            Math.Abs(rootWorld.Scale.Z) > 1e-30 ? 1.0 / rootWorld.Scale.Z : 0);
        return unrotated * invScale;
    }

    private static bool TryGetGameObjectName(SceneHierarchy hierarchy, long transformPathId, out string name)
    {
        name = "";
        if (!hierarchy.TransformsByPathId.TryGetValue(transformPathId, out var t))
            return false;
        if (t.GameObject.FileId != 0)
            return false;
        if (!hierarchy.GameObjectsByPathId.TryGetValue(t.GameObject.PathId, out var go))
            return false;
        name = go.Name;
        return name.Length > 0;
    }

    /// <summary>
    /// Get the immediate parent Transform's GameObject name (for checking End09/End27).
    /// </summary>
    private static string? FindMarkerParentName(SceneHierarchy hierarchy, long markerTransformPathId)
    {
        if (!hierarchy.TransformsByPathId.TryGetValue(markerTransformPathId, out var t))
            return null;
        if (t.Father.FileId != 0 || t.Father.PathId == 0)
            return null;
        if (!hierarchy.TransformsByPathId.TryGetValue(t.Father.PathId, out var father))
            return null;
        if (father.GameObject.FileId != 0)
            return null;
        if (!hierarchy.GameObjectsByPathId.TryGetValue(father.GameObject.PathId, out var go))
            return null;
        return go.Name;
    }

    /// <summary>
    /// Find a descendant named MarkerAnchor (docs/17 §7.1). Present on 30 of 33 tiers,
    /// absent on the 3 Crawlerway tiers.
    /// </summary>
    private static (long PathId, string Name)? FindMarkerAnchor(
        SceneHierarchy hierarchy, List<long> descendants, long rootTransformPathId)
    {
        foreach (var descPathId in descendants)
        {
            if (descPathId == rootTransformPathId) continue;
            if (!TryGetGameObjectName(hierarchy, descPathId, out var name))
                continue;
            if (name == "MarkerAnchor")
                return (descPathId, name);
        }
        return null;
    }

    private static List<long> CollectDescendants(SceneHierarchy hierarchy, long rootPathId)
    {
        var result = new List<long>();
        var stack = new Stack<long>();
        stack.Push(rootPathId);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            result.Add(current);
            if (!hierarchy.TransformsByPathId.TryGetValue(current, out var t))
                continue;
            foreach (var (fileId, childPathId) in t.Children)
            {
                if (fileId == 0 && childPathId != 0)
                    stack.Push(childPathId);
            }
        }
        return result;
    }

    #endregion
}
