// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.World;

/// <summary>
/// Plan 2119 (slice 4): the map between the world a module provider shows its mods and the sim's. The provider's world is the sim's inertial frame with the
/// second and third axes swapped (a reflection) and the controlled vessel at the origin; a vessel there is turned by <c>LookRotation(forward, up)</c> of the
/// images of its assembly axes +Z and +Y. Pure.
/// </summary>
public static class ExternalWorldFrame
{
    /// <summary>A position or direction of the provider's world as an inertial one (the swap is its own inverse).</summary>
    public static Vec3 ToInertial((double X, double Y, double Z) world) => new(world.X, world.Z, world.Y);

    /// <summary>
    /// The sim attitude (body frame to inertial, as <c>WorldVessel.Attitude</c>) of a vessel the provider shows turned by <paramref name="rotation"/> (x y z w, the
    /// vessel transform's): the attitude whose assembly +Z and +Y axes, taken to the world, are the transform's forward and up.
    /// </summary>
    public static Quat AttitudeFromWorldRotation((double X, double Y, double Z, double W) rotation)
    {
        var q = new Quat(rotation.X, rotation.Y, rotation.Z, rotation.W).Normalized;
        var forward = ToInertial(Tuple(q.Rotate(new Vec3(0, 0, 1))));
        var up = ToInertial(Tuple(q.Rotate(new Vec3(0, 1, 0))));
        var bodyForward = CraftAssembly.AssemblyToBodyPosition(new Vec3(0, 0, 1));
        var bodyUp = CraftAssembly.AssemblyToBodyPosition(new Vec3(0, 1, 0));
        // The attitude takes the frame (bodyForward, bodyUp) to (forward, up): B^-1 then A, with each frame as the rotation that has its two axes as columns.
        return (FromAxes(forward, up) * FromAxes(bodyForward, bodyUp).Inverse).Normalized;
    }

    /// <summary>The images of a vessel's assembly +Z and +Y in the provider's world for the attitude <paramref name="attitude"/>: the forward and up its transform has.</summary>
    public static (Vec3 Forward, Vec3 Up) WorldAxesOf(Quat attitude)
    {
        var forward = attitude.Rotate(CraftAssembly.AssemblyToBodyPosition(new Vec3(0, 0, 1)));
        var up = attitude.Rotate(CraftAssembly.AssemblyToBodyPosition(new Vec3(0, 1, 0)));
        return (new Vec3(forward.X, forward.Z, forward.Y), new Vec3(up.X, up.Z, up.Y));
    }

    private static (double X, double Y, double Z) Tuple(Vec3 v) => (v.X, v.Y, v.Z);

    /// <summary>The rotation whose first column is <paramref name="a"/> (the image of +X), second <paramref name="b"/> and third <c>a x b</c>; a and b are unit and square.</summary>
    private static Quat FromAxes(Vec3 a, Vec3 b)
    {
        var c = Vec3.Cross(a, b);
        // Columns a, b, c: m00 = a.X, m10 = a.Y, m20 = a.Z, m01 = b.X, m11 = b.Y, m21 = b.Z, m02 = c.X, m12 = c.Y, m22 = c.Z.
        var trace = a.X + b.Y + c.Z;
        double x, y, z, w;
        if (trace > 0)
        {
            var s = System.Math.Sqrt(trace + 1.0) * 2.0;
            w = 0.25 * s;
            x = (b.Z - c.Y) / s;
            y = (c.X - a.Z) / s;
            z = (a.Y - b.X) / s;
        }
        else if (a.X > b.Y && a.X > c.Z)
        {
            var s = System.Math.Sqrt(1.0 + a.X - b.Y - c.Z) * 2.0;
            w = (b.Z - c.Y) / s;
            x = 0.25 * s;
            y = (b.X + a.Y) / s;
            z = (c.X + a.Z) / s;
        }
        else if (b.Y > c.Z)
        {
            var s = System.Math.Sqrt(1.0 + b.Y - a.X - c.Z) * 2.0;
            w = (c.X - a.Z) / s;
            x = (b.X + a.Y) / s;
            y = 0.25 * s;
            z = (c.Y + b.Z) / s;
        }
        else
        {
            var s = System.Math.Sqrt(1.0 + c.Z - a.X - b.Y) * 2.0;
            w = (a.Y - b.X) / s;
            x = (c.X + a.Z) / s;
            y = (c.Y + b.Z) / s;
            z = 0.25 * s;
        }
        return new Quat(x, y, z, w).Normalized;
    }
}
