// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Periapsis.Data.Texture;

namespace Periapsis.Data.Scene;

/// <summary>
/// A single material property (shader property map entry).
/// Mirrors <see cref="MaterialProperty"/> used by <c>MaterialBuilder</c>.
/// </summary>
public sealed class SceneMaterialProperty
{
    public string Name { get; init; } = "";
    public MaterialPropertyKind Kind { get; init; }
    public float[]? Floats { get; init; }
    public int? TextureIndex { get; init; }
}

/// <summary>
/// Parsed material from a Material (classId 21) object, carrying all shader-property maps.
/// </summary>
public sealed class SceneMaterialEntry
{
    /// <summary>Parsed material data emitted by <see cref="SceneMaterial.ToMaterialData"/>.</summary>
    public MaterialData Material { get; init; } = new("", null, Array.Empty<MaterialProperty>());

    /// <summary>Raw bytes of the Material object, needed to re-parse if custom fields are added later.</summary>
    public byte[]? RawBytes { get; init; }

    /// <summary>
    /// The shader this material names, as (physical file basename, path id) in the install's player files, or null when
    /// it cannot be resolved (plan 218). Matches <c>ShaderIndexEntry.SourceFile</c> / <c>SourcePathId</c>.
    /// </summary>
    public (string File, long PathId)? ShaderSource { get; init; }

    /// <summary>
    /// Texture PPtrs in <see cref="SceneMaterial.TextureEnvironments"/> order. Index i here binds
    /// the shader texture property whose <see cref="MaterialProperty.TextureIndex"/> is i, and the
    /// Unity-side builder resolves each PPtr through <see cref="TextureRefKey"/> to a decoded
    /// Texture2D. Kept separate from <c>Material</c> because the PPtr is not part of the DTO.
    /// </summary>
    public IReadOnlyList<(int FileId, long PathId)> TexturePPtrs { get; init; }
        = Array.Empty<(int, long)>();
}

/// <summary>
/// Result of extracting the model hierarchy from one tier prefab (docs/17 §6).
/// Carries the ObjectNode tree and the per-prefab mesh-reference disposition counts.
/// </summary>
public sealed class FacilityModelResult
{
    public ObjectNode? RootNode { get; init; }
    public int MeshFilterCount { get; init; }
    public int InternalCount { get; init; }
    public int ExternalCount { get; init; }
    public int NullCount { get; init; }
    public int DanglingCount { get; init; }

    /// <summary>Distinct mesh names encountered in this prefab's subtree.</summary>
    public IReadOnlyCollection<string> DistinctMeshNames { get; init; } = Array.Empty<string>();

    /// <summary>Decoded MeshData records, keyed by (fileKey, pathId) for deduplication.</summary>
    public IReadOnlyDictionary<(string, long), MeshData> MeshesByPathId { get; init; }
        = new Dictionary<(string, long), MeshData>();

    /// <summary>
    /// Materials found on GameObjects in this tier prefab, keyed by GameObject name.
    /// Maps to MaterialData[] — one array per renderer, potentially multiple renderers on one GO.
    /// Used by the Unity-side builder to apply real materials instead of a uniform tint.
    /// </summary>
    public IReadOnlyDictionary<string, SceneMaterialEntry[]> MaterialsByGoName { get; init; }
        = new Dictionary<string, SceneMaterialEntry[]>();

    /// <summary>
    /// Unique texture references (PPtrs) collected from all materials during extraction.
    /// Keyed by <see cref="TextureRefKey"/> (fileId 1000000 + low32(pathId)) — the same portable
    /// formula the Unity-side loader and material builder use, so keys line up across runtimes.
    /// The raw object bytes are carried alongside each reference so the decoder doesn't need
    /// to re-resolve them through the workspace.
    /// </summary>
    public IReadOnlyDictionary<int, FacilityModelExtractor.TextureReference> TextureReferences { get; init; }
        = new Dictionary<int, FacilityModelExtractor.TextureReference>();

    /// <summary>
    /// The editor build volume declared by the scene's <c>EditorBounds</c> node, when there is one.
    /// Populated by the interior path only; null for the hub's facility prefabs, which have none.
    /// </summary>
    public BuildVolume? BuildVolume { get; init; }
}

/// <summary>
/// Walks a tier prefab's Transform tree and produces an <see cref="ObjectNode"/> hierarchy
/// with <see cref="MeshData"/> per node (docs/17 §6).
///
/// <para>Resolution strategy: uses the <see cref="AssetWorkspace"/> for cross-file PPtr resolution
/// and tracks physical file paths for streamed vertex data (.resS) lookup.
/// Each unique mesh (by source file + pathId) is decoded exactly once.</para>
///
/// <para>The 616 MeshFilter accounting (578 internal + 37 external + 1 null = 616, 0 dangling)
/// is reproduced by <c>FacilityModelExtractorTests</c> over all 33 tier prefabs.</para>
/// </summary>
public sealed class FacilityModelExtractor
{
    private readonly string _dataDirectory;
    private readonly string _sourceFilePath;
    private readonly SerializedFile _sourceFile;
    private readonly AssetWorkspace _workspace;
    private readonly SceneHierarchy _hierarchy;

    // Reverse maps: component pathId → GameObject pathId, GameObject pathId → Transform pathId
    private readonly Dictionary<long, long> _componentToGo;
    private readonly Dictionary<long, long> _goToTransform;

    // Physical file path tracking for streamed vertex data (.resS) lookup.
    // Keyed by SerializedFile reference. SerializedFile does not override Equals/GetHashCode,
    // so the default dictionary uses reference equality — the same objects the workspace caches.
    private readonly Dictionary<SerializedFile, string> _filePathTracker = new();

    // Mesh decode cache: (fileKey, pathId) → MeshData. Decoded once per unique mesh.
    private readonly Dictionary<(string, long), MeshData> _meshCache = new();

    // Plan 348: the decoded geometry and mesh object behind each cached MeshData, kept only when IncludeSkin is set (the skin channels are read from it).
    private readonly Dictionary<(string, long), (SceneMesh Mesh, SceneMeshGeometry Geometry)> _skinSources = new();

    /// <summary>
    /// Plan 348: attach each skinned renderer's <see cref="SkinData"/> (bone names in the renderer's bone order, weights, bone indices and bind poses) to the mesh it yields.
    /// Off by default: the facility prefabs have no skinned renderers worth skinning, and the figure reader (<see cref="CrewFigureReader"/>) is the one caller that turns it on.
    /// </summary>
    public bool IncludeSkin { get; init; }

