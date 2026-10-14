// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.IO;
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Config;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 161: switching control away from a landed craft and back leaves it landed where it was.</summary>
public sealed class LandedSwitchBack161Tests
{
    private static string Bodies(double radius, double mu, double rot, double moonRot = 138984) => $$"""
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
            mu = {{mu.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}}
            radius = {{radius.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}}
            soi = 84159286
            parent = 1
            rotPeriod = {{rot.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}}
        }
        BODY
        {
            id = 3
            name = Moon
            mu = 6.51e10
            radius = 200000
            soi = 1300000
            parent = 2
            semiMajorAxis = 6000000
            rotPeriod = {{moonRot.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}}
        }
        """;

    /// <summary>The landed craft started on rails (an added orbital vessel made primary), then touched down.</summary>
    private static (DemoFreePlaySession S, int OtherIndex) Setup(string bodies, bool startedOnRails, int landBody = 2, bool padOther = false)
    {
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-161-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "probe.craft");
        File.WriteAllText(craftPath, TestCraftHelper.TestCraftText);
        var s = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: startedOnRails && !padOther ? 200_000 : 0, bodiesConfigText: bodies,
            spawnOnPad: !startedOnRails || padOther, elevationSampler: null, externalCraftPath: craftPath,
            externalPartCatalogue: catalogue, externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        var other = s.TryAddOrbitalVessel(craftPath, catalogue, densities, startedOnRails ? landBody : 2, 300_000, 90);
        Assert.True(other > 0);
        if (startedOnRails)
        {
            Assert.Null(s.SwitchControlTo(other));
            other = 1;
        }
        Assert.True(s.TryPrimaryPhys(out var phys, out var body));
        var theta = body.RotationAngleAt(s.UniversalTime);
        var fixedPos = BodyFixedFrame.FromInertial(phys.Position, theta);
        var up = fixedPos.Normalized;
        if (startedOnRails)
            fixedPos = up * (body.EquatorialRadius ?? 0.0);
        var seed = System.Math.Abs(up.X) < 0.9 ? new Vec3(1, 0, 0) : new Vec3(0, 1, 0);
        var tangent = (seed - up * Vec3.Dot(seed, up)).Normalized;
        var pos = startedOnRails ? fixedPos + up * 3 : fixedPos + tangent * 500.0;
        var vel = BodyFixedFrame.SurfaceVelocity(BodyFixedFrame.ToInertial(pos, theta), body.RotationPeriod);
        s.SetPrimaryPhysics(phys with { Position = BodyFixedFrame.ToInertial(pos, theta), Velocity = vel });
        for (var i = 0; i < 1200 && !s.IsLanded; i++)
            s.Step(1.0 / 60.0);
        Assert.True(s.IsLanded, "setup failed: never landed");
        for (var i = 0; i < 60; i++)
            s.Step(1.0 / 60.0);
        Assert.True(s.IsLanded);
        return (s, other);
    }

    private static Vec3 BodyFixed(DemoFreePlaySession s)
    {
        Assert.True(s.TryPrimaryPhys(out var phys, out var body));
        return BodyFixedFrame.FromInertial(phys.Position, body.RotationAngleAt(s.UniversalTime));
    }

    private static void Check(DemoFreePlaySession s, Vec3 before)
    {
        for (var i = 0; i < 30; i++)
            s.Step(1.0 / 60.0);
        Assert.True(s.IsLanded, "not landed after switching back");
        var d = (BodyFixed(s) - before).Magnitude;
        Assert.True(d < 0.5, $"moved {d:F2} m body-fixed");
        Assert.True(s.TryPrimaryPhys(out var phys, out var body));
        var rel = (phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod)).Magnitude;
        Assert.True(rel < 0.5, $"surface-relative speed {rel:F2} m/s");
    }

    public static IEnumerable<object[]> Cases()
    {
        foreach (var body in new[] { "slow", "home", "moon", "moonpad", "static" })
        foreach (var rails in new[] { true, false })
        foreach (var away in new[] { "now", "20s", "warp" })
            yield return new object[] { body, rails, away };
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Switching_away_and_back_keeps_a_landed_craft_landed(string body, bool startedOnRails, string away)
    {
        var text = body == "static" ? Bodies(600000, 3.5316e12, 21600, 1.0e12) : body == "slow" ? Bodies(200000, 6.51e10, 138984) : Bodies(600000, 3.5316e12, 21600);
        var (s, other) = Setup(text, startedOnRails, body.StartsWith("moon") || body == "static" ? 3 : 2, body == "moonpad" || body == "static");
        var before = BodyFixed(s);
        Assert.Null(s.SwitchControlTo(other));
        if (away == "20s")
            for (var i = 0; i < 1000; i++) s.Step(0.02);
        else if (away == "warp")
            for (var i = 0; i < 6; i++) s.Step(1.0, 100.0);
        Assert.Null(s.SwitchControlTo(other));
        Check(s, away == "now" ? before : BodyFixedAfter(s, before, away));
    }

    // The ground turns under a craft that stayed put: compare against the same body-fixed point.
    private static Vec3 BodyFixedAfter(DemoFreePlaySession s, Vec3 before, string away) => before;
}
