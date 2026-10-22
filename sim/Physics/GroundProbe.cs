// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Point and normal at a ray-ground intersection in body-fixed frame (plan 068 Block 2).
/// All coordinates are body-fixed (body centre origin, metres), and all magnitudes are metres.
/// </summary>
public readonly record struct GroundHit(
    Vec3 Point,
    Vec3 Normal,
    double Distance)
{
    /// <summary>Intersection point in body-fixed frame (m from body centre).</summary>
    public Vec3 Point { get; init; } = Point;

    /// <summary>Surface normal in body-fixed frame, pointing away from body.</summary>
    public Vec3 Normal { get; init; } = Normal;

    /// <summary>Distance along the ray from origin to hit point (m).</summary>
    public double Distance { get; init; } = Distance;
}

/// <summary>
/// Ground query for body-fixed rays: terrain height, pad deck, or test planes (plan 068 Block 2).
/// All coordinates are body-fixed (body centre origin, metres).
/// </summary>
public interface IGroundProbe
{
    /// <summary>
    /// Cast a ray in body-fixed frame and find the first surface intersection.
    /// </summary>
    /// <param name="origin">Ray origin in body-fixed frame (m from body centre).</param>
    /// <param name="unitDirection">Ray direction, must be unit length (normalized).</param>
    /// <param name="maxLength">Maximum search distance along the ray (m). A hit beyond this returns false.</param>
    /// <param name="hit">Intersection point, normal, and distance if found.</param>
    /// <returns>True if an intersection was found within maxLength; false if no hit or no surface.</returns>
    bool TryCast(Vec3 origin, Vec3 unitDirection, double maxLength, out GroundHit hit);
}

/// <summary>
/// Terrain height probe using the elevation sampler with coarse marching and bisection refinement (plan 068 Block 2).
/// Marches along the ray detecting the sign change of (|p| - terrainRadius(p)), then bisects to ≤ 1 mm accuracy.
/// The normal is sampled at the hit footprint latitude/longitude, not at the ray origin.
/// </summary>
public sealed class TerrainGroundProbe : IGroundProbe
{
    private readonly BodyRecord _body;
    private readonly BodyElevationSampler? _sampler;

    /// <summary>Coarse march step size in metres (default 0.25 m, or maxLength/16 if smaller).</summary>
    public const double CoarseStepMetres = 0.25;

    /// <summary>Bisection refinement tolerance in metres (1 mm for all probes).</summary>
    public const double BisectionToleranceMetres = 0.001;

    private readonly bool _levelled;

    /// <param name="levelled">
    /// Plan 220: use the levelled plane (<see cref="SurfaceQuery.GroundRadius"/>, the paving's height inside a site) instead
    /// of the drawn terrain. Used for a craft inside a site that has no probe report yet, where the paving is assumed.
    /// </param>
    public TerrainGroundProbe(BodyRecord body, BodyElevationSampler? sampler, bool levelled = false)
    {
        Guard.ThrowIfNull(body);
        _body = body;
        _sampler = sampler;
        _levelled = levelled && sampler != null;
    }

    private double SurfaceRadius(double lat, double lon)
    {
        if (!_levelled)
            return SurfaceQuery.ContactRadius(_body, _sampler, lat, lon);
        var r = _body.EquatorialRadius ?? 0.0;
        return System.Math.Max(r, SurfaceQuery.GroundRadius(_body, _sampler!, lat, lon));
    }