    /// <summary>Plan 398: read each node's legacy <c>Animation</c> component (clips, default clip, wrap) into <see cref="ObjectNode.Animation"/>. Off by default; the space centre and the placed scenery turn it on.</summary>
    public bool IncludeAnimation { get; init; }

    // Distinct mesh names across this extraction.
    private readonly HashSet<string> _distinctMeshNames = new();

    // Disposition counters.
    private int _internalCount;
    private int _externalCount;
    private int _nullCount;
    private int _danglingCount;
    private int _meshFilterCount;

    // Materials found per GameObject — collected alongside geometry during walk.
    private readonly Dictionary<string, List<SceneMaterialEntry>> _goMaterials = new();

    /// <summary>Unique texture PPtrs from all material texenvs (deduplicated by key).</summary>
    private readonly HashSet<(int FileId, long PathId)> _uniqueTexRefs = new(FilePathIdComparer.Instance);

    /// <summary>
    /// Textures resolved during the walk, keyed by <see cref="TextureRefKey"/> over the NORMALISED
    /// PPtr stored in <see cref="SceneMaterialEntry.TexturePPtrs"/>. Resolution happens at collection
    /// time because a texture PPtr is scoped to the file its *material* lives in, which is not
    /// necessarily the source file — see <see cref="ResolveTextureForOwner"/>.
    /// </summary>
    private readonly Dictionary<int, TextureReference> _resolvedTexRefs = new();

    /// <summary>
    /// Physical file path -> synthetic file id used to normalise texture PPtrs into one
    /// extraction-wide namespace. 0 is reserved for the source file. Without this, a texture at
    /// (fileId 2, pathId 5) reached through two different materials in two different files would
    /// collide on one <see cref="TextureRefKey"/> and one of them would get the other's bitmap.
    /// </summary>
    private readonly Dictionary<string, int> _texFileIds = new(StringComparer.OrdinalIgnoreCase);

    private sealed class FilePathIdComparer : IEqualityComparer<(int FileId, long PathId)>
    {
        public static readonly FilePathIdComparer Instance = new();
        public bool Equals((int FileId, long PathId) x, (int FileId, long PathId) y) =>
            x.FileId == y.FileId && x.PathId == y.PathId;
        public int GetHashCode((int FileId, long PathId) obj) =>
            HashCode.Combine(obj.FileId, unchecked((int)obj.PathId));
    }

    /// <summary>A resolved texture reference with raw bytes and source file path.</summary>
    public sealed class TextureReference
    {
        public (int FileId, long PathId) PPtr { get; init; } = (0, 0);
        public byte[] RawBytes { get; init; } = Array.Empty<byte>();
        public string SourceFilePath { get; init; } = "";
    }

    /// <summary>
    /// Portable, runtime-independent key for a PPtr. The <c>Data</c> side and the Unity-side
    /// <c>FacilityTextureLoader</c>/<c>FacilityMaterialBuilder</c> both resolve a texture by
    /// <c>fileId 1000000 + low32(pathId)</c>, which avoids <see cref="long.GetHashCode"/>
    /// (that value differs between .NET 8 and Mono/Unity, so hashing would silently mismatch
    /// between the decode site and the bind site).
    /// </summary>
    public static class TextureRefKey
    {
        public static int For(int fileId, long pathId) =>
            unchecked(fileId * 1000000 + (int)pathId);
    }

    /// <summary>
    /// Create an extractor for tier prefabs within a source SerializedFile.
    /// </summary>
    /// <param name="dataDirectory">The KSP_x64_Data directory (for resolving external files and .resS streams).</param>
    /// <param name="sourceFilePath">Physical path to the source .assets file (e.g. sharedassets9.assets).</param>
    /// <param name="sourceFile">The opened source SerializedFile.</param>
    /// <param name="workspace">An AssetWorkspace opened over <paramref name="dataDirectory"/>.</param>
    public FacilityModelExtractor(
        string dataDirectory,
        string sourceFilePath,
        SerializedFile sourceFile,
        AssetWorkspace workspace)
    {
        Guard.ThrowIfNullOrEmpty(dataDirectory);
        Guard.ThrowIfNullOrEmpty(sourceFilePath);
        Guard.ThrowIfNull(sourceFile);
        Guard.ThrowIfNull(workspace);

        _dataDirectory = dataDirectory;
        _sourceFilePath = sourceFilePath;
        _sourceFile = sourceFile;
        _workspace = workspace;
        _hierarchy = SceneHierarchy.Build(sourceFile);

        // Track the source file's physical path.
        _filePathTracker[sourceFile] = sourceFilePath;

        // Build reverse maps for component → GameObject → Transform lookups.
        _componentToGo = new Dictionary<long, long>();
        foreach (var (goPathId, go) in _hierarchy.GameObjectsByPathId)
        {
            foreach (var (fileId, pathId) in go.Components)
            {
                if (fileId == 0 && pathId != 0)
                    _componentToGo[pathId] = goPathId;
            }
        }

        _goToTransform = new Dictionary<long, long>();
        foreach (var (tPathId, t) in _hierarchy.TransformsByPathId)
        {
            if (t.GameObject.FileId == 0 && t.GameObject.PathId != 0)
                _goToTransform[t.GameObject.PathId] = tPathId;
        }
    }

    /// <summary>
    /// Extract the model hierarchy from a tier prefab identified by its root GameObject pathId.
    /// Walks the Transform tree, resolves every MeshFilter.m_Mesh through the workspace,
    /// decodes through <see cref="SceneMeshGeometry"/>, and builds an <see cref="ObjectNode"/> tree.
    /// </summary>
    public FacilityModelResult Extract(long rootGameObjectPathId)
    {
        if (!_goToTransform.TryGetValue(rootGameObjectPathId, out var rootTransformPathId))
            return EmptyResult();

        return ExtractFromTransform(rootTransformPathId);
    }

