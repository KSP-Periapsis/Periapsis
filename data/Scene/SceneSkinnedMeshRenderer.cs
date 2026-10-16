// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Parsed SkinnedMeshRenderer (classId 137) tail (docs/14 §7.19.9).
/// Reads m_Mesh, m_Bones, m_RootBone, and m_AABB from the SkinnedMeshRenderer-specific tail
/// after the shared Renderer prefix.
/// </summary>
public sealed class SceneSkinnedMeshRenderer
{
    /// <summary>PPtr to the Mesh (classId 43).</summary>
    public (int FileId, long PathId) Mesh { get; init; }

    /// <summary>PPtrs to bone Transforms.</summary>
    public IReadOnlyList<(int FileId, long PathId)> Bones { get; init; } = Array.Empty<(int, long)>();

    /// <summary>PPtr to the root bone Transform.</summary>
    public (int FileId, long PathId) RootBone { get; init; }

    /// <summary>Bounding box centre.</summary>
    public (float X, float Y, float Z) AABBCenter { get; init; }

    /// <summary>Bounding box half-extent.</summary>
    public (float X, float Y, float Z) AABBExtent { get; init; }

    /// <summary>
    /// Parse a SkinnedMeshRenderer from raw object bytes (docs/14 §7.19.9).
    /// Skips the 64-byte renderer prefix and m_Materials, then reads the SkinnedMeshRenderer-specific tail.
    /// </summary>
    public static SceneSkinnedMeshRenderer? Parse(byte[] data)
    {
        Guard.ThrowIfNull(data);
        if (data.Length < 32) return null;

        // Plan 287: a renderer is not a MonoBehaviour. The shared Renderer prefix is the fixed 64 bytes SceneMeshRenderer reads
        // (component pointer, flags, layer mask, priority, lightmap index and tiling), then m_Materials. The earlier code read a
        // MonoBehaviour header here (script pointer and name string), landed in the wrong place, and returned null for every
        // skinned renderer, so the flag and rope on the pad had no mesh (docs/14 section 7.19.6, 7.19.9).
        if (data.Length < 68) return null;
        var le = new LittleEndianReader(data, 64);

        // Skip the shared Renderer prefix: m_Materials (vector of PPtr<Material>)
        // int32 count, then count * 12 bytes
        if (le.Position + 4 > data.Length) return null;
        int materialCount = le.ReadInt32();
        if (materialCount < 0 || materialCount > 1000) return null;
        le.Position += materialCount * 12;

        // The rest of the shared Renderer: static-batch window (4), batch root, probe anchor and probe volume pointers (3 x 12),
        // sorting layer id (4) and sorting layer + order (2 + 2) = 48 bytes. The skinned tail starts after them.
        le.Position += 48;

        // Now the SkinnedMeshRenderer-specific tail (docs/14 §7.19.9)
        // int32 m_Quality
        if (le.Position + 4 > data.Length) return null;
        le.ReadInt32(); // m_Quality

        // bool m_UpdateWhenOffscreen, bool m_SkinnedMotionVectors, align to 4
        if (le.Position + 4 > data.Length) return null;
        le.ReadByte(); // m_UpdateWhenOffscreen
        le.ReadByte(); // m_SkinnedMotionVectors
        le.Align4();

        // PPtr<Mesh> m_Mesh (12 bytes)
        if (le.Position + 12 > data.Length) return null;
        int meshFileId = le.ReadInt32();
        long meshPathId = le.ReadInt64();

        // vector<PPtr<Transform>> m_Bones
        if (le.Position + 4 > data.Length) return null;
        int boneCount = le.ReadInt32();
        if (boneCount < 0 || boneCount > 1000) return null;
        var bones = new List<(int, long)>(boneCount);
        for (int i = 0; i < boneCount; i++)
        {
            if (le.Position + 12 > data.Length) return null;
            int boneFileId = le.ReadInt32();
            long bonePathId = le.ReadInt64();
            bones.Add((boneFileId, bonePathId));
        }

        // vector<float> m_BlendShapeWeights
        if (le.Position + 4 > data.Length) return null;
        int blendWeightCount = le.ReadInt32();
        if (blendWeightCount < 0 || blendWeightCount > 10000) return null;
        le.Position += blendWeightCount * 4; // skip the float data

        // PPtr<Transform> m_RootBone (12 bytes)
        if (le.Position + 12 > data.Length) return null;
        int rootBoneFileId = le.ReadInt32();
        long rootBonePathId = le.ReadInt64();

        // AABB m_AABB (24 bytes: Vector3f center + Vector3f extent)
        if (le.Position + 24 > data.Length) return null;
        float cx = le.ReadFloat(), cy = le.ReadFloat(), cz = le.ReadFloat();
        float ex = le.ReadFloat(), ey = le.ReadFloat(), ez = le.ReadFloat();

        // bool m_DirtyAABB + align
        if (le.Position + 4 > data.Length) return null;
        le.ReadByte(); // m_DirtyAABB
        le.Align4();

        return new SceneSkinnedMeshRenderer
        {
            Mesh = (meshFileId, meshPathId),
            Bones = bones,
            RootBone = (rootBoneFileId, rootBonePathId),
            AABBCenter = (cx, cy, cz),
            AABBExtent = (ex, ey, ez),
        };
    }
}
