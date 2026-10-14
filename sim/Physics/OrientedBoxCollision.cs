// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// An oriented box: a centre, three unit axes (mutually perpendicular) and the half-length along each (plan 114).
/// </summary>
public readonly record struct OrientedBox(Vec3 Centre, Vec3 AxisX, Vec3 AxisY, Vec3 AxisZ, Vec3 HalfExtents)
{
    /// <summary>Radius of the sphere around the centre that holds the whole box.</summary>
    public double HalfDiagonal => HalfExtents.Magnitude;

    /// <summary>This box moved by <paramref name="offset"/>.</summary>
    public OrientedBox Translated(Vec3 offset) => this with { Centre = Centre + offset };
}

/// <summary>
/// Separating-axis test between two oriented boxes (plan 114): the 3 + 3 face axes and the 9 edge cross products,
/// skipping crosses of near-parallel edges. The overlap is the smallest penetration over the axes.
/// </summary>
public static class OrientedBoxCollision
{
    /// <summary>Cross products shorter than this (edges nearly parallel) are not axes.</summary>
    public const double ParallelEpsilon = 1e-6;

    /// <summary>
    /// <c>true</c> when the boxes overlap. <paramref name="depth"/> is the penetration along the axis of least
    /// penetration and <paramref name="normal"/> the unit vector along that axis pointing from
    /// <paramref name="a"/> to <paramref name="b"/>: moving B by <c>normal * depth</c> (or A by the opposite)
    /// separates them. Both are zero when they do not overlap.
    /// </summary>
    public static bool TryIntersect(in OrientedBox a, in OrientedBox b, out double depth, out Vec3 normal)
    {
        depth = 0;
        normal = Vec3.Zero;

        var aAxes = new[] { a.AxisX, a.AxisY, a.AxisZ };
        var bAxes = new[] { b.AxisX, b.AxisY, b.AxisZ };
        var aHalf = new[] { a.HalfExtents.X, a.HalfExtents.Y, a.HalfExtents.Z };
        var bHalf = new[] { b.HalfExtents.X, b.HalfExtents.Y, b.HalfExtents.Z };
        var delta = b.Centre - a.Centre;

        var bestDepth = double.MaxValue;
        var bestAxis = Vec3.Zero;

        bool Test(Vec3 axis)
        {
            var radiusA = 0.0;
            var radiusB = 0.0;
            for (var i = 0; i < 3; i++)
            {
                radiusA += aHalf[i] * System.Math.Abs(Vec3.Dot(aAxes[i], axis));
                radiusB += bHalf[i] * System.Math.Abs(Vec3.Dot(bAxes[i], axis));
            }

            var along = Vec3.Dot(delta, axis);
            var overlap = radiusA + radiusB - System.Math.Abs(along);
            if (overlap <= 0)
                return false;
            if (overlap < bestDepth)
            {
                bestDepth = overlap;
                bestAxis = along < 0 ? -axis : axis;
            }
            return true;
        }

        for (var i = 0; i < 3; i++)
            if (!Test(aAxes[i]))
                return false;
        for (var i = 0; i < 3; i++)
            if (!Test(bAxes[i]))
                return false;
        for (var i = 0; i < 3; i++)
            for (var j = 0; j < 3; j++)
            {
                var cross = Vec3.Cross(aAxes[i], bAxes[j]);
                var length = cross.Magnitude;
                if (length < ParallelEpsilon)
                    continue;
                if (!Test(cross / length))
                    return false;
            }

        depth = bestDepth;
        normal = bestAxis;
        return true;
    }
}
