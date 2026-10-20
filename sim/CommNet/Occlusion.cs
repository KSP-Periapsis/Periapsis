// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.CommNet;

/// <summary>A body as the line-of-sight test sees it: a sphere (commnet step 04).</summary>
/// <param name="Id">The body's id.</param>
/// <param name="Name">The body's name (shown by the debug readout; a data string, never project text).</param>
/// <param name="Centre">Centre in the common frame the nodes are in.</param>
/// <param name="RadiusMetres">The sphere's radius (the body's datum radius; terrain and atmosphere do not count, <c>[VERIFY]</c>).</param>
public sealed record CommOccluder(int Id, string Name, Vec3 Centre, double RadiusMetres);

/// <summary>
/// Line of sight between two points past a set of spheres (commnet step 04, <c>docs/plans/commnet/04-occlusion.md</c>): the straight segment is blocked by a body when its closest approach
/// to the body's centre is below the body's radius plus a margin (<see cref="CommNetTuning.OcclusionMarginMetres"/>, <c>[H]</c>). Terrain and atmosphere do not block <c>[VERIFY]</c>.
/// </summary>
public static class Occlusion
{
    /// <summary>
    /// A tolerance so an end on a body's own surface is not blocked by that body: the test sphere for a body an end stands on is shrunk to
    /// just under that end's distance from the centre. A numerical guard, not a game value.
    /// </summary>
    public const double EndpointToleranceMetres = 0.01;

    /// <summary>
    /// The closest approach of the segment a-b to <paramref name="centre"/>, in metres (the distance to the nearer end when the closest point of the line lies outside the segment).
    /// Worked relative to <paramref name="a"/> so large coordinates keep their precision.
    /// </summary>
    public static double ClosestApproach(Vec3 a, Vec3 b, Vec3 centre)
    {
        var ab = b - a;
        var ac = centre - a;
        var len2 = ab.SqrMagnitude;
        var t = len2 <= 0.0 ? 0.0 : System.Math.Clamp(Vec3.Dot(ac, ab) / len2, 0.0, 1.0);
        return (ab * t - ac).Magnitude;
    }

    /// <summary>
    /// The sphere radius the segment is tested against for one body: the body's radius plus the margin, but never more than just under the distance of either end from the body's
    /// centre (a landed vessel or a station stands on its own body's surface, and that body does not block it from the sky above its local horizon; only directions below the horizon cross the sphere).
    /// </summary>
    public static double TestRadius(CommOccluder body, Vec3 a, Vec3 b, double marginMetres)
    {
        var radius = body.RadiusMetres + marginMetres;
        var ra = (a - body.Centre).Magnitude;
        var rb = (b - body.Centre).Magnitude;
        return System.Math.Min(radius, System.Math.Min(ra, rb) - EndpointToleranceMetres);
    }

    /// <summary>The body whose sphere the segment a-b passes deepest into, or null when the line of sight is clear.</summary>
    public static CommOccluder? BlockingBody(Vec3 a, Vec3 b, IReadOnlyList<CommOccluder> bodies, double marginMetres = 0.0)
    {
        Guard.ThrowIfNull(bodies);
        CommOccluder? worst = null;
        var worstDepth = 0.0;
        foreach (var body in bodies)
        {
            if (body.RadiusMetres <= 0.0)
                continue;
            var depth = TestRadius(body, a, b, marginMetres) - ClosestApproach(a, b, body.Centre);
            if (depth > worstDepth)
            {
                worst = body;
                worstDepth = depth;
            }
        }
        return worst;
    }

    /// <summary>True when some body blocks the segment a-b.</summary>
    public static bool Blocked(Vec3 a, Vec3 b, IReadOnlyList<CommOccluder> bodies, double marginMetres = 0.0) => BlockingBody(a, b, bodies, marginMetres) is not null;
}
