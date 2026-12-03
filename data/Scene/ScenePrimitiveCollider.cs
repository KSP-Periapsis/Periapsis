// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

namespace Periapsis.Data.Scene;

/// <summary>
/// Common 28-byte prefix for BoxCollider (65), SphereCollider (135), CapsuleCollider (136).
/// See docs/14 §7.21.1.
/// </summary>
public readonly record struct PrimitiveColliderCommon(
    int GameObjectFileId, long GameObjectPathId,
    int MaterialFileId, long MaterialPathId,
    bool IsTrigger, bool Enabled);

/// <summary>BoxCollider (classId 65, 52 bytes). §7.21.1.</summary>
public readonly record struct SceneBoxCollider(
    PrimitiveColliderCommon Common,
    float SizeX, float SizeY, float SizeZ,
    float CenterX, float CenterY, float CenterZ);

/// <summary>SphereCollider (classId 135, 44 bytes). §7.21.1.</summary>
public readonly record struct SceneSphereCollider(
    PrimitiveColliderCommon Common,
    float Radius,
    float CenterX, float CenterY, float CenterZ);

/// <summary>CapsuleCollider (classId 136, 52 bytes). §7.21.1.</summary>
public readonly record struct SceneCapsuleCollider(
    PrimitiveColliderCommon Common,
    float Radius, float Height,
    int Direction,
    float CenterX, float CenterY, float CenterZ);

/// <summary>
/// Parses primitive collider components from raw serialized-file bytes.
/// All three types share a 28-byte common prefix; the tail is per-class.
/// Layout per docs/14 §7.21.1.
/// </summary>
public static class ScenePrimitiveCollider
{
    /// <summary>
    /// Parse the 28-byte common prefix: two PPtrs (12 bytes each), m_IsTrigger, m_Enabled, padding.
    /// PPtr layout: m_FileID (int32, 4 bytes) + m_PathID (int64, 8 bytes) = 12 bytes.
    /// </summary>
    private static PrimitiveColliderCommon ParseCommon(ref LittleEndianReader r)
    {
        // +0  PPtr<GameObject>   m_GameObject   12 bytes
        int goFileId = r.ReadInt32();
        long goPathId = r.ReadInt64();

        // +12 PPtr<PhysicMaterial> m_Material    12 bytes
        int matFileId = r.ReadInt32();
        long matPathId = r.ReadInt64();

        // +24 u8 m_IsTrigger
        bool isTrigger = r.ReadByte() != 0;
        // +25 u8 m_Enabled
        bool enabled = r.ReadByte() != 0;
        // +26 u8[2] padding (align 4)
        r.ReadByte();
        r.ReadByte();

        return new PrimitiveColliderCommon(goFileId, goPathId, matFileId, matPathId, isTrigger, enabled);
    }

    public static SceneBoxCollider ParseBox(byte[] data)
    {
        var r = new LittleEndianReader(data, 0);
        var common = ParseCommon(ref r);
        // +28 Vector3f m_Size (12 bytes)
        float sx = r.ReadFloat();
        float sy = r.ReadFloat();
        float sz = r.ReadFloat();
        // +40 Vector3f m_Center (12 bytes)
        float cx = r.ReadFloat();
        float cy = r.ReadFloat();
        float cz = r.ReadFloat();
        return new SceneBoxCollider(common, sx, sy, sz, cx, cy, cz);
    }

    public static SceneSphereCollider ParseSphere(byte[] data)
    {
        var r = new LittleEndianReader(data, 0);
        var common = ParseCommon(ref r);
        // +28 float m_Radius (4 bytes)
        float radius = r.ReadFloat();
        // +32 Vector3f m_Center (12 bytes)
        float cx = r.ReadFloat();
        float cy = r.ReadFloat();
        float cz = r.ReadFloat();
        return new SceneSphereCollider(common, radius, cx, cy, cz);
    }

    public static SceneCapsuleCollider ParseCapsule(byte[] data)
    {
        var r = new LittleEndianReader(data, 0);
        var common = ParseCommon(ref r);
        // +28 float m_Radius (4 bytes)
        float radius = r.ReadFloat();
        // +32 float m_Height (4 bytes)
        float height = r.ReadFloat();
        // +36 int32 m_Direction (0=X, 1=Y, 2=Z)
        int direction = r.ReadInt32();
        // +40 Vector3f m_Center (12 bytes)
        float cx = r.ReadFloat();
        float cy = r.ReadFloat();
        float cz = r.ReadFloat();
        return new SceneCapsuleCollider(common, radius, height, direction, cx, cy, cz);
    }
}

/// <summary>
/// Plan 1799: a WheelCollider (Unity's wheel collider, tag 29 of a <c>.mu</c> object). Its payload is 19 floats after the tag, 80 bytes incl. the tag:
/// mass, radius, suspension distance, centre (x, y, z), the suspension spring (spring, damper, target position), then the forward and the sideways
/// friction curves (extremum slip, extremum value, asymptote slip, asymptote value, stiffness each). Payload order read from the files and checked on
/// the Firespitter biplane gear (mass 0.1, radius 0.55, travel 0.055, centre 0; the two friction curves are Unity's defaults 1, 20000, 2, 10000, 1).
/// </summary>
public sealed record SceneWheelCollider(
    float Mass,
    float Radius,
    float SuspensionDistance,
    float CenterX,
    float CenterY,
    float CenterZ,
    float SpringStiffness,
    float SpringDamper,
    float SpringTarget,
    float[] ForwardFriction,
    float[] SidewaysFriction);
