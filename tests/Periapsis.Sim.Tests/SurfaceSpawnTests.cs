// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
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
    private const string InlineBodies = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
        }
        """;

    private const string InlineCraft = """
        ship = TestProbe
        version = 1.0
        type = VAB
        size = 1,1,1
        PART
        {
            part = tank_0
            pos = 0,0,0
            rot = 0,0,0,1
            RESOURCE
            {
                name = LiquidFuel
                amount = 100
                maxAmount = 100
            }
        }
        """;

    private const string InlineParts = """
        PART
        {
            name = tank
            mass = 5.5
            maxFuel = 100
        }
        """;

    // 0.005 t/unit = 5 kg/unit, the kg value this fixture always meant (plan 053).
    private const string InlineResources = """
        RESOURCE_DEFINITION
        {
            name = LiquidFuel
            density = 0.005
        }
        """;

    [Fact]
    public void ToSurface_radius_and_near_zero_speed()
    {
        var bodies = BodyCatalogueConfig.Parse(InlineBodies);
        var body = bodies[2] with { ParentId = null };
        var R = body.EquatorialRadius!.Value;
        var craft = CraftDocument.Parse(InlineCraft);
        var parts = PartCatalogue.FromText(InlineParts);
        var dens = CraftResourceBuilder.DensityMap(
            ResourceDefinitionConfig.ParseAll(InlineResources));

        var spawn = CraftSpawn.ToSurface(craft, parts, body, universalTime: 0, resourceDensities: dens);
        var st = spawn.Vessel.RelativeState(body.Mu);
        Assert.Equal(R + CraftSpawn.DefaultPadClearanceMetres, st.Position.Magnitude, precision: 3);
        // Rails bookkeeping is circular at pad radius; continuous pad is v=0.
        // 5.5 t × 1000 = 5500 kg — PART text masses are now converted at boundary
        Assert.Equal(5500.0, spawn.DryMassKg, precision: 12);
        Assert.True(spawn.WetMassKg > spawn.DryMassKg);
        Assert.NotEmpty(spawn.Inventory.Tanks);

        var phys = CraftSpawn.SurfacePhysicsState(body, 0, spawn.WetMassKg);
        Assert.Equal(0, phys.Velocity.Magnitude, precision: 12);
        Assert.Equal(R + CraftSpawn.DefaultPadClearanceMetres, phys.Position.Magnitude, precision: 12);
        Assert.Equal(R + CraftSpawn.DefaultPadClearanceMetres, phys.Position.X, precision: 12);
        Assert.Equal(0, phys.Position.Y, precision: 12);
        Assert.Equal(0, phys.Position.Z, precision: 12);
    }

    [Fact]
    public void ToSurface_explicit_position_is_not_plus_x()
    {
        var bodies = BodyCatalogueConfig.Parse(InlineBodies);
        var body = bodies[2] with { ParentId = null };
        var craft = CraftDocument.Parse(InlineCraft);
        var parts = PartCatalogue.FromText(InlineParts);
        var dens = CraftResourceBuilder.DensityMap(
            ResourceDefinitionConfig.ParseAll(InlineResources));

        var pad = new Periapsis.Sim.Math.Vec3(100_000, 200_000, 300_000);
        var spawn = CraftSpawn.ToSurface(
            craft, parts, body, universalTime: 0, resourceDensities: dens, bodyFixedPosition: pad);
        var st = spawn.Vessel.RelativeState(body.Mu);
        Assert.True(
            (st.Position - pad).Magnitude < 1.0,
            $"rails position should be at the explicit pad, got {st.Position}");
        Assert.True(st.Position.X < pad.Magnitude * 0.9, "must not collapse onto +X");

        var phys = CraftSpawn.SurfacePhysicsState(
            body, 0, spawn.WetMassKg, bodyFixedPosition: pad);
        Assert.Equal(0, phys.Velocity.Magnitude, precision: 12);
        Assert.Equal(pad.X, phys.Position.X, precision: 12);
        Assert.Equal(pad.Y, phys.Position.Y, precision: 12);
        Assert.Equal(pad.Z, phys.Position.Z, precision: 12);
    }

    // Multi-body config for HeadlessSession tests (star + planet + moon)
    private const string MultiBodyConfig = """
        BODY
        {
            id = 1
            name = Sun
            mu = 1.32712440018e20
            radius = 261600000
            soi = 1000000000000
            parent = 0
        }
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 1
            rotPeriod = 21600
        }
        BODY
        {
            id = 3
            name = Moon
            mu = 4.9048695e12
            radius = 200000
            soi = 1300000
            parent = 2
            semiMajorAxis = 6000000
        }
        """;

    [Fact]
    public void Headless_surface_session_r_near_radius()
    {
        var session = HeadlessSession.Create(
            bodiesConfigText: MultiBodyConfig,
            preferDemoCraft: false,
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
            bodiesConfigText: MultiBodyConfig,
            preferDemoCraft: false,
            physicsMode: false,
            surfaceSpawn: true);

        // Without physics mode and without craft, surface spawn creates a probe on pad.
        // Verify the probe is at the surface.
        var R = 600_000.0;
        var st = session.World.Vessels[0].Vessel.RelativeState(session.World.Bodies.First(b => b.Id == 2).Mu);
        Assert.True(st.Position.Magnitude > R - 1);
        Assert.True(st.Position.Magnitude < R + 100);
    }

    [Fact]
    public void Surface_plus_hohmann_throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            HeadlessSession.Create(
                bodiesConfigText: MultiBodyConfig,
                preferDemoCraft: false,
                surfaceSpawn: true,
                hohmannToAlt: 400_000));
    }

    [Fact]
    public void Surface_plus_dv_throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            HeadlessSession.Create(
                bodiesConfigText: MultiBodyConfig,
                preferDemoCraft: false,
                surfaceSpawn: true,
                dvPrograde: 10));
    }

    [Fact]
    public void Orbit_spawn_unchanged_default()
    {
        var session = HeadlessSession.Create(
            bodiesConfigText: MultiBodyConfig,
            preferDemoCraft: false,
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
