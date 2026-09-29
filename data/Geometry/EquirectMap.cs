namespace Periapsis.Data.Geometry;

/// <summary>
/// Where a body's equirectangular maps (elevation, scaled-space colour, decals) put a given
/// longitude: the single definition every mesh UV and every map sampler uses (plan 059).
/// <para>
/// Longitude here is the elevation/mesh longitude — <c>atan2(x, z)</c> in the Y-up mesh,
/// <c>BodyFixedFrame.ToElevationSpherical</c> in the sim. Latitude maps to
/// <c>v = 0.5 + lat/π</c> and is not in question.
/// </para>
/// <para>
/// <b>Measured, not derived</b> (2026-09-28). The home body's elevation map was compared, land/sea
/// mask against land/sea mask, with a published community map of the planet (plain equirectangular,
/// <c>u = geodeticLon/360 + 0.5</c>, space centre marked at u 0.291 = geodetic −74.6°). At the
/// reference's own resolution (0.35°/pixel) the agreement peaks at exactly a 270° mirrored shift,
/// 91.1 %, falling off symmetrically (269.65° / 270.35°: 91.0 %); every other flip scores lower. With
/// the sim's <c>elevationLon = 90° − geodeticLon</c> that is <see cref="UOffset"/> = 0.
/// </para>
/// <para>
/// CORRECTION: this was <c>+0.5</c> in six places (Quadsphere, TerrainChunk, SurfacePatch, the
/// sampler twice, and implicitly LatLongSphere). That put the space centre on the far side of the
/// planet from the reference: a coast with the sea north of it, not the north–south coast with the
/// sea to the east. The earlier choice was made so the pad landed on land at a plausible height —
/// one point, which a wrong convention can satisfy by coincidence; a whole-planet mask cannot.
/// </para>
/// </summary>
public static class EquirectMap
{
    /// <summary>u at longitude 0. See the type remarks for the measurement.</summary>
    public const double UOffset = 0.0;

    /// <summary>Map u for an elevation/mesh longitude in radians. Not wrapped: texture sampling
    /// repeats, and callers that index texels wrap themselves.</summary>
    public static double U(double longitudeRadians) => longitudeRadians / (2.0 * Math.PI) + UOffset;

    /// <summary>Map v for a latitude in radians (south pole 0, north pole 1).</summary>
    public static double V(double latitudeRadians) => 0.5 + latitudeRadians / Math.PI;
}
