// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Periapsis.Data.Scene;
using Periapsis.Data.Model;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Result of parsing a tier prefab: the ObjectNode hierarchy plus any materials found on
    /// GameObject renderers within the prefab. Used by 036e to wire real facility materials.
    /// </summary>
    public sealed class ParsedTierPrefab
    {
        /// <summary>The tier prefab's pathId within sharedassets9.assets (fileId is always 0). Populated by <see cref="ExtractTierPrefab"/>; keys the prewarm template store.</summary>
        public long PrefabPathId { get; set; }

        public ObjectNode RootNode { get; set; } = null!;
        public IReadOnlyDictionary<string, SceneMaterialEntry[]> MaterialsByGoName { get; set; } =
            new Dictionary<string, SceneMaterialEntry[]>();

        /// <summary>
        /// Decoded texture references collected during extraction.
        /// Keyed by <see cref="FacilityModelExtractor.TextureRefKey"/> (fileId × 1000000 + pathId).
        /// Raw bytes are available for decode on main thread.
        /// </summary>
        public IReadOnlyDictionary<int, FacilityModelExtractor.TextureReference> TextureReferences { get; set; } =
            new Dictionary<int, FacilityModelExtractor.TextureReference>();
    }
    /// <summary>
    /// A pre-built, inert hierarchy for one structure unit (a tiered facility or a single connector
    /// piece), constructed during the LoadingScene's Facilities phase (037 fold-in). Kept inactive
    /// under the "KSC_FacilityTemplates" holder until <see cref="SpaceCenterController"/>'s hub
    /// attach takes it, reparents it under the site root and configures it. The pop-in-free fast
    /// path that 030/036d anticipated ("the site builds during the loading phase"); the progressive
    /// <see cref="FacilityDataLoader.ExtractTierPrefab"/> path remains the fallback whenever a
    /// template was not prewarmed (e.g. a non-default <c>facilityTier</c>).
    /// </summary>
    public sealed class StructureTemplate
    {
        public GameObject Root;
        public Color Tint;

        /// <summary>The tier prefab's own root name (a connector's scene-level GO name is the composite "<c>nodeName_pieceName</c>", formed at attach).</summary>
        public string PieceName;

        /// <summary>
        /// Connector pieces carry their own scene-root placement (docs/17 §5.1), which the hub
        /// needs at attach time even though the template was built at load. Tiered facilities are
        /// placed from the roster node's own transform instead, so this stays false for them.
        /// </summary>
        public bool HasOwnPlacement;
        public Vector3 PlacementPosition;
        public Quaternion PlacementRotation;
        public Vector3 PlacementScale;

        /// <summary>
        /// The ObjectNode tree extracted from the prefab (plan 042). Used by
        /// <c>SpaceCenterController.AttachFacilityTemplate</c> to build collision geometry
        /// on the FacilityCollision layer. Null for templates built before this field existed.
        /// </summary>
        public Periapsis.Data.Model.ObjectNode RootNode;
    }
    /// <summary>
    /// Loads the space-centre facility roster (docs/17 §5, plan 036c/036d) from the reference
    /// install's sharedassets9.assets — the same file <see cref="BodyHeightMapLoader"/> and
    /// <c>BodyCatalogue</c> read from. File-backed open (umbrella decision 2 in
    /// docs/plans/036-facility-geometry.md): the 552 MB container is never fully materialised here.
    /// </summary>
    public static class FacilityDataLoader
    {
        private static SerializedFile _sf;
        private static AssetWorkspace _workspace;
        private static string _dataDirectory;
        private static string _sharedAssetsPath;

        private static FacilityCatalogue _catalogue;
        private static IReadOnlyList<(long PathId, string Name)> _tierPrefabs;
        private static Dictionary<long, string> _tierPrefabNameByGoPathId;
        private static Dictionary<string, FacilitySpawnMarkers.TierSpawnData> _spawnDataByPrefabName;
        private static IReadOnlyList<SceneNamedLocation> _namedLocations;

        /// <summary>
        /// Pre-built structure templates (LoadingScene's Facilities phase), keyed by the tier
        /// prefab's pathId (fileId is always 0 for these — the same guard ExtractTierPrefab uses).
        /// Templates are never consumed: each site build instantiates copies (plan 183). A node whose prefab was not prewarmed
        /// falls back to <see cref="ExtractTierPrefab"/> unchanged, so a non-default facilityTier
        /// or a direct jump into flight keeps today's progressive build.
        /// </summary>
        private static readonly Dictionary<long, StructureTemplate> _structureTemplates = new();

        public static bool IsLoaded => _catalogue != null;

        /// <summary>The KSP_x64_Data directory, populated after <see cref="EnsureCatalog"/> succeeds.</summary>
        public static string DataDirectory => _dataDirectory ?? "";

        /// <summary>The facility roster. Null until <see cref="EnsureCatalog"/> succeeds.</summary>
        public static FacilityCatalogue Catalogue => _catalogue;

        /// <summary>
        /// Initialise the facility catalogue from a reference install root. Safe to call multiple
        /// times; subsequent calls are no-ops once loaded.
        /// </summary>
        public static void EnsureCatalog(string installRoot)
        {
            if (_catalogue != null) return;
            if (string.IsNullOrEmpty(installRoot)) return;

            _dataDirectory = Path.Combine(installRoot, "KSP_x64_Data");
            _sharedAssetsPath = Path.Combine(_dataDirectory, "sharedassets9.assets");
            if (!File.Exists(_sharedAssetsPath))
            {
                Debug.LogWarning($"[Periapsis] sharedassets9.assets not found at: {_sharedAssetsPath}");
                return;
            }

            try
            {
                _sf = SerializedFile.Open(_sharedAssetsPath);
                _workspace = new AssetWorkspace(_dataDirectory);

                _catalogue = FacilityCatalogue.Build(_sf);
                _tierPrefabs = FacilityCatalogue.FindTierPrefabsByName(_sf);

                _tierPrefabNameByGoPathId = new Dictionary<long, string>();
                foreach (var (pathId, name) in _tierPrefabs)
                    _tierPrefabNameByGoPathId[pathId] = name;

                var spawnData = FacilitySpawnMarkers.FindAll(SceneHierarchy.Build(_sf), _tierPrefabs);
                _spawnDataByPrefabName = new Dictionary<string, FacilitySpawnMarkers.TierSpawnData>();
                foreach (var d in spawnData)
                    _spawnDataByPrefabName[d.PrefabName] = d;

                _namedLocations = SceneNamedLocation.ReadAll(_sf);

                Debug.Log($"[Periapsis] Facility catalogue: {_catalogue.Nodes.Count} facility nodes, " +
                          $"{_tierPrefabs.Count} tier prefabs (expect 33), " +
                          $"{spawnData.Count} tier prefabs with spawn markers/anchors.");
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis] Failed to build facility catalogue: {ex.Message}");
                _catalogue = null;
            }
        }

        /// <summary>
        /// Extract a facility's tier-1 (or given) prefab into a neutral ObjectNode tree, decoding
        /// every referenced mesh and collecting materials from MeshRenderer components.
        /// Returns the full <see cref="ParsedTierPrefab"/> result including materials by GameObject name.
        /// </summary>
        public static ParsedTierPrefab ExtractTierPrefab((int FileId, long PathId) tierRef)
        {
            if (_sf == null) { Debug.LogWarning("[Periapsis] ExtractTierPrefab: _sf is null"); return new(); }
            if (tierRef.FileId != 0) { Debug.LogWarning($"[Periapsis] ExtractTierPrefab: cross-file tierRef (fileId={tierRef.FileId}) not supported"); return new(); }
            if (tierRef.PathId == 0) { Debug.LogWarning("[Periapsis] ExtractTierPrefab: tierRef.PathId == 0"); return new(); }

            var extractor = new FacilityModelExtractor(_dataDirectory, _sharedAssetsPath, _sf, _workspace);
            var result = extractor.Extract(tierRef.PathId);
            if (result.RootNode == null)
                Debug.LogWarning($"[Periapsis] ExtractTierPrefab: Extract(pathId={tierRef.PathId}) returned no RootNode " +
                                  $"(MeshFilterCount={result.MeshFilterCount}, Internal={result.InternalCount}, " +
                                  $"External={result.ExternalCount}, Null={result.NullCount}, Dangling={result.DanglingCount})");

            return new ParsedTierPrefab
            {
                PrefabPathId = tierRef.PathId,
                RootNode = result.RootNode,
                MaterialsByGoName = result.MaterialsByGoName,
                TextureReferences = result.TextureReferences,
            };
        }

        /// <summary>True when a pre-built structure template exists for the given prefab pathId.</summary>
        public static bool HasStructureTemplate(long prefabPathId)
        {
            return _structureTemplates.ContainsKey(prefabPathId);
        }

        /// <summary>Number of pre-built structure templates currently in the store (plan 183 diagnostics).</summary>
        public static int StructureTemplateCount => _structureTemplates.Count;

        /// <summary>Store a pre-built inert structure template (called by the LoadingScene's Facilities phase).</summary>
        public static void StoreStructureTemplate(long prefabPathId, StructureTemplate template)
        {
            if (template?.Root == null) return;
            _structureTemplates[prefabPathId] = template;
        }

        /// <summary>
        /// Instantiate a copy of the pre-built template for the given prefab pathId (plan 183). The
        /// stored original stays in the store, inactive, under the DontDestroyOnLoad holder, and is
        /// never parented into a scene, so every site build (each launch and hub return) can use it.
        /// The returned template carries the same metadata; its <see cref="StructureTemplate.Root"/> is
        /// a fresh, INACTIVE, unparented scene-root clone that the caller parents and activates
        /// (inactive so no Awake runs before placement). Returns null when the prefab was not
        /// prewarmed or its original was destroyed; the caller then falls back to
        /// <see cref="ExtractTierPrefab"/>.
        /// </summary>
        public static StructureTemplate InstantiateStructureTemplate(long prefabPathId)
        {
            if (!_structureTemplates.TryGetValue(prefabPathId, out var template)) return null;
            if (template.Root == null) return null;

            // Instantiate with no parent: the clone lands in the active scene's root and keeps the
            // original's inactive state (activeSelf is copied), so nothing runs until the caller
            // activates it.
            var clone = UnityEngine.Object.Instantiate(template.Root);
            clone.SetActive(false);
            return new StructureTemplate
            {
                Root = clone,
                Tint = template.Tint,
                PieceName = template.PieceName,
                HasOwnPlacement = template.HasOwnPlacement,
                PlacementPosition = template.PlacementPosition,
                PlacementRotation = template.PlacementRotation,
                PlacementScale = template.PlacementScale,
                RootNode = template.RootNode,
            };
        }

        /// <summary>
        /// The spawn-marker data for a facility's tier-1 prefab, keyed by the prefab's own name
        /// (e.g. "LaunchPadLevel1"), or null if that tier prefab carries no markers.
        /// </summary>
        public static FacilitySpawnMarkers.TierSpawnData FindSpawnData((int FileId, long PathId) tierRef)
        {
            if (_tierPrefabNameByGoPathId == null || tierRef.FileId != 0) return null;
            if (!_tierPrefabNameByGoPathId.TryGetValue(tierRef.PathId, out var name)) return null;
            return _spawnDataByPrefabName.TryGetValue(name, out var d) ? d : null;
        }

        /// <summary>
        /// A facility's spawn marker in space-centre-local metres: the facility node's own
        /// placement composed with the marker's offset inside its tier prefab (docs/17 §5.1 —
        /// "every Facility child is at the origin with identity rotation, so the frame composes
        /// trivially", and §7.2's worked composition for the pad).
        /// <para>
        /// This is the one place that composition lives, because two independent copies of it
        /// WILL drift: the y component is what pins the whole space centre to the terrain (the
        /// site is anchored so the pad's marker lands on the sim's pad position), so a caller that
        /// composes it slightly differently puts craft underground.
        /// </para>
        /// </summary>
        /// <param name="facilityNodeName">Roster node name, e.g. "LaunchPad" or "Runway".</param>
        /// <param name="tier">1-3; different tiers' markers sit at genuinely different offsets.</param>
        /// <param name="markerName">Marker name to match, e.g. "LaunchPad_spawn" or "SpawnPoint".</param>
        /// <param name="parentName">
        /// Optional marker parent to disambiguate — the runway carries two markers both named
        /// SpawnPoint, at opposite ends, whose parents are End09 and End27 (docs/17 §7.1).
        /// </param>
        public static bool TryGetSpawnMarkerSiteOffsetMetres(
            string facilityNodeName,
            int tier,
            string markerName,
            string parentName,
            out Vector3 offsetMetres)
        {
            offsetMetres = Vector3.zero;

            var catalogue = Catalogue;
            if (catalogue == null || string.IsNullOrEmpty(facilityNodeName)) return false;

            FacilityNode node = null;
            foreach (var n in catalogue.Nodes)
            {
                if (n.Name == facilityNodeName) { node = n; break; }
            }
            if (node?.Tiers == null) return false;

            var tierRef = tier switch
            {
                1 => node.Tiers.Tier1,
                2 => node.Tiers.Tier2,
                _ => node.Tiers.Tier3,
            };

            var spawnData = FindSpawnData(tierRef);
            if (spawnData == null) return false;

            FacilitySpawnMarkers.SpawnMarkerInfo marker = null;
            foreach (var m in spawnData.Markers)
            {
                if (!string.IsNullOrEmpty(markerName) && m.Name != markerName) continue;
                if (!string.IsNullOrEmpty(parentName) && m.ParentName != parentName) continue;
                marker = m;
                break;
            }
            if (marker == null) return false;

            var rel = marker.RelativePosition;
            var relUnity = new Vector3((float)rel.X, (float)rel.Y, (float)rel.Z);

            var nodeRotation = new Quaternion(
                node.LocalRotation.X, node.LocalRotation.Y,
                node.LocalRotation.Z, node.LocalRotation.W);
            var nodeScale = new Vector3(
                node.LocalScale.X, node.LocalScale.Y, node.LocalScale.Z);
            var nodePosition = new Vector3(
                node.LocalPosition.X, node.LocalPosition.Y, node.LocalPosition.Z);

            offsetMetres = nodePosition + nodeRotation * Vector3.Scale(relUnity, nodeScale);
            return true;
        }

        /// <summary>The display name for a facility's GameObject name, if a 6A102EB8 entry exists.</summary>
        public static string DisplayNameFor(string gameObjectName)
        {
            if (_namedLocations == null || string.IsNullOrEmpty(gameObjectName)) return null;
            foreach (var loc in _namedLocations)
                if (loc.GameObjectName == gameObjectName && !string.IsNullOrEmpty(loc.DisplayName))
                    return loc.DisplayName;
            return null;
        }
    }
}
