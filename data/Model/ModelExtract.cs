// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Data.Texture;

namespace Periapsis.Data.Model;

/// <summary>One triangle submesh (docs/02 §8.5).</summary>
public sealed class SubmeshData
{
    public SubmeshData(int[] indices) => Indices = indices ?? throw new ArgumentNullException(nameof(indices));
    public int[] Indices { get; }
}

/// <summary>
/// Neutral mesh DTO (no Unity types). Positions are xyz float triples interleaved.
/// </summary>
public sealed class MeshData
{
    public MeshData(
        float[] positions,
        IReadOnlyList<SubmeshData> submeshes,
        float[]? normals = null,
        float[]? tangents = null,
        float[]? uv0 = null,
        float[]? uv1 = null,
        string? name = null,
        int[]? materialIndices = null,
        float[]? colors = null,
        bool isCollision = false,
        bool isSkinned = false)
    {
        Positions = positions ?? throw new ArgumentNullException(nameof(positions));
        Submeshes = submeshes ?? throw new ArgumentNullException(nameof(submeshes));
        Normals = normals;
        Tangents = tangents;
        Uv0 = uv0;
        Uv1 = uv1;
        Name = name;
        MaterialIndices = materialIndices;
        Colors = colors;
        IsCollision = isCollision;
        IsSkinned = isSkinned;
    }

    /// <summary>Interleaved xyz (length = vertexCount × 3).</summary>
    public float[] Positions { get; }
    public float[]? Normals { get; }
    /// <summary>Interleaved xyzw (vertexCount × 4) when present.</summary>
    public float[]? Tangents { get; }
    public float[]? Uv0 { get; }
    public float[]? Uv1 { get; }
    /// <summary>Interleaved rgba (vertexCount × 4) when present (docs/20 §5 slot 3).</summary>
    public float[]? Colors { get; }
    public IReadOnlyList<SubmeshData> Submeshes { get; }

    /// <summary>Name of the .mu object that contains this mesh (docs/02 §4).</summary>
    public string? Name { get; }

    /// <summary>
    /// Material indices from tag 8 (renderer) that this mesh uses (docs/02 §8.8).
    /// Null when not captured. Used to assign correct materials to each mesh in the hierarchy.
    /// </summary>
    public int[]? MaterialIndices { get; }

    /// <summary>
    /// True when this mesh came from a collision chunk (tag 25 in .mu, docs/02 §8.7),
    /// false when it came from a render chunk (tag 7). The format distinguishes the two;
    /// this flag records that distinction so consumers can route collision geometry to
    /// colliders and render geometry to renderers without relying on node-name heuristics.
    /// </summary>
    public bool IsCollision { get; }

    /// <summary>
    /// True when this mesh was read through a tag-9 skinned-mesh chunk (docs/02 §8.8), which is its own
    /// renderer and carries no tag-8 chunk. False for tag-7 and tag-25 meshes.
    /// </summary>
    public bool IsSkinned { get; }

    /// <summary>Plan 335: the bone names, per-vertex weights and bind poses of a tag-9 mesh (docs/02 §8.12), or null for any other mesh.</summary>
    public SkinData? Skin { get; init; }

    public int VertexCount => Positions.Length / 3;
    public int IndexCount => Submeshes.Sum(s => s.Indices.Length);
}

/// <summary>
/// The skin of a tag-9 mesh (plan 335, docs/02 §8.12): the bone names, four weights and four bone indices per vertex, and one 4x4 bind-pose matrix per bone
/// (16 floats each, in the file's order).
/// </summary>
public sealed class SkinData
{
    public SkinData(string[] boneNames, float[] weights, int[] boneIndices, float[] bindPoses)
    {
        BoneNames = boneNames;
        Weights = weights;
        BoneIndices = boneIndices;
        BindPoses = bindPoses;
    }

    public string[] BoneNames { get; }

    /// <summary>Four weights per vertex.</summary>
    public float[] Weights { get; }

    /// <summary>Four bone indices per vertex (into <see cref="BoneNames"/>).</summary>
    public int[] BoneIndices { get; }

    /// <summary>16 floats per bone, as stored.</summary>
    public float[] BindPoses { get; }
}

/// <summary>
/// Static-batch window for a renderer: when non-zero, the renderer draws only
/// the window [firstSubMesh, firstSubMesh + count) of a shared mesh (docs/14 §7.19.3).
/// </summary>
public sealed class StaticBatchWindow
{
    public ushort FirstSubMesh { get; init; }
    public ushort SubMeshCount { get; init; }
}

