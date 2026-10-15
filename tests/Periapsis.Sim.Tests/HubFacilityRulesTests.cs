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
    public void Pad_OpensThePickerForVabCraftOnThePad_OrResumesAFlightInProgress()
    {
        var empty = HubFacilityRules.Resolve("LaunchPad", vesselInWorld: false);
        Assert.Equal(HubClickKind.OpenCraftPicker, empty.Kind);
        Assert.Equal(CraftFacility.Vab, empty.Facility);
        Assert.Equal(SpawnSite.Pad, empty.Site);

        Assert.Equal(HubClickKind.ResumeFlight, HubFacilityRules.Resolve("LaunchPad", vesselInWorld: true).Kind);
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
    public void TrackingStation_NeedsAVessel_ElseSaysSo()
    {
        Assert.Equal(HubClickKind.EnterTrackingStation, HubFacilityRules.Resolve("TrackingStation", true).Kind);
        var none = HubFacilityRules.Resolve("TrackingStation", false);
        Assert.Equal(HubClickKind.ShowNotice, none.Kind);
        Assert.Equal(HubFacilityRules.TrackingStationEmptyNotice, none.Notice);
    }

    [Fact]
    public void OtherBuildings_ShowAnUnimplementedNotice_AndTheRestAreNotTargets()
    {
        var admin = HubFacilityRules.Resolve("Administration", false);
        Assert.Equal(HubClickKind.ShowNotice, admin.Kind);
        Assert.Equal("Administration is not implemented yet.", admin.Notice);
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