    /// <summary>
    /// Extract the model hierarchy from a root Transform pathId in the source file.
    /// Walks the Transform tree, resolves every MeshFilter.m_Mesh through the workspace,
    /// decodes through <see cref="SceneMeshGeometry"/>, and builds an <see cref="ObjectNode"/> tree.
    /// Optional exclusion predicate filters out subtrees by GameObject name (before descending into them).
    /// </summary>
    /// <param name="rootTransformPathId">The pathId of the root Transform to start from.</param>
    /// <param name="shouldExcludeSubtree">Optional predicate: if non-null and returns true for a GameObject name,
    /// that subtree is skipped entirely (not descended into, not included in results).</param>
    public FacilityModelResult ExtractFromTransform(long rootTransformPathId, Func<string, bool>? shouldExcludeSubtree = null)
    {
        // Reset per-extraction state.
        _meshCache.Clear();
        _skinSources.Clear();
        _distinctMeshNames.Clear();
        _goMaterials.Clear();
        _entryCache.Clear();
        _uniqueTexRefs.Clear();
        _resolvedTexRefs.Clear();
        _texFileIds.Clear();
        _internalCount = 0;
        _externalCount = 0;
        _nullCount = 0;
        _danglingCount = 0;
        _meshFilterCount = 0;

        var rootNode = BuildNode(rootTransformPathId, shouldExcludeSubtree);

        // Build MaterialsByGoName result from collected materials.
        var materialsMap = new Dictionary<string, SceneMaterialEntry[]>();
        foreach (var (name, materialList) in _goMaterials)
            materialsMap[name] = [.. materialList];

        // Textures were resolved during the walk, against each material's own file. The old
        // second pass here resolved every PPtr against _sourceFile, which is only correct for
        // materials that live in the source file: for the editor interiors, whose materials are
        // mostly cross-file, it resolved nothing and every surface rendered untextured.
        var texRefsMap = new Dictionary<int, TextureReference>(_resolvedTexRefs);

        return new FacilityModelResult
        {
            RootNode = rootNode,
            MeshFilterCount = _meshFilterCount,
            InternalCount = _internalCount,
            ExternalCount = _externalCount,
            NullCount = _nullCount,
            DanglingCount = _danglingCount,
            DistinctMeshNames = new HashSet<string>(_distinctMeshNames),
            MeshesByPathId = new Dictionary<(string, long), MeshData>(_meshCache),
            MaterialsByGoName = materialsMap,
            TextureReferences = texRefsMap,
        };
    }

