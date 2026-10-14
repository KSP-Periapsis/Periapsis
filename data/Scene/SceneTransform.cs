// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Quaternion (4 floats, docs/14 §7.9).
/// </summary>
public readonly struct SceneQuaternion
{
    public float X { get; }
    public float Y { get; }
    public float Z { get; }
    public float W { get; }

    public SceneQuaternion(float x, float y, float z, float w)
    {
        X = x; Y = y; Z = z; W = w;
    }

    public static SceneQuaternion Identity => new(0, 0, 0, 1);
}

/// <summary>
/// Parsed Transform (classId 4 and 224, docs/14 §7.9). Full TRS retained.
/// The probe originally skipped 40 bytes here (the TRS); docs/17 §12 records that nothing
/// in this feature works without them.
/// </summary>
public sealed class SceneTransform
{
    /// <summary>PPtr to the owning GameObject.</summary>
    public (int FileId, long PathId) GameObject { get; init; }

    /// <summary>PPtr to the parent Transform. {0, 0} for a root Transform.</summary>
    public (int FileId, long PathId) Father { get; init; }

    /// <summary>PPtrs to child Transforms.</summary>
    public IReadOnlyList<(int FileId, long PathId)> Children { get; init; } = Array.Empty<(int, long)>();

    /// <summary>Local rotation quaternion.</summary>
    public SceneQuaternion LocalRotation { get; init; }

    /// <summary>Local position (3 floats).</summary>
    public (float X, float Y, float Z) LocalPosition { get; init; }

    /// <summary>Local scale (3 floats).</summary>
    public (float X, float Y, float Z) LocalScale { get; init; }

    /// <summary>
    /// Parse a Transform from raw object bytes (docs/14 §7.9).
    /// Layout: m_GameObject, m_LocalRotation, m_LocalPosition, m_LocalScale, m_Children, m_Father.
    /// No strings, no alignment padding — everything is already 4-byte aligned.
    /// Handles both classId 4 (Transform) and classId 224 (RectTransform); for RectTransform,
    /// the additional anchor fields after the base layout are ignored.
    /// </summary>
    public static SceneTransform Parse(byte[] data)
    {
        Guard.ThrowIfNull(data);
        var le = new LittleEndianReader(data, 0);

        // PPtr<GameObject> m_GameObject — 12 bytes
        int goFileId = le.ReadInt32();
        long goPathId = le.ReadInt64();

        // Quaternionf m_LocalRotation — 4 floats, 16 bytes
        float rotX = le.ReadFloat();
        float rotY = le.ReadFloat();
        float rotZ = le.ReadFloat();
        float rotW = le.ReadFloat();

        // Vector3f m_LocalPosition — 3 floats, 12 bytes
        float posX = le.ReadFloat();
        float posY = le.ReadFloat();
        float posZ = le.ReadFloat();

        // Vector3f m_LocalScale — 3 floats, 12 bytes
        float scaleX = le.ReadFloat();
        float scaleY = le.ReadFloat();
        float scaleZ = le.ReadFloat();

        // m_Children — int32 count + count * PPtr<Transform>
        int childCount = le.ReadInt32();
        if (childCount < 0 || childCount > 100_000)
            throw new InvalidDataException($"implausible Transform children count {childCount}");

        var children = new List<(int, long)>(childCount);
        for (int i = 0; i < childCount; i++)
        {
            int childFileId = le.ReadInt32();
            long childPathId = le.ReadInt64();
            children.Add((childFileId, childPathId));
        }

        // PPtr<Transform> m_Father — 12 bytes
        int fatherFileId = le.ReadInt32();
        long fatherPathId = le.ReadInt64();

        return new SceneTransform
        {
            GameObject = (goFileId, goPathId),
            Father = (fatherFileId, fatherPathId),
            Children = children,
            LocalRotation = new SceneQuaternion(rotX, rotY, rotZ, rotW),
            LocalPosition = (posX, posY, posZ),
            LocalScale = (scaleX, scaleY, scaleZ),
        };
    }
}
