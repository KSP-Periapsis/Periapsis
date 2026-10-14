// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Parsed GameObject (classId 1, docs/14 §7.5). Component PPtr array, m_Layer, m_Name, m_IsActive.
/// Replaces the two duplicated private name-only helpers that were in CelestialBodyReader and OrbitReader.
/// </summary>
public sealed class SceneGameObject
{
    /// <summary>Component PPtr array: each entry is (m_FileID, m_PathID), 12 bytes each.</summary>
    public IReadOnlyList<(int FileId, long PathId)> Components { get; init; } = Array.Empty<(int, long)>();

    /// <summary>m_Layer (docs/14 §7.5).</summary>
    public uint Layer { get; init; }

    /// <summary>m_Name — the GameObject's name (docs/14 §7.5).</summary>
    public string Name { get; init; } = "";

    /// <summary>m_Tag (docs/14 §7.5) — the uint16 between m_Name and m_IsActive.</summary>
    public ushort Tag { get; init; }

    /// <summary>m_IsActive (docs/14 §7.5).</summary>
    public bool IsActive { get; init; }

    /// <summary>
    /// Parse a GameObject from raw object bytes (docs/14 §7.5).
    /// </summary>
    public static SceneGameObject Parse(byte[] data)
    {
        Guard.ThrowIfNull(data);
        var le = new LittleEndianReader(data, 0);
        int limit = data.Length;

        int componentCount = le.ReadInt32();
        if (componentCount < 0 || componentCount > 10000)
            throw new InvalidDataException($"implausible GameObject component count {componentCount}");

        var components = new List<(int, long)>(componentCount);
        for (int i = 0; i < componentCount; i++)
        {
            int fileId = le.ReadInt32();
            long pathId = le.ReadInt64();
            components.Add((fileId, pathId));
        }

        uint layer = le.ReadUInt32();

        string name = le.ReadAlignedString(limit);

        // m_Tag is a uint16 and sits between m_Name and m_IsActive (docs/14 §7.5). It was
        // previously not read, so m_IsActive took the low byte of the tag instead: every
        // Untagged object (tag 0) decoded as IsActive == false. That made all 48 of level12's
        // interior nodes inactive, which is why the editor interiors built and then rendered
        // nothing at all.
        ushort tag = (ushort)le.ReadInt16();

        bool isActive = le.ReadByte() != 0;

        return new SceneGameObject
        {
            Components = components,
            Layer = layer,
            Name = name,
            Tag = tag,
            IsActive = isActive,
        };
    }
}