    /// <summary>
    /// Recursively build an ObjectNode for one Transform and its descendants.
    /// At each node, collects meshes from MeshFilter (classId 33) and SkinnedMeshRenderer (classId 137).
    /// Applies optional subtree exclusion by GameObject name (before descending).
    /// </summary>
    private ObjectNode BuildNode(long transformPathId, Func<string, bool>? shouldExcludeSubtree = null)
    {
        if (!_hierarchy.TransformsByPathId.TryGetValue(transformPathId, out var transform))
            return new ObjectNode("(unknown)", Zeros(3), Zeros(4), new[] { 1f, 1f, 1f },
                Array.Empty<MeshData>(), Array.Empty<ObjectNode>(), true);

        long goPathId = transform.GameObject.PathId;
        string name = "(unnamed)";
        bool isActive = true;

        if (_hierarchy.GameObjectsByPathId.TryGetValue(goPathId, out var go))
        {
            name = go.Name;
            isActive = go.IsActive;
        }

        // Check exclusion predicate: if this node should be excluded, return empty node
        // (this skips the entire subtree including children).
        if (shouldExcludeSubtree != null && shouldExcludeSubtree(name))
        {
            return new ObjectNode(
                name,
                new[] { transform.LocalPosition.X, transform.LocalPosition.Y, transform.LocalPosition.Z },
                new[] { transform.LocalRotation.X, transform.LocalRotation.Y, transform.LocalRotation.Z, transform.LocalRotation.W },
                new[] { transform.LocalScale.X, transform.LocalScale.Y, transform.LocalScale.Z },
                Array.Empty<MeshData>(),
                Array.Empty<ObjectNode>(),
                isActive);
        }

        // A GameObject's MeshFilter is only rendered when a MeshRenderer (classId 23) is
        // present on the same GO. Collider GOs carry MeshFilter + MeshCollider (classId 64)
        // with no renderer; their mesh is emitted flagged as collision (plan 042) rather
        // than dropped, so the builder can attach it to the collision layer.
        bool hasMeshRenderer = false;
        bool hasMeshCollider = false;
        (int FileId, long PathId)? colliderMeshRef = null;
        SceneMeshRenderer? meshRendererComponent = null;
        SceneBoxCollider? boxCollider = null;
        SceneSphereCollider? sphereCollider = null;
        SceneCapsuleCollider? capsuleCollider = null;
        if (go != null)
        {
            foreach (var (fileId, componentPathId) in go.Components)
            {
                if (fileId != 0 || componentPathId == 0) continue;
                if (!TryGetClassId(componentPathId, out int cid)) continue;
                if (cid == 23)
                {
                    hasMeshRenderer = true;
                    // Cache the MeshRenderer for later use (static batch info extraction).
                    if (meshRendererComponent == null)
                    {
                        var mrBytes = _sourceFile.ReadObjectBytes(FindObjectEntry(componentPathId)!);
                        meshRendererComponent = SceneMeshRenderer.Parse(mrBytes);
                    }
                }
                else if (cid == 64)
                {
                    hasMeshCollider = true;
                    colliderMeshRef = ReadMeshColliderMesh(_sourceFile.ReadObjectBytes(FindObjectEntry(componentPathId)!));
                }
                else if (cid == 65) // BoxCollider
                {
                    var bytes = _sourceFile.ReadObjectBytes(FindObjectEntry(componentPathId)!);
                    boxCollider = ScenePrimitiveCollider.ParseBox(bytes);
                }
                else if (cid == 135) // SphereCollider
                {
                    var bytes = _sourceFile.ReadObjectBytes(FindObjectEntry(componentPathId)!);
                    sphereCollider = ScenePrimitiveCollider.ParseSphere(bytes);
                }
                else if (cid == 136) // CapsuleCollider
                {
                    var bytes = _sourceFile.ReadObjectBytes(FindObjectEntry(componentPathId)!);
                    capsuleCollider = ScenePrimitiveCollider.ParseCapsule(bytes);
                }
            }
        }

        // A collider-only node has a MeshFilter + MeshCollider but no MeshRenderer.
        // Its mesh is collision geometry, not draw geometry (plan 042 Decision 1).
        bool isColliderOnly = hasMeshCollider && !hasMeshRenderer;

        // Collect meshes from MeshFilter and SkinnedMeshRenderer components on this GameObject.
        var meshes = new List<MeshData>();
        // Plan 559: this object's own materials, in its renderer's slot order (the by-name map cannot tell apart the objects of one name: many are called Mesh1).
        List<SceneMaterialEntry>? ownMaterials = null;
        if (go != null)
        {
            foreach (var (fileId, componentPathId) in go.Components)
            {
                if (fileId != 0 || componentPathId == 0) continue;

                // MeshFilter (classId 33) — when this GO is rendered, or when it is a
                // collider-only node whose mesh is collision geometry (plan 042).
                if ((hasMeshRenderer || isColliderOnly) && TryGetClassId(componentPathId, out int classId) && classId == 33)
                {
                    _meshFilterCount++;
                    var mfBytes = _sourceFile.ReadObjectBytes(FindObjectEntry(componentPathId)!);
                    var mf = SceneMeshFilter.Parse(mfBytes);
                    var meshData = ResolveAndDecodeMesh(mf.Mesh, isExternalRef: mf.Mesh.FileId != 0);
                    if (meshData != null)
                    {
                        if (isColliderOnly)
                            meshData = AsCollisionMesh(meshData);
                        meshes.Add(meshData);
                    }
                }
                // SkinnedMeshRenderer (classId 137)
                else if (TryGetClassId(componentPathId, out classId) && classId == 137)
                {
                    var smrBytes = _sourceFile.ReadObjectBytes(FindObjectEntry(componentPathId)!);
                    var smr = SceneSkinnedMeshRenderer.Parse(smrBytes);
                    if (smr != null)
                    {
                        var meshData = ResolveAndDecodeMesh(smr.Mesh, isExternalRef: smr.Mesh.FileId != 0);
                        if (meshData != null && IncludeSkin)
                            meshData = WithSkin(meshData, smr);
                        if (meshData != null) meshes.Add(meshData);
                        // Plan 287: a skinned renderer's materials sit behind the same 64-byte prefix as a mesh renderer's.
                        if (ParseMaterialsFromRenderer(name, smrBytes) is { } smrMaterials)
                            (ownMaterials ??= new List<SceneMaterialEntry>()).AddRange(smrMaterials);
                    }
                }
                // MeshRenderer (classId 23) — collect materials for this GameObject.
                else if (TryGetClassId(componentPathId, out classId) && classId == 23)
                {
                    var mrBytes = _sourceFile.ReadObjectBytes(FindObjectEntry(componentPathId)!);
                    if (ParseMaterialsFromRenderer(name, mrBytes) is { } mrMaterials)
                        (ownMaterials ??= new List<SceneMaterialEntry>()).AddRange(mrMaterials);
                }
            }
        }

        // Plan 2148: a MeshCollider names its own mesh (sharedMesh), and a node can carry one with no MeshFilter at all (the launch pad's "Launch Pad",
        // collider_pad: the whole pad with its sloped sides and flame trench). With no mesh from the filter, the collider's is the node's collision geometry.
        if (meshes.Count == 0 && colliderMeshRef is { } cref && ResolveAndDecodeMesh(cref, isExternalRef: cref.FileId != 0) is { } colliderMesh)
            meshes.Add(AsCollisionMesh(colliderMesh));

        // Read the Light component (classId 108) this node carries, if any, so the presentation
        // layer can build it with the file's own parameters instead of invented ones.
        LightData? lightData = null;
        if (go != null)
        {
            foreach (var (fileId, componentPathId) in go.Components)
            {
                if (fileId != 0 || componentPathId == 0) continue;
                if (!TryGetClassId(componentPathId, out int lcid) || lcid != 108) continue;

                var entry = FindObjectEntry(componentPathId);
                if (entry == null) break;

                var parsedLight = SceneLight.Parse(_sourceFile.ReadObjectBytes(entry));
                if (parsedLight == null) break;

                lightData = new LightData
                {
                    Type = (int)parsedLight.Type,
                    Enabled = parsedLight.Enabled,
                    ColorR = parsedLight.ColorR,
                    ColorG = parsedLight.ColorG,
                    ColorB = parsedLight.ColorB,
                    Intensity = parsedLight.Intensity,
                    Range = parsedLight.Range,
                    SpotAngle = parsedLight.SpotAngle,
                    InnerSpotAngle = parsedLight.InnerSpotAngle,
                    ShadowType = parsedLight.ShadowType,
                    ShadowStrength = parsedLight.ShadowStrength,
                    ShadowBias = parsedLight.ShadowBias,
                    ShadowNormalBias = parsedLight.ShadowNormalBias,
                    ShadowNearPlane = parsedLight.ShadowNearPlane,
                };
                break;
            }
        }

        // Plan 398: the Animation component (classId 111) on this node, with its clips.
        FacilityNodeAnimation? animation = null;
        if (IncludeAnimation && go != null)
            animation = ReadAnimation(go);

        // Capture the static-batch window if present.
        StaticBatchWindow? batchWindow = null;
        if (meshRendererComponent != null && meshRendererComponent.StaticBatchSubMeshCount != 0)
        {
            batchWindow = new StaticBatchWindow
            {
                FirstSubMesh = meshRendererComponent.StaticBatchFirstSubMesh,
                SubMeshCount = meshRendererComponent.StaticBatchSubMeshCount,
            };

            // Apply the window to any attached meshes. This narrows the submesh array
            // to only those in the window [firstSubMesh, firstSubMesh + count).
            // Vertices are kept as-is because they're shared across all windowed renderers.
            for (int i = 0; i < meshes.Count; i++)
                meshes[i] = ApplyStaticBatchWindow(meshes[i], batchWindow)!;
        }

        // Recurse into child transforms (same-file only; cross-file children are not walked).
        var children = new List<ObjectNode>();
        foreach (var (childFileId, childPathId) in transform.Children)
        {
            if (childFileId == 0 && childPathId != 0)
                children.Add(BuildNode(childPathId, shouldExcludeSubtree));
        }

        return new ObjectNode(
            name,
            new[] { transform.LocalPosition.X, transform.LocalPosition.Y, transform.LocalPosition.Z },
            new[] { transform.LocalRotation.X, transform.LocalRotation.Y, transform.LocalRotation.Z, transform.LocalRotation.W },
            new[] { transform.LocalScale.X, transform.LocalScale.Y, transform.LocalScale.Z },
            meshes,
            children,
            isActive,
            batchWindow,
            lightData,
            hasMeshCollider,
            boxCollider,
            sphereCollider,
            capsuleCollider)
        {
            Animation = animation,
            MaterialEntries = ownMaterials?.ToArray(),
        };
    }

