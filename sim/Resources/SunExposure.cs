// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using static System.Math;

namespace Periapsis.Sim.Resources;

/// <summary>
/// Plan 1140: how much of the star's disc a point sees past the bodies that block it, 0 (umbra) to 1 (full sun), with a penumbra from the star's angular size.
/// The one function the solar panels, the electrical catch-up and the heads' body shading all read, so a drawn eclipse and the panel output always agree.
/// Each body is a disc of angular radius asin(R/d) on the sky; the star's visible share is one minus the overlap of the two discs over the star's disc.
/// Several occluders are combined by multiplying their visible shares (exact for one, a close bound where two overlap).
/// </summary>
public static class SunExposure
{
    /// <summary>One body that may block the star: its centre and radius, in the same inertial frame as the point.</summary>
    public readonly record struct Occluder(int BodyId, Vec3 Centre, double Radius);

    /// <summary>Visible share (0..1) of a star disc of angular radius <paramref name="sunAngular"/> past a body disc of angular radius <paramref name="bodyAngular"/> whose centre is <paramref name="separation"/> away (all radians).</summary>
    public static double VisibleShare(double sunAngular, double bodyAngular, double separation)
    {
        if (sunAngular <= 0.0)
            return separation < bodyAngular ? 0.0 : 1.0;
        if (separation >= sunAngular + bodyAngular)
            return 1.0;
        if (separation <= Abs(bodyAngular - sunAngular))
            return bodyAngular >= sunAngular ? 0.0 : 1.0 - bodyAngular * bodyAngular / (sunAngular * sunAngular);
        var rs = sunAngular;
        var rb = bodyAngular;
        var d = separation;
        var a = rs * rs * Acos(Clamp((d * d + rs * rs - rb * rb) / (2.0 * d * rs), -1.0, 1.0));
        var b = rb * rb * Acos(Clamp((d * d + rb * rb - rs * rs) / (2.0 * d * rb), -1.0, 1.0));
        var k = 0.5 * Sqrt(Max(0.0, (-d + rs + rb) * (d + rs - rb) * (d - rs + rb) * (d + rs + rb)));
        var overlap = a + b - k;
        return Clamp(1.0 - overlap / (PI * rs * rs), 0.0, 1.0);
    }

    /// <summary>Full-sun share of <paramref name="point"/> past the given occluders (those not in the way are skipped cheaply).</summary>
    public static double Fraction(Vec3 point, Vec3 sunCentre, double sunRadius, IReadOnlyList<Occluder> occluders)
    {
        var toSun = sunCentre - point;
        var sunDist = toSun.Magnitude;
        if (sunDist < 1e-6)
            return 1.0;
        var sunDir = toSun / sunDist;
        var sunAngular = sunRadius > 0.0 ? Asin(Min(1.0, sunRadius / sunDist)) : 0.0;
        var share = 1.0;
        for (var i = 0; i < occluders.Count; i++)
        {
            var o = occluders[i];
            var oc = o.Centre - point;
            var dist = oc.Magnitude;
            if (dist <= o.Radius)
                return 0.0; // inside the body
            if (dist >= sunDist)
                continue; // beyond the star
            var cos = Vec3.Dot(oc, sunDir) / dist;
            var separation = Acos(Clamp(cos, -1.0, 1.0));
            var bodyAngular = Asin(Min(1.0, o.Radius / dist));
            if (separation >= sunAngular + bodyAngular)
                continue;
            share *= VisibleShare(sunAngular, bodyAngular, separation);
            if (share <= 0.0)
                return 0.0;
        }
        return share;
    }

    /// <summary>
    /// The occluder set for a point: every body but the star with a radius. <paramref name="excludeBodyId"/> leaves one out (a body shading itself is not an eclipse).
    /// Allocates the list; a caller that runs every frame keeps and refills one with the list overload.
    /// </summary>
    public static List<Occluder> Collect(IReadOnlyDictionary<int, Vec3> bodyPositions, IReadOnlyList<BodyRecord> bodies, int sunBodyId, int excludeBodyId = -1)
    {
        var list = new List<Occluder>(bodies.Count);
        Collect(list, bodyPositions, bodies, sunBodyId, excludeBodyId);
        return list;
    }

    /// <summary>The occluder set into a list the caller owns (cleared first).</summary>
    public static void Collect(List<Occluder> into, IReadOnlyDictionary<int, Vec3> bodyPositions, IReadOnlyList<BodyRecord> bodies, int sunBodyId, int excludeBodyId = -1)
    {
        into.Clear();
        for (var b = 0; b < bodies.Count; b++)
        {
            var body = bodies[b];
            if (body.Id == sunBodyId || body.Id == excludeBodyId)
                continue;
            if (body.EquatorialRadius is not double radius || radius <= 0 || !bodyPositions.TryGetValue(body.Id, out var pos))
                continue;
            into.Add(new Occluder(body.Id, pos, radius));
        }
    }

    /// <summary>Sun share at a point from the world's body positions: the shared call the electrical step and the heads use.</summary>
    public static double At(IReadOnlyDictionary<int, Vec3> bodyPositions, IReadOnlyList<BodyRecord> bodies, Vec3 point, int sunBodyId, int excludeBodyId = -1)
    {
        if (!bodyPositions.TryGetValue(sunBodyId, out var sunPos))
            return 1.0;
        var sunRadius = 0.0;
        for (var b = 0; b < bodies.Count; b++)
        {
            if (bodies[b].Id == sunBodyId && bodies[b].EquatorialRadius is double r)
                sunRadius = r;
        }
        // A list per thread, refilled each call: the electrical step calls this every tick and must not allocate.
        var list = _scratch ??= new List<Occluder>(16);
        Collect(list, bodyPositions, bodies, sunBodyId, excludeBodyId);
        return Fraction(point, sunPos, sunRadius, list);
    }

    [System.ThreadStatic]
    private static List<Occluder>? _scratch;
}
