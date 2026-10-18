// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Bodies;

/// <summary>
/// Surface elevation and gravity queries (plan 007 §2). Facade over <see cref="PhysicsIntegrator"/>
/// and <see cref="BodyElevationSampler"/> for altitude and ground acceleration calculations.
/// </summary>
public static class SurfaceQuery
{
    /// <summary>
    /// Gravity acceleration at body-fixed position. Delegates to <see cref="PhysicsIntegrator.Acceleration"/>
    /// with zero extra acceleration. Requires positive gravitational parameter.
    /// </summary>
    /// <param name="body">Celestial body (must have <c>Mu &gt; 0</c>).</param>
    /// <param name="bodyFixedPosition">Position vector in body-fixed frame (m).</param>
    /// <returns>Gravitational acceleration (m/s²).</returns>
    /// <exception cref="ArgumentException">When <c>body.Mu ≤ 0</c>.</exception>
    public static Vec3 GravityAcceleration(BodyRecord body, Vec3 bodyFixedPosition)
    {
        if (body.Mu <= 0)
            throw new ArgumentException("Body μ must be > 0.", nameof(body));

        return PhysicsIntegrator.Acceleration(body.Mu, bodyFixedPosition, Vec3.Zero);
    }

    /// <summary>
    /// Ground radius at given latitude/longitude (plan 007 §2). Queries elevation map when available;
    /// returns bare equatorial radius when the body has no elevation data. Requires positive equatorial radius.
    /// </summary>
    /// <param name="body">Celestial body (must have <c>EquatorialRadius &gt; 0</c>).</param>
    /// <param name="sampler">Elevation map sampler (loaded from scene assets).</param>
    /// <param name="latitudeRadians">Body-fixed latitude, -π/2 (south pole) to +π/2 (north pole).</param>
    /// <param name="longitudeRadians">Body-fixed longitude, wraps at ±π.</param>
    /// <returns>Distance from body centre to ground surface (m).</returns>
    /// <exception cref="ArgumentException">When <c>body.EquatorialRadius</c> is null or ≤ 0.</exception>
    public static double GroundRadius(BodyRecord body, BodyElevationSampler sampler,
        double latitudeRadians, double longitudeRadians)
    {
        if (body.EquatorialRadius is not double R || R <= 0)
            throw new ArgumentException(
                "GroundRadius requires BodyRecord.EquatorialRadius > 0.",
                nameof(body));

        if (sampler.TryGetElevationMetres(body.Id, latitudeRadians, longitudeRadians, out var elevation))
            return R + elevation;

        return R;
    }

    /// <summary>
    /// Plan 220: radius of the terrain as it is DRAWN (<c>BodyElevationSampler.TryGetRenderElevationMetres</c>): the
    /// levelled ground less a registered site's render drop. Inside the space centre this sits 1 m below the plane the
    /// facilities stand on, so what a craft rests on off the paving is the grass the player sees; paved surfaces hold craft
    /// up through their own colliders. Outside any site it equals <see cref="GroundRadius"/>.
    /// </summary>
    public static double DrawnGroundRadius(BodyRecord body, BodyElevationSampler sampler,
        double latitudeRadians, double longitudeRadians)
    {
        if (body.EquatorialRadius is not double R || R <= 0)
            throw new ArgumentException(
                "DrawnGroundRadius requires BodyRecord.EquatorialRadius > 0.",
                nameof(body));

        if (sampler.TryGetRenderElevationMetres(body.Id, latitudeRadians, longitudeRadians, out var elevation))
            return R + elevation;

        return R;
    }

    /// <summary>
    /// Radius of the first thing a descending craft hits: dry ground when elevation
    /// is positive, otherwise the sea-level sphere (equatorial radius). The height
    /// map goes well below sea level over the ocean; the water visual sits at
    /// <c>R</c>, so radar altitude and landing must not use the seabed. A body with procedural terrain and no
    /// map (plan 347) has no sea: contact follows its ground even where that dips below <c>R</c>.
    /// </summary>
    public static double ContactRadius(BodyRecord body, BodyElevationSampler? sampler,
        double latitudeRadians, double longitudeRadians)
    {
        if (body.EquatorialRadius is not double R || R <= 0)
            throw new ArgumentException(
                "ContactRadius requires BodyRecord.EquatorialRadius > 0.",
                nameof(body));

        if (sampler is null)
            return R;

        // Plan 220: the drawn terrain, not the levelled plane, so a craft off the paving rests on the visible ground.
        var ground = DrawnGroundRadius(body, sampler, latitudeRadians, longitudeRadians);
        // Plan 347: a body whose terrain is procedural has no water at the datum, so ground below it is still the ground.
        return ground > R || !sampler.FloorsContactAtDatum(body.Id) ? ground : R;
    }