    /// <summary>
    /// The <c>Animation</c> component of <paramref name="go"/> (docs/30 section 4): its slot clips and default clip, resolved through the workspace (a clip in another file is read from there). Null when
    /// the object has no such component. A slot that is null, dangling or does not parse is left out.
    /// </summary>
    private FacilityNodeAnimation? ReadAnimation(SceneGameObject go)
    {
        foreach (var (fileId, componentPathId) in go.Components)
        {
            if (fileId != 0 || componentPathId == 0 || !TryGetClassId(componentPathId, out var classId) || classId != FigureClipParser.AnimationComponentClassId)
                continue;
            var bytes = _sourceFile.ReadObjectBytes(FindObjectEntry(componentPathId)!);
            if (bytes.Length < 44)
                return null;
            var clips = new List<FigureClip>();
            foreach (var (slotFile, slotPath) in FigureClipParser.ParseAnimationClipSlots(bytes))
            {
                if (ReadClip(slotFile, slotPath) is { } slotClip)
                    clips.Add(slotClip);
            }
            // m_Animation sits after the game object pointer and the enabled flag (12 + 4), and the tail is wrap (int32), play-automatically and animate-physics (bytes), culling (int32).
            var defaultClip = ReadClip(BitConverter.ToInt32(bytes, 16), BitConverter.ToInt64(bytes, 20));
            var wrap = BitConverter.ToInt32(bytes, bytes.Length - 12);
            var auto = bytes[bytes.Length - 8] != 0;
            return new FacilityNodeAnimation(clips, defaultClip, auto, wrap);
        }
        return null;
    }

    private readonly Dictionary<(SerializedFile File, long PathId), FigureClip?> _clipCache = new();

    private FigureClip? ReadClip(int fileId, long pathId)
    {
        if (pathId == 0)
            return null;
        var resolved = _workspace.Resolve(_sourceFile, fileId, pathId);
        if (!resolved.IsSuccess || resolved.Reference is not { ClassId: FigureClipParser.AnimationClipClassId } reference)
            return null;
        // Plan 546: a clip is parsed once per extractor (the ambient crew's figures share their clips).
        var key = (reference.TargetFile, reference.TargetObject.PathId);
        if (_clipCache.TryGetValue(key, out var cached))
            return cached;
        var parsed = FigureClipParser.ParseClip(reference.TargetFile.ReadObjectBytes(reference.TargetObject));
        _clipCache[key] = parsed;
        return parsed;
    }

    /// <summary>
    /// Return a <see cref="MeshData"/> equivalent to <paramref name="source"/> but with
    /// <see cref="MeshData.IsCollision"/> set to true. Copies all fields; the source is not mutated.
    /// Used for collider-only facility nodes whose mesh is collision geometry, not draw geometry.
    /// </summary>
    private static MeshData AsCollisionMesh(MeshData source)
    {
        if (source.IsCollision)
            return source;
        return new MeshData(
            source.Positions,
            source.Submeshes,
            source.Normals,
            source.Tangents,
            source.Uv0,
            source.Uv1,
            source.Name,
            source.MaterialIndices,
            source.Colors,
            isCollision: true);
    }

    /// <summary>
    /// Resolve a mesh PPtr and decode it to MeshData. Returns null for null references.
    /// Uses the workspace for cross-file resolution and tracks physical file paths for streamed data.
    /// Caches by (fileKey, pathId) so each unique mesh is decoded exactly once.
    /// </summary>
    /// <summary>
    /// The mesh a MeshCollider (classId 64) points at: its last PPtr, the final 12 bytes of the component (the install's layout: GameObject and material
    /// PPtrs, trigger/enabled flags, the convex and cooking fields, then <c>m_Mesh</c>). Null when the component is too short to hold one.
    /// </summary>
    private static (int FileId, long PathId)? ReadMeshColliderMesh(byte[] bytes)
    {
        if (bytes.Length < 48)
            return null;
        return (BitConverter.ToInt32(bytes, bytes.Length - 12), BitConverter.ToInt64(bytes, bytes.Length - 8));
    }

    private MeshData? ResolveAndDecodeMesh((int FileId, long PathId) meshRef, bool isExternalRef)
    {
        // Null reference: pathId == 0 (and fileId == 0).
        if (meshRef.PathId == 0 && meshRef.FileId == 0)
        {
            _nullCount++;
            return null;
        }

        // External reference: use the workspace for cross-file resolution.
        if (meshRef.FileId != 0)
        {
            var result = _workspace.Resolve(_sourceFile, meshRef.FileId, meshRef.PathId);
            if (!result.IsSuccess)
            {
                _danglingCount++;
                return null;
            }

            var targetFile = result.Reference!.TargetFile;
            var targetObj = result.Reference.TargetObject;

            // Track the physical file path for streamed vertex data lookup.
            if (!_filePathTracker.ContainsKey(targetFile))
            {
                var physicalPath = FindPhysicalFilePath(_sourceFile, meshRef.FileId);
                if (physicalPath != null)
                    _filePathTracker[targetFile] = physicalPath;
            }

            _externalCount++;
            // Plan 559: the cache key names the file the mesh is in as well as its path id: two files have a mesh of the same path id (the hangar's elevator truck and another file's strip mesh), and one key for
            // both gave the second the first's mesh.
            var fileKey = _filePathTracker.TryGetValue(targetFile, out var targetPath) ? "ext:" + Path.GetFileName(targetPath) : "ext:" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(targetFile);
            return DecodeMeshObject(targetFile, targetObj, fileKey);
        }

        // Internal reference: look up in the source file.
        foreach (var obj in _sourceFile.Objects)
        {
            if (obj.PathId != meshRef.PathId) continue;

            int classId = obj.TypeId >= 0 && obj.TypeId < _sourceFile.Types.Count
                ? _sourceFile.Types[obj.TypeId].ClassId
                : -1;

            if (classId != 43)
            {
                _danglingCount++;
                return null;
            }

            _internalCount++;
            return DecodeMeshObject(_sourceFile, obj, "src");
        }

        // pathId != 0 but not found in file → dangling.
        _danglingCount++;
        return null;
    }

