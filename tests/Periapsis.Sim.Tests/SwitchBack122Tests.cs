// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 122 review: a craft on the pad that control is switched away from and back to must fly as if it had never
/// been left (attitude, inertia, control authority, and the first seconds of a held climb).
/// </summary>
public class SwitchBack122Tests
{
    private const string RotatingBody = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21600
        }
        """;

    private readonly ITestOutputHelper _out;

    public SwitchBack122Tests(ITestOutputHelper output) => _out = output;

    private sealed class Rig
    {
        public DemoFreePlaySession Session = null!;
        public string CraftPath = "";
        public PartCatalogue Catalogue = null!;
        public IReadOnlyDictionary<string, double> Densities = null!;
    }

    private static Rig Create()
    {
        var catalogue = PartCatalogue.FromText(GimbalEndToEndTests.GimballedPartsText);
        var densities = CraftResourceBuilder.DensityMap(
            ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-122b-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "gimbal-test.craft");
        File.WriteAllText(craftPath, GimbalEndToEndTests.GimballedCraftText);
        var session = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: 0,
            bodiesConfigText: RotatingBody,
            spawnOnPad: true,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DragCubeSamplerTests.Fixture());
        return new Rig { Session = session, CraftPath = craftPath, Catalogue = catalogue, Densities = densities };
    }

    private static void Run(DemoFreePlaySession s, double seconds, double throttle)
    {
        s.SetControls(s.CurrentControls with { Throttle = throttle });
        for (var i = 0; i < (int)System.Math.Round(seconds / 0.02); i++)
            s.Step(0.02);
    }

    private static double TiltDegrees(DemoFreePlaySession s)
    {
        s.TryPrimaryPhys(out var phys, out _);
        var nose = s.EffectiveAttitude.Rotate(Vec3.UnitZ).Normalized;
        var up = phys.Position.Normalized;
        return System.Math.Acos(System.Math.Clamp(Vec3.Dot(nose, up), -1, 1)) * 180.0 / System.Math.PI;
    }

    private static double Altitude(DemoFreePlaySession s)
    {
        s.TryPrimaryPhys(out var phys, out _);
        return phys.Position.Magnitude - 600_000.0;
    }

    // Away for a minute on the far vessel, then back: the body has turned 3 degrees, the craft must stand as before.
    private static Rig AwayAndBack(double awaySeconds)
    {
        var rig = Create();
        var s = rig.Session;
        Run(s, 2.0, 0.0);
        var index = s.TryAddOrbitalVessel(rig.CraftPath, rig.Catalogue, rig.Densities, 2, 200_000, 20);
        Assert.Null(s.SwitchControlTo(index));
        Run(s, awaySeconds, 0.0);
        Assert.Null(s.SwitchControlTo(1));
        return rig;
    }

    [Theory]
    [InlineData(2.0)]
    [InlineData(60.0)]
    public void ACraftOnThePad_SwitchedAwayAndBack_StandsAsBefore(double awaySeconds)
    {
        var plain = Create();
        Run(plain.Session, 2.0, 0.0);
        var back = AwayAndBack(awaySeconds).Session;

        // Attitude against local up: the same (the held record's inertial attitude used to be left behind by the turning body).
        Assert.True(System.Math.Abs(TiltDegrees(back) - TiltDegrees(plain.Session)) < 0.002,
            $"tilt {TiltDegrees(back):F4} vs {TiltDegrees(plain.Session):F4} degrees");
        Assert.True(back.IsLanded);
        Assert.True(System.Math.Abs(Altitude(back) - Altitude(plain.Session)) < 0.01);

        // Inertia and control authority are the craft's own, not the far vessel's.
        Assert.Equal(plain.Session.MomentOfInertiaAboutCom, back.MomentOfInertiaAboutCom, 3);
        Assert.True((plain.Session.ControlFrame.Inverse * back.ControlFrame).W > 0.999999);
        Assert.True((plain.Session.ThrustAxisBody - back.ThrustAxisBody).Magnitude < 1e-9);
        Assert.Equal(plain.Session.ThrustForceNewtons, back.ThrustForceNewtons, 3);

        // The first seconds under full throttle: the same tilt and height in both.
        Run(plain.Session, 4.0, 1.0);
        Run(back, 4.0, 1.0);
        Assert.True(System.Math.Abs(TiltDegrees(back) - TiltDegrees(plain.Session)) < 0.01,
            $"tilt after the burn {TiltDegrees(back):F4} vs {TiltDegrees(plain.Session):F4} degrees");
        Assert.True(System.Math.Abs(Altitude(back) - Altitude(plain.Session)) < 0.05);
        Assert.True(back.HoldAttitudeErrorDegrees < 0.01);
    }
}