    public bool TryCast(Vec3 origin, Vec3 unitDirection, double maxLength, out GroundHit hit)
    {
        hit = default;

        if (_body.EquatorialRadius is not double R || R <= 0 || maxLength <= 0)
            return false;

        // Coarse march step
        var coarseStep = System.Math.Min(CoarseStepMetres, maxLength / 16.0);
        if (coarseStep <= 0)
            coarseStep = maxLength / 2.0;

        // Check origin: if already below terrain, hit at distance 0
        var originRadius = origin.Magnitude;
        var originLat = System.Math.Asin(
            System.Math.Clamp(origin.Z / originRadius, -1.0, 1.0));
        var originLon = System.Math.Atan2(origin.X, origin.Y);
        var originTerrainRadius = SurfaceRadius(originLat, originLon);

        if (originRadius < originTerrainRadius)
        {
            // Origin is below ground; report hit at distance 0 with normal at origin footprint
            hit = new GroundHit(
                origin,
                _sampler != null
                    ? SurfaceQuery.SurfaceNormal(_body, _sampler, originLat, originLon)
                    : origin.Normalized,
                0.0);
            return true;
        }

        // Coarse march: look for sign change of (|p| - terrainRadius(p))
        double lastDistance = 0.0;
        double lastRadius = originRadius;
        double lastTerrainRadius = originTerrainRadius;
        bool lastInside = originRadius < originTerrainRadius;

        // Integer-indexed, ending exactly at maxLength. Accumulating `dist += step` against
        // `dist <= maxLength` can round past the last sample and skip the final segment: a leg whose
        // hit lay there flickered between contact and none every step (plan 068 Editor acceptance).
        var samples = (int)System.Math.Ceiling(maxLength / coarseStep - 1e-9);
        for (var i = 1; i <= samples; i++)
        {
            var dist = i == samples ? maxLength : i * coarseStep;
            var pos = origin + unitDirection * dist;
            var r = pos.Magnitude;
            var (lat, lon, _) = BodyFixedFrame.ToElevationSpherical(pos);
            var terrainR = SurfaceRadius(lat, lon);
            bool inside = r < terrainR;

            // Check for sign change: was outside, now inside (entering the ground)
            if (!lastInside && inside)
            {
                // Bisect between lastDistance and dist
                return BisectAndHit(origin, unitDirection, lastDistance, dist, out hit);
            }

            lastDistance = dist;
            lastRadius = r;
            lastTerrainRadius = terrainR;
            lastInside = inside;
        }

        // No hit found along the ray
        return false;
    }

    /// <summary>Signed height of a point above the terrain under it (negative inside).</summary>
    private double Height(Vec3 point)
    {
        var (lat, lon, _) = BodyFixedFrame.ToElevationSpherical(point);
        return point.Magnitude - SurfaceRadius(lat, lon);
    }

    private bool BisectAndHit(Vec3 origin, Vec3 unitDirection, double t0, double t1, out GroundHit hit)
    {
        // Bisect the bracket [t0 outside, t1 inside], keeping the signed heights at both ends, then
        // finish with one linear interpolation between them. Bisection alone stops at the tolerance
        // and quantises the distance to it (plan 068: a 0.58 mm step at the rover's stiffness was a
        // 440 N load jitter); the interpolation is exact on locally planar ground.
        var h0 = Height(origin + unitDirection * t0);
        var h1 = Height(origin + unitDirection * t1);
        while (t1 - t0 > BisectionToleranceMetres)
        {
            var tmid = (t0 + t1) / 2.0;
            var hmid = Height(origin + unitDirection * tmid);
            if (hmid < 0)
            {
                t1 = tmid;
                h1 = hmid;
            }
            else
            {
                t0 = tmid;
                h0 = hmid;
            }
        }

        var hitDist = h0 - h1 > 0 ? t0 + (t1 - t0) * h0 / (h0 - h1) : (t0 + t1) / 2.0;
        var hitPoint = origin + unitDirection * hitDist;
        var (hitLat, hitLon, _) = BodyFixedFrame.ToElevationSpherical(hitPoint);
        var hitNormal = _sampler != null
            ? SurfaceQuery.SurfaceNormal(_body, _sampler, hitLat, hitLon)
            : hitPoint.Normalized;

        hit = new GroundHit(hitPoint, hitNormal, hitDist);
        return true;
    }
}

/// <summary>
/// Pad deck plane probe: tests a plane at the deck radius inside the pad footprint (plan 068 Block 2).
/// The deck is a plane (or thin sphere shell at deck radius), bounded by the footprint.
/// When combined with terrain via <see cref="CombinedGroundProbe"/>, the deck wins inside the
/// footprint, and the terrain wins outside.
/// </summary>
public sealed class PadDeckGroundProbe : IGroundProbe
{
    private readonly Vec3 _padCentreBodyFixed;
    private readonly double _padDeckRadiusMetres;
    private readonly double _padFootprintRadiusMetres;

    public PadDeckGroundProbe(Vec3 padCentreBodyFixed, double padDeckRadiusMetres, double padFootprintRadiusMetres)
    {
        _padCentreBodyFixed = padCentreBodyFixed;
        _padDeckRadiusMetres = padDeckRadiusMetres;
        _padFootprintRadiusMetres = padFootprintRadiusMetres;
    }