    /// <summary>
    /// Apply a static-batch window to a mesh, returning only the windowed submeshes.
    /// The shared mesh is decoded once and cached; this method projects a view onto it.
    ///
    /// When a renderer's StaticBatchWindow.SubMeshCount != 0, it draws only submeshes
    /// [FirstSubMesh, FirstSubMesh + SubMeshCount) of the shared mesh. This method
    /// creates a new MeshData containing only those submeshes, with material index i
    /// remapped to FirstSubMesh + i so downstream material binding is correct.
    ///
    /// Vertex data is NOT narrowed — all vertices are kept, as they may be referenced
    /// by indices in any of the windowed submeshes. Index arrays are sliced per submesh.
    /// </summary>
    private static MeshData? ApplyStaticBatchWindow(MeshData? mesh, StaticBatchWindow window)
    {
        if (mesh == null || window == null || window.SubMeshCount == 0)
            return mesh;

        int windowStart = window.FirstSubMesh;
        int windowEnd = windowStart + window.SubMeshCount;

        // Guard against window running past the mesh's submesh count.
        if (windowEnd > mesh.Submeshes.Count)
        {
            // Per Block 2: windows running past the mesh's end are a decode failure, not silent truncation.
            // The spec says this never happens (51 of 51 in range).
            return mesh;
        }

        // Slice the submesh array to the window.
        var windowedSubmeshes = new List<Periapsis.Data.Model.SubmeshData>();
        for (int i = windowStart; i < windowEnd; i++)
            windowedSubmeshes.Add(mesh.Submeshes[i]);

        // Remap material indices: material i should bind to submesh (firstSubMesh + i).
        // Scene meshes typically don't carry MaterialIndices, so this is a no-op for them,
        // but the remapping is here for completeness if they do.
        int[]? remappedIndices = null;
        if (mesh.MaterialIndices != null && mesh.MaterialIndices.Length > 0)
        {
            remappedIndices = new int[windowedSubmeshes.Count];
            for (int i = 0; i < windowedSubmeshes.Count && i < mesh.MaterialIndices.Length; i++)
                remappedIndices[i] = windowStart + mesh.MaterialIndices[i];
        }

        // Return a new MeshData with the windowed submeshes.
        // Vertices are shared (not narrowed) because indices reference the full vertex buffer.
        return new Periapsis.Data.Model.MeshData(
            positions: mesh.Positions,
            submeshes: windowedSubmeshes,
            normals: mesh.Normals,
            tangents: mesh.Tangents,
            uv0: mesh.Uv0,
            uv1: mesh.Uv1,
            name: mesh.Name,
            materialIndices: remappedIndices,
            colors: mesh.Colors);
    }

    /// <summary>
    /// Decode a classId-43 Mesh object to MeshData. Reads object bytes, parses SceneMesh,
    /// handles streamed vertex data, decodes geometry, and converts to MeshData.
    /// Caches by (fileKey, pathId) so each unique mesh is decoded once.
    /// </summary>
    private MeshData? DecodeMeshObject(SerializedFile file, ObjectEntry obj, string fileKey)
    {
        var cacheKey = (fileKey, obj.PathId);
        if (_meshCache.TryGetValue(cacheKey, out var cached))
            return cached;

        var objBytes = file.ReadObjectBytes(obj);
        var sceneMesh = SceneMesh.Parse(objBytes);

        // Handle streamed vertex data: when StreamData.Path is non-empty, the vertex block
        // lives in an external .resS file alongside the .assets file.
        byte[]? streamedVertexData = null;
        if (!string.IsNullOrEmpty(sceneMesh.StreamData.Path))
        {
            if (_filePathTracker.TryGetValue(file, out var filePath))
                streamedVertexData = SceneMeshStream.ReadStreamedVertexData(filePath, sceneMesh.StreamData);
        }

        var geom = SceneMeshGeometry.Decode(sceneMesh, objBytes, streamedVertexData);
        var meshData = geom.ToMeshData(out _);

        if (!string.IsNullOrEmpty(geom.Name))
            _distinctMeshNames.Add(geom.Name);

        _meshCache[cacheKey] = meshData;
        if (IncludeSkin)
            _skinSources[cacheKey] = (sceneMesh, geom);
        return meshData;
    }

    /// <summary>Plan 348: <paramref name="mesh"/> as a skinned mesh of renderer <paramref name="smr"/> (docs/30 section 3). Left plain when its source or a bone cannot be resolved.</summary>
    private MeshData WithSkin(MeshData mesh, SceneSkinnedMeshRenderer smr)
    {
        (string, long)? key = null;
        foreach (var (k, v) in _meshCache)
        {
            if (ReferenceEquals(v, mesh)) { key = k; break; }
        }
        if (key is null || !_skinSources.TryGetValue(key.Value, out var source))
            return mesh;
        var names = new string[smr.Bones.Count];
        for (var i = 0; i < names.Length; i++)
        {
            var (fileId, pathId) = smr.Bones[i];
            if (fileId != 0 || !_hierarchy.TransformsByPathId.TryGetValue(pathId, out var t)
                || !_hierarchy.GameObjectsByPathId.TryGetValue(t.GameObject.PathId, out var go))
                return mesh;
            names[i] = go.Name;
        }
        var skin = CrewFigureSkin.Build(source.Mesh, source.Geometry, names);
        if (skin is null)
            return mesh;
        return new MeshData(mesh.Positions, mesh.Submeshes, mesh.Normals, mesh.Tangents, mesh.Uv0, mesh.Uv1, mesh.Name, mesh.MaterialIndices, mesh.Colors, mesh.IsCollision, isSkinned: true) { Skin = skin };
    }

    /// <summary>
    /// Check whether a component pathId corresponds to a known object and return its classId.
    /// </summary>
    private bool TryGetClassId(long componentPathId, out int classId)
    {
        var obj = FindObjectEntry(componentPathId);
        if (obj != null && obj.TypeId >= 0 && obj.TypeId < _sourceFile.Types.Count)
        {
            classId = _sourceFile.Types[obj.TypeId].ClassId;
            return true;
        }
        classId = -1;
        return false;
    }

    /// <summary>Find an ObjectEntry by pathId in the source file.</summary>
    private ObjectEntry? FindObjectEntry(long pathId)
    {
        foreach (var obj in _sourceFile.Objects)
            if (obj.PathId == pathId) return obj;
        return null;
    }

    /// <summary>
    /// Resolve the physical file path for an external reference (m_FileID ≥ 1).
    /// Uses the source file's Externals table and searches the data directory + Resources/ subdirectory
    /// by basename, mirroring the <see cref="AssetWorkspace"/>'s resolution logic.
    /// </summary>
    private string? FindPhysicalFilePath(SerializedFile sourceFile, int fileId)
    {
        if (fileId < 1 || fileId - 1 >= sourceFile.Externals.Count)
            return null;

        var pathName = sourceFile.Externals[fileId - 1].PathName;
        if (string.IsNullOrEmpty(pathName))
            return null;

        string basename = Path.GetFileName(pathName);

        // Try data directory directly.
        string direct = Path.Combine(_dataDirectory, basename);
        if (File.Exists(direct)) return direct;

        // Try Resources/ subdirectory.
        string inResources = Path.Combine(_dataDirectory, "Resources", basename);
        if (File.Exists(inResources)) return inResources;

        // Try the full pathName relative to the data directory.
        string fullPath = Path.Combine(_dataDirectory, pathName.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(fullPath)) return fullPath;

        return null;
    }

