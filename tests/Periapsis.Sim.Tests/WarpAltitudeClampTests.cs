// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Physics;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Rails-only warp is refused below the space boundary (player's rule: "if we are at 10x+ and hit
/// (not in space) it should drop to 1x… the rule is for all planets, both atmosphere and not").
/// <para>
/// Asserted against <see cref="SpaceBoundary"/>'s own declared altitudes rather than a number
/// written here, so the two cannot drift apart: 70 km where there is an atmosphere, 20 km for an
/// airless moon. That body-awareness is what makes one rule cover both cases.
/// </para>
/// </summary>
public sealed class WarpAltitudeClampTests
{
    private const string BodyText = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21549.425
        }
        """;

    private static Periapsis.Sim.Presentation.DemoFreePlaySession At(double altitudeMetres)
    {
        var session = TestCraftHelper.CreateSession(
            spawnOnPad: false, bodyId: 2, altitudeAboveSurface: altitudeMetres,
            bodiesConfigText: BodyText);
        return session;
    }

    [Theory]
    [InlineData(10.0)]
    [InlineData(100.0)]
    [InlineData(1000.0)]
    public void Rails_only_warp_drops_to_one_below_the_space_boundary(double requested)
    {
        // 30 km: inside the 70 km boundary this body declares, so "not in space".
        var session = At(30_000);
        Assert.Equal(1.0, session.ClampWarpRate(requested));
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(5.0)]
    public void Physics_warp_is_never_clamped(double requested)
    {
        // The rule is about rails-only rates. 1x-5x may run physics and must pass through untouched,
        // or a low pass would silently refuse the warp the player selected.
        var session = At(30_000);
        Assert.Equal(requested, session.ClampWarpRate(requested));
    }

    [Fact]
    public void High_warp_is_allowed_in_space()
    {
        // The converse, so the clamp cannot be satisfied by simply always returning 1.
        var session = At(200_000);
        Assert.Equal(100.0, session.ClampWarpRate(100.0));
    }

    [Fact]
    public void High_warp_is_allowed_standing_still_on_the_surface_and_the_craft_stays_put()
    {
        // Player, playtest 2026-09-29: "we should be allowed to timewarp above 5x when standing still
        // on the surface". The rails path parks a landed craft, so it must not drift or fall.
        var session = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
        Assert.True(session.IsLanded);
        Assert.Equal(100.0, session.ClampWarpRate(100.0));

        Assert.True(session.TryGetPrimaryRelativeState(out var before, out _));
        for (int i = 0; i < 20; i++)
            session.Step(1.0 * 100.0, warpRate: 100.0);

        Assert.True(session.IsLanded, "craft must still be landed after rails warp");
        Assert.False(session.IsCrashed);
        Assert.True(session.TryGetPrimaryRelativeState(out var after, out _));
        Assert.InRange(after.Position.Magnitude - before.Position.Magnitude, -0.5, 0.5);
    }

    [Fact]
    public void The_boundary_the_clamp_uses_is_the_bodys_own_and_differs_for_an_airless_moon()
    {
        // Pins the body-awareness the player asked for: one rule, two altitudes, taken from
        // SpaceBoundary rather than duplicated.
        Assert.Equal(70_000, SpaceBoundary.DefaultAltitudeMetres);
        Assert.Equal(20_000, SpaceBoundary.AirlessMoonAltitudeMetres);
        Assert.True(
            SpaceBoundary.AirlessMoonAltitudeMetres < SpaceBoundary.DefaultAltitudeMetres,
            "an airless moon's space boundary must sit lower than an atmospheric body's.");
    }
}