    [System.Runtime.CompilerServices.MethodImpl((System.Runtime.CompilerServices.MethodImplOptions)512)] // AggressiveOptimization (not named in netstandard2.1)
    public bool TryCast(Vec3 origin, Vec3 unitDirection, double maxLength, out GroundHit hit)
    {
        hit = default;

        if (_padDeckRadiusMetres <= 0 || maxLength <= 0)
            return false;

        // The pad deck is a plane tangent to a sphere at _padCentreBodyFixed (which is body-fixed already).
        // For a simpler model, treat it as a plane with normal pointing away from body centre.
        var padNormal = _padCentreBodyFixed.Normalized;
        var padDist = _padDeckRadiusMetres; // Distance from origin (body centre) along the normal

        // Ray-plane intersection: origin + t * direction intersects plane at
        // dot(origin + t*direction - padCentre, padNormal) = padDist
        // t = (padDist - dot(origin, padNormal)) / dot(direction, padNormal)
        var denom = Vec3.Dot(unitDirection, padNormal);

        // Ray parallel to plane
        if (System.Math.Abs(denom) < 1e-9)
            return false;

        var numer = padDist - Vec3.Dot(origin, padNormal);

        // Origin already below the deck (by less than the reach) inside the footprint: touching
        // at distance 0. Otherwise a leg pushed through the deck would fall to the terrain below.
        if (numer > 0 && numer <= maxLength && IsInFootprint(origin, padNormal))
        {
            hit = new GroundHit(origin, padNormal, 0.0);
            return true;
        }

        var t = numer / denom;

        // Ray must intersect plane in the forward direction within maxLength
        if (t < 0 || t > maxLength)
            return false;

        var hitPoint = origin + unitDirection * t;

        // Check if hit point is within the pad footprint
        if (!IsInFootprint(hitPoint, padNormal))
            return false;

        hit = new GroundHit(hitPoint, padNormal, t);
        return true;
    }

    private bool IsInFootprint(Vec3 hitPoint, Vec3 padNormal)
    {
        // The footprint is a circle on the plane. Check great-circle distance.
        // Angle between the two vectors from body centre
        var upNorm = padNormal;
        var dirNorm = hitPoint.Normalized;

        // Check if on the same hemisphere
        if (Vec3.Dot(upNorm, dirNorm) <= 0)
            return false;

        // Great-circle distance at pad radius
        var crossMag = Vec3.Cross(upNorm, dirNorm).Magnitude;
        return _padDeckRadiusMetres * crossMag <= _padFootprintRadiusMetres;
    }
}

/// <summary>
/// Test plane probe: an arbitrary plane defined by a point and normal (plan 068 Block 2).
/// Used only in unit tests for deterministic settlement and tip-over measurements.
/// </summary>
public sealed class PlaneGroundProbe : IGroundProbe
{
    private readonly Vec3 _planePoint;
    private readonly Vec3 _planeNormal;

    /// <param name="planePoint">A point on the plane in body-fixed frame.</param>
    /// <param name="planeNormal">Unit normal to the plane, pointing "away" (into which a craft rests).</param>
    public PlaneGroundProbe(Vec3 planePoint, Vec3 planeNormal)
    {
        _planePoint = planePoint;
        _planeNormal = planeNormal.Normalized;
    }

    public bool TryCast(Vec3 origin, Vec3 unitDirection, double maxLength, out GroundHit hit)
    {
        hit = default;

        if (maxLength <= 0)
            return false;

        // Ray-plane intersection
        var denom = Vec3.Dot(unitDirection, _planeNormal);

        if (System.Math.Abs(denom) < 1e-9)
            return false; // Ray parallel to plane

        var numer = Vec3.Dot(_planePoint - origin, _planeNormal);

        // Origin already below the plane (by less than the reach): touching at distance 0, as the
        // terrain probe reports. Without this a contact pushed through the surface sees nothing.
        if (numer > 0 && numer <= maxLength)
        {
            hit = new GroundHit(origin, _planeNormal, 0.0);
            return true;
        }

        var t = numer / denom;

        if (t < 0 || t > maxLength)
            return false; // Intersection behind ray or beyond maxLength

        var hitPoint = origin + unitDirection * t;
        hit = new GroundHit(hitPoint, _planeNormal, t);
        return true;
    }
}

