// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Geometry;

namespace Periapsis.Data.Parts;

/// <summary>
/// Plan 1737: the faces of a wheel's tyre along its axle, from the support points of the part's drawn model. The part's drag-cube box is the whole part (bracket, arm and
/// tyre), so it is not the tyre's width. The tyre is the points at or beyond <see cref="RimFraction"/> of the wheel's radius from the axle line; the bracket and the hub
/// sit nearer the axle. The faces are the least and greatest coordinate of those points along the axle, in the part's own (unflipped) frame and metres.
/// </summary>
public static class TyreFaces
{
    /// <summary>The share of the wheel radius a point must reach from the axle line to count as tyre (the tread and the rim edge sit at the radius; a bracket sits inside it).</summary>
    public const double RimFraction = 0.85;

    /// <summary>
    /// The tyre's faces along <paramref name="axle"/> (a unit vector in the part's frame) from the points of its support hull, for a wheel of <paramref name="radiusMetres"/>.
    /// False when no point reaches the rim (no width is known).
    /// </summary>
    public static bool TryFromHull(IReadOnlyList<Vec3d> points, (double X, double Y, double Z) axle, double radiusMetres, out double minAlong, out double maxAlong)
    {
        minAlong = 0.0;
        maxAlong = 0.0;
        if (points is null || points.Count == 0 || !(radiusMetres > 0))
            return false;
        var rim = RimFraction * radiusMetres;
        var rimSquared = rim * rim;
        var any = false;
        foreach (var p in points)
        {
            var along = p.X * axle.X + p.Y * axle.Y + p.Z * axle.Z;
            var radialSquared = p.X * p.X + p.Y * p.Y + p.Z * p.Z - along * along;
            if (radialSquared < rimSquared)
                continue;
            if (!any)
            {
                minAlong = maxAlong = along;
                any = true;
            }
            else
            {
                minAlong = System.Math.Min(minAlong, along);
                maxAlong = System.Math.Max(maxAlong, along);
            }
        }
        return any && maxAlong > minAlong;
    }

    /// <summary>
    /// The rim points of a wheel: the support points at or beyond <see cref="RimFraction"/> of <paramref name="radiusMetres"/> from the axle line, in the
    /// part's own frame. Plan 1742: these are the tyre's solid body, which a rolled wheel rests on. Empty when no point reaches the rim.
    /// </summary>
    public static List<Vec3d> RimPoints(IReadOnlyList<Vec3d> points, (double X, double Y, double Z) axle, double radiusMetres)
    {
        var rimPoints = new List<Vec3d>();
        if (points is null || points.Count == 0 || !(radiusMetres > 0))
            return rimPoints;
        var rim = RimFraction * radiusMetres;
        var rimSquared = rim * rim;
        foreach (var p in points)
        {
            var along = p.X * axle.X + p.Y * axle.Y + p.Z * axle.Z;
            var radialSquared = p.X * p.X + p.Y * p.Y + p.Z * p.Z - along * along;
            if (radialSquared >= rimSquared)
                rimPoints.Add(p);
        }
        return rimPoints;
    }
}
