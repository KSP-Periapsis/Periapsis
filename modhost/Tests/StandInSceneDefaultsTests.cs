// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.World;
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1820: what a mod reads in a scene before any craft is mirrored. The stand-ins give the state a game has there (the active vessel has a main
/// body, the map camera has a target, the editor has its panels), so a mod's per-frame code does not throw on a null it would never see in the game.
/// </summary>
[Collection("NativeWorld")]
public sealed class StandInSceneDefaultsTests
{
    private static ExternalBody HomeBody() =>
        new("Kerbin", null, 600000, 3.5316e12, 21600, true, 70000, 0, 0, 0, 0, 0, 0, 0, (0, 0, 0)) { Home = true };

    [Fact]
    public void The_placeholder_active_vessel_takes_the_home_body_once_bodies_are_mirrored()
    {
        var world = new NativeWorld(null, null, null);
        // The baseline: the constructor's vessel has no body until the system is mirrored (the throw Kerbal Engineer hit).
        Assert.Null(FlightGlobals.ActiveVessel.mainBody);

        world.MirrorBodies(new[] { HomeBody() }, (0, 0, 0));

        Assert.NotNull(Planetarium.fetch.Home);
        Assert.Same(Planetarium.fetch.Home, FlightGlobals.ActiveVessel.mainBody);
    }

    /// <summary>
    /// Plan 2004: a body the previous world left as the current one (a mirrored flight or a test sets it, and it is never cleared) is not the new
    /// world's: the placeholder vessel starts with none, as in a fresh game. The suite failed the baseline above after an earlier class had left one.
    /// </summary>
    [Fact]
    public void A_new_world_drops_the_previous_worlds_current_body()
    {
        FlightGlobals.currentMainBody = new GameObject("StaleHome").AddComponent<CelestialBody>();
        _ = new NativeWorld(null, null, null);

        Assert.Null(FlightGlobals.currentMainBody);
        Assert.Null(FlightGlobals.ActiveVessel.mainBody);
    }

    [Fact]
    public void The_map_camera_exists_and_starts_on_the_home_body()
    {
        var world = new NativeWorld(null, null, null);
        Assert.NotNull(PlanetariumCamera.fetch);

        world.MirrorBodies(new[] { HomeBody() }, (0, 0, 0));

        var target = PlanetariumCamera.fetch.target;
        Assert.NotNull(target);
        Assert.Equal(MapObject.ObjectType.CelestialBody, target.type);
        Assert.Same(Planetarium.fetch.Home, target.celestialBody);
    }

    /// <summary>
    /// Plan 1823: the flight's highest stage still to fire is one below the vessel's currentStage (a vessel on the pad has currentStage one above its top
    /// stage). The stand-in returned currentStage, so a staging simulation started one stage empty and its "current" stage read 0 m/s.
    /// </summary>
    [Theory]
    [InlineData(8, 7)]
    [InlineData(2, 1)]
    [InlineData(1, 0)]
    [InlineData(0, 0)]
    public void In_flight_the_highest_stage_still_to_fire_is_one_below_the_vessels_current_stage(int currentStage, int lastStage)
    {
        _ = new NativeWorld(null, null, null); // the placeholder active vessel exists once a world does
        var vessel = FlightGlobals.ActiveVessel;
        var saved = vessel.currentStage;
        try
        {
            vessel.currentStage = currentStage;
            Assert.False(HighLogic.LoadedSceneIsEditor);
            Assert.Equal(lastStage, KSP.UI.Screens.StageManager.LastStage);
        }
        finally
        {
            vessel.currentStage = saved;
        }
    }

    [Fact]
    public void The_editor_panels_instance_exists_and_the_pointer_is_never_over_it()
    {
        var panels = KSP.UI.Screens.EditorPanels.Instance;
        Assert.NotNull(panels);
        Assert.Same(panels, KSP.UI.Screens.EditorPanels.Instance);
        Assert.False(panels.IsMouseOver());
    }
}