    /// <summary>
    /// Surface normal vector at a given lat/lon position (plan 039a). Derived by finite-differencing
    /// the elevation sampler at small angular offsets in two tangent directions and taking the cross
    /// product, producing a first-order tangent-plane estimate. Returns the normal in body-fixed
    /// Cartesian coordinates, pointing away from the body centre.
    ///
    /// The offset size is chosen to balance numerical stability (too small → cancellation error) and
    /// geometric accuracy (too large → nonlinear curvature). At wheel spacing (a few metres on a
    /// large body), this approximation introduces error on the order of 0.1–1.0 degree in slope
    /// angle; it is fit-for-purpose for suspension contact but not for high-precision photogrammetry.
    /// </summary>
    /// <param name="body">Celestial body (must have <c>EquatorialRadius &gt; 0</c>).</param>
    /// <param name="sampler">Elevation map sampler (loaded from scene assets).</param>
    /// <param name="latitudeRadians">Body-fixed latitude, -π/2 (south pole) to +π/2 (north pole).</param>
    /// <param name="longitudeRadians">Body-fixed longitude, wraps at ±π.</param>
    /// <returns>Unit surface normal in body-fixed frame, pointing away from body centre.</returns>
    /// <exception cref="ArgumentException">When <c>body.EquatorialRadius</c> is null or ≤ 0.</exception>
    public static Vec3 SurfaceNormal(BodyRecord body, BodyElevationSampler sampler,
        double latitudeRadians, double longitudeRadians)
    {
        if (body.EquatorialRadius is not double R || R <= 0)
            throw new ArgumentException(
                "SurfaceNormal requires BodyRecord.EquatorialRadius > 0.",
                nameof(body));

        Guard.ThrowIfNull(sampler);

        // Finite-difference offset in radians. At body radius 600 km, this is R * dTheta ~= 0.006 m
        // angular offset — small enough for first-order tangent plane, large enough to avoid
        // cancellation in float64.
        const double dTheta = 1e-8;

        // Sample elevation at three points: centre, offset north, offset east.
        var r0 = GroundRadius(body, sampler, latitudeRadians, longitudeRadians);
        var rNorth = GroundRadius(body, sampler, latitudeRadians + dTheta, longitudeRadians);
        var rEast = GroundRadius(body, sampler, latitudeRadians, longitudeRadians + dTheta);

        // Convert to Cartesian using FromElevationSpherical — NOT ToCartesian, which pairs with
        // ToSpherical's atan2(Y, X) and places these points at the wrong longitude (see
        // BodyFixedFrame's remarks on the two coexisting conventions).
        var p0 = Periapsis.Sim.Frames.BodyFixedFrame.FromElevationSpherical(
            latitudeRadians, longitudeRadians, r0);

        // Point slightly north (increasing latitude).
        var pNorth = Periapsis.Sim.Frames.BodyFixedFrame.FromElevationSpherical(
            latitudeRadians + dTheta, longitudeRadians, rNorth);

        // Point slightly east (increasing longitude).
        var pEast = Periapsis.Sim.Frames.BodyFixedFrame.FromElevationSpherical(
            latitudeRadians, longitudeRadians + dTheta, rEast);

        // Tangent vectors: differences in the surface positions.
        // These lie in the tangent plane to the surface.
        var tangentNorth = pNorth - p0;
        var tangentEast = pEast - p0;

        // Surface normal = tangentNorth × tangentEast.
        // Right-hand rule: if north is "up" on the surface and east is "right",
        // then the cross product points outward (away from the body centre).
        var normal = Vec3.Cross(tangentNorth, tangentEast);

        // Normalize to unit length.
        var magnitude = normal.Magnitude;
        if (magnitude > 0)
            normal = normal / magnitude;
        else
            // Degenerate case (shouldn't happen on a well-behaved heightfield): fall back to
            // radial direction from the body centre.
            normal = p0.Normalized;

        return normal;
    }
}
