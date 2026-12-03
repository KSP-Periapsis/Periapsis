// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 2104: the stability assist's limit-cycle guard (<see cref="ControlHandover.ObserveHold"/>) and the hold's frequency on a slow surface.</summary>
public class AssistHoldGuardTests
{
    private const double Dt = 1.0 / 30;

    /// <summary>Feeds a sinusoidal pitch rate of the given amplitude (deg/s), growth per second and angular frequency for the seconds.</summary>
    private static void Ring(ControlHandover h, double amplitudeDeg, double growthPerSec, double omega, double seconds, double from = 0)
    {
        for (var i = 0; i < (int)(seconds / Dt); i++)
        {
            var t = from + i * Dt;
            var rate = amplitudeDeg * System.Math.Exp(growthPerSec * t) * System.Math.Sin(omega * t) * System.Math.PI / 180;
            h.ObserveHold(new Vec3(rate, 0, 0), true, false, false, Dt);
        }
    }

    [Fact]
    public void A_ring_that_does_not_decay_cuts_the_gain_and_a_decaying_one_does_not()
    {
        var steady = new ControlHandover();
        Ring(steady, 20, 0.0, 6.0, 3.0); // bang-bang: constant amplitude at 1 Hz
        Assert.True(steady.HoldFactor.X < 0.5, $"factor {steady.HoldFactor.X:F2} after 3 s of a steady 20 deg/s ring");
        Assert.True(steady.HoldFactor.X >= ControlHandover.HoldFactorMin - 1e-9);
        Assert.True(System.Math.Abs(steady.HoldFactor.Y - 1.0) < 1e-12 && System.Math.Abs(steady.HoldFactor.Z - 1.0) < 1e-12, "the axes that were not watched keep the design gain");

        var decaying = new ControlHandover();
        Ring(decaying, 20, -0.7, 6.0, 6.0); // a damped response: the peak falls to half each half-cycle
        Assert.True(System.Math.Abs(decaying.HoldFactor.X - 1.0) < 1e-9, $"factor {decaying.HoldFactor.X:F3} after a damped ring-down");
    }

    [Fact]
    public void A_ring_below_the_floor_is_left_alone()
    {
        var h = new ControlHandover();
        Ring(h, 1.0, 0.0, 6.0, 10.0); // 1 deg/s, under the 2 deg/s floor
        Assert.True(System.Math.Abs(h.HoldFactor.X - 1.0) < 1e-9);
    }

    [Fact]
    public void The_gain_comes_back_once_the_axis_is_quiet_and_an_unwatched_axis_gives_it_back_slowly()
    {
        var h = new ControlHandover();
        Ring(h, 20, 0.0, 6.0, 3.0);
        var cut = h.HoldFactor.X;
        Assert.True(cut < 0.5);
        for (var i = 0; i < (int)(30 / Dt); i++)
            h.ObserveHold(Vec3.Zero, true, false, false, Dt);
        Assert.True(h.HoldFactor.X > cut + 0.1, $"factor {h.HoldFactor.X:F2} 30 s after the ring ended (was {cut:F2})");

        var player = new ControlHandover();
        Ring(player, 20, 0.0, 6.0, 3.0);
        var before = player.HoldFactor.X;
        player.ObserveHold(Vec3.Zero, false, false, false, Dt); // one step with the player on the axis does not undo it
        Assert.True(player.HoldFactor.X < before + 0.05);
    }

    [Fact]
    public void Reset_gives_every_axis_the_design_gain()
    {
        var h = new ControlHandover();
        Ring(h, 20, 0.0, 6.0, 3.0);
        h.Reset();
        Assert.True(System.Math.Abs(h.HoldFactor.X - 1.0) < 1e-12);
    }
}
