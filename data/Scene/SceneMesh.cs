// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// A submesh record (docs/20 §3). 48 bytes each.
/// </summary>
public sealed class SceneSubMesh
{
    /// <summary>Byte offset into m_IndexBuffer (NOT an index number).</summary>
    public uint FirstByte { get; init; }

    /// <summary>Number of indices (not bytes).</summary>
    public uint IndexCount { get; init; }

    /// <summary>0 = triangle list. 0 on all 3,472 submeshes in the corpus.</summary>
    public int Topology { get; init; }

    /// <summary>0 on all 3,472 submeshes. Semantics undetermined (docs/20 §12 item 3).</summary>
    public uint BaseVertex { get; init; }

    public uint FirstVertex { get; init; }
    public uint VertexCount { get; init; }

    /// <summary>Per-submesh AABB centre (docs/20 §3 +24).</summary>
    public (float X, float Y, float Z) LocalAABBCenter { get; init; }

    /// <summary>Per-submesh AABB half-extent (docs/20 §3 +36).</summary>
    public (float X, float Y, float Z) LocalAABBExtent { get; init; }
}

/// <summary>
/// A vertex channel descriptor (docs/20 §5). 4 bytes each.
/// A channel's array index is its semantic slot; dimension == 0 means absent.
/// </summary>
public sealed class SceneChannelInfo
{
    /// <summary>Which interleaved stream this channel lives in.</summary>
    public byte Stream { get; init; }

    /// <summary>Byte offset within that stream's per-vertex stride.</summary>
    public byte Offset { get; init; }

    /// <summary>Vertex attribute format (0=Float32, 1=Float16, 2=UNorm8, 10=UInt32).</summary>
    public byte Format { get; init; }

    /// <summary>
    /// Raw dimension byte. Low nibble = component count; high nibble = flags (docs/20 §5, §12 item 1).
    /// Use <see cref="Dimension"/> for the component count.
    /// </summary>
    public byte DimensionRaw { get; init; }

    /// <summary>Component count (low nibble of <see cref="DimensionRaw"/>).</summary>
    public int Dimension => DimensionRaw & 0x0F;

    /// <summary>High nibble flags. Non-zero on 103 of 9,643 entries, always Normal, always value 3.</summary>
    public int HighNibble => (DimensionRaw >> 4) & 0x0F;
}

/// <summary>
/// Vertex data block (docs/20 §5).
/// </summary>
public sealed class SceneVertexData
{
    public uint VertexCount { get; init; }
    public IReadOnlyList<SceneChannelInfo> Channels { get; init; } = Array.Empty<SceneChannelInfo>();

    /// <summary>Inline vertex block bytes. Empty when the block is streamed (docs/20 §6).</summary>
    public byte[] Data { get; init; } = Array.Empty<byte>();
}

/// <summary>
/// Streaming info trailer (docs/20 §6, docs/14 §7.3). Identical shape to Texture2D's.
/// </summary>
public sealed class SceneStreamingInfo
{
    public uint Offset { get; init; }
    public uint Size { get; init; }

    /// <summary>Relative filename. Empty when the vertex block is inline.</summary>
    public string Path { get; init; } = "";
}

/// <summary>
/// AABB (axis-aligned bounding box): centre + half-extent, 24 bytes (docs/20 §7).
/// </summary>
public readonly struct SceneAABB
{
    public float CenterX { get; }
    public float CenterY { get; }
    public float CenterZ { get; }
    public float ExtentX { get; }
    public float ExtentY { get; }
    public float ExtentZ { get; }

    public SceneAABB(float cx, float cy, float cz, float ex, float ey, float ez)
    {
        CenterX = cx; CenterY = cy; CenterZ = cz;
        ExtentX = ex; ExtentY = ey; ExtentZ = ez;
    }
}

/// <summary>
/// Compressed mesh block (docs/20 §8). 164 bytes when empty (2,155 of 2,156 meshes).
/// The structural parse reads the raw bytes; decode is in SceneMeshGeometry.
/// </summary>
public sealed class SceneCompressedMesh
{
    /// <summary>Raw bytes of the compressed mesh block. 164 bytes when empty.</summary>
    public byte[] RawBytes { get; init; } = Array.Empty<byte>();
}

/// <summary>
/// Structural parse of a Unity Mesh object (classId 43, docs/20 §2).
/// Walks the layout field by field and asserts it lands exactly on the object's end.
/// No interpretation of vertex contents — that is <see cref="SceneMeshGeometry"/>'s job.
/// </summary>
public sealed class SceneMesh
{
    public string Name { get; init; } = "";
    public IReadOnlyList<SceneSubMesh> SubMeshes { get; init; } = Array.Empty<SceneSubMesh>();

