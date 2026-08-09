using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Resources;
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
        Assert.Equal(150, inv.DryMass, precision: 12);
        Assert.Equal(150, inv.TotalMass, precision: 12);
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
}
