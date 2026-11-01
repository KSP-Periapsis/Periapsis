// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1141: a craft with a solar panel in low orbit, run through the real session step for one orbit around a planet that orbits a star: in the planet's shadow the panels
/// make nothing, on the day side their full rate, and in the penumbra something between (the shared <see cref="Periapsis.Sim.Resources.SunExposure"/>).
/// The expectation is worked out here from the bodies' positions, not read from the code under test.
/// </summary>
public class PanelEclipseTests
{
    private const double PlanetRadius = 600_000;
    private const double Altitude = 100_000;

    private const string BodiesText = """
        BODY
        {
            id = 1
            name = Star
            mu = 1.1723328e18
            radius = 2.6e8
            soi = 1e15
            parent = 0
        }

        BODY
        {
            id = 2
            name = Home
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 1
            sma = 1.36e10
            ecc = 0
            inc = 0
            lpe = 0
            lan = 0
            mna = 0
            epoch = 0
        }
        """;

    private const string PartsText = """
        PART
        {
            name = test.solarPanel
            title = Test Solar Panel
            category = Power
            mass = 0.015
            MODULE
            {
                name = ModuleSolarPanel
                chargeRate = 1.5
            }
        }

        PART
        {
            name = test.battery
            title = Test Battery
            category = Power
            mass = 0.1
            RESOURCE
            {
                name = ElectricCharge
                amount = 100
                maxAmount = 100
                flowMode = ALL_VESSEL
            }
        }
        """;

    private const string CraftText = """
        ship = Panel Test
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.solarPanel_1
            pos = 0,0,0
            rot = 0.7071068,0,0,0.7071068
            link = test.battery_2
        }

        PART
        {
            part = test.battery_2
            pos = 0,1,0
            rot = 0,0,0,1
            link = test.solarPanel_1
        }
        """;

    private static DemoFreePlaySession Session()
    {
        var catalogue = PartCatalogue.FromText(PartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "periapsis-panel-eclipse-" + System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        var craftPath = System.IO.Path.Combine(dir, "panel.craft");
        System.IO.File.WriteAllText(craftPath, CraftText);
        return DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: Altitude,
            bodiesConfigText: BodiesText,
            spawnOnPad: false,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DragCubeSamplerTests.Fixture());
    }

    private sealed record Sample(double Gen, double Share, bool CertainUmbra, bool SunSide);

    private static List<Sample> OneOrbit(DemoFreePlaySession session)
    {
        var samples = new List<Sample>();
        // A circular orbit at this height takes about 1,800 s; the penumbra is crossed in about 12 s, so one-second steps catch it.
        for (var i = 0; i < 2000; i++)
        {
            session.Step(1.0);
            var world = session.World;
            var vessel = world.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel;
            var home = world.Bodies.First(b => b.Id == 2);
            var position = world.BodyPositions[2] + vessel.RelativeState(home.Mu).Position;
            var toSun = (world.BodyPositions[1] - position).Normalized;
            var fromPlanet = position - world.BodyPositions[2];
            var along = Vec3.Dot(fromPlanet, toSun);
            var across = (fromPlanet - toSun * along).Magnitude;
            // Behind the planet and well inside its cylinder: umbra whatever the sun's size. In front of it: the day side.
            var certainUmbra = along < 0 && across < 0.8 * PlanetRadius;
            samples.Add(new Sample(session.LastEcGenerationRate, session.LastEcSunShare, certainUmbra, along > 0 || across > 1.3 * PlanetRadius));
        }
        return samples;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_panel_in_low_orbit_makes_nothing_in_the_planets_shadow_and_something_between_in_the_penumbra(bool powered)
    {
        var session = Session();
        // Powered: a throttle above zero keeps the craft in the physics step (the other path of the electrical step); unpowered it coasts on rails.
        if (powered)
        {
            Assert.True(session.TryPrimaryPhys(out var phys, out _));
            session.SetPrimaryPhysics(new Periapsis.Sim.Physics.PhysicsState(phys.DominantBodyId, phys.Position, phys.Velocity, session.UniversalTime, phys.Mass));
            session.SetControls(session.CurrentControls with { Throttle = 0.01 });
        }
        var samples = OneOrbit(session);
        Assert.Equal(powered, session.FlightMode == Periapsis.Sim.Physics.FlightMode.Physics);
        var full = samples.Max(s => s.Gen);
        var id = session.EcSnapshot!.VariableGenerators[0].PartInstanceId;
        Assert.True(full > 0.0, $"the panel makes power in sun; sun-lit samples {samples.Count(s => s.Share >= 1.0)}, sunDirBody {session.LastEcSunDirectionBody}, normal {session.EcSnapshot!.VariableGenerators[0].NormalBodyFrame}, exposure {session.GetSolarPanelExposure(DemoFreePlaySession.PrimaryVesselIndex, id)}");

        var umbra = samples.Where(s => s.CertainUmbra).ToList();
        Assert.True(umbra.Count > 200, $"about a third of the orbit is in the shadow ({umbra.Count} samples)");
        Assert.All(umbra, s => Assert.Equal(0.0, s.Gen, 9));
        Assert.All(umbra, s => Assert.Equal(0.0, s.Share, 9));

        var day = samples.Where(s => s.SunSide && s.Share >= 1.0).ToList();
        Assert.True(day.Count > 400);
        Assert.Contains(day, s => s.Gen > 0.99 * full);

        // Between: some samples see part of the star, and what a panel makes there never exceeds the full rate times the share.
        var penumbra = samples.Where(s => s.Share > 0.001 && s.Share < 0.999).ToList();
        Assert.True(penumbra.Count >= 4, $"penumbra samples: {penumbra.Count}");
        Assert.All(penumbra, s => Assert.True(s.Gen <= full * s.Share * (1.0 + 1e-6) + 1e-9, $"gen {s.Gen} share {s.Share} full {full}"));
    }

    /// <summary>
    /// Time warp: a rails step of several minutes used to take one sample of the sun, at the end of the step, for all of it: a craft that dived into the shadow in the middle of a
    /// 300 s step kept the full output for the whole step (or lost it for all of it). The charge made over three orbits must match the one-second reference.
    /// </summary>
    [Fact]
    public void A_long_rails_step_makes_the_charge_the_one_second_steps_make()
    {
        var reference = Session();
        var reference_total = 0.0;
        for (var i = 0; i < 5400; i++)
        {
            reference.Step(1.0);
            reference_total += reference.LastEcGenerationRate;
        }

        var warped = Session();
        var warped_total = 0.0;
        for (var i = 0; i < 18; i++)
        {
            warped.Step(300.0, 1000.0);
            warped_total += warped.LastEcGenerationRate * 300.0;
        }

        Assert.True(reference_total > 1000.0);
        Assert.InRange(warped_total / reference_total, 0.97, 1.03);
    }

    [Fact]
    public void The_panel_exposure_readout_agrees_with_the_power_it_makes()
    {
        var session = Session();
        var checkedShadow = false;
        for (var i = 0; i < 2000; i++)
        {
            session.Step(1.0);
            if (session.LastEcSunShare >= 1.0)
                continue;
            var id = session.EcSnapshot!.VariableGenerators[0].PartInstanceId;
            var exposure = session.GetSolarPanelExposure(DemoFreePlaySession.PrimaryVesselIndex, id)!.Value;
            Assert.Equal(session.LastEcGenerationRate, exposure.EcPerSecond, 6);
            if (session.LastEcSunShare <= 0.0)
            {
                Assert.Equal(0.0, exposure.Fraction, 9);
                checkedShadow = true;
            }
        }
        Assert.True(checkedShadow);
    }
}
