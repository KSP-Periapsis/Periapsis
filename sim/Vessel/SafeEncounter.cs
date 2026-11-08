// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Vessel;

/// <summary>
/// Plan 1590: what a transfer planner aims at. A Lambert path aimed at the target's centre is bent by the target's pull into the surface (the drawn encounter of a plan with a 963 km "closest approach" had a
/// periapsis of minus 248 km), so the plan aims for an encounter whose periapsis, as the map draws it (the patched conics of the planned path), is a chosen height above the surface: the aim point is moved
/// off the centre in the B-plane (perpendicular to the arrival's relative velocity) and the offset is solved until the drawn periapsis is that height.
/// </summary>
public static class SafeEncounter
{
    /// <summary>The wanted height of the periapsis above the surface (above the atmosphere's top where there is one) is this share of the body's radius, at least <see cref="MinimumAltitudeMetres"/>: far enough off that the aim's error cannot put the pass into the ground, near enough to be a useful flyby or capture.</summary>
    public const double RadiusShare = 0.1;

    /// <summary>The least wanted height of the periapsis above the surface, or above the top of the atmosphere (m).</summary>
    public const double MinimumAltitudeMetres = 10_000.0;

    /// <summary>The periapsis counts as on target when it is this share of the wanted height away from it.</summary>
    public const double ToleranceShare = 0.15;

    /// <summary>The wanted periapsis height above the surface: the top of the atmosphere (if any) plus <see cref="RadiusShare"/> of the radius, at least <see cref="MinimumAltitudeMetres"/>.</summary>
    public static double WantedAltitude(BodyRecord body)
    {
        var radius = body.EquatorialRadius ?? 0.0;
        return (body.AtmosphereTopAltitude ?? 0.0) + System.Math.Max(MinimumAltitudeMetres, RadiusShare * radius);
    }

    /// <summary>The wanted periapsis radius (m from the body's centre).</summary>
    public static double WantedRadius(BodyRecord body) => (body.EquatorialRadius ?? 0.0) + WantedAltitude(body);

    /// <summary>The highest periapsis radius a plan may report as safe: twice the wanted height above the surface.</summary>
    public static double BandHighRadius(BodyRecord body) => (body.EquatorialRadius ?? 0.0) + 2.0 * WantedAltitude(body);

    /// <summary>The lowest periapsis radius a plan may report as safe: above the surface and the atmosphere's top by half the radius share (at least half the minimum height).</summary>
    public static double BandLowRadius(BodyRecord body)
    {
        var radius = body.EquatorialRadius ?? 0.0;
        return radius + (body.AtmosphereTopAltitude ?? 0.0) + 0.5 * System.Math.Max(MinimumAltitudeMetres, RadiusShare * radius);
    }

    /// <summary>True when a drawn periapsis radius is inside the band (above the surface and the atmosphere, not far beyond the wanted height).</summary>
    public static bool InBand(BodyRecord body, double periapsisRadius) =>
        periapsisRadius >= BandLowRadius(body) && periapsisRadius <= BandHighRadius(body);

    /// <summary>
    /// The direction of the aim offset: the target's radial direction (away from the centre body) with its part along the arrival's relative velocity taken out, so it lies in the B-plane.
    /// </summary>
    public static Vec3 OffsetDirection(Vec3 targetPosition, Vec3 relativeVelocity)
    {
        var radial = targetPosition.Normalized;
        var speed = relativeVelocity.Magnitude;
        if (!(speed > 1e-9))
            return radial;
        var along = relativeVelocity / speed;
        var d = radial - along * Vec3.Dot(radial, along);
        if (d.Magnitude > 1e-6)
            return d.Normalized;
        var other = System.Math.Abs(along.Z) < 0.9 ? new Vec3(0.0, 0.0, 1.0) : new Vec3(1.0, 0.0, 0.0);
        return Vec3.Cross(along, other).Normalized;
    }

    /// <summary>The impact parameter of a pass with periapsis radius <paramref name="rp"/> at the speed <paramref name="vInfinity"/> about a body of <paramref name="mu"/> (where the search starts).</summary>
    public static double ImpactParameter(double mu, double rp, double vInfinity)
    {
        var v2 = vInfinity * vInfinity;
        return v2 > 1e-9 ? rp * System.Math.Sqrt(1.0 + 2.0 * mu / (rp * v2)) : rp;
    }

    /// <summary>Where the offset search starts: the impact parameter of the wanted periapsis at the arrival speed, at most <see cref="MaxStartSphereShare"/> of the target's sphere (a slow arrival's focusing gives an absurd figure).</summary>
    public static double StartOffset(BodyRecord target, double arrivalSpeed) =>
        System.Math.Min(ImpactParameter(target.Mu, WantedRadius(target), arrivalSpeed), MaxStartSphereShare * target.SphereOfInfluenceRadius);

    /// <summary>The largest start of the offset search, as a share of the target's sphere radius.</summary>
    public const double MaxStartSphereShare = 0.1;

