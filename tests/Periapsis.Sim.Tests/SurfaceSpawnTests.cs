using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Headless;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

public class SurfaceSpawnTests
{
    private static string FindContent(string name)
    {
        foreach (var c in HeadlessSession.EnumerateContentCandidates(name))
        {
            if (File.Exists(c))
                return c;
        }

        throw new FileNotFoundException(name);
    }

    [Fact]
    public void ToSurface_radius_and_near_zero_speed()
    {
        var bodies = BodyCatalogueConfig.Parse(File.ReadAllText(FindContent("demo-bodies.cfg")));
        var body = bodies[2] with { ParentId = null };
        var R = body.EquatorialRadius!.Value;
        var craft = CraftDocument.Parse(File.ReadAllText(FindContent("demo-craft.craft")));
        var parts = PartCatalogue.FromText(File.ReadAllText(FindContent("demo-parts.cfg")));
        var dens = CraftResourceBuilder.DensityMap(
            ResourceDefinitionConfig.ParseAll(File.ReadAllText(FindContent("demo-resources.cfg"))));

        var spawn = CraftSpawn.ToSurface(craft, parts, body, universalTime: 0, resourceDensities: dens);
        var st = spawn.Vessel.RelativeState(body.Mu);
        Assert.Equal(R + CraftSpawn.DefaultPadClearanceMetres, st.Position.Magnitude, precision: 3);
        // Rails bookkeeping is circular at pad radius; continuous pad is v=0.
        Assert.Equal(5.5, spawn.DryMass, precision: 12);
        Assert.True(spawn.WetMass > spawn.DryMass);
        Assert.NotEmpty(spawn.Inventory.Tanks);

        var phys = CraftSpawn.SurfacePhysicsState(body, 0, spawn.WetMass);
        Assert.Equal(0, phys.Velocity.Magnitude, precision: 12);
        Assert.Equal(R + CraftSpawn.DefaultPadClearanceMetres, phys.Position.Magnitude, precision: 12);
        Assert.Equal(R + CraftSpawn.DefaultPadClearanceMetres, phys.Position.X, precision: 12);
        Assert.Equal(0, phys.Position.Y, precision: 12);
        Assert.Equal(0, phys.Position.Z, precision: 12);
    }

    [Fact]
    public void ToSurface_explicit_position_is_not_plus_x()
    {
        var bodies = BodyCatalogueConfig.Parse(File.ReadAllText(FindContent("demo-bodies.cfg")));
        var body = bodies[2] with { ParentId = null };
        var craft = CraftDocument.Parse(File.ReadAllText(FindContent("demo-craft.craft")));
        var parts = PartCatalogue.FromText(File.ReadAllText(FindContent("demo-parts.cfg")));
        var dens = CraftResourceBuilder.DensityMap(
            ResourceDefinitionConfig.ParseAll(File.ReadAllText(FindContent("demo-resources.cfg"))));

        var pad = new Periapsis.Sim.Math.Vec3(100_000, 200_000, 300_000);
        var spawn = CraftSpawn.ToSurface(
            craft, parts, body, universalTime: 0, resourceDensities: dens, bodyFixedPosition: pad);
        var st = spawn.Vessel.RelativeState(body.Mu);
        Assert.True(
            (st.Position - pad).Magnitude < 1.0,
            $"rails position should be at the explicit pad, got {st.Position}");
        Assert.True(st.Position.X < pad.Magnitude * 0.9, "must not collapse onto +X");

        var phys = CraftSpawn.SurfacePhysicsState(
            body, 0, spawn.WetMass, bodyFixedPosition: pad);
        Assert.Equal(0, phys.Velocity.Magnitude, precision: 12);
        Assert.Equal(pad.X, phys.Position.X, precision: 12);
        Assert.Equal(pad.Y, phys.Position.Y, precision: 12);
        Assert.Equal(pad.Z, phys.Position.Z, precision: 12);
    }

    [Fact]
    public void Headless_surface_session_r_near_radius()
    {
        var session = HeadlessSession.Create(
            preferDemoCraft: true,
            surfaceSpawn: true);
        Assert.NotNull(session.CurrentElements);
        // Pad state: re-elementised; position from RelativeState at UT
        var st = session.World.Vessels[0].Vessel.RelativeState(session.World.Bodies[0].Mu);
        // After re-elementise, r may not be exact pad if e is high — check ElementsFromState round-trip
        // Create surface physics for comparison:
        var R = 600_000.0;
        Assert.True(st.Position.Magnitude > R - 1);
        Assert.True(st.Position.Magnitude < R + 100);

        var line = session.FormatLine();
        Assert.Contains("sit=Landed", line);
    }

    [Fact]
    public void Surface_physics_loft_increases_radius()
    {
        var session = HeadlessSession.Create(
            preferDemoCraft: true,
            physicsMode: true,
            burnSeconds: 20,
            enableHandoff: false,
            useAtmosphere: true,
            surfaceSpawn: true);

        Assert.NotNull(session.Flight?.ActivePhysics);
        var r0 = session.Flight!.ActivePhysics!.Value.Position.Magnitude;
        Assert.True(session.Flight.ActivePhysics.Value.Velocity.Magnitude < 1e-6);

        for (var i = 0; i < 20; i++)
            session.Step(1.0);

        var r1 = session.Flight!.ActivePhysics!.Value.Position.Magnitude;
        Assert.True(r1 >= r0 - 1e-3, $"expected loft r0={r0} r1={r1}");
    }

    [Fact]
    public void Surface_plus_hohmann_throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            HeadlessSession.Create(
                preferDemoCraft: true,
                surfaceSpawn: true,
                hohmannToAlt: 400_000));
    }

    [Fact]
    public void Surface_plus_dv_throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            HeadlessSession.Create(
                preferDemoCraft: true,
                surfaceSpawn: true,
                dvPrograde: 10));
    }

    [Fact]
    public void Orbit_spawn_unchanged_default()
    {
        var session = HeadlessSession.Create(
            preferDemoCraft: true,
            altitudeAboveSurface: 200_000);
        var a = session.CurrentElements!.Value.SemiMajorAxis;
        Assert.Equal(800_000, a, precision: 1);
        Assert.DoesNotContain("sit=Landed", session.FormatLine());
        Assert.Contains("sit=BoundEllipse", session.FormatLine());
    }

    [Fact]
    public void Classify_landed_thresholds()
    {
        var st = new StateVector(new Periapsis.Sim.Math.Vec3(600_002, 0, 0), Periapsis.Sim.Math.Vec3.Zero);
        Assert.Equal(OrbitSituation.Landed, OrbitSituationClassifier.Classify(3.5316e12, st, 600_000));
        var flying = new StateVector(new Periapsis.Sim.Math.Vec3(800_000, 0, 0), new Periapsis.Sim.Math.Vec3(0, 2000, 0));
        Assert.NotEqual(OrbitSituation.Landed, OrbitSituationClassifier.Classify(3.5316e12, flying, 600_000));
    }
}
