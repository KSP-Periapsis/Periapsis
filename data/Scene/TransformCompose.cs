// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Composes a local transform with its parent's (plan 223): <c>position = parentPos + parentRot * (parentScale * local)</c>,
/// <c>rotation = parentRot * localRot</c>. Pure maths, no engine types.
/// </summary>
public static class TransformCompose
{
    public static SceneQuaternion Multiply(SceneQuaternion a, SceneQuaternion b) => new(
        a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
        a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
        a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
        a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

    public static (float X, float Y, float Z) Rotate(SceneQuaternion q, (float X, float Y, float Z) v)
    {
        // v' = v + 2w(u x v) + 2 u x (u x v), u = (q.x, q.y, q.z)
        float ux = q.X, uy = q.Y, uz = q.Z;
        float cx = uy * v.Z - uz * v.Y, cy = uz * v.X - ux * v.Z, cz = ux * v.Y - uy * v.X;
        float dx = uy * cz - uz * cy, dy = uz * cx - ux * cz, dz = ux * cy - uy * cx;
        return (v.X + 2f * (q.W * cx + dx), v.Y + 2f * (q.W * cy + dy), v.Z + 2f * (q.W * cz + dz));
    }

    public static ((float X, float Y, float Z) Position, SceneQuaternion Rotation) Apply(
        (float X, float Y, float Z) parentPosition, SceneQuaternion parentRotation, (float X, float Y, float Z) parentScale,
        (float X, float Y, float Z) localPosition, SceneQuaternion localRotation)
    {
        var scaled = (localPosition.X * parentScale.X, localPosition.Y * parentScale.Y, localPosition.Z * parentScale.Z);
        var r = Rotate(parentRotation, scaled);
        return ((parentPosition.X + r.X, parentPosition.Y + r.Y, parentPosition.Z + r.Z), Multiply(parentRotation, localRotation));
    }
}