/// <summary>
/// The editor build volume an interior scene declares, in the interior's own frame.
/// Centre and half-extents, in metres.
/// </summary>
public sealed class BuildVolume
{
    public float CentreX { get; init; }
    public float CentreY { get; init; }
    public float CentreZ { get; init; }
    public float ExtentX { get; init; }
    public float ExtentY { get; init; }
    public float ExtentZ { get; init; }
}

/// <summary>
/// A light authored on a scene node, with the parameters the source file actually stores.
/// Populated from <c>SceneLight</c> (classId 108); see that type for how the layout was derived.
/// Null on every node that carries no Light component.
/// </summary>
public sealed class LightData
{
    public int Type { get; init; }            // 0 Spot, 1 Directional, 2 Point, 3 Area
    public bool Enabled { get; init; }
    public float ColorR { get; init; }
    public float ColorG { get; init; }
    public float ColorB { get; init; }
    /// <summary>Colour alpha. Present in tag-23 chunks (docs/02 §8.8.3); 1 in every one of them.</summary>
    public float ColorA { get; init; } = 1f;
    /// <summary>Layer bit mask the light affects (tag 23, docs/02 §8.8.3). All bits set when the file does not say.</summary>
    public uint CullingMask { get; init; } = 0xFFFFFFFFu;
    public float Intensity { get; init; }
    public float Range { get; init; }
    public float SpotAngle { get; init; }
    public float InnerSpotAngle { get; init; }
    public int ShadowType { get; init; }
    public float ShadowStrength { get; init; }
    public float ShadowBias { get; init; }
    public float ShadowNormalBias { get; init; }
    public float ShadowNearPlane { get; init; }
}

/// <summary>
/// One tag-23 chunk exactly as stored (docs/02 §8.8.3): the owning object's name and the nine payload words after the
/// tag word. Diagnostic for the census; <see cref="LightData"/> is the decoded form.
/// </summary>
public sealed class RawLightChunk
{
    public RawLightChunk(string owner, uint[] words)
    {
        Owner = owner ?? "";
        Words = words ?? throw new ArgumentNullException(nameof(words));
    }

    /// <summary>Name of the object whose chunk list holds the tag-23 chunk.</summary>
    public string Owner { get; }

    /// <summary>The nine payload words (36 bytes), little-endian, in file order.</summary>
    public uint[] Words { get; }
}

/// <summary>A fixed-size object chunk kept undecoded: its tag and the bytes after the tag word (plan 214).</summary>
public sealed record RawObjectChunk(uint Tag, byte[] Payload);

/// <summary>
/// Represents an object in the .mu hierarchy with its local transform and meshes.
/// Docs 02 §4, §8.9: each object has a name, transform (position, rotation, scale),
/// and zero or more mesh chunks.
/// </summary>
public sealed class ObjectNode
{
    public ObjectNode(
        string name,
        float[] position,
        float[] rotation,
        float[] scale,
        IReadOnlyList<MeshData> meshes,
        IReadOnlyList<ObjectNode> children,
        bool isActive = true,
        StaticBatchWindow? staticBatchWindow = null,
        LightData? light = null,
        bool hasMeshCollider = false,
        SceneBoxCollider? boxCollider = null,
        SceneSphereCollider? sphereCollider = null,
        SceneCapsuleCollider? capsuleCollider = null,
        IReadOnlyList<int>? materialIndices = null,
        string gameObjectTag = "Untagged",
        uint gameObjectLayer = 0,
        IReadOnlyList<RawObjectChunk>? rawChunks = null)
    {
        GameObjectTag = gameObjectTag;
        GameObjectLayer = gameObjectLayer;
        RawChunks = rawChunks ?? Array.Empty<RawObjectChunk>();
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Position = position ?? throw new ArgumentNullException(nameof(position));
        Rotation = rotation ?? throw new ArgumentNullException(nameof(rotation));
        Scale = scale ?? throw new ArgumentNullException(nameof(scale));
        Meshes = meshes ?? Array.Empty<MeshData>();
        Children = children ?? Array.Empty<ObjectNode>();
        IsActive = isActive;
        StaticBatchWindow = staticBatchWindow;
        Light = light;
        HasMeshCollider = hasMeshCollider;
        BoxCollider = boxCollider;
        SphereCollider = sphereCollider;
        CapsuleCollider = capsuleCollider;
        MaterialIndices = materialIndices;
    }

