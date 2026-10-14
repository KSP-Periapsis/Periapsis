// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 122: control can move to a vessel anywhere: far away in orbit, landed elsewhere, or around another body.
/// Sessions are built on a bare sphere (no elevation sampler).
/// </summary>
public class SwitchDistantVessels122Tests
{
    private const double Radius = 600_000.0;
    private const double MoonRadius = 200_000.0;
    private const double EarthMu = 3.5316e12;

    private const string Bodies = """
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

    private sealed class Fixture
    {
        public DemoFreePlaySession Session = null!;
        public string CraftPath = "";
        public PartCatalogue Catalogue = null!;
        public IReadOnlyDictionary<string, double> Densities = null!;
    }

    private static Fixture Create(double altitude = 200_000)
    {
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-122-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "probe.craft");
        File.WriteAllText(craftPath, TestCraftHelper.TestCraftText);
        var session = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: altitude,
            bodiesConfigText: Bodies,
            spawnOnPad: false,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        return new Fixture { Session = session, CraftPath = craftPath, Catalogue = catalogue, Densities = densities };
    }

    private static int AddOrbiting(Fixture f, int bodyId, double altitude, double meanAnomalyDegrees) =>
        f.Session.TryAddOrbitalVessel(f.CraftPath, f.Catalogue, f.Densities, bodyId, altitude, meanAnomalyDegrees);

    private static void Run(DemoFreePlaySession session, double seconds)
    {
        for (var i = 0; i < (int)System.Math.Round(seconds / 0.02); i++)
            session.Step(0.02);
    }

    private static (double SemiMajorAxis, double Eccentricity) Orbit(double mu, StateVector s)
    {
        var r = s.Position.Magnitude;
        var v2 = s.Velocity.SqrMagnitude;
        var a = 1.0 / (2.0 / r - v2 / mu);
        var evec = (s.Position * (v2 - mu / r) - s.Velocity * Vec3.Dot(s.Position, s.Velocity)) * (1.0 / mu);
        return (a, evec.Magnitude);
    }

    private static (double SemiMajorAxis, double Eccentricity) PrimaryOrbit(DemoFreePlaySession session)
    {
        Assert.True(session.TryGetPrimaryRelativeState(out var state, out var body));
        return Orbit(body.Mu, state);
    }

    private static (double SemiMajorAxis, double Eccentricity) RecordOrbit(DemoFreePlaySession session, int index)
    {
        var vessel = session.World.Vessels[index].Vessel;
        var body = session.World.Bodies.Single(b => b.Id == vessel.DominantBodyId);
        return Orbit(body.Mu, vessel.RelativeState(body.Mu));
    }

    private static void AssertSameOrbit((double SemiMajorAxis, double Eccentricity) expected, (double SemiMajorAxis, double Eccentricity) actual)
    {
        Assert.True(System.Math.Abs(expected.SemiMajorAxis - actual.SemiMajorAxis) < expected.SemiMajorAxis * 1e-5,
            $"semi-major axis {expected.SemiMajorAxis} vs {actual.SemiMajorAxis}");
        Assert.True(System.Math.Abs(expected.Eccentricity - actual.Eccentricity) < 1e-5,
            $"eccentricity {expected.Eccentricity} vs {actual.Eccentricity}");
    }

    private static double ChordDegrees(double chordMetres, double orbitRadius) =>
        2 * System.Math.Asin(chordMetres / 2 / orbitRadius) * 180.0 / System.Math.PI;

    [Fact]
    public void Switch_ToACraftInOrbit500KmAway_MovesControl_AndTheOldOneKeepsItsOrbitOnRails()
    {
        var f = Create();
        var session = f.Session;
        Run(session, 1.0);
        var index = AddOrbiting(f, 2, 200_000, ChordDegrees(500_000, Radius + 200_000));
        Assert.Equal(1, index);
        session.TryGetPrimaryRelativeState(out var before, out _);
        var targetPosition = session.World.Vessels[1].Vessel.RelativeState(EarthMu).Position;
        Assert.InRange((targetPosition - before.Position).Magnitude, 480_000, 520_000);
        var oldOrbit = PrimaryOrbit(session);
        var targetOrbit = RecordOrbit(session, 1);

        Assert.Null(session.SwitchControlTo(1));

        Assert.True(session.TryPrimaryPhys(out var phys, out _));
        Assert.True((phys.Position - targetPosition).Magnitude < 1.0);
        Assert.Equal(1, session.ControlSwitchCount);
        Assert.True(session.World.Vessels[1].OnRails);
        AssertSameOrbit(oldOrbit, RecordOrbit(session, 1));
        Run(session, 10.0);
        AssertSameOrbit(oldOrbit, RecordOrbit(session, 1));
        AssertSameOrbit(targetOrbit, PrimaryOrbit(session));
        Assert.Equal(session.UniversalTime, session.World.Vessels[1].Vessel.UniversalTime, 3);
    }

    [Fact]
    public void Switch_ToACraftLanded50KmAway_HoldsTheOldOne_AndTheNewOneStandsOnTheGround()
    {
        var f = Create();
        var session = f.Session;
        var position = new Vec3(Radius + 1.5, 0, 0);
        session.SetPrimaryPhysics(new PhysicsState(2, position, BodyFixedFrame.SurfaceVelocity(position, 21600),
            session.UniversalTime, session.PrimaryInventory?.TotalMassKg ?? 800));
        session.SetPrimaryAttitude(Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2));
        Run(session, 3.0);
        Assert.True(session.IsLanded);
        var angle = 50_000.0 / Radius;
        var index = AddOrbiting(f, 2, 0, 0);
        var spot = new Vec3((Radius + 1.5) * System.Math.Cos(angle), (Radius + 1.5) * System.Math.Sin(angle), 0);
        session.World.SetLandedBodyFixed(index, spot);
        session.TryPrimaryPhys(out var outgoing, out var body);
        var outgoingFixed = BodyFixedFrame.FromInertial(outgoing.Position, body.RotationAngleAt(outgoing.UniversalTime));
        Assert.InRange((spot - outgoingFixed).Magnitude, 49_000, 51_000);

        Assert.Null(session.SwitchControlTo(index));

        Assert.True(session.IsLanded);
        Assert.Null(session.World.Vessels[0].LandedBodyFixed);
        var held = session.World.Vessels[1];
        Assert.NotNull(held.LandedBodyFixed);
        Assert.True((held.LandedBodyFixed!.Value - outgoingFixed).Magnitude < 0.05);
        Run(session, 2.0);
        session.TryPrimaryPhys(out var now, out _);
        Assert.InRange(now.Position.Magnitude - Radius, -0.5, 3.0);
        Assert.True(session.IsLanded);
        Assert.True((session.World.Vessels[1].LandedBodyFixed!.Value - outgoingFixed).Magnitude < 0.05);
    }

    [Fact]
    public void Switch_ToACraftAroundAnotherBody_MakesThatBodyTheFlightsBody_AndKeepsItsOrbit()
    {
        var f = Create();
        var session = f.Session;
        Run(session, 1.0);
        var index = AddOrbiting(f, 3, 100_000, 30);
        Assert.Equal(1, index);
        var moonOrbit = RecordOrbit(session, 1);
        var earthOrbit = PrimaryOrbit(session);
        Assert.Equal(3, session.World.Vessels[1].Vessel.DominantBodyId);

        Assert.Null(session.SwitchControlTo(1));

        Assert.True(session.TryGetPrimaryRelativeState(out var state, out var body));
        Assert.Equal(3, body.Id);
        Assert.True(session.TryPrimaryPhys(out var phys, out var physBody));
        Assert.Equal(3, physBody.Id);
        Assert.Equal(3, phys.DominantBodyId);
        // The new body's gravity, not the old one's: a circular orbit keeps its speed, sqrt(mu / r).
        var circular = System.Math.Sqrt(body.Mu / (MoonRadius + 100_000));
        Assert.InRange(state.Velocity.Magnitude, 0.99 * circular, 1.01 * circular);
        Run(session, 60.0);
        session.TryGetPrimaryRelativeState(out var after, out var bodyAfter);
        Assert.Equal(3, bodyAfter.Id);
        AssertSameOrbit(moonOrbit, PrimaryOrbit(session));
        Assert.InRange(after.Position.Magnitude, MoonRadius + 99_000, MoonRadius + 101_000);
        // The one left behind is on rails around its own body, unchanged.
        Assert.Equal(2, session.World.Vessels[1].Vessel.DominantBodyId);
        Assert.True(session.World.Vessels[1].OnRails);
        AssertSameOrbit(earthOrbit, RecordOrbit(session, 1));
    }

    [Fact]
    public void Switch_BackAndForth_LeavesBothOrbitsUnchanged()
    {
        var f = Create();
        var session = f.Session;
        Run(session, 1.0);
        AddOrbiting(f, 2, 200_000, ChordDegrees(500_000, Radius + 200_000));
        var orbitA = PrimaryOrbit(session);
        var orbitB = RecordOrbit(session, 1);

        for (var round = 0; round < 3; round++)
        {
            Assert.Null(session.SwitchControlTo(1));
            Run(session, 5.0);
            AssertSameOrbit(orbitB, PrimaryOrbit(session));
            AssertSameOrbit(orbitA, RecordOrbit(session, 1));
            Assert.Null(session.SwitchControlTo(1));
            Run(session, 5.0);
            AssertSameOrbit(orbitA, PrimaryOrbit(session));
            AssertSameOrbit(orbitB, RecordOrbit(session, 1));
        }
    }

    [Fact]
    public void Switch_ToAFlag_IsStillRefused()
    {
        var f = Create();
        var session = f.Session;
        Run(session, 1.0);
        var index = AddOrbiting(f, 2, 200_000, 20);
        session.World.SetKind(index, VesselKind.Flag);

        Assert.Equal("a flag cannot be controlled", session.SwitchControlTo(index));
    }
}