    /// <summary>The samples of the path the map draws a planned path with: the entry to the target's sphere is found on this grid, so the periapsis of the patch (about 2 percent of it) depends on it and the plan must ask with the map's number.</summary>
    public const int MapSamples = 1024;

    /// <summary>
    /// The periapsis radius (m from the target's centre) of the encounter patch the map draws for the departure <paramref name="node"/> (the patched conics of the path after it), or null when the path has none.
    /// </summary>
    public static double? DrawnPeriapsis(RailsVessel chaser, IReadOnlyList<BodyRecord> bodies, ManoeuvreNode node, int targetBodyId, int samples = MapSamples)
    {
        try
        {
            var (pos, vel) = BodyPropagator.ComputeAll(bodies, node.UniversalTime);
            var atBurn = new RailsVessel(chaser.DominantBodyId, chaser.Elements, node.UniversalTime);
            var after = RailsPropagator.ApplyImpulsiveDeltaVLocal(atBurn, bodies, pos, node.DeltaVPrograde, node.DeltaVNormal, node.DeltaVRadial, vel);
            BodyRecord? dominant = null;
            BodyRecord? target = null;
            foreach (var b in bodies)
            {
                if (b.Id == chaser.DominantBodyId)
                    dominant = b;
                if (b.Id == targetBodyId)
                    target = b;
            }
            if (dominant is null || target is null)
                return null;
            var path = ForwardOrbitPath.Sample(after, bodies, pos, vel, node.UniversalTime, samples, dominant.Value.EquatorialRadius ?? 0.0);
            foreach (var patch in path.Patches)
            {
                if (patch.BodyId == targetBodyId)
                    return PatchGeometry.TryPeriapsis(target.Value.Mu, patch, out var r, out _, out _) ? r : null;
            }
        }
        catch (ArgumentException)
        {
        }
        return null;
    }

    /// <summary>
    /// Solves the aim offset (m; <paramref name="nodeAt"/> builds the node for an offset) for which the drawn periapsis (<paramref name="periapsisOf"/>) is the target's wanted radius, within
    /// <see cref="ToleranceShare"/> of the wanted height. The periapsis grows with the offset (about linearly for a fast arrival, with its square where the target's pull focuses the path), so the search takes a
    /// secant step on the logarithms inside a bracket every evaluation narrows; a path that misses the sphere counts as a periapsis too large.
    /// </summary>
    public static bool TrySolve(
        Func<double, ManoeuvreNode?> nodeAt,
        Func<ManoeuvreNode, double?> periapsisOf,
        BodyRecord target,
        double startOffset,
        out ManoeuvreNode node,
        out double periapsis,
        int maxEvaluations = 14)
    {
        node = default;
        periapsis = 0.0;
        var wanted = WantedRadius(target);
        var tolerance = ToleranceShare * WantedAltitude(target);
        // lo: the largest offset known to give a periapsis under the wanted one; hi: the smallest that gave one over it (or no encounter at all, with no periapsis value).
        double lo = 0.0, peLo = 0.0, hi = double.PositiveInfinity, peHi = double.NaN;
        var b = startOffset;
        for (var i = 0; i < maxEvaluations; i++)
        {
            var n = nodeAt(b);
            double? pe = n is { } built ? periapsisOf(built) : null;
            if (n is { } ok && pe is double p && System.Math.Abs(p - wanted) < tolerance)
            {
                node = ok;
                periapsis = p;
                return true;
            }
            if (pe is double p2 && p2 < wanted)
            {
                lo = b;
                peLo = p2;
            }
            else
            {
                hi = b;
                peHi = pe is double p3 ? p3 : double.NaN;
            }

            double next;
            if (lo > 0.0 && double.IsFinite(hi) && !double.IsNaN(peHi) && peLo > 0.0 && peHi > peLo)
            {
                // Interpolate on the logarithms between the two ends.
                var f = (System.Math.Log(wanted) - System.Math.Log(peLo)) / (System.Math.Log(peHi) - System.Math.Log(peLo));
                next = lo * System.Math.Pow(hi / lo, System.Math.Clamp(f, 0.05, 0.95));
            }
            else if (double.IsFinite(hi) && !double.IsNaN(peHi) && lo <= 0.0 && peHi > 0.0)
            {
                next = System.Math.Max(0.2 * hi, hi * wanted / peHi);
            }
            else if (!double.IsFinite(hi) && lo > 0.0 && peLo > 0.0)
            {
                next = System.Math.Min(4.0 * lo, lo * wanted / peLo);
            }
            else if (double.IsFinite(hi))
            {
                next = 0.5 * (lo + hi);
            }
            else
            {
                next = 1.5 * b;
            }
            if (double.IsFinite(hi) && (next <= lo || next >= hi))
                next = 0.5 * (lo + hi);
            b = next;
        }
        return false;
    }
}
