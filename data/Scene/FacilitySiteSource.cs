// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// The space-centre facility roster, its tier prefabs and spawn markers, opened from a reference install's
/// <c>sharedassets9.assets</c> (docs/17 §5-§7). The engine-free equivalent of the Unity head's <c>FacilityDataLoader</c>, for a
/// head that has no Unity-side loader (plan 262). File-backed: the 552 MB container is never fully read into memory.
/// </summary>
/// <remarks>
/// One extractor serves every call (its per-extraction state is reset on each one), so this type is not thread-safe: call it
/// from one thread at a time.
/// </remarks>
public sealed class FacilitySiteSource
{
    private readonly SerializedFile _file;
    private readonly FacilityModelExtractor _extractor;
    private readonly IReadOnlyList<(long PathId, string Name)> _tierPrefabs;
    private readonly Dictionary<long, string> _tierPrefabNameByGoPathId = new();
    private readonly Dictionary<string, FacilitySpawnMarkers.TierSpawnData> _spawnDataByPrefabName = new();

    /// <summary>The <c>KSP_x64_Data</c> directory (stream files and external assets resolve against it).</summary>
    public string DataDirectory { get; }

    /// <summary>The facility roster.</summary>
    public FacilityCatalogue Catalogue { get; }

    /// <summary>
    /// The plain props that hang directly under the space centre's scene object next to the roster's buildings (plan 591, docs/17 §5.3): the monolith (<c>monolith00</c>, at
    /// (320.407, 15.21554, 2088.94), scale 8). They are no roster node (no facility component), so the roster never drew them.
    /// </summary>
    public IReadOnlyList<SiteProp> Props { get; }

    /// <summary>A prop under the space centre's scene object: its object and its own transform in the site's axes.</summary>
    public sealed record SiteProp(
        string Name, (int FileId, long PathId) Ref, (float X, float Y, float Z) LocalPosition, SceneQuaternion LocalRotation, (float X, float Y, float Z) LocalScale);

    private static IReadOnlyList<SiteProp> FindProps(SceneHierarchy hierarchy)
    {
        var props = new List<SiteProp>();
        foreach (var (pathId, go) in hierarchy.FindGameObjectsByName(n => n == "monolith00"))
        {
            var t = hierarchy.GetTransformOfGameObject(pathId);
            if (t is null || t.Father.PathId == 0 || !hierarchy.TransformsByPathId.TryGetValue(t.Father.PathId, out var parent))
                continue;
            if (!hierarchy.GameObjectsByPathId.TryGetValue(parent.GameObject.PathId, out var parentGo) || parentGo.Name != "KSC")
                continue;
            props.Add(new SiteProp(go.Name, (0, pathId), t.LocalPosition, t.LocalRotation, t.LocalScale));
        }
        return props;
    }

    private FacilitySiteSource(string dataDirectory, string sharedAssetsPath, SerializedFile file)
    {
        DataDirectory = dataDirectory;
        _file = file;
        Catalogue = FacilityCatalogue.Build(file);
        _tierPrefabs = FacilityCatalogue.FindTierPrefabsByName(file);
        foreach (var (pathId, name) in _tierPrefabs)
            _tierPrefabNameByGoPathId[pathId] = name;
        var hierarchy = SceneHierarchy.Build(file);
        foreach (var data in FacilitySpawnMarkers.FindAll(hierarchy, _tierPrefabs))
            _spawnDataByPrefabName[data.PrefabName] = data;
        Props = FindProps(hierarchy);
        _extractor = new FacilityModelExtractor(dataDirectory, sharedAssetsPath, file, new AssetWorkspace(dataDirectory)) { IncludeSkin = true, IncludeAnimation = true };
    }

    /// <summary>
    /// Opens the install's facility data. Null when <c>KSP_x64_Data/sharedassets9.assets</c> is missing or holds no roster; a file
    /// that is there but does not parse throws.
    /// </summary>
    /// <param name="installRoot">The install root (the folder that holds <c>KSP_x64_Data</c>).</param>
    public static FacilitySiteSource? Open(string installRoot)
    {
        if (string.IsNullOrEmpty(installRoot))
            return null;
        var dataDirectory = Periapsis.Data.Content.InstallLayout.DataDirectory(installRoot);
        var path = Path.Combine(dataDirectory, "sharedassets9.assets");
        if (!File.Exists(path))
            return null;
        var source = new FacilitySiteSource(dataDirectory, path, SerializedFile.Open(path));
        return source.Catalogue.Nodes.Count == 0 ? null : source;
    }

    /// <summary>Extracts one tier prefab (or connector piece): its object tree, materials by object name and texture references.</summary>
    public FacilityModelResult Extract((int FileId, long PathId) prefabRef)
    {
        if (prefabRef.FileId != 0 || prefabRef.PathId == 0)
            throw new ArgumentException($"Prefab reference ({prefabRef.FileId}, {prefabRef.PathId}) is not in the roster file.", nameof(prefabRef));
        return _extractor.Extract(prefabRef.PathId);
    }

    /// <summary>The spawn markers of a tier prefab, or null when it carries none.</summary>
    public FacilitySpawnMarkers.TierSpawnData? FindSpawnData((int FileId, long PathId) tierRef)
    {
        if (tierRef.FileId != 0 || !_tierPrefabNameByGoPathId.TryGetValue(tierRef.PathId, out var name))
            return null;
        return _spawnDataByPrefabName.TryGetValue(name, out var data) ? data : null;
    }

    /// <summary>
    /// A facility's spawn marker in site-local metres at <paramref name="tier"/> (<see cref="FacilitySelection.SpawnMarkerSiteOffset"/>).
    /// </summary>
    /// <param name="facilityNodeName">Roster node name, for example <c>LaunchPad</c> or <c>Runway</c>.</param>
    /// <param name="tier">1 to 3: the tiers' markers sit at different offsets.</param>
    /// <param name="markerName">Marker name, for example <c>LaunchPad_spawn</c> or <c>SpawnPoint</c>; null or empty matches any.</param>
    /// <param name="parentName">Marker parent to tell the runway's two <c>SpawnPoint</c>s apart (<c>End09</c>, <c>End27</c>); null or empty matches any.</param>
    public bool TryGetSpawnMarkerSiteOffset(
        string facilityNodeName, int tier, string? markerName, string? parentName, out (float X, float Y, float Z) offset)
    {
        offset = default;
        FacilityNode? node = null;
        foreach (var candidate in Catalogue.Nodes)
        {
            if (candidate.Name == facilityNodeName)
            {
                node = candidate;
                break;
            }
        }
        if (node?.Tiers == null)
            return false;

        var data = FindSpawnData(FacilitySelection.ChosenTierRef(node, tier));
        if (data == null)
            return false;
        foreach (var marker in data.Markers)
        {
            if (!string.IsNullOrEmpty(markerName) && marker.Name != markerName)
                continue;
            if (!string.IsNullOrEmpty(parentName) && marker.ParentName != parentName)
                continue;
            var rel = marker.RelativePosition;
            offset = FacilitySelection.SpawnMarkerSiteOffset(node, (rel.X, rel.Y, rel.Z));
            return true;
        }
        return false;
    }
}
