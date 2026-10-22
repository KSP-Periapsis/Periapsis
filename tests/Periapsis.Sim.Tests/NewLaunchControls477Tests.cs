// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 477: a new launch in the same session starts with the default control state, not the previous flight's.</summary>
public sealed class NewLaunchControls477Tests
{
    [Fact]
    public void Master_volume_at_zero_silences_every_category_and_the_interface_click()
    {
        var mix = new Periapsis.Data.Settings.SoundSettings { Master = 0.0 };
        foreach (var category in Enum.GetValues<SoundCategory>())
            Assert.Equal(0.0, SoundRules.Gain(mix, category), 1e-12);
        var director = new FlightSoundDirector { Mix = mix };
        Assert.Equal(0.0, director.UiClick().Volume, 1e-12);
    }

    [Fact]
    public void A_new_pad_launch_resets_assist_hold_rcs_brake_and_navball_frame()
    {
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-477-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "probe.craft");
        File.WriteAllText(craftPath, TestCraftHelper.TestCraftText);
        var session = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres, bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: true, externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities);

        // The previous flight's state: assist off, a directional hold, RCS on, the brake latched, a locked navball frame.
        session.StabilityAssistEnabled = false;
        session.StabilityHoldMode = StabilityHoldMode.Prograde;
        session.RcsEnabled = true;
        session.BrakeLatched = true;
        session.SetViewMode(FlightViewMode.Orbit);

        Assert.True(session.TrySpawnCraftOnPad(craftPath, catalogue, densities));

        Assert.True(session.StabilityAssistEnabled);
        Assert.Equal(StabilityHoldMode.Current, session.StabilityHoldMode);
        Assert.False(session.RcsEnabled);
        Assert.False(session.BrakeLatched);
        Assert.Equal(FlightViewMode.Auto, session.ViewMode);
    }
}
