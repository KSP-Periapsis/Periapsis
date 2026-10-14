// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 099: a landed craft stays put through time warp. The rails surface hold re-stamped the parked state to the
/// new UT keeping the inertial position, so a craft off the pad latch was left behind by the rotating ground
/// (174.7 m/s at the equator). A facility touchdown at deck height must also keep the pad latch.
/// </summary>
public sealed class LandedWarp099Tests
{
    // The shared test body does not rotate, which would hide the bug (AGENTS.md, "Landed attitude needs a spinning body").
    private const string SpinningBodyText = """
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

    private const double WarpRate = 50.0;
    private const int WarpSteps = 2000;

    private readonly ITestOutputHelper _out;

    public LandedWarp099Tests(ITestOutputHelper output) => _out = output;

    private static DemoFreePlaySession OnPad() =>
        TestCraftHelper.CreateSession(
            spawnOnPad: true,
            bodyId: 2,
            bodiesConfigText: SpinningBodyText,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());

    private static Vec3 BodyFixedPosition(DemoFreePlaySession session)
    {
        Assert.True(session.TryPrimaryPhys(out var phys, out var body));
        return BodyFixedFrame.FromInertial(phys.Position, body.RotationAngleAt(session.UniversalTime));
    }

    /// <summary>Move the craft 500 m along the ground off the pad and let it settle on the terrain.</summary>
    private static DemoFreePlaySession LandedOnTerrain()
    {
        var session = OnPad();
        Assert.True(session.TryPrimaryPhys(out var phys, out var body));
        var theta = body.RotationAngleAt(session.UniversalTime);
        var fixedPos = BodyFixedFrame.FromInertial(phys.Position, theta);
        var up = fixedPos.Normalized;
        var seed = System.Math.Abs(up.X) < 0.9 ? new Vec3(1, 0, 0) : new Vec3(0, 1, 0);
        var tangent = (seed - up * Vec3.Dot(seed, up)).Normalized;
        var moved = BodyFixedFrame.ToInertial(fixedPos + tangent * 500.0, theta);
        session.SetPrimaryPhysics(phys with { Position = moved });
        for (var i = 0; i < 600 && !session.IsLanded; i++)
            session.Step(1.0 / 60.0);
        Assert.True(session.IsLanded, "setup failed: craft never landed on terrain away from the pad");
        Assert.False(session.IsRestingOnPad);
        return session;
    }

    [Fact]
    public void Landed_on_terrain_stays_put_through_warp()
    {
        var session = LandedOnTerrain();
        var before = BodyFixedPosition(session);
        for (var i = 0; i < WarpSteps; i++)
            session.Step(1.0, WarpRate);
        var moved = (BodyFixedPosition(session) - before).Magnitude;
        _out.WriteLine($"terrain: body-fixed position change after {WarpSteps} x 1 s at {WarpRate}x = {moved:F4} m");
        Assert.True(session.IsLanded);
        Assert.True(moved < 0.01, $"landed craft moved {moved:F3} m relative to the ground through warp");
    }

    [Fact]
    public void Latched_on_pad_stays_put_through_warp()
    {
        var session = OnPad();
        session.Step(1.0 / 60.0);
        Assert.True(session.IsRestingOnPad);
        var before = BodyFixedPosition(session);
        for (var i = 0; i < WarpSteps; i++)
            session.Step(1.0, WarpRate);
        var moved = (BodyFixedPosition(session) - before).Magnitude;
        _out.WriteLine($"pad: body-fixed position change after {WarpSteps} x 1 s at {WarpRate}x = {moved:F4} m");
        Assert.True(session.IsRestingOnPad);
        Assert.True(moved < 0.01, $"pad craft moved {moved:F3} m relative to the ground through warp");
    }

    private static void ReportUpFacingContact(DemoFreePlaySession session, double surfaceRadius)
    {
        var pos = BodyFixedPosition(session);
        var up = pos.Normalized;
        session.ReportFacilityContacts(
            new[] { new ObstacleContact(up * surfaceRadius, up, 0.05) },
            collisionReady: true);
        session.Step(1.0 / 60.0);
    }

    [Fact]
    public void Deck_height_facility_touchdown_keeps_the_pad_latch()
    {
        var session = OnPad();
        session.Step(1.0 / 60.0);
        Assert.True(session.IsRestingOnPad);

        ReportUpFacingContact(session, session.PadBodyFixedPosition.Magnitude);

        Assert.True(session.IsRestingOnPad, $"deck-height contact cleared the pad latch ({session.PadLatchClearReason})");
        Assert.Equal(0.0, session.RestingFacilitySurfaceRadiusMetres);
    }

    [Fact]
    public void Touchdown_three_metres_above_the_deck_clears_the_pad_latch()
    {
        var session = OnPad();
        session.Step(1.0 / 60.0);
        Assert.True(session.IsRestingOnPad);

        ReportUpFacingContact(session, session.PadBodyFixedPosition.Magnitude + 3.0);

        Assert.False(session.IsRestingOnPad, "a roof 3 m above the deck must not be taken for the deck");
    }
}
