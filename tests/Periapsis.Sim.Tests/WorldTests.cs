// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Save;
using Periapsis.Sim.Vessel;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

public class WorldTests
{
    private const double Mu = 1e14;
    private const int BodyId = 1;
    private static readonly BodyRecord Body = new(BodyId, Mu, 1e12, null);
    private static readonly BodyRecord[] Bodies = [Body];
    private static readonly Dictionary<int, Vec3> Positions = new() { [BodyId] = Vec3.Zero };

    [Fact]
    public void AdvanceRails_syncs_ut_and_progresses_state()
    {
        var world = new SimWorld(Bodies, Positions, universalTime: 0);
        world.AddVessel(new RailsVessel(BodyId, new OrbitalElements(7e6, 0, 0, 0, 0, 0, 0, BodyId), 0, "A"));
        world.AddVessel(new RailsVessel(BodyId, new OrbitalElements(8e6, 0, 0, 0, 0, 0, 0, BodyId), 0, "B"));

        var r0 = world.Vessels[0].Vessel.RelativeState(Mu).Position;

        world.AdvanceRails(deltaTime: 100, maxStep: 10);

        Assert.Equal(100, world.UniversalTime, precision: 9);
        Assert.Equal(100, world.Vessels[0].Vessel.UniversalTime, precision: 9);
        Assert.Equal(100, world.Vessels[1].Vessel.UniversalTime, precision: 9);
        var r1 = world.Vessels[0].Vessel.RelativeState(Mu).Position;
        Assert.True((r1 - r0).Magnitude > 1.0, "vessel A should have moved");
    }

    [Fact]
    public void FromFlightSave_two_vessels()
    {
        var text = """
            FLIGHTSTATE
            {
            	VESSEL
            	{
            		name = One
            		ORBIT
            		{
            			SMA = 7000000
            			ECC = 0
            			INC = 0
            			LPE = 0
            			LAN = 0
            			MNA = 0
            			EPH = 10
            			REF = 1
            		}
            	}
            	VESSEL
            	{
            		name = Two
            		ORBIT
            		{
            			SMA = 9000000
            			ECC = 0
            			INC = 0
            			LPE = 0
            			LAN = 0
            			MNA = 1
            			EPH = 50
            			REF = 1
            		}
            	}
            }
            """;

        var world = SimWorld.FromFlightSave(text, Bodies, Positions);
        Assert.Equal(2, world.Vessels.Count);
        Assert.Equal(50, world.UniversalTime, precision: 9);
        Assert.Equal("One", world.Vessels[0].Vessel.Name);
        Assert.Equal("Two", world.Vessels[1].Vessel.Name);
        Assert.Empty(world.SkippedUnknownRef);
    }

    [Fact]
    public void TryDock_close_slow_succeeds_and_merges_mass()
    {
        var world = new SimWorld(Bodies, Positions, universalTime: 0);
        var el = new OrbitalElements(7e6, 0, 0, 0, 0, 0, 0, BodyId);
        var invA = new ResourceInventory(100, Array.Empty<ResourceTank>());
        var invB = new ResourceInventory(50, Array.Empty<ResourceTank>());
        world.AddVessel(new RailsVessel(BodyId, el, 0, "A"), invA);
        var elB = new OrbitalElements(7e6, 0, 0, 0, 0, 1e-6, 0, BodyId);
        world.AddVessel(new RailsVessel(BodyId, elB, 0, "B"), invB);

        var result = world.TryDock(0, 1, maxDistance: 1e5, maxRelSpeed: 100);
        Assert.True(result.Success, result.Reason);
        Assert.Single(world.Vessels);
        Assert.Equal("A", world.Vessels[0].Vessel.Name);
        Assert.NotNull(world.Vessels[0].Inventory);
        var inv = world.Vessels[0].Inventory!;
        Assert.Equal(150, inv.DryMassKg, precision: 12);
        Assert.Equal(150, inv.TotalMassKg, precision: 12);
    }

