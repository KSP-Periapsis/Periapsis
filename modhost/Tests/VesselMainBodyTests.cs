// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.World;
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1965: a stand-in vessel has a main body whichever path made it (the real vessel always has one; MechJeb's stage stats read it in
/// every simulation, so a null body faulted <c>RunSimulation</c> on a debris vessel). Each creation path of <see cref="NativeWorld"/> is checked.
/// </summary>
[Collection("NativeWorld")]
public sealed class VesselMainBodyTests
{
    [Fact]
    public void Every_creation_path_gives_a_stand_in_vessel_a_main_body()
    {
        // The current body is process-wide state (other tests read it), so it is put back when this test ends.
        var previous = FlightGlobals.currentMainBody;
        try
        {
            var world = new NativeWorld(null, null, null);

            // Plan 2004: a new world has no current body (the constructor's vessel gets none), so the primary takes the home body once the system is
            // mirrored, as the placeholder does (plan 1820).
            world.MirrorBodies(new[] { new ExternalBody("Kerbin", null, 600000, 3.5316e12, 21600, true, 70000, 0, 0, 0, 0, 0, 0, 0, (0, 0, 0)) { Home = true } }, (0, 0, 0));
            Assert.NotNull(world.Vessel.mainBody);

            // Then the flight has a current body: the vessels made after it take it.
            FlightGlobals.currentMainBody = new GameObject("Home").AddComponent<CelestialBody>();

            // The first claimed key takes the primary; the next key makes a vessel (VesselFor's new-vessel path).
            Assert.Same(world.Vessel, world.VesselFor("craft-a", "Craft A"));
            Assert.NotNull(world.VesselFor("craft-b", "Craft B").mainBody);

            // An unloaded vessel (the rails path, UnloadedVessel).
            Assert.NotNull(world.UnloadedVessel("craft-unloaded", "Debris", "signature", out _).mainBody);

            // The editor's throwaway vessel.
            Assert.NotNull(world.VesselFor(NativeWorld.EditorVesselKey, "Editor ship").mainBody);
        }
        finally
        {
            FlightGlobals.currentMainBody = previous;
        }
    }
}
