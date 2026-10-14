// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 160: a landed primary vessel saves and restores landed.</summary>
public sealed class LandedSaveLoad160Tests
{
    private static string BodyText(double radius, double mu, double rotPeriod) => $$"""
        BODY
        {
            id = 2
            name = Earth
            mu = {{mu.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}}
            radius = {{radius.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}}
            soi = 84159286
            parent = 0
            rotPeriod = {{rotPeriod.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}}
        }
        """;

    private readonly ITestOutputHelper _out;
    public LandedSaveLoad160Tests(ITestOutputHelper output) => _out = output;

    private static DemoFreePlaySession LandedOnTerrain(string bodyText)
    {
        var session = TestCraftHelper.CreateSession(
            spawnOnPad: true, bodyId: 2, bodiesConfigText: bodyText,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        Assert.True(session.TryPrimaryPhys(out var phys, out var body));
        var theta = body.RotationAngleAt(session.UniversalTime);
        var fixedPos = BodyFixedFrame.FromInertial(phys.Position, theta);
        var up = fixedPos.Normalized;
        var seed = System.Math.Abs(up.X) < 0.9 ? new Vec3(1, 0, 0) : new Vec3(0, 1, 0);
        var tangent = (seed - up * Vec3.Dot(seed, up)).Normalized;
        session.SetPrimaryPhysics(phys with { Position = BodyFixedFrame.ToInertial(fixedPos + tangent * 500.0, theta) });
        for (var i = 0; i < 600 && !session.IsLanded; i++)
            session.Step(1.0 / 60.0);
        Assert.True(session.IsLanded, "setup failed: never landed");
        Assert.False(session.IsRestingOnPad);
        return session;
    }

    private static Vec3 BodyFixed(DemoFreePlaySession s)
    {
        Assert.True(s.TryPrimaryPhys(out var phys, out var body));
        return BodyFixedFrame.FromInertial(phys.Position, body.RotationAngleAt(s.UniversalTime));
    }

    private void RoundTrip(string bodyText, int warpSteps)
    {
        var s = LandedOnTerrain(bodyText);
        for (var i = 0; i < warpSteps; i++)
            s.Step(1.0, 5.0);
        Assert.True(s.IsLanded);
        var before = BodyFixed(s);

        s.PrepareWorldForSave();
        var text = s.World.ToFlightSaveText();
        _out.WriteLine(text);
        Assert.Contains("sit = LANDED", text);

        var loaded = SimWorld.FromFlightSave(text, s.World.Bodies, s.World.BodyPositions, s.World.BodyVelocities);
        while (s.World.Vessels.Count > 0)
            s.World.RemoveVessel(s.World.Vessels.Count - 1);
        foreach (var v in loaded.Vessels)
            s.World.AddVessel(v);
        s.World.SetUniversalTime(loaded.UniversalTime);
        s.ApplyLoadedVesselState();
        for (var i = 0; i < 30; i++)
            s.Step(1.0 / 60.0);

        Assert.True(s.IsLanded, "not landed after load");
        Assert.True((BodyFixed(s) - before).Magnitude < 0.5, $"moved {(BodyFixed(s) - before).Magnitude:F2} m body-fixed");
        Assert.True(s.TryPrimaryPhys(out var phys, out var body));
        var rel = phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod);
        Assert.True(rel.Magnitude < 0.5, $"surface-relative speed {rel.Magnitude:F2} m/s");
    }

    [Fact]
    public void Landed_on_fast_home_like_body_round_trips() => RoundTrip(BodyText(600000, 3.5316e12, 21600), 0);

    [Fact]
    public void Landed_on_slow_body_round_trips() => RoundTrip(BodyText(200000, 6.51e10, 138984), 0);

    [Fact]
    public void Landed_on_slow_body_after_warp_round_trips() => RoundTrip(BodyText(200000, 6.51e10, 138984), 20);

    /// <summary>Almost no angular momentum at rest: the old path wrote a ground-level circular orbit (orbital speed on load).</summary>
    [Fact]
    public void Landed_on_nearly_static_body_round_trips() => RoundTrip(BodyText(200000, 6.51e10, 1.0e8), 0);

    /// <summary>Plan 161: a surface state too slow to elementise saves a circular record; sit = LANDED still restores it landed.</summary>
    [Fact]
    public void Landed_on_effectively_static_body_round_trips() => RoundTrip(BodyText(200000, 6.51e10, 1.0e12), 0);
}