    /// <summary>A copy of this object with another local rotation (plan 527).</summary>
    public ObjectNode WithRotation(float[] rotation) =>
        new(Name, Position, rotation, Scale, Meshes, Children, IsActive, StaticBatchWindow, Light, HasMeshCollider, BoxCollider, SphereCollider, CapsuleCollider,
            MaterialIndices, GameObjectTag, GameObjectLayer, RawChunks) { Animation = Animation, MaterialEntries = MaterialEntries, ParticleEmitter = ParticleEmitter, WheelCollider = WheelCollider };

    /// <summary>Object name from the .mu file.</summary>
    public string Name { get; }

    /// <summary>Unity GameObject tag string from tag 24 (docs/02 §5.1); <c>Untagged</c> when the object has none. Plan 214.</summary>
    public string GameObjectTag { get; }

    /// <summary>Unity layer from tag 24 (docs/02 §5.1). Plan 214.</summary>
    public uint GameObjectLayer { get; }

    /// <summary>Undecoded small collider chunks (tags 26-30) of this object, payload after the tag word. Plan 214.</summary>
    public IReadOnlyList<RawObjectChunk> RawChunks { get; }

    /// <summary>Local position (xyz, 3 floats).</summary>
    public float[] Position { get; }

    /// <summary>Local rotation (quaternion xyzw, 4 floats).</summary>
    public float[] Rotation { get; }

    /// <summary>Local scale (xyz, 3 floats).</summary>
    public float[] Scale { get; }

    /// <summary>Mesh chunks belonging to this object.</summary>
    public IReadOnlyList<MeshData> Meshes { get; }

    /// <summary>The <c>Animation</c> component this object carries, with its clips resolved (plan 398); null when it has none or the reader was not asked to look. A scene object only; a part model's clips are <see cref="ModelAnimation"/>.</summary>
    public Periapsis.Data.Scene.FacilityNodeAnimation? Animation { get; init; }

    /// <summary>Plan 1444: the tag-31 particle emitter authored on this object (docs/02 §8.8.4), null when none.</summary>
    public MuParticleEmitter? ParticleEmitter { get; init; }

    /// <summary>Plan 1799: the WheelCollider authored on this object (tag 29, <see cref="SceneWheelCollider"/>), null when none.</summary>
    public SceneWheelCollider? WheelCollider { get; init; }

    /// <summary>Plan 559: the materials of this scene object's own renderer, one per slot in the renderer's order (a slot repeated keeps its place); null when it has none or it is not a scene object.</summary>
    public IReadOnlyList<Periapsis.Data.Scene.SceneMaterialEntry>? MaterialEntries { get; init; }
    /// <summary>Child objects in the hierarchy.</summary>
    public IReadOnlyList<ObjectNode> Children { get; }

    /// <summary>Whether this object is active (docs/17 §8.4). Defaults to true.</summary>
    public bool IsActive { get; }

    /// <summary>
    /// Static-batch window, when this node's renderer is part of a batched group.
    /// Non-null when StaticBatchSubMeshCount != 0 (docs/14 §7.19.3). Null for unbatched renderers.
    /// </summary>
    public StaticBatchWindow? StaticBatchWindow { get; }

    /// <summary>The Light authored on this node, with the file's own parameters. Null when none.</summary>
    public LightData? Light { get; }

    /// <summary>
    /// True when the source scene carried a <c>MeshCollider</c> component (classId 64) on this
    /// node's GameObject. Populated by <c>FacilityModelExtractor</c> for facility prefabs;
    /// always false for .mu parts (which use tag-25 provenance on <see cref="MeshData.IsCollision"/>
    /// instead). The builder uses this to decide where to attach authored collision geometry.
    /// </summary>
    public bool HasMeshCollider { get; }

    /// <summary>
    /// BoxCollider data (classId 65) from the source scene, or null if none.
    /// Coordinates are in the owning GameObject's local space (§7.21.3).
    /// </summary>
    public SceneBoxCollider? BoxCollider { get; }

    /// <summary>
    /// SphereCollider data (classId 135) from the source scene, or null if none.
    /// Coordinates are in the owning GameObject's local space (§7.21.3).
    /// </summary>
    public SceneSphereCollider? SphereCollider { get; }

    /// <summary>
    /// CapsuleCollider data (classId 136) from the source scene, or null if none.
    /// Coordinates are in the owning GameObject's local space (§7.21.3).
    /// </summary>
    public SceneCapsuleCollider? CapsuleCollider { get; }
    /// <summary>
    /// Model material-table indices from this object's renderer (tag 8), one per submesh;
    /// null when the object has no renderer chunk (docs/02 §8.8.1).
    /// </summary>
    public IReadOnlyList<int>? MaterialIndices { get; }
}

