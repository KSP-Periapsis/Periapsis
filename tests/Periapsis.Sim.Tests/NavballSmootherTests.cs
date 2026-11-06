// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

public class NavballSmootherTests
{
    private static NavballSmoother.Inputs At(double deg)
    {
        var r = deg * System.Math.PI / 180.0;
        var fwd = new Vec3(System.Math.Sin(r), 0, System.Math.Cos(r));
        var right = new Vec3(System.Math.Cos(r), 0, -System.Math.Sin(r));
        var up = new Vec3(0, 1, 0);
        var frame = new NavReferenceFrame(right, up, fwd, fwd, -fwd, right, -right, up, -up, fwd, null, null);
        return new NavballSmoother.Inputs(fwd, up, frame);
    }

    [Fact]
    public void TenHertzTurnChangesEveryFrameWithoutSteps()
    {
        // A craft turning 90 deg/s, ticks at 10 Hz, drawn at 60 fps: the drawn heading grows evenly, no flat runs.
        var smoother = new NavballSmoother();
        var last = double.NaN;
        var checkedFrames = 0;
        for (var frame = 0; frame < 60; frame++)
        {
            var t = frame / 60.0;
            var tick = (int)System.Math.Floor(t * 10 + 1e-9);
            var alpha = t * 10 - tick;
            var h = NavballPose.HeadingOf(smoother.Smooth(At(tick * 9.0), tick, alpha).Forward);
            if (frame > 12)
            {
                var step = h - last;
                Assert.True(step > 0.5 && step < 2.5, $"frame {frame}: step {step}");
                checkedFrames++;
            }
            last = h;
        }
        Assert.True(checkedFrames > 40);
    }

    [Fact]
    public void NoAlphaPassesThrough()
    {
        var smoother = new NavballSmoother();
        smoother.Smooth(At(0), 1, null);
        var o = smoother.Smooth(At(40), 2, null);
        Assert.InRange(NavballPose.HeadingOf(o.Forward), 39.99, 40.01);
    }

    [Fact]
    public void SlerpHalfwayIsMidpointAndKeepsLength()
    {
        var m = NavballSmoother.Slerp(new Vec3(1, 0, 0), new Vec3(0, 1, 0), 0.5);
        Assert.InRange(m.X, 0.7071 - 1e-3, 0.7071 + 1e-3);
        Assert.InRange(m.Magnitude, 0.999, 1.001);
    }

    [Fact]
    public void OptionalDirectionAppearingIsTakenFromTheEndThatHasIt()
    {
        var a = At(0);
        var b = At(10) with { Frame = At(10).Frame with { TargetDirection = new Vec3(0, 0, 1) } };
        Assert.NotNull(NavballSmoother.Blend(a, b, 0.5).Frame.TargetDirection);
    }
}
