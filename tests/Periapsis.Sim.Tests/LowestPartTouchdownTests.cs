// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 065: touchdown is judged when the craft's lowest collision sphere reaches the surface, and a
/// landed craft rests on that sphere rather than on its centre of mass.
/// </summary>
public sealed class LowestPartTouchdownTests
{
    private const double DropHeightMetres = 20.0;

    // Small enough that the one-step overshoot (g * dt) stays well inside the 0.1 m/s acceptance bar.
    private const double FineStep = 0.002;

    private static (DemoFreePlaySession Session, double R, double G, double Clearance) DropFrom(double heightMetres)
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
        Assert.True(session.TryGetPrimaryRelativeState(out _, out var body));
        var R = body.EquatorialRadius!.Value;
        var pos = new Vec3(R + heightMetres, 0, 0);
        var still = BodyFixedFrame.SurfaceVelocity(pos, body.RotationPeriod);
        session.SetPrimaryPhysics(new PhysicsState(body.Id, pos, still, 0, session.PrimaryInventory!.TotalMassKg));
        var clearance = session.LowestPointBelowComMetres(pos.Normalized);
        return (session, R, body.Mu / (R * R), clearance);
    }

    [Fact]
    public void Free_fall_touchdown_speed_is_taken_when_the_lowest_part_arrives()
    {
        var (session, _, g, clearance) = DropFrom(DropHeightMetres);
        Assert.True(clearance > 0.5, $"test craft must reach well below its CoM, got {clearance:F2} m");

        // The test craft carries no part extents, so its shape is one whole-craft sphere with no part
        // id and the impact cascade has nothing to judge; read the arrival speed off the flight state
        // instead — the speed on the last airborne step, which the hold judged on the next.
        var arrivalSpeed = 0.0;
        for (var i = 0; i < 5_000 && !session.IsLanded && !session.IsCrashed; i++)
        {
            if (session.TryPrimaryPhys(out var p, out _))
                arrivalSpeed = p.Velocity.Magnitude;
            session.Step(FineStep);
        }

        Assert.True(session.IsLanded || session.IsCrashed, "drop never touched down");
        var expected = System.Math.Sqrt(2 * g * (DropHeightMetres - clearance));
        Assert.True(System.Math.Abs(arrivalSpeed - expected) < 0.1,
            $"touchdown {arrivalSpeed:F2} m/s, expected {expected:F2} (clearance {clearance:F2} m)");
    }

    [Fact]
    public void Landed_craft_rests_on_its_lowest_part()
    {
        var (session, R, _, _) = DropFrom(0.5);
        Assert.True(session.TryGetPrimaryRelativeState(out var start, out _));
        // Start just above the lowest-part contact so the drop is a gentle landing.
        var clearance = session.LowestPointBelowComMetres(start.Position.Normalized);
        var pos = start.Position.Normalized * (R + clearance + 0.3);
        Assert.True(session.TryPrimaryPhys(out var phys, out _));
        session.SetPrimaryPhysics(phys with { Position = pos });

        for (var i = 0; i < 200; i++)
            session.Step(DemoFreePlaySession.PhysicsMaxStep);

        Assert.True(session.IsLanded, "gentle drop should land");
        Assert.False(session.IsCrashed);
        Assert.True(session.TryGetPrimaryRelativeState(out var st, out _));
        var lowestPoint = st.Position.Magnitude - session.LowestPointBelowComMetres(st.Position.Normalized);
        Assert.True(System.Math.Abs(lowestPoint - R) < 0.05,
            $"lowest sphere {lowestPoint - R:F3} m from the contact radius");
    }
}
