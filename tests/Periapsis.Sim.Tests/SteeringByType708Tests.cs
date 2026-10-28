// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Settings;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 708: steering follows the vessel type alone; the launch site gives the type, the player may change it, a save keeps it.</summary>
public sealed class SteeringByType708Tests
{
    [Theory]
    [InlineData("Plane", true)]
    [InlineData("Ship", false)]
    [InlineData("Rover", false)]
    [InlineData(null, false)]
    public void Only_the_type_Plane_is_a_plane(string? type, bool expected) =>
        Assert.Equal(expected, PlaneControlLayoutRules.IsPlane(type));

    [Theory]
    [InlineData("Pad", "Ship", false)]
    [InlineData("CovePad", "Ship", false)]
    [InlineData("Runway", "Plane", true)]
    [InlineData("IslandRunway", "Plane", true)]
    public void Launch_site_sets_the_type_and_the_layout(string site, string expectedType, bool expectedPlane)
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: true);
        session.PrimaryLaunchSite = site;
        Assert.Equal(expectedType, VesselTypes.Canonical(session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].TypeName));
        Assert.Equal(expectedPlane, session.PrimaryIsPlane);
    }

    [Fact]
    public void An_existing_type_is_kept_when_the_site_is_set()
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: true);
        session.SetVesselTypeTo(DemoFreePlaySession.PrimaryVesselIndex, VesselTypes.Rover);
        session.PrimaryLaunchSite = "Runway";
        Assert.False(session.PrimaryIsPlane);
    }

    [Fact]
    public void Changing_the_type_in_flight_changes_the_layout_at_once()
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: true);
        session.PrimaryLaunchSite = "Pad";
        Assert.False(session.PrimaryIsPlane);
        Assert.Null(session.SetVesselTypeTo(DemoFreePlaySession.PrimaryVesselIndex, VesselTypes.Plane));
        Assert.True(session.PrimaryIsPlane);
        Assert.Null(session.SetVesselTypeTo(DemoFreePlaySession.PrimaryVesselIndex, VesselTypes.Ship));
        Assert.False(session.PrimaryIsPlane);
    }

    [Fact]
    public void The_type_survives_a_save()
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: true);
        session.PrimaryLaunchSite = "Runway";
        var loaded = World.World.FromFlightSave(session.World.ToFlightSaveText(), session.World.Bodies);
        Assert.Equal("Plane", VesselTypes.Canonical(loaded.Vessels[0].TypeName));
    }
}