    // BlendShapeData — always empty in the corpus (docs/20 §11)
    public int BlendShapeVertexCount { get; init; }
    public int BlendShapeCount { get; init; }
    public int BlendChannelCount { get; init; }
    public int BlendFullWeightCount { get; init; }

    // Skinning arrays
    public byte[] BindPose { get; init; } = Array.Empty<byte>(); // 64 bytes per matrix
    public byte[] BoneNameHashes { get; init; } = Array.Empty<byte>(); // uint32 each
    public uint RootBoneNameHash { get; init; }
    public byte[] BonesAABB { get; init; } = Array.Empty<byte>(); // 24 bytes each
    public byte[] VariableBoneCountWeights { get; init; } = Array.Empty<byte>(); // uint32 each

    public byte MeshCompression { get; init; }
    public bool IsReadable { get; init; }
    public bool KeepVertices { get; init; }
    public bool KeepIndices { get; init; }

    /// <summary>0 = 16-bit indices, 1 = 32-bit. 0 on 2,156 of 2,156 (docs/20 §11).</summary>
    public int IndexFormat { get; init; }

    /// <summary>Raw index buffer bytes. Length is in bytes, not indices (docs/20 §4).</summary>
    public byte[] IndexBuffer { get; init; } = Array.Empty<byte>();

    public SceneVertexData VertexData { get; init; } = new();
    public SceneCompressedMesh CompressedMesh { get; init; } = new();
    public SceneAABB LocalAABB { get; init; }
    public int MeshUsageFlags { get; init; }

    public byte[] BakedConvexCollisionMesh { get; init; } = Array.Empty<byte>();
    public byte[] BakedTriangleCollisionMesh { get; init; } = Array.Empty<byte>();

    public float MeshMetric0 { get; init; }
    public float MeshMetric1 { get; init; }

    public SceneStreamingInfo StreamData { get; init; } = new();

