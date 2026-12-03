// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Periapsis.Data.Scene;

namespace Periapsis.Data.Parts;

/// <summary>
/// Plan 1799: the wheel spec of a part whose wheel is a Unity WheelCollider in a mod's model (<see cref="WheelPartData.ColliderWheelSource"/>): the
/// collider's radius and travel, and the direction its suspension runs (its own down, carried through the model's transforms into the part). The
/// stock wheel numbers that a collider does not carry (the rated load, the grip scale, the spring ratio) take the stock defaults [H]; the live values
/// (radius, travel, spring, damper, torques) are read from the collider each step by the native layer.
/// </summary>
public static class WheelColliderSpec
{
    /// <summary>[H] The rated load of a stock small gear (tonnes), the grip scale of a collider's contact.</summary>
    public const double DefaultMaximumLoadTonnes = 10.0;

    /// <summary>[H] The stock wheel modules' default spring and damper ratios (WheelPartData's defaults).</summary>
    public const double DefaultSpringRatio = 28.0;
    public const double DefaultDamperRatio = 2.0;

    /// <summary>[H] Travel used when the collider gives none.</summary>
    public const double FallbackTravelMetres = 0.2;

    /// <summary>The spec of a collider named <paramref name="name"/>, its suspension running along <paramref name="downInPart"/> (part frame, unit).</summary>
    public static WheelSpec Build(string name, SceneWheelCollider collider, (double X, double Y, double Z) downInPart) =>
        new(
            WheelName: name,
            RadiusMetres: collider.Radius > 0 ? collider.Radius : 0.5,
            SpringRatio: DefaultSpringRatio,
            DamperRatio: DefaultDamperRatio,
            SuspensionDistanceMetres: collider.SuspensionDistance > 0 ? collider.SuspensionDistance : FallbackTravelMetres,
            MaximumLoadTonnes: DefaultMaximumLoadTonnes,
            MaxBrakeTorque: 0.0,
            SteeringRangeDegreesOrZero: 0.0,
            WheelSpeedMax: 0.0,
            HasMotor: true,
            Kind: WheelKind.Motorized,
            HasBrakes: true,
            ModelColliderName: name,
            SuspensionAxisLocal: downInPart);

    /// <summary>
    /// The first WheelCollider in the model trees <paramref name="roots"/> (depth first), with its name and the direction of its own down (-Y) in the
    /// root frame, the rotations of every transform from the root down to it applied. Returns false when no root holds one.
    /// </summary>
    public static bool TryFind(IEnumerable<ObjectNode> roots, out SceneWheelCollider collider, out (double X, double Y, double Z) down, out string name)
    {
        foreach (var root in roots)
            if (Search(root, Identity, out collider, out down, out name))
                return true;
        collider = null!;
        down = (0, -1, 0);
        name = "";
        return false;
    }

    private static readonly float[] Identity = { 0f, 0f, 0f, 1f };

    private static bool Search(ObjectNode node, float[] parentRotation, out SceneWheelCollider collider, out (double X, double Y, double Z) down, out string name)
    {
        var rotation = Multiply(parentRotation, node.Rotation is { Length: >= 4 } r ? r : Identity);
        if (node.WheelCollider is { } found)
        {
            collider = found;
            down = Rotate(rotation, 0, -1, 0);
            name = node.Name;
            return true;
        }
        foreach (var child in node.Children)
            if (Search(child, rotation, out collider, out down, out name))
                return true;
        collider = null!;
        down = (0, -1, 0);
        name = "";
        return false;
    }

    // Unity quaternions (x, y, z, w), Hamilton product: a then b.
    private static float[] Multiply(float[] a, float[] b) => new float[]
    {
        a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1],
        a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0],
        a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3],
        a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2],
    };

    private static (double X, double Y, double Z) Rotate(float[] q, double x, double y, double z)
    {
        double qx = q[0], qy = q[1], qz = q[2], w = q[3];
        // t = 2 (u x v); v' = v + w t + u x t, with u = (qx, qy, qz).
        double tx = 2 * (qy * z - qz * y), ty = 2 * (qz * x - qx * z), tz = 2 * (qx * y - qy * x);
        return (x + w * tx + (qy * tz - qz * ty), y + w * ty + (qz * tx - qx * tz), z + w * tz + (qx * ty - qy * tx));
    }
}