/// <summary>Material property kinds from docs/02 §7.1 type tags.</summary>
public enum MaterialPropertyKind
{
    Color = 0,
    ScalarEnum = 2,
    Scalar = 3,
    Texture = 4,
    Unknown = -1,
}

/// <summary>One material property (shader property list for format v4–5).</summary>
public sealed class MaterialProperty
{
    public MaterialProperty(string name, MaterialPropertyKind kind, float[]? floats = null, int? textureIndex = null)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Kind = kind;
        Floats = floats;
        TextureIndex = textureIndex;
    }

    public string Name { get; }
    public MaterialPropertyKind Kind { get; }
    public float[]? Floats { get; }
    public int? TextureIndex { get; }
}

/// <summary>
/// Material rendering family, derived from the shader index (old format, v0–3) or
/// shader name string (new format, v4–5). Controls how the Unity material is configured
/// (opaque, cutout, transparent, additive, unlit).
/// </summary>
public enum MaterialFamily
{
    Opaque,
    Cutout,
    Transparent,
    Additive,
    Unlit,
    /// <summary>Depth-only: writes depth, no colour (an occlusion mask).</summary>
    DepthMask,
}

/// <summary>Neutral material DTO.</summary>
public sealed class MaterialData
{
    public MaterialData(
        string? name,
        string? shaderName,
        IReadOnlyList<MaterialProperty> properties,
        int? shaderIndex = null,
        MaterialFamily family = MaterialFamily.Opaque)
    {
        Name = name;
        ShaderName = shaderName;
        Properties = properties ?? Array.Empty<MaterialProperty>();
        ShaderIndex = shaderIndex;
        Family = family;
    }

    public string? Name { get; }
    public string? ShaderName { get; }
    /// <summary>Old-format shader index (v0–3) when name string absent.</summary>
    public int? ShaderIndex { get; }
    public IReadOnlyList<MaterialProperty> Properties { get; }

    /// <summary>The shader this material is drawn with: the name it carries (v4-5), or the one its old shader index stands for (<see cref="OldFormatShaders"/>, plan 400).</summary>
    public string? ResolvedShaderName => ShaderName ?? (ShaderIndex is int i ? OldFormatShaders.NameOf(i) : null);

    /// <summary>Rendering family (opaque, cutout, transparent, additive, unlit).</summary>
    public MaterialFamily Family { get; }

    /// <summary>Texture table index bound to <c>_MainTex</c> when present.</summary>
    public int? MainTexIndex
    {
        get
        {
            foreach (var p in Properties)
            {
                if (p.Kind == MaterialPropertyKind.Texture
                    && string.Equals(p.Name, "_MainTex", StringComparison.Ordinal)
                    && p.TextureIndex is int i)
                    return i;
            }

            return null;
        }
    }
}

/// <summary>Extracted model: meshes, materials, texture table strings, and object hierarchy.</summary>
public sealed class ModelExtract
{
    public ModelExtract(
        string? modelName,
        uint version,
        IReadOnlyList<MeshData> meshes,
        IReadOnlyList<MaterialData> materials,
        IReadOnlyList<string> textureRefs,
        float[]? rootScale = null,
        float[]? rootRotation = null,
        ObjectNode? rootObject = null,
        IReadOnlyList<ModelAnimation>? animations = null,
        int recoveredObjectHeaders = 0,
        IReadOnlyList<RawLightChunk>? lightChunks = null)
    {
        LightChunks = lightChunks ?? Array.Empty<RawLightChunk>();
        ModelName = modelName;
        Version = version;
        Meshes = meshes ?? Array.Empty<MeshData>();
        Materials = materials ?? Array.Empty<MaterialData>();
        TextureRefs = textureRefs ?? Array.Empty<string>();
        RootScale = rootScale;
        RootRotation = rootRotation;
        RootObject = rootObject;
        Animations = animations ?? Array.Empty<ModelAnimation>();
        RecoveredObjectHeaders = recoveredObjectHeaders;
    }

