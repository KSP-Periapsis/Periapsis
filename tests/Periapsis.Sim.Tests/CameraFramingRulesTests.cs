// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 279: where the cameras start and what a drag does, with hand-worked values.</summary>
public sealed class CameraFramingRulesTests
{
    [Theory]
    [InlineData(90.0, 0.0, 270.0)]   // runway nose east: the camera sits west of the craft
    [InlineData(270.0, 2.0, 90.0)]   // nose west: camera east
    [InlineData(0.0, 0.0, 180.0)]
    [InlineData(200.0, -5.0, 20.0)]
    public void FlightCamera_StartsBehindTheNose(double heading, double pitch, double expected) =>
        Assert.True(CameraFramingRules.BearingDifferenceDegrees(CameraFramingRules.InitialFlightBearingDegrees(heading, pitch), expected) < 1e-9);

    [Theory]
    [InlineData(90.0, 90.0)]
    [InlineData(10.0, -75.0)]
    [InlineData(double.NaN, 0.0)]
    public void FlightCamera_OnATailStandingCraft_TakesThePadBearing(double heading, double pitch) =>
        Assert.Equal(CameraFramingRules.PadBearingDegrees, CameraFramingRules.InitialFlightBearingDegrees(heading, pitch), 9);

    [Fact]
    public void BearingDifference_WrapsAroundNorth()
    {
        Assert.Equal(20.0, CameraFramingRules.BearingDifferenceDegrees(350.0, 10.0), 9);
        Assert.Equal(180.0, CameraFramingRules.BearingDifferenceDegrees(0.0, 180.0), 9);
        Assert.Equal(90.0, CameraFramingRules.BearingDifferenceDegrees(45.0, 315.0), 9);
    }

    [Fact]
    public void HubCamera_IsSouthWestOfTheFlag_AndLooksDownAtIt()
    {
        var (east, up, north) = CameraFramingRules.CameraOffset(CameraFramingRules.HubFlagBearingDegrees, CameraFramingRules.HubPitchDegrees, CameraFramingRules.HubDistanceMetres);
        Assert.True(east < 0 && north < 0, "south-west means west (east < 0) and south (north < 0)");
        // 676 m at 30 degrees: 338 m up, 585.4 m along the ground, 414.0 m on each of the two horizontal axes.
        Assert.Equal(338.0, up, 3);
        Assert.Equal(-414.0, east, 0);
        Assert.Equal(-414.0, north, 0);
        Assert.Equal(676.0, System.Math.Sqrt(east * east + up * up + north * north), 6);
    }

    [Fact]
    public void Drag_TurnsAndTiltsByTheExpectedAmount()
    {
        Assert.Equal(0.7 - 0.5, CameraFramingRules.YawAfterDrag(0.7, 100.0), 9);   // 100 px = 0.5 rad
        Assert.Equal(0.25 + 0.2, CameraFramingRules.PitchAfterDrag(0.25, 40.0), 9);
        Assert.Equal(CameraFramingRules.MaxPitchRadians, CameraFramingRules.PitchAfterDrag(1.4, 1000.0), 9);
        Assert.Equal(-CameraFramingRules.MaxPitchRadians, CameraFramingRules.PitchAfterDrag(-1.4, -1000.0), 9);
    }
}