    /// <summary>
    /// Parse a Mesh object from raw object bytes (docs/20 §2).
    /// The parse must land exactly on the end of the byte array — any deviation means a wrong field size.
    /// </summary>
    public static SceneMesh Parse(byte[] data)
    {
        Guard.ThrowIfNull(data);
        var le = new LittleEndianReader(data, 0);
        int limit = data.Length;

        // m_Name — aligned string
        string name = le.ReadAlignedString(limit);

        // m_SubMeshes
        int subMeshCount = le.ReadInt32();
        if (subMeshCount < 0 || subMeshCount > 100_000)
            throw new InvalidDataException($"implausible subMesh count {subMeshCount}");

        var subMeshes = new List<SceneSubMesh>(subMeshCount);
        for (int i = 0; i < subMeshCount; i++)
        {
            subMeshes.Add(new SceneSubMesh
            {
                FirstByte = le.ReadUInt32(),
                IndexCount = le.ReadUInt32(),
                Topology = le.ReadInt32(),
                BaseVertex = le.ReadUInt32(),
                FirstVertex = le.ReadUInt32(),
                VertexCount = le.ReadUInt32(),
                LocalAABBCenter = (le.ReadFloat(), le.ReadFloat(), le.ReadFloat()),
                LocalAABBExtent = (le.ReadFloat(), le.ReadFloat(), le.ReadFloat()),
            });
        }

        // BlendShapeData m_Shapes (docs/20 §2) — always empty in the corpus
        int bsVertexCount = le.ReadInt32();
        // Skip bsVertexCount × 40 bytes
        le.Position += bsVertexCount * 40;

        int bsShapeCount = le.ReadInt32();
        // Skip bsShapeCount × 12 bytes
        le.Position += bsShapeCount * 12;

        int bsChannelCount = le.ReadInt32();
        for (int i = 0; i < bsChannelCount; i++)
        {
            // aligned string name, then 12 bytes
            le.ReadAlignedString(limit);
            le.Position += 12; // uint32 nameHash, int32 frameIndex, int32 frameCount
        }

        int bsFullWeightCount = le.ReadInt32();
        le.Position += bsFullWeightCount * 4; // float32 each

        // m_BindPose — 64 bytes per matrix
        int bindPoseCount = le.ReadInt32();
        var bindPose = le.ReadBytes(bindPoseCount * 64);

        // m_BoneNameHashes — uint32 each
        int boneNameHashCount = le.ReadInt32();
        var boneNameHashes = le.ReadBytes(boneNameHashCount * 4);

        // m_RootBoneNameHash
        uint rootBoneNameHash = le.ReadUInt32();

        // m_BonesAABB — 24 bytes each (MinMaxAABB: Vector3f min, Vector3f max)
        int bonesAABBCount = le.ReadInt32();
        var bonesAABB = le.ReadBytes(bonesAABBCount * 24);

        // m_VariableBoneCountWeights — uint32 each
        int varBoneWeightCount = le.ReadInt32();
        var varBoneWeights = le.ReadBytes(varBoneWeightCount * 4);

        // m_MeshCompression, m_IsReadable, m_KeepVertices, m_KeepIndices + align
        byte meshCompression = le.ReadByte();
        bool isReadable = le.ReadByte() != 0;
        bool keepVertices = le.ReadByte() != 0;
        bool keepIndices = le.ReadByte() != 0;
        le.Align4();

        // m_IndexFormat
        int indexFormat = le.ReadInt32();

        // m_IndexBuffer — size in BYTES
        int indexBufferSize = le.ReadInt32();
        if (indexBufferSize < 0 || indexBufferSize > limit)
            throw new InvalidDataException($"implausible index buffer size {indexBufferSize}");
        var indexBuffer = le.ReadBytes(indexBufferSize);
        le.Align4();

        // VertexData m_VertexData (docs/20 §5)
        uint vertexCount = le.ReadUInt32();

        int channelCount = le.ReadInt32();
        if (channelCount < 0 || channelCount > 100)
            throw new InvalidDataException($"implausible channel count {channelCount}");

        var channels = new List<SceneChannelInfo>(channelCount);
        for (int i = 0; i < channelCount; i++)
        {
            channels.Add(new SceneChannelInfo
            {
                Stream = le.ReadByte(),
                Offset = le.ReadByte(),
                Format = le.ReadByte(),
                DimensionRaw = le.ReadByte(),
            });
        }

        // m_DataSize — inline vertex block
        int dataSize = le.ReadInt32();
        if (dataSize < 0 || dataSize > limit)
            throw new InvalidDataException($"implausible vertex data size {dataSize}");
        var vertexData = le.ReadBytes(dataSize);
        le.Align4();

        // CompressedMesh m_CompressedMesh (docs/20 §8)
        // 164 bytes when empty. The structural parse reads the raw bytes.
        int compressedStart = le.Position;
        var compressedMesh = ParseCompressedMesh(data, ref le, limit);
        int compressedSize = le.Position - compressedStart;

        // m_LocalAABB — 24 bytes (docs/20 §7)
        var aabb = new SceneAABB(
            le.ReadFloat(), le.ReadFloat(), le.ReadFloat(),
            le.ReadFloat(), le.ReadFloat(), le.ReadFloat());

        // m_MeshUsageFlags
        int meshUsageFlags = le.ReadInt32();

        // m_BakedConvexCollisionMesh
        int bakedConvexSize = le.ReadInt32();
        var bakedConvex = le.ReadBytes(bakedConvexSize);
        le.Align4();

        // m_BakedTriangleCollisionMesh
        int bakedTriSize = le.ReadInt32();
        var bakedTri = le.ReadBytes(bakedTriSize);
        le.Align4();

        // m_MeshMetrics[0..1]
        float metric0 = le.ReadFloat();
        float metric1 = le.ReadFloat();

        // StreamingInfo m_StreamData (docs/20 §6, docs/14 §7.3)
        uint streamOffset = le.ReadUInt32();
        uint streamSize = le.ReadUInt32();
        string streamPath = le.ReadAlignedString(limit);

        // Landing check: must be exactly at the end
        if (le.Position != limit)
        {
            throw new InvalidDataException(
                $"Mesh parse landing mismatch: parser at {le.Position}, object end {limit}. " +
                $"Difference: {limit - le.Position} bytes. Name: \"{name}\" " +
                $"compressedMeshRawLen={compressedMesh.Length}");
        }

        return new SceneMesh
        {
            Name = name,
            SubMeshes = subMeshes,
            BlendShapeVertexCount = bsVertexCount,
            BlendShapeCount = bsShapeCount,
            BlendChannelCount = bsChannelCount,
            BlendFullWeightCount = bsFullWeightCount,
            BindPose = bindPose,
            BoneNameHashes = boneNameHashes,
            RootBoneNameHash = rootBoneNameHash,
            BonesAABB = bonesAABB,
            VariableBoneCountWeights = varBoneWeights,
            MeshCompression = meshCompression,
            IsReadable = isReadable,
            KeepVertices = keepVertices,
            KeepIndices = keepIndices,
            IndexFormat = indexFormat,
            IndexBuffer = indexBuffer,
            VertexData = new SceneVertexData
            {
                VertexCount = vertexCount,
                Channels = channels,
                Data = vertexData,
            },
            CompressedMesh = new SceneCompressedMesh { RawBytes = compressedMesh },
            LocalAABB = aabb,
            MeshUsageFlags = meshUsageFlags,
            BakedConvexCollisionMesh = bakedConvex,
            BakedTriangleCollisionMesh = bakedTri,
            MeshMetric0 = metric0,
            MeshMetric1 = metric1,
            StreamData = new SceneStreamingInfo
            {
                Offset = streamOffset,
                Size = streamSize,
                Path = streamPath,
            },
        };
    }