    /// <summary>
    /// Plan 1588: this model as a part model is placed, with the root object's own rotation taken out (the same instance when it is the identity already). A part's model root is placed
    /// by the part's <c>MODEL</c> block (its <c>rotation</c> line, none by default), not by the transform the file's root object carries: the corpus says so. Of the 16 parts whose
    /// root is turned and whose single surface node says which side of the node the body lies on, the body is on that side without the root turn for 16 and with it for 9; the
    /// 2.5 m to 1.25 m adapter with its root turned 180 degrees about X has its wide end under its size-2 top node with the turn applied and over it without (the node says over), and
    /// a booster tank whose root is turned 90 degrees about Z lay on its side with nodes 7 m from its ends. A part model's reader takes the model through <see cref="ModelExtractCache"/>
    /// or through this method; a model that is not a part (an internal space, a navball) keeps its root.
    /// </summary>
    public ModelExtract WithoutRootRotation()
    {
        if (RootRotation is not { Length: >= 4 } r || RootObject is null)
            return this;
        if (Math.Abs(r[0]) < 1e-6f && Math.Abs(r[1]) < 1e-6f && Math.Abs(r[2]) < 1e-6f)
            return this;
        var identity = new float[] { 0, 0, 0, 1 };
        return new ModelExtract(ModelName, Version, Meshes, Materials, TextureRefs, RootScale, identity, RootObject.WithRotation(identity), Animations, RecoveredObjectHeaders, LightChunks);
    }

    public string? ModelName { get; }
    public uint Version { get; }
    public IReadOnlyList<MeshData> Meshes { get; }
    public IReadOnlyList<MaterialData> Materials { get; }
    /// <summary>Raw texture table filenames (order = index).</summary>
    public IReadOnlyList<string> TextureRefs { get; }

    /// <summary>
    /// Root object's local scale from the .mu transform (xyz, 3 floats).
    /// Null when not captured (legacy extracts). Most parts have (1,1,1).
    /// </summary>
    public float[]? RootScale { get; }

    /// <summary>
    /// Root object's local rotation from the .mu transform (quaternion xyzw, 4 floats).
    /// Null when not captured (legacy extracts). Aligns mesh with part coordinate system.
    /// </summary>
    public float[]? RootRotation { get; }

    /// <summary>
    /// Root object node in the hierarchy, with per-object transforms and child objects.
    /// Null for legacy extracts. Use this to build the proper Unity hierarchy with per-object transforms.
    /// </summary>
    public ObjectNode? RootObject { get; }

    /// <summary>
    /// Decoded tag-2 animation clips (plan 054). Empty when the file has no animations.
    /// </summary>
    public IReadOnlyList<ModelAnimation> Animations { get; }

    /// <summary>
    /// Diagnostic: how many times the loader's tolerant "naked object header" fallback fired during this extract
    /// (docs/02 §8.9 point 2). Every object in a well-formed file is introduced by a tag-0 marker, so a non-zero
    /// value means a chunk upstream of the recovered header was mis-sized and swallowed that marker. The same
    /// mis-sizing can swallow a tag-1 close marker (§8.9.1) instead, which this count cannot see but which leaves
    /// later siblings under the wrong parent. Zero is the expected value for every well-formed file; zero on all
    /// 702 stock <c>.mu</c> files is the plan 079 acceptance check. Always zero for extracts not built from a
    /// <c>.mu</c> object stream.
    /// </summary>
    public int RecoveredObjectHeaders { get; }

    /// <summary>
    /// Every tag-23 chunk in the file in stream order, including those in objects not attached to
    /// <see cref="RootObject"/>'s tree (docs/02 §8.8.3). Diagnostic denominator for the light census.
    /// </summary>
    public IReadOnlyList<RawLightChunk> LightChunks { get; }

    public int TotalVertices => Meshes.Sum(m => m.VertexCount);
    public int TotalIndices => Meshes.Sum(m => m.IndexCount);

    /// <summary>
    /// Resolve texture refs and fill <see cref="ResolvedTexturePaths"/> via <see cref="TextureResolver"/>.
    /// </summary>
    public IReadOnlyList<TextureResolveResult> ResolveTextures(string modelDirectory)
    {
        Guard.ThrowIfNullOrEmpty(modelDirectory);
        var list = new List<TextureResolveResult>(TextureRefs.Count);
        foreach (var r in TextureRefs)
            list.Add(TextureResolver.Resolve(modelDirectory, r));
        return list;
    }

    /// <summary>Main texture ref string for a material, if table index is valid.</summary>
    public string? MainTextureRef(MaterialData material)
    {
        Guard.ThrowIfNull(material);
        if (material.MainTexIndex is not int i || i < 0 || i >= TextureRefs.Count)
            return null;
        return TextureRefs[i];
    }
}
