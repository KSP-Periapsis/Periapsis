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

        // Reset per-extraction state.
        _meshCache.Clear();
        _distinctMeshNames.Clear();
        _goMaterials.Clear();
        _uniqueTexRefs.Clear();
        _internalCount = 0;
        _externalCount = 0;
        _nullCount = 0;
        _danglingCount = 0;
        _meshFilterCount = 0;

        var rootNode = BuildNode(rootTransformPathId);

        // Build MaterialsByGoName result from collected materials.
        var materialsMap = new Dictionary<string, SceneMaterialEntry[]>();
        foreach (var (name, materialList) in _goMaterials)
            materialsMap[name] = [.. materialList];

        // Build TextureReferences result — resolve each unique texture PPtr to raw bytes + source path.
        var texRefsMap = new Dictionary<int, TextureReference>();
        foreach (var (fileId, pathId) in _uniqueTexRefs)
        {
            var refKey = TextureRefKey.For(fileId, pathId);
            if (ResolveTextureRef(fileId, pathId, out var texRawBytes, out var texSourcePath))
                texRefsMap[refKey] = new TextureReference
                {
                    PPtr = (fileId, pathId),
                    RawBytes = texRawBytes,
                    SourceFilePath = texSourcePath,
                };
        }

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
    /// </summary>
    private ObjectNode BuildNode(long transformPathId)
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

        // A GameObject's MeshFilter is only rendered when a MeshRenderer (classId 23) is
        // present on the same GO. Collider GOs carry MeshFilter + MeshCollider (classId 64)
        // with no renderer; decoding their mesh here would draw invisible collider geometry
        // on top of the real surface and z-fight with it.
        bool hasMeshRenderer = false;
        if (go != null)
        {
            foreach (var (fileId, componentPathId) in go.Components)
            {
                if (fileId != 0 || componentPathId == 0) continue;
                if (TryGetClassId(componentPathId, out int cid) && cid == 23) { hasMeshRenderer = true; break; }
            }
        }

        // Decals are flat ground-plane geometry the original renders as its own
        // lower layer; without that layer's blending they draw opaque over the real
        // terrain and z-fight with it. For now, skip any GO whose name contains
        // "decal" entirely (no mesh, no material collection).
        bool isDecal = name.Contains("decal", StringComparison.OrdinalIgnoreCase);

        // Collect meshes from MeshFilter and SkinnedMeshRenderer components on this GameObject.
        var meshes = new List<MeshData>();
        if (go != null && !isDecal)
        {
            foreach (var (fileId, componentPathId) in go.Components)
            {
                if (fileId != 0 || componentPathId == 0) continue;

                // MeshFilter (classId 33) — only when this GO is actually rendered.
                if (hasMeshRenderer && TryGetClassId(componentPathId, out int classId) && classId == 33)
                {
                    _meshFilterCount++;
                    var mfBytes = _sourceFile.ReadObjectBytes(FindObjectEntry(componentPathId)!);
                    var mf = SceneMeshFilter.Parse(mfBytes);
                    var meshData = ResolveAndDecodeMesh(mf.Mesh, isExternalRef: mf.Mesh.FileId != 0);
                    if (meshData != null) meshes.Add(meshData);
                }
                // SkinnedMeshRenderer (classId 137)
                else if (TryGetClassId(componentPathId, out classId) && classId == 137)
                {
                    var smrBytes = _sourceFile.ReadObjectBytes(FindObjectEntry(componentPathId)!);
                    var smr = SceneSkinnedMeshRenderer.Parse(smrBytes);
                    if (smr != null)
                    {
                        var meshData = ResolveAndDecodeMesh(smr.Mesh, isExternalRef: smr.Mesh.FileId != 0);
                        if (meshData != null) meshes.Add(meshData);
                    }
                }
                // MeshRenderer (classId 23) — collect materials for this GameObject.
                else if (TryGetClassId(componentPathId, out classId) && classId == 23)
                {
                    var mrBytes = _sourceFile.ReadObjectBytes(FindObjectEntry(componentPathId)!);
                    ParseMaterialsFromRenderer(name, mrBytes);
                }
            }
        }

        // Recurse into child transforms (same-file only; cross-file children are not walked).
        var children = new List<ObjectNode>();
        foreach (var (childFileId, childPathId) in transform.Children)
        {
            if (childFileId == 0 && childPathId != 0)
                children.Add(BuildNode(childPathId));
        }

        return new ObjectNode(
            name,
            new[] { transform.LocalPosition.X, transform.LocalPosition.Y, transform.LocalPosition.Z },
            new[] { transform.LocalRotation.X, transform.LocalRotation.Y, transform.LocalRotation.Z, transform.LocalRotation.W },
            new[] { transform.LocalScale.X, transform.LocalScale.Y, transform.LocalScale.Z },
            meshes,
            children,
            isActive);
    }

    /// <summary>
    /// Resolve a mesh PPtr and decode it to MeshData. Returns null for null references.
    /// Uses the workspace for cross-file resolution and tracks physical file paths for streamed data.
    /// Caches by (fileKey, pathId) so each unique mesh is decoded exactly once.
    /// </summary>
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
            return DecodeMeshObject(targetFile, targetObj, "ext");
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
        return meshData;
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
    private void ParseMaterialsFromRenderer(string goName, byte[] mrBytes)
    {
        var mr = SceneMeshRenderer.Parse(mrBytes);
        if (mr == null || mr.Materials.Count == 0) return;

        // Track which materials we've already parsed (a GO might have multiple renderers).
        var seenPathIds = new HashSet<long>();

        var materialList = new List<SceneMaterialEntry>();

        foreach (var matRef in mr.Materials)
        {
            if (matRef.FileId == 0 && matRef.PathId == 0) continue; // null ref

            // Skip duplicates within this renderer
            if (!seenPathIds.Add(matRef.PathId)) continue;

            byte[]? matBytes = null;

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
            }

            if (matBytes == null) continue;

            var sceneMat = SceneMaterial.Parse(matBytes);
            if (sceneMat == null) continue;

            // Collect unique texture references from this material's texenvs.
            var texturePPtrs = new List<(int, long)>();
            foreach (var texEnv in sceneMat.TextureEnvironments)
            {
                _AddTextureRef(texEnv.Texture.FileId, texEnv.Texture.PathId);
                texturePPtrs.Add((texEnv.Texture.FileId, texEnv.Texture.PathId));
            }

            var entry = new SceneMaterialEntry
            {
                Material = sceneMat.ToMaterialData(goName),
                RawBytes = matBytes,
                TexturePPtrs = texturePPtrs,
            };
            materialList.Add(entry);
        }

        if (materialList.Count > 0)
        {
            // Merge with existing entries for this GO name (multiple renderers possible).
            if (!_goMaterials.TryGetValue(goName, out var existing))
            {
                _goMaterials[goName] = materialList;
            }
            else
            {
                existing.AddRange(materialList);
            }
        }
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
