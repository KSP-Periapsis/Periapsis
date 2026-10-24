// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 587: a survey waypoint that asks for a flight altitude is drawn at that altitude, and its text says so.</summary>
public class WaypointAltitude587Tests
{
    [Fact]
    public void GroundWaypoint_StaysOnTheGround()
    {
        Assert.Null(WaypointAltitude.MarkerAltitudeMetres(WaypointBand.Ground, 70_000));
        Assert.Equal(600_000.0, WaypointAltitude.MarkerRadius(600_000.0, 599_000.0, WaypointBand.Ground, 70_000), 6);
        Assert.Equal("", WaypointAltitude.Words(WaypointBand.Ground, 70_000));
    }

    [Fact]
    public void HighWaypoint_IsDrawnAtItsThresholdAboveSeaLevel()
    {
        Assert.Equal(12_000.0, WaypointAltitude.MarkerAltitudeMetres(WaypointBand.High, 12_000)!.Value, 6);
        Assert.Equal(612_000.0, WaypointAltitude.MarkerRadius(601_500.0, 600_000.0, WaypointBand.High, 12_000), 6);
    }

    [Fact]
    public void LowWaypoint_IsHalfwayUp_AndNeverBelowTheGround()
    {
        Assert.Equal(500.0, WaypointAltitude.MarkerAltitudeMetres(WaypointBand.Low, 1_000)!.Value, 6);
        Assert.Equal(601_000.0, WaypointAltitude.MarkerRadius(601_000.0, 600_000.0, WaypointBand.Low, 1_000), 6);
    }

    [Fact]
    public void PlaceText_ReadsNaturallyNearAndFar()
    {
        Assert.Equal("at the space centre", SurfacePlaces.DescribeFrom(50.0, 10.0, "the space centre"));
        Assert.Equal("at the space centre", SurfacePlaces.DescribeFrom(600.0, 10.0, "the space centre"));
        Assert.Equal("4200 m NE of the space centre", SurfacePlaces.DescribeFrom(4200.0, 44.0, "the space centre"));
    }

    [Fact]
    public void Words_NameTheAltitude()
    {
        Assert.Equal("flying above 70,000 m altitude", WaypointAltitude.Words(WaypointBand.High, 70_000));
        Assert.Equal("flying below 1,000 m altitude", WaypointAltitude.Words(WaypointBand.Low, 1_000));
    }
}