    [Fact]
    public void TryDock_far_fails()
    {
        var world = new SimWorld(Bodies, Positions, 0);
        world.AddVessel(new RailsVessel(BodyId, new OrbitalElements(7e6, 0, 0, 0, 0, 0, 0, BodyId), 0, "A"));
        world.AddVessel(new RailsVessel(BodyId, new OrbitalElements(9e6, 0, 0, 0, 0, 0, 0, BodyId), 0, "B"));

        var result = world.TryDock(0, 1, maxDistance: 10, maxRelSpeed: 1e6);
        Assert.False(result.Success);
        Assert.Equal(2, world.Vessels.Count);
        Assert.Contains("far", result.Reason!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TryDock_fast_relative_fails()
    {
        // Different mean anomalies on same circle → large separation or moderate rel speed;
        // with very tight maxRelSpeed and moderate distance budget, fail on speed when close enough,
        // otherwise fail on distance — either way Success is false.
        var world = new SimWorld(Bodies, Positions, 0);
        var elA = new OrbitalElements(7e6, 0, 0, 0, 0, 0, 0, BodyId);
        var elB = new OrbitalElements(7e6, 0, 0, 0, 0, 0.5, 0, BodyId);
        world.AddVessel(new RailsVessel(BodyId, elA, 0, "A"));
        world.AddVessel(new RailsVessel(BodyId, elB, 0, "B"));

        var result = world.TryDock(0, 1, maxDistance: 1e7, maxRelSpeed: 1e-12);
        Assert.False(result.Success);
        Assert.Equal(2, world.Vessels.Count);
    }

    [Fact]
    public void FindDockablePairs_three_vessels_one_pair()
    {
        var world = new SimWorld(Bodies, Positions, 0);
        var elClose = new OrbitalElements(7e6, 0, 0, 0, 0, 0, 0, BodyId);
        world.AddVessel(new RailsVessel(BodyId, elClose, 0, "A"));
        world.AddVessel(new RailsVessel(BodyId, new OrbitalElements(7e6, 0, 0, 0, 0, 1e-7, 0, BodyId), 0, "B"));
        world.AddVessel(new RailsVessel(BodyId, new OrbitalElements(1e7, 0, 0, 0, 0, 0, 0, BodyId), 0, "C"));

        var pairs = world.FindDockablePairs(maxDistance: 1e5, maxRelSpeed: 50);
        Assert.Single(pairs);
        Assert.Equal(0, pairs[0].A);
        Assert.Equal(1, pairs[0].B);
    }

    [Fact]
    public void Export_round_trip_two_vessels()
    {
        var text = """
            FLIGHTSTATE
            {
            	VESSEL
            	{
            		name = Alpha
            		sit = ORBITING
            		ORBIT
            		{
            			SMA = 7000000
            			ECC = 0.01
            			INC = 10
            			LPE = 20
            			LAN = 30
            			MNA = 0.5
            			EPH = 0
            			REF = 1
            		}
            		PART
            		{
            			name = pod
            		}
            	}
            	VESSEL
            	{
            		name = Bravo
            		ORBIT
            		{
            			SMA = 8000000
            			ECC = 0
            			INC = 0
            			LPE = 0
            			LAN = 0
            			MNA = 0
            			EPH = 0
            			REF = 1
            		}
            		PART
            		{
            			name = tank
            		}
            		PART
            		{
            			name = engine
            		}
            	}
            }
            """;

        var world = SimWorld.FromFlightSave(text, Bodies, Positions);
        Assert.Equal(2, world.Vessels.Count);

        var exported = world.ToFlightSaveText();
        var again = FlightSave.FindVessels(exported);
        Assert.Equal(2, again.Count);

        Assert.Equal(world.Vessels[0].Vessel.Name, again[0].Name);
        Assert.Equal(world.Vessels[1].Vessel.Name, again[1].Name);
        Assert.Equal(world.Vessels[0].Vessel.Elements.SemiMajorAxis, again[0].Orbit.SemiMajorAxis, precision: 3);
        Assert.Equal(world.Vessels[0].Vessel.Elements.Eccentricity, again[0].Orbit.Eccentricity, precision: 6);
        Assert.Equal(1, again[0].Orbit.BodyRefId);
        Assert.Equal(1, again[1].Orbit.BodyRefId);
        Assert.Equal(new[] { "pod" }, again[0].PartNames);
        Assert.Equal(new[] { "tank", "engine" }, again[1].PartNames);
        Assert.Equal("ORBITING", again[0].Sit);
    }

    [Fact]
    public void Undock_after_dock_restores_count_and_mass()
    {
        var world = new SimWorld(Bodies, Positions, 0);
        var el = new OrbitalElements(7e6, 0, 0, 0, 0, 0, 0, BodyId);
        var def = new ResourceDefinition("LF", 1.0);
        var invA = new ResourceInventory(100, new[] { new ResourceTank(def, 20, 20) });
        var invB = new ResourceInventory(50, new[] { new ResourceTank(def, 10, 10) });
        world.AddVessel(new RailsVessel(BodyId, el, 0, "A"), invA, partNames: new[] { "pod" });
        world.AddVessel(
            new RailsVessel(BodyId, new OrbitalElements(7e6, 0, 0, 0, 0, 1e-6, 0, BodyId), 0, "B"),
            invB,
            partNames: new[] { "tank" });

        Assert.True(world.TryDock(0, 1, 1e5, 100).Success);
        Assert.Single(world.Vessels);
        var combined = world.Vessels[0].Inventory!.TotalMassKg;

        const double sep = 50.0;
        var undock = world.Undock(0, fractionMass: 0.5, separationDistance: sep);
        Assert.True(undock.Success, undock.Reason);
        Assert.Equal(2, world.Vessels.Count);

        var mA = world.Vessels[0].Inventory!.TotalMassKg;
        var mB = world.Vessels[1].Inventory!.TotalMassKg;
        Assert.Equal(combined, mA + mB, precision: 6);

        var mu = Mu;
        var rA = world.Vessels[0].Vessel.RelativeState(mu).Position;
        var rB = world.Vessels[1].Vessel.RelativeState(mu).Position;
        Assert.True((rB - rA).Magnitude >= sep * 0.5, $"sep={(rB - rA).Magnitude}");

        Assert.True(double.IsFinite(world.Vessels[0].Vessel.Elements.SemiMajorAxis));
        Assert.True(double.IsFinite(world.Vessels[1].Vessel.Elements.SemiMajorAxis));

        var exported = world.ToFlightSaveText();
        Assert.Equal(2, FlightSave.FindVessels(exported).Count);
    }

    [Fact]
    public void Undock_without_inventory_still_spawns_b()
    {
        var world = new SimWorld(Bodies, Positions, 0);
        world.AddVessel(new RailsVessel(BodyId, new OrbitalElements(7e6, 0, 0, 0, 0, 0, 0, BodyId), 0, "Solo"));
        var u = world.Undock(0, 0.5, separationDistance: 25);
        Assert.True(u.Success, u.Reason);
        Assert.Equal(2, world.Vessels.Count);
        var d = (world.Vessels[1].Vessel.RelativeState(Mu).Position
                 - world.Vessels[0].Vessel.RelativeState(Mu).Position).Magnitude;
        Assert.True(d >= 12.0);
    }
}