/// <summary>
/// Combined probe: returns the nearest hit among multiple ground probes (plan 068 Block 2).
/// Used to combine terrain and pad deck: the deck takes priority inside its footprint,
/// and terrain takes priority outside, because the nearest hit is returned.
/// </summary>
public sealed class CombinedGroundProbe : IGroundProbe
{
    private readonly IReadOnlyList<IGroundProbe> _probes;

    public CombinedGroundProbe(params IGroundProbe[] probes)
    {
        Guard.ThrowIfNull(probes);
        _probes = (probes ?? Array.Empty<IGroundProbe>());
    }

    [System.Runtime.CompilerServices.MethodImpl((System.Runtime.CompilerServices.MethodImplOptions)512)] // AggressiveOptimization (not named in netstandard2.1)
    public bool TryCast(Vec3 origin, Vec3 unitDirection, double maxLength, out GroundHit hit)
    {
        hit = default;
        double nearestDistance = double.MaxValue;
        bool foundAny = false;

        foreach (var probe in _probes)
        {
            if (probe.TryCast(origin, unitDirection, maxLength, out var probeHit))
            {
                if (probeHit.Distance < nearestDistance)
                {
                    nearestDistance = probeHit.Distance;
                    hit = probeHit;
                    foundAny = true;
                }
            }
        }

        return foundAny;
    }
}

/// <summary>
/// A site surface found under one contact element by the presentation layer's raycast (plan 069): the
/// hit point and normal in body-fixed frame, and the collider that supplied it, for diagnostics.
/// Plan 149: <paramref name="IsRoof"/> marks a hit on a collider that is not ground-tagged (a building top); only
/// hull-point reports set it.
/// </summary>
public readonly record struct ContactSurfaceHit(Vec3 PointBodyFixed, Vec3 NormalBodyFixed, string Source, bool IsRoof = false);

/// <summary>
/// A plane through a reported hit, honoured only within <c>patchRadius</c> of the reported point
/// (plan 069). The hit is a frame old by the time the sim uses it, so it is extended as a plane, the
/// same assumption the per-outer-step plane cache makes; the bound stops a stale hit from carrying the
/// wheel past the edge of the slab it came from.
/// </summary>
public sealed class BoundedPlaneGroundProbe : IGroundProbe
{
    private readonly PlaneGroundProbe _plane;
    private readonly Vec3 _point;
    private readonly double _patchRadius;

    public BoundedPlaneGroundProbe(Vec3 point, Vec3 normal, double patchRadius)
    {
        _plane = new PlaneGroundProbe(point, normal);
        _point = point;
        _patchRadius = patchRadius;
    }

    public bool TryCast(Vec3 origin, Vec3 unitDirection, double maxLength, out GroundHit hit)
    {
        if (!_plane.TryCast(origin, unitDirection, maxLength, out hit))
            return false;
        if ((hit.Point - _point).Magnitude <= _patchRadius)
            return true;
        hit = default;
        return false;
    }
}

/// <summary>
/// An authored surface that takes precedence over a fallback (plan 069): the preferred hit wins unless
/// the fallback is nearer by more than <c>toleranceMetres</c>. A paved site slab is the surface a wheel
/// should ride; the terrain heightfield under it is an approximation that was measured 3 to 5 cm above
/// the runway's top along the whole strip, which "nearest wins" let hide the runway entirely. A slab
/// further below the terrain than the tolerance is buried and is ignored.
/// </summary>
public sealed class PreferredGroundProbe : IGroundProbe
{
    private readonly IGroundProbe _preferred;
    private readonly IGroundProbe _fallback;
    private readonly double _tolerance;

    public PreferredGroundProbe(IGroundProbe preferred, IGroundProbe fallback, double toleranceMetres)
    {
        Guard.ThrowIfNull(preferred);
        Guard.ThrowIfNull(fallback);
        _preferred = preferred;
        _fallback = fallback;
        _tolerance = toleranceMetres;
    }

    public bool TryCast(Vec3 origin, Vec3 unitDirection, double maxLength, out GroundHit hit)
    {
        var hasPreferred = _preferred.TryCast(origin, unitDirection, maxLength, out var preferred);
        var hasFallback = _fallback.TryCast(origin, unitDirection, maxLength, out var fallback);
        if (hasPreferred && (!hasFallback || preferred.Distance <= fallback.Distance + _tolerance))
        {
            hit = preferred;
            return true;
        }
        hit = fallback;
        return hasFallback;
    }
}
