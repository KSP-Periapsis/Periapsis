// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>
/// The levelled site under the space centre must land ON the space centre. Sounds too obvious to
/// test; it was wrong for a whole session precisely because nothing checked it — the flatten
/// registered successfully, logged successfully, and governed open ocean a quarter of the way
/// around the body, because its centre was given in geodetic longitude while the elevation sampler
/// is indexed in the elevation-map convention.
/// </summary>
public class SpaceCentreSiteFlattenTests
{
    private const int BodyId = 5;
    private const double R = 600000.0;

    private static BodyElevationSampler.SiteFlatten Flatten() =>
        DemoFreePlaySession.CreateSpaceCentreSiteFlatten(BodyId, R);

    /// <summary>Elevation-map lat/lon for a geodetic pair — the round trip the sampler expects.</summary>
    private static (double Lat, double Lon) Elevation(double latDegrees, double lonDegrees)
    {
        var dir = BodyFixedFrame.ToCartesian(
            latDegrees * System.Math.PI / 180.0, lonDegrees * System.Math.PI / 180.0, 1.0);
        var (lat, lon, _) = BodyFixedFrame.ToElevationSpherical(dir);
        return (lat, lon);
    }

    private static double DistanceMetres(
        BodyElevationSampler.SiteFlatten flatten, (double Lat, double Lon) point)
    {
        var dLat = point.Lat - flatten.LatitudeRadians;
        var dLon = point.Lon - flatten.LongitudeRadians;
        var sinLat = System.Math.Sin(dLat / 2);
        var sinLon = System.Math.Sin(dLon / 2);
        var h = sinLat * sinLat
                + System.Math.Cos(flatten.LatitudeRadians) * System.Math.Cos(point.Lat)
                  * sinLon * sinLon;
        return 2.0 * System.Math.Asin(System.Math.Sqrt(System.Math.Min(1.0, h))) * R;
    }

    [Fact]
    public void SiteTerrainRenderDropClearsTheQuantisationByAMetre()
    {
        // Plan 220: 0.15 m (plan 217) let terrain poke through the paving; the drop is a clear metre again, and
        // contact follows the drawn terrain instead (SurfaceQuery.ContactRadius), so nothing floats.
        Assert.True(DemoFreePlaySession.SiteTerrainRenderDropMetres >= 0.5);
    }

    [Fact]
    public void TheFlattenIsCentredInTheElevationFrameNotTheGeodeticOne()
    {
        // The regression guard. The two conventions differ by lon -> 90° - lon, so the geodetic
        // value is not merely imprecise here, it is a different place entirely.
        var flatten = Flatten();
        var geodeticLon = DemoFreePlaySession.StockPadLongitudeDegrees * System.Math.PI / 180.0;
        var expected = Elevation(
            DemoFreePlaySession.StockPadLatitudeDegrees,
            DemoFreePlaySession.StockPadLongitudeDegrees);

        Assert.Equal(expected.Lon, flatten.LongitudeRadians, precision: 9);
        Assert.Equal(expected.Lat, flatten.LatitudeRadians, precision: 9);
        Assert.True(System.Math.Abs(flatten.LongitudeRadians - geodeticLon) > 1.0,
            "the elevation-frame longitude must differ from the geodetic one; if these have become "
            + "equal, either a convention changed or the conversion was dropped again");
    }

    [Theory]
    // Every part of the strip a craft can be placed on, plus the pad itself, must be fully levelled.
    [InlineData("pad", DemoFreePlaySession.StockPadLatitudeDegrees,
        DemoFreePlaySession.StockPadLongitudeDegrees)]
    [InlineData("runway threshold", DemoFreePlaySession.StockRunwayLatitudeDegrees,
        DemoFreePlaySession.StockRunwayLongitudeDegrees)]
    [InlineData("runway far end", DemoFreePlaySession.StockRunwayFarEndLatitudeDegrees,
        DemoFreePlaySession.StockRunwayFarEndLongitudeDegrees)]
    [InlineData("runway middle",
        (DemoFreePlaySession.StockRunwayLatitudeDegrees
         + DemoFreePlaySession.StockRunwayFarEndLatitudeDegrees) / 2,
        (DemoFreePlaySession.StockRunwayLongitudeDegrees
         + DemoFreePlaySession.StockRunwayFarEndLongitudeDegrees) / 2)]
    public void TheWholeStripLiesInsideTheFullyLevelledCore(
        string what, double latDegrees, double lonDegrees)
    {
        // "Runway middle" is the one that showed the bug in the running game: the raw sphere's
        // sagitta under a flat 2428 m strip is 2428²/8R ≈ 1.2 m, so an unflattened middle swallows
        // the runway while both ends stay proud.
        var flatten = Flatten();
        var distance = DistanceMetres(flatten, Elevation(latDegrees, lonDegrees));

        Assert.True(distance < flatten.InnerRadiusMetres,
            $"the {what} is {distance:F0} m from the flatten centre, outside the fully levelled "
            + $"core of {flatten.InnerRadiusMetres:F0} m");
    }

    [Fact]
    public void TheFlattenCarriesTheRenderDropAndTheStandardRadii()
    {
        var flatten = Flatten();

        Assert.Equal(BodyId, flatten.BodyId);
        Assert.Equal(R, flatten.BodyRadiusMetres);
        Assert.Equal(DemoFreePlaySession.SiteFlattenInnerRadiusMetres, flatten.InnerRadiusMetres);
        Assert.Equal(DemoFreePlaySession.SiteFlattenOuterRadiusMetres, flatten.OuterRadiusMetres);
        Assert.Equal(DemoFreePlaySession.SiteTerrainRenderDropMetres, flatten.RenderDropMetres);
    }

    [Fact]
    public void ABodyWithNoRadiusIsRefusedRatherThanSilentlyPlacedAtTheCentre()
    {
        Assert.Throws<ArgumentException>(
            () => DemoFreePlaySession.CreateSpaceCentreSiteFlatten(BodyId, 0));
    }
}
