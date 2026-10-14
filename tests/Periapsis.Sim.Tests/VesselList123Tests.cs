// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 123: the vessel list. Sessions are built on a bare sphere (no elevation sampler).</summary>
public class VesselList123Tests
{
    private const double Radius = 600_000.0;

    private const string Bodies = """
        BODY
        {
            id = 1
            name = Star
            mu = 1.32712440018e20
            radius = 261600000
            soi = 1000000000000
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
            rotPeriod = 21600
        }
        BODY
        {
            id = 3
            name = Sat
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

    private static Fixture Create()
    {
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-123-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "probe.craft");
        File.WriteAllText(craftPath, TestCraftHelper.TestCraftText);
        var session = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: 200_000,
            bodiesConfigText: Bodies,
            spawnOnPad: false,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        return new Fixture { Session = session, CraftPath = craftPath, Catalogue = catalogue, Densities = densities };
    }

    private static void Run(DemoFreePlaySession session, double seconds)
    {
        for (var i = 0; i < (int)System.Math.Round(seconds / 0.02); i++)
            session.Step(0.02);
    }

    /// <summary>A landed primary, an orbiting probe 500 km away and a flag.</summary>
    private static (Fixture F, int Probe, int Flag) Landed()
    {
        var f = Create();
        var session = f.Session;
        var position = new Vec3(Radius + 1.5, 0, 0);
        session.SetPrimaryPhysics(new PhysicsState(2, position, BodyFixedFrame.SurfaceVelocity(position, 21600),
            session.UniversalTime, session.PrimaryInventory?.TotalMassKg ?? 800));
        session.SetPrimaryAttitude(Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2));
        Run(session, 3.0);
        Assert.True(session.IsLanded);
        var chord = 2 * System.Math.Asin(500_000.0 / 2 / (Radius + 200_000)) * 180.0 / System.Math.PI;
        var probe = session.TryAddOrbitalVessel(f.CraftPath, f.Catalogue, f.Densities, 2, 200_000, chord);
        var flag = session.TryAddOrbitalVessel(f.CraftPath, f.Catalogue, f.Densities, 2, 0, 0);
        session.World.SetKind(flag, VesselKind.Flag);
        session.World.SetLandedBodyFixed(flag, new Vec3(Radius + 1.5, 100, 0));
        return (f, probe, flag);
    }

    [Fact]
    public void List_LandedPrimaryOrbitingProbeAndFlag_ReportsSituationsDistancesAndSwitchability()
    {
        var (f, probe, flag) = Landed();
        var rows = f.Session.VesselList();

        Assert.Equal(3, rows.Count);
        var primary = rows[0];
        Assert.True(primary.IsControlled);
        Assert.Equal(0, primary.Index);
        Assert.Equal(VesselSituation.Landed, primary.Situation);
        Assert.InRange(primary.DistanceMetres!.Value, -0.001, 0.001);
        Assert.False(primary.CanSwitch);
        Assert.Equal("Home", primary.BodyName);

        // Nearest first: the flag (about 100 m) before the probe (about 500 km).
        Assert.Equal(flag, rows[1].Index);
        Assert.Equal(probe, rows[2].Index);

        var flagRow = rows[1];
        Assert.Equal(VesselKind.Flag, flagRow.Kind);
        Assert.Equal(VesselSituation.Landed, flagRow.Situation);
        Assert.InRange(flagRow.DistanceMetres!.Value, 50, 150);
        Assert.False(flagRow.CanSwitch);
        Assert.Equal("a flag cannot be controlled", flagRow.SwitchRefusal);

        var probeRow = rows[2];
        Assert.Equal(VesselSituation.Orbiting, probeRow.Situation);
        Assert.InRange(probeRow.DistanceMetres!.Value, 400_000, 560_000);
        Assert.True(probeRow.CanSwitch);
        Assert.Null(probeRow.SwitchRefusal);
        Assert.True(probeRow.CanTarget);
        Assert.False(probeRow.IsTarget);
    }

    [Fact]
    public void List_SwitchabilityAgreesWithSwitchControlTo()
    {
        var (f, probe, flag) = Landed();
        var session = f.Session;
        foreach (var row in session.VesselList().Where(r => !r.IsControlled))
            Assert.Equal(session.SwitchRefusal(row.Index), row.SwitchRefusal);
        Assert.Equal("a flag cannot be controlled", session.SwitchControlTo(flag));
        Assert.Null(session.SwitchRefusal(probe));
        Assert.Equal("no such vessel", session.SwitchRefusal(0));
        Assert.Equal("no such vessel", session.SwitchRefusal(99));
    }

    [Fact]
    public void List_MarksTheTarget_AndSetTargetRefusesThePrimary()
    {
        var (f, probe, _) = Landed();
        var session = f.Session;
        Assert.Null(session.SetTarget(probe));
        var rows = session.VesselList();
        Assert.True(rows.Single(r => r.Index == probe).IsTarget);
        Assert.Single(rows, r => r.IsTarget);
        Assert.Equal("no such vessel", session.SetTarget(0));
        Assert.Equal("no such vessel", session.SetTarget(99));
    }

    [Fact]
    public void List_AfterSwitching_PutsTheNewlyControlledVesselFirst()
    {
        var (f, probe, _) = Landed();
        var session = f.Session;
        Assert.Null(session.SwitchControlTo(probe));
        var rows = session.VesselList();
        Assert.True(rows[0].IsControlled);
        Assert.Equal(VesselSituation.Orbiting, rows[0].Situation);
        // The old primary is now a landed vessel several hundred km away and can be switched back to.
        var old = rows.Single(r => r.Situation == VesselSituation.Landed && r.Kind == VesselKind.Craft);
        Assert.True(old.CanSwitch);
        Assert.InRange(old.DistanceMetres!.Value, 400_000, 560_000);
    }

    [Fact]
    public void List_VesselAtAnotherBody_HasNoDistance_AndSortsLast()
    {
        var f = Create();
        Run(f.Session, 1.0);
        var near = f.Session.TryAddOrbitalVessel(f.CraftPath, f.Catalogue, f.Densities, 2, 250_000, 10);
        var far = f.Session.TryAddOrbitalVessel(f.CraftPath, f.Catalogue, f.Densities, 3, 100_000, 30);
        var rows = f.Session.VesselList();
        Assert.Equal(near, rows[1].Index);
        Assert.Equal(far, rows[2].Index);
        Assert.Null(rows[2].DistanceMetres);
        Assert.Equal("Sat", rows[2].BodyName);
        Assert.Equal(VesselSituation.Orbiting, rows[2].Situation);
        Assert.True(rows[2].CanSwitch);
    }

    [Fact]
    public void Switch_ToTheTargetedVessel_ClearsTheTarget_AndTheOldPrimaryIsNotTargeted()
    {
        var (f, probe, _) = Landed();
        var session = f.Session;
        Assert.Null(session.SetTarget(probe));

        Assert.Null(session.SwitchControlTo(probe));

        Assert.Null(session.TargetVesselIndex);
        Assert.DoesNotContain(session.VesselList(), r => r.IsTarget);
        Assert.False(session.VesselList()[0].CanTarget);
    }
}