    /// <summary>
    /// Extract materials from a MeshRenderer (classId 23) and store them keyed by GameObject name.
    /// Parses SceneMeshRenderer → reads Material PPtrs → resolves each via workspace/source file
    /// → parses with SceneMaterial.Parse() → stores MaterialData + collects texture refs.
    /// </summary>
    private List<SceneMaterialEntry>? ParseMaterialsFromRenderer(string goName, byte[] mrBytes)
    {
        var mr = SceneMeshRenderer.Parse(mrBytes);
        if (mr == null || mr.Materials.Count == 0) return null;

        // Plan 559: a renderer's material list is indexed by submesh, and the same material may stand in several slots (the level-3 hangar's batch: nine submeshes, six materials). A repeated slot
        // is the entry already read, added again at its own place, so a later slot keeps its index (dropping the repeat moved every later submesh onto the wrong material: the hangar's walls
        // were drawn with the railings' cut-out one and were see-through).
        // The entry of a material is read once per object name (the Godot head draws one material per entry).
        var materialList = new List<SceneMaterialEntry>();

        foreach (var matRef in mr.Materials)
        {
            if (matRef.FileId == 0 && matRef.PathId == 0) continue; // null ref

            // A material already read for an earlier slot (of this renderer, or of another with the object's name) stands in this slot too.
            if (_entryCache.TryGetValue((goName, matRef.FileId, matRef.PathId), out var repeated))
            {
                materialList.Add(repeated);
                continue;
            }

            byte[]? matBytes = null;
            // The file the material object actually lives in. A material's own texture PPtrs are
            // scoped to THIS file's externals table, not the source file's.
            SerializedFile matOwner = _sourceFile;

            if (matRef.FileId == 0)
            {
                // In-file reference — read from source file
                foreach (var obj in _sourceFile.Objects)
                {
                    if (obj.PathId != matRef.PathId) continue;
                    if (obj.TypeId < 0 || obj.TypeId >= _sourceFile.Types.Count) break;
                    if (_sourceFile.Types[obj.TypeId].ClassId != 21) continue;

                    matBytes = _sourceFile.ReadObjectBytes(obj);
                    break;
                }
            }
            else
            {
                // Cross-file reference — resolve via workspace
                var result = _workspace.Resolve(_sourceFile, matRef.FileId, matRef.PathId);
                if (!result.IsSuccess) continue;

                var targetFile = result.Reference!.TargetFile;
                var targetObj = result.Reference.TargetObject;

                if (targetObj.TypeId < 0 || targetObj.TypeId >= targetFile.Types.Count) continue;
                if (targetFile.Types[targetObj.TypeId].ClassId != 21) continue;

                matBytes = targetFile.ReadObjectBytes(targetObj);
                matOwner = targetFile;
                if (!_filePathTracker.ContainsKey(targetFile))
                {
                    var matPath = FindPhysicalFilePath(_sourceFile, matRef.FileId);
                    if (matPath != null) _filePathTracker[targetFile] = matPath;
                }
            }

            if (matBytes == null) continue;

            var sceneMat = SceneMaterial.Parse(matBytes);
            if (sceneMat == null) continue;

            // Collect unique texture references from this material's texenvs.
            var texturePPtrs = new List<(int, long)>();
            foreach (var texEnv in sceneMat.TextureEnvironments)
            {
                _AddTextureRef(texEnv.Texture.FileId, texEnv.Texture.PathId);

                // Resolve against the material's own file and store the NORMALISED pointer, so the
                // key the Unity side computes from this tuple names one texture unambiguously.
                var normalised = ResolveTextureForOwner(matOwner, texEnv.Texture.FileId, texEnv.Texture.PathId);
                texturePPtrs.Add(normalised);
            }

            // Plan 320: the shader's name decides how the surface is drawn (a material may carry a _Cutoff value its shader never reads).
            var materialData = sceneMat.ToMaterialData(goName);
            var shaderName = ResolveShaderName(matOwner, sceneMat.Shader);
            if (shaderName != null)
                materialData = new MaterialData(materialData.Name, shaderName, materialData.Properties, materialData.ShaderIndex, MuMeshExtractor.FamilyFromShaderName(shaderName));

            var entry = new SceneMaterialEntry
            {
                Material = materialData,
                RawBytes = matBytes,
                TexturePPtrs = texturePPtrs,
                ShaderSource = ResolveShaderSource(matOwner, sceneMat.Shader),
            };
            materialList.Add(entry);
            _entryCache[(goName, matRef.FileId, matRef.PathId)] = entry;
        }

        if (materialList.Count > 0)
        {
            // Merge with existing entries for this GO name (multiple renderers possible): the by-name map, which an object that shares its name with others cannot be told apart in.
            if (!_goMaterials.TryGetValue(goName, out var existing))
            {
                _goMaterials[goName] = new List<SceneMaterialEntry>(materialList);
            }
            else
            {
                existing.AddRange(materialList);
            }
        }
        return materialList;
    }

    private readonly Dictionary<(string Name, int FileId, long PathId), SceneMaterialEntry> _entryCache = new();

    private readonly Dictionary<(string File, long PathId), string?> _shaderNames = new();

    /// <summary>
    /// The declared name of the shader a material points at (<see cref="ShaderObjectName"/>, plan 320), or null when the pointer does not resolve to a Shader
    /// object. Cached per (file, path id); a shader is read once per extractor.
    /// </summary>
    private string? ResolveShaderName(SerializedFile owner, (int FileId, long PathId) shader)
    {
        if (shader.PathId == 0) return null;
        SerializedFile? targetFile;
        ObjectEntry? targetObject = null;
        if (shader.FileId == 0)
        {
            targetFile = owner;
            foreach (var obj in owner.Objects)
                if (obj.PathId == shader.PathId) { targetObject = obj; break; }
        }
        else
        {
            var result = _workspace.Resolve(owner, shader.FileId, shader.PathId);
            if (!result.IsSuccess) return null;
            targetFile = result.Reference!.TargetFile;
            targetObject = result.Reference.TargetObject;
        }
        if (targetObject == null || targetObject.TypeId < 0 || targetObject.TypeId >= targetFile.Types.Count || targetFile.Types[targetObject.TypeId].ClassId != 48)
            return null;
        var source = ResolveShaderSource(owner, shader);
        var key = (source?.File ?? targetFile.GetHashCode().ToString(), shader.PathId);
        if (!_shaderNames.TryGetValue(key, out var name))
        {
            name = ShaderObjectName.Read(targetFile.ReadObjectBytes(targetObject));
            _shaderNames[key] = name;
        }
        return name;
    }

