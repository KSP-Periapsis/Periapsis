// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// <see cref="NavReference.ToFrameLocal"/> — the projection that lets a navball renderer orient the
/// ball from the craft's attitude *relative to the frame*.
/// <para>
/// This exists because the first navball implementation oriented the ball from the frame triad alone.
/// That triad is derived from position and velocity only, so it is very nearly constant while the
/// craft rotates: the ball sat still and the instrument conveyed nothing. Nothing in the snapshot
/// could express vessel-relative attitude until these frame-local axes were added, so the failure was
/// invisible to every sim-side test. Keep the projection pinned.
/// </para>
/// </summary>
public class NavFrameLocalTests
{
    // A canonical orthonormal frame deliberately NOT aligned with the world axes, so a wrong
    // implementation that quietly returns the input cannot pass.
    private static readonly Vec3 FrameRight = new Vec3(0, 0, 1);
    private static readonly Vec3 FrameUp = new Vec3(1, 0, 0);
    private static readonly Vec3 FrameForward = new Vec3(0, 1, 0);

    private static Vec3 Local(Vec3 world) =>
        NavReference.ToFrameLocal(world, FrameRight, FrameUp, FrameForward);

    [Fact]
    public void FrameAxesMapToTheUnitAxes()
    {
        AssertClose(new Vec3(1, 0, 0), Local(FrameRight));
        AssertClose(new Vec3(0, 1, 0), Local(FrameUp));
        AssertClose(new Vec3(0, 0, 1), Local(FrameForward));
    }

    [Fact]
    public void NegatedFrameAxesMapToNegatedUnitAxes()
    {
        AssertClose(new Vec3(-1, 0, 0), Local(-FrameRight));
        AssertClose(new Vec3(0, -1, 0), Local(-FrameUp));
        AssertClose(new Vec3(0, 0, -1), Local(-FrameForward));
    }

    [Fact]
    public void ProjectionIsNotTheIdentity()
    {
        // Guards the degenerate "just hand the world vector back" implementation: for this frame,
        // world +X is frame-up, so the result must differ from the input.
        var world = new Vec3(1, 0, 0);
        var local = Local(world);

        Assert.True((local - world).Magnitude > 0.5, "projection returned the world vector unchanged");
        AssertClose(new Vec3(0, 1, 0), local);
    }

    [Fact]
    public void ProjectionPreservesUnitLengthAndAngles()
    {
        var a = new Vec3(0.3, -0.5, 0.81).Normalized;
        var b = new Vec3(-0.7, 0.2, 0.4).Normalized;

        var la = Local(a);
        var lb = Local(b);

        Assert.Equal(1.0, la.Magnitude, 9);
        Assert.Equal(1.0, lb.Magnitude, 9);
        // An orthonormal change of basis is a rotation/reflection: dot products survive it.
        Assert.Equal(Vec3.Dot(a, b), Vec3.Dot(la, lb), 9);
    }

    [Fact]
    public void InputIsNormalisedSoScaleDoesNotLeakThrough()
    {
        var scaled = Local(FrameForward * 1234.5);
        AssertClose(new Vec3(0, 0, 1), scaled);
        Assert.Equal(1.0, scaled.Magnitude, 9);
    }

    [Fact]
    public void ZeroInputReturnsZeroRatherThanNaN()
    {
        var local = Local(Vec3.Zero);

        Assert.Equal(0.0, local.X, 9);
        Assert.Equal(0.0, local.Y, 9);
        Assert.Equal(0.0, local.Z, 9);
        Assert.False(double.IsNaN(local.X) || double.IsNaN(local.Y) || double.IsNaN(local.Z));
    }

    private static void AssertClose(Vec3 expected, Vec3 actual)
    {
        Assert.True(
            (expected - actual).Magnitude < 1e-9,
            $"expected ({expected.X}, {expected.Y}, {expected.Z}), got ({actual.X}, {actual.Y}, {actual.Z})");
    }
}
