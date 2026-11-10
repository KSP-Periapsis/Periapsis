// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 273: what a click on each facility of the space-centre hub asks for.</summary>
public sealed class HubFacilityRulesTests
{
    [Fact]
    public void Pad_OpensThePickerForVabCraftOnThePad_WhateverIsInTheWorld()
    {
        // Plan 1608: with vessels in orbit a pad click once resumed the flight (a random vessel); it always lists the craft now.
        foreach (var vessel in new[] { false, true })
        {
            var click = HubFacilityRules.Resolve("LaunchPad", vesselInWorld: vessel);
            Assert.Equal(HubClickKind.OpenCraftPicker, click.Kind);
            Assert.Equal(CraftFacility.Vab, click.Facility);
            Assert.Equal(SpawnSite.Pad, click.Site);
        }
    }

    [Fact]
    public void Runway_OpensThePickerForHangarCraftOnTheRunway_WhateverIsInTheWorld()
    {
        foreach (var vessel in new[] { false, true })
        {
            var click = HubFacilityRules.Resolve("Runway", vessel);
            Assert.Equal(HubClickKind.OpenCraftPicker, click.Kind);
            Assert.Equal(CraftFacility.Sph, click.Facility);
            Assert.Equal(SpawnSite.Runway, click.Site);
        }
    }

    [Fact]
    public void Assembly_Buildings_OpenTheirEditor()
    {
        Assert.Equal(CraftFacility.Vab, HubFacilityRules.Resolve("VehicleAssemblyBuilding", false).Facility);
        Assert.Equal(CraftFacility.Sph, HubFacilityRules.Resolve("SpaceplaneHangar", false).Facility);
        Assert.Equal(HubClickKind.OpenVesselEditor, HubFacilityRules.Resolve("SpaceplaneHangar", false).Kind);
    }

    [Fact]
    public void TrackingStation_AlwaysOpens_AlsoWithNothingInFlight()
    {
        Assert.Equal(HubClickKind.EnterTrackingStation, HubFacilityRules.Resolve("TrackingStation", true).Kind);
        var none = HubFacilityRules.Resolve("TrackingStation", false);
        Assert.Equal(HubClickKind.EnterTrackingStation, none.Kind);
        Assert.Null(none.Notice);
    }

    [Fact]
    public void TheCareerBuildingsOpenTheirWindows_AndTheRestAreNotTargets()
    {
        // Plan 422: Mission Control opens the contracts screen. Plan 424: the Administration opens the strategies window.
        Assert.Equal(HubClickKind.OpenMissionControl, HubFacilityRules.Resolve("MissionControl", false).Kind);
        var admin = HubFacilityRules.Resolve("Administration", false);
        Assert.Equal(HubClickKind.OpenAdministration, admin.Kind);
        Assert.Null(admin.Notice);
        Assert.Equal(HubClickKind.None, HubFacilityRules.Resolve("FlagPole", false).Kind);
        Assert.Equal(HubClickKind.None, HubFacilityRules.Resolve("Crawlerway", false).Kind);
    }

    [Fact]
    public void DisplayNames_AreReadable_AndUnknownNodesKeepTheirName()
    {
        Assert.Equal("Launch Pad", HubFacilityRules.DisplayName("LaunchPad"));
        Assert.Equal("Vehicle Assembly Building", HubFacilityRules.DisplayName("VehicleAssemblyBuilding"));
        Assert.Equal("FlagPole", HubFacilityRules.DisplayName("FlagPole"));
    }
}