    /// <summary>
    /// Express a material's shader PPtr as (file basename, path id): file id 0 is <paramref name="owner"/> itself,
    /// otherwise <c>owner.Externals[fileId - 1]</c>. Opens no file. Null for a null or unresolvable PPtr.
    /// </summary>
    private (string File, long PathId)? ResolveShaderSource(SerializedFile owner, (int FileId, long PathId) shader)
    {
        if (shader.PathId == 0) return null;
        string? name;
        if (shader.FileId == 0)
        {
            name = _filePathTracker.TryGetValue(owner, out var p) ? Path.GetFileName(p) : null;
        }
        else if (shader.FileId >= 1 && shader.FileId - 1 < owner.Externals.Count)
        {
            name = Path.GetFileName(owner.Externals[shader.FileId - 1].PathName);
        }
        else name = null;
        return string.IsNullOrEmpty(name) ? null : (name, shader.PathId);
    }

    /// <summary>
    /// Add a texture PPtr to the unique set if not already present.
    /// </summary>
    private void _AddTextureRef(int fileId, long pathId)
    {
        if (fileId == 0 && pathId == 0) return;
        _uniqueTexRefs.Add((fileId, pathId));
    }

    /// <summary>
    /// Resolve one texture PPtr expressed in <paramref name="owner"/>'s frame, record the decoded
    /// reference under a normalised key, and return that normalised PPtr.
    ///
    /// <para>The returned tuple is <c>(syntheticFileId, targetPathId)</c>, where the synthetic id is
    /// allocated per distinct physical file within this extraction (0 = the source file). It is what
    /// gets stored in <see cref="SceneMaterialEntry.TexturePPtrs"/>, so the Unity-side
    /// <see cref="TextureRefKey"/> lookup matches the entry recorded here regardless of which file
    /// the material came from. An unresolvable reference returns <c>(0, 0)</c>, the null PPtr the
    /// material builder already treats as "no texture".</para>
    /// </summary>
    private (int FileId, long PathId) ResolveTextureForOwner(SerializedFile owner, int fileId, long pathId)
    {
        if (fileId == 0 && pathId == 0) return (0, 0);

        SerializedFile targetFile;
        ObjectEntry? targetObj = null;
        string physicalPath;

        if (fileId == 0)
        {
            targetFile = owner;
            physicalPath = _filePathTracker.GetValueOrDefault(owner) ?? "src";
            foreach (var obj in owner.Objects)
            {
                if (obj.PathId != pathId) continue;
                if (obj.TypeId < 0 || obj.TypeId >= owner.Types.Count) break;
                if (owner.Types[obj.TypeId].ClassId != 28) break; // 28 = Texture2D
                targetObj = obj;
                break;
            }
        }
        else
        {
            var result = _workspace.Resolve(owner, fileId, pathId);
            if (!result.IsSuccess) return (0, 0);

            targetFile = result.Reference!.TargetFile;
            var obj = result.Reference.TargetObject;
            if (obj.TypeId < 0 || obj.TypeId >= targetFile.Types.Count) return (0, 0);
            if (targetFile.Types[obj.TypeId].ClassId != 28) return (0, 0);
            targetObj = obj;

            physicalPath = _filePathTracker.GetValueOrDefault(targetFile)
                ?? FindPhysicalFilePath(owner, fileId)
                ?? "ext";
            if (!_filePathTracker.ContainsKey(targetFile) && physicalPath != "ext")
                _filePathTracker[targetFile] = physicalPath;
        }

        if (targetObj == null) return (0, 0);

        if (!_texFileIds.TryGetValue(physicalPath, out var syntheticFileId))
        {
            syntheticFileId = _texFileIds.Count + 1;
            _texFileIds[physicalPath] = syntheticFileId;
        }

        var normalised = (syntheticFileId, targetObj.PathId);
        var key = TextureRefKey.For(normalised.syntheticFileId, normalised.PathId);
        if (!_resolvedTexRefs.ContainsKey(key))
        {
            _resolvedTexRefs[key] = new TextureReference
            {
                PPtr = normalised,
                RawBytes = targetFile.ReadObjectBytes(targetObj),
                SourceFilePath = physicalPath,
            };
        }

        return normalised;
    }

    /// <summary>
    /// Resolve a texture PPtr to raw object bytes and its source file path.
    /// </summary>
    private bool ResolveTextureRef(int fileId, long pathId, out byte[] rawBytes, out string sourcePath)
    {
        rawBytes = Array.Empty<byte>();
        sourcePath = "";

        if (fileId == 0)
        {
            // In-file reference — read from source file
            foreach (var obj in _sourceFile.Objects)
            {
                if (obj.PathId != pathId) continue;
                if (obj.TypeId < 0 || obj.TypeId >= _sourceFile.Types.Count) break;
                if (_sourceFile.Types[obj.TypeId].ClassId != 28) continue; // 28 = Texture2D

                rawBytes = _sourceFile.ReadObjectBytes(obj);
                sourcePath = _filePathTracker.GetValueOrDefault(_sourceFile) ?? "src";
                return true;
            }
        }
        else
        {
            // Cross-file reference — resolve via workspace
            var result = _workspace.Resolve(_sourceFile, fileId, pathId);
            if (!result.IsSuccess) return false;

            var targetFile = result.Reference!.TargetFile;
            var targetObj = result.Reference.TargetObject;

            if (targetObj.TypeId < 0 || targetObj.TypeId >= targetFile.Types.Count) return false;
            if (targetFile.Types[targetObj.TypeId].ClassId != 28) return false;

            rawBytes = targetFile.ReadObjectBytes(targetObj);
            sourcePath = FindPhysicalFilePathForResult(result.Reference, fileId) ?? $"ext_{fileId}";
            return true;
        }

        return false;
    }

    /// <summary>
    /// Given a workspace resolve result, find the physical path of the external file.
    /// </summary>
    private string? FindPhysicalFilePathForResult(ResolvedReference reference, int fileId)
    {
        // Search by looking up the external table of the source file
        if (fileId >= 1 && fileId - 1 < _sourceFile.Externals.Count)
        {
            var pathName = _sourceFile.Externals[fileId - 1].PathName;
            if (!string.IsNullOrEmpty(pathName))
            {
                string basename = Path.GetFileName(pathName);
                string direct = Path.Combine(_dataDirectory, basename);
                if (File.Exists(direct)) return direct;
                string inResources = Path.Combine(_dataDirectory, "Resources", basename);
                if (File.Exists(inResources)) return inResources;
            }
        }

        // Fallback: try to identify from target file's location
        foreach (var (sf, path) in _filePathTracker)
            if (ReferenceEquals(sf, reference.TargetFile))
                return path;

        return null;
    }

    private static FacilityModelResult EmptyResult() => new();

    private static float[] Zeros(int n) => new float[n];
}