    /// <summary>
    /// Parse the CompressedMesh block (docs/20 §8).
    /// 164 bytes when empty (2,155 of 2,156 meshes).
    /// Layout: 5 PackedFloatVector (20 bytes each empty) + 5 PackedIntVector (12 bytes each empty) + uint32 m_UVInfo.
    /// Returns the raw bytes of the block.
    /// </summary>
    private static byte[] ParseCompressedMesh(byte[] data, ref LittleEndianReader le, int limit)
    {
        int start = le.Position;

        // The actual field order in the data differs from the spec's description.
        // The real order is: 4 PFVs (Vertices, UV, Normals, Tangents), then 5 PIVs
        // (Weights, NormalSigns, TangentSigns, BoneIndices, Triangles), then FloatColors
        // (1 PFV), then m_UVInfo. The spec puts FloatColors between the PIV groups, but
        // corpus measurement proves it's at the end.
        // 4 PackedFloatVectors: Vertices, UV, Normals, Tangents
        for (int i = 0; i < 4; i++)
        {
            int p = le.Position;
            uint numItems = le.ReadUInt32();
            le.ReadFloat(); // range
            le.ReadFloat(); // start
            int dataSize = le.ReadInt32();
            if (dataSize < 0 || dataSize > 100_000_000)
                throw new InvalidDataException(
                    $"PFV[{i}] at {p}: numItems={numItems} dataSize={dataSize} (implausible)");
            le.Position += dataSize;
            le.Align4();
            le.ReadByte(); // bitSize
            le.Align4();
        }

        // 5 PackedIntVectors: Weights, NormalSigns, TangentSigns, BoneIndices, Triangles
        for (int i = 0; i < 5; i++)
        {
            int p = le.Position;
            uint numItems = le.ReadUInt32();
            int dataSize = le.ReadInt32();
            if (dataSize < 0 || dataSize > 100_000_000)
                throw new InvalidDataException(
                    $"PIV[{i}] at {p}: numItems={numItems} dataSize={dataSize} (implausible). " +
                    $"Entered compressed at {start}, data len {data.Length}");
            le.Position += dataSize;
            le.Align4();
            le.ReadByte(); // bitSize
            le.Align4();
        }

        // FloatColors (1 PackedFloatVector, at the end)
        {
            int p = le.Position;
            uint numItems = le.ReadUInt32();
            le.ReadFloat(); // range
            le.ReadFloat(); // start
            int dataSize = le.ReadInt32();
            if (dataSize < 0 || dataSize > 100_000_000)
                throw new InvalidDataException(
                    $"FloatColors PFV at {p}: numItems={numItems} dataSize={dataSize} (implausible)");
            le.Position += dataSize;
            le.Align4();
            le.ReadByte(); // bitSize
            le.Align4();
        }

        // m_UVInfo
        le.ReadUInt32();

        int size = le.Position - start;
        var raw = new byte[size];
        Array.Copy(data, start, raw, 0, size);
        return raw;
    }

    /// <summary>
    /// Skip a PackedFloatVector (docs/20 §8.3).
    /// Empty: uint32 numItems(=0) + float range + float start + int32 dataSize(=0) + align + byte bitSize(=0) + align = 20 bytes.
    /// </summary>
    private static void SkipPackedFloatVector(ref LittleEndianReader le)
    {
        le.ReadUInt32(); // numItems
        le.ReadFloat();  // range
        le.ReadFloat();  // start
        int dataSize = le.ReadInt32();
        if (dataSize < 0 || dataSize > 100_000_000)
            throw new InvalidDataException($"PackedFloatVector: implausible dataSize {dataSize} at pos {le.Position - 4}");
        le.Position += dataSize;
        le.Align4();
        le.ReadByte();   // bitSize
        le.Align4();
    }

    /// <summary>
    /// Skip a PackedIntVector (docs/20 §8.3).
    /// Empty: uint32 numItems(=0) + int32 dataSize(=0) + align + byte bitSize(=0) + align = 12 bytes.
    /// </summary>
    private static void SkipPackedIntVector(ref LittleEndianReader le)
    {
        le.ReadUInt32(); // numItems
        int dataSize = le.ReadInt32();
        if (dataSize < 0 || dataSize > 100_000_000)
            throw new InvalidDataException($"PackedIntVector: implausible dataSize {dataSize} at pos {le.Position - 4}");
        le.Position += dataSize;
        le.Align4();
        le.ReadByte();   // bitSize
        le.Align4();
    }
}
