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
    /// Radius of the first thing a descending craft hits: dry ground when elevation
    /// is positive, otherwise the sea-level sphere (equatorial radius). The height
    /// map goes well below sea level over the ocean; the water visual sits at
    /// <c>R</c>, so radar altitude and landing must not use the seabed.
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

        var ground = GroundRadius(body, sampler, latitudeRadians, longitudeRadians);
        return ground > R ? ground : R;
    }
}
