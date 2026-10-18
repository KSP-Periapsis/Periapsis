// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 355: the air a part meets is the vessel's velocity plus the part's own turning speed about the centre of mass
/// (omega x r), so a tail that moves down lifts back: aerodynamic damping in pitch, yaw and roll. Pure sim tests, no install.
/// Frame as in <see cref="ControlSurfaces112M2Tests"/>: body +Z forward, +Y up, torque about +X positive takes the nose down.
/// </summary>
public class LocalFlow355Tests
{
    private const double Deg = System.Math.PI / 180.0;
    private readonly ITestOutputHelper _output;

    public LocalFlow355Tests(ITestOutputHelper output) => _output = output;

    private static VesselAeroResult Sample(Vec3 position, Vec3 velocity, Vec3 angularVelocity, double deflection = 0)
    {
        var physics = DragCubeSamplerTests.Fixture();
        var parts = new List<CraftAssemblyPart> { ControlSurfaces112M2Tests.Part("s_1", "surface", position) };
        var occlusion = new VesselDragOcclusion(
            new Dictionary<string, double[]>(), new Dictionary<string, string>(),
            ControlSurfaceDeflections: new Dictionary<string, double> { ["s_1"] = deflection });
        return VesselAeroSampler.Sample(
            Quat.Identity, velocity, 0.3, 1.2, parts, new Dictionary<string, PartDragCubes>(), physics,
            liftingSurfacesByPartName: new Dictionary<string, LiftingSurfaceEntry> { ["surface"] = ControlSurfaces112M2Tests.Elevon() },
            dragOcclusion: occlusion, angularVelocityBody: angularVelocity);
    }

    [Theory]
    [InlineData(0.3)]
    [InlineData(-0.3)]
    [InlineData(1.2)]
    public void A_tail_behind_the_centre_of_mass_damps_a_pitch_rate(double omegaX)
    {
        var velocity = new Vec3(0, 0, 150);
        var tail = new Vec3(0, 0, -4);
        var still = Sample(tail, velocity, Vec3.Zero);
        var turning = Sample(tail, velocity, new Vec3(omegaX, 0, 0));
        var change = turning.NetTorque.X - still.NetTorque.X;
        _output.WriteLine($"omega {omegaX}: pitch torque change {change:F1} N.m (still {still.NetTorque.X:F1})");
        // The torque about +X opposes the rotation about +X.
        Assert.True(change * omegaX < 0.0, $"torque change {change} should oppose omega {omegaX}");
    }

    [Fact]
    public void The_damping_is_the_torque_of_the_flow_the_turning_part_actually_meets()
    {
        // omega x r at the tail is (0, 4 omega, 0): the local flow is the vessel's plus that. Sampling a still vessel in that flow
        // gives the same force and torque (the surface's centre of lift is its origin here; the Mach number differs by 1e-4).
        var tail = new Vec3(0, 0, -4);
        var omega = 0.5;
        var turning = Sample(tail, new Vec3(0, 0, 150), new Vec3(omega, 0, 0));
        var inThatFlow = Sample(tail, new Vec3(0, 4 * omega, 150), Vec3.Zero);
        Near(inThatFlow.NetForce.Y, turning.NetForce.Y, 1e-3);
        Near(inThatFlow.NetForce.Z, turning.NetForce.Z, 1e-3);
        Near(inThatFlow.NetTorque.X, turning.NetTorque.X, 1e-3);
    }

    private static void Near(double expected, double actual, double relative) =>
        Assert.True(System.Math.Abs(expected - actual) <= relative * System.Math.Max(1.0, System.Math.Abs(expected)),
            $"expected {expected:E5}, got {actual:E5} (relative tolerance {relative})");

    [Fact]
    public void The_damping_coefficient_is_the_lift_slope_times_the_arm_squared_over_the_speed()
    {
        // About a 5 degree angle of attack (the fixture's lift curve is flat at 0): the torque change per unit pitch rate, dM/domega,
        // against the same surface's torque change per radian of angle of attack times arm / speed, since the flow at the tail
        // tilts by omega * arm / speed.
        var tail = new Vec3(0, 0, -4);
        var speed = 150.0;
        var alpha = 5 * Deg;
        var h = 1e-4;
        Vec3 Flow(double a) => new Vec3(0, speed * System.Math.Sin(a), speed * System.Math.Cos(a));
        var momentPerRadian = (Sample(tail, Flow(alpha + h), Vec3.Zero).NetTorque.X - Sample(tail, Flow(alpha - h), Vec3.Zero).NetTorque.X) / (2 * h);

        // Rotate about the flow's own frame: use the flow at 5 degrees and a small rate; the local flow tilt is omega * 4 / speed.
        var omega = 1e-3;
        var spinning = Sample(tail, Flow(alpha), new Vec3(omega, 0, 0));
        var still = Sample(tail, Flow(alpha), Vec3.Zero);
        var perRate = (spinning.NetTorque.X - still.NetTorque.X) / omega;
        var expected = momentPerRadian * 4.0 / speed;
        _output.WriteLine($"dM/dalpha {momentPerRadian:F0} N.m/rad, dM/domega {perRate:F2} (expected {expected:F2}) N.m.s/rad");
        Assert.True(perRate < 0.0);
        Near(expected, perRate, 0.02);
    }

    [Fact]
    public void No_turning_means_exactly_the_old_result()
    {
        var tail = new Vec3(0, 0, -4);
        var a = Sample(tail, new Vec3(0, 3, 150), Vec3.Zero, 5 * Deg);
        var b = Sample(tail, new Vec3(0, 3, 150), default, 5 * Deg);
        Assert.Equal(a.NetTorque.X, b.NetTorque.X, 12);
        Assert.Equal(a.NetForce.Y, b.NetForce.Y, 12);
    }

    [Fact]
    public void A_fin_aft_of_the_centre_of_mass_damps_a_yaw_rate_too()
    {
        // A vertical fin (normal along body X: assembly X maps through the basis) 4 m aft; yaw rate about +Y moves it sideways.
        var physics = DragCubeSamplerTests.Fixture();
        var entry = new LiftingSurfaceEntry("fin", 1.0 / 0.036, "Default", 'X', 1);
        var parts = new List<CraftAssemblyPart> { ControlSurfaces112M2Tests.Part("f_1", "fin", new Vec3(0, 0, -4)) };
        foreach (var omega in new[] { 0.4, -0.4 })
        {
            VesselAeroResult Run(Vec3 w) => VesselAeroSampler.Sample(
                Quat.Identity, new Vec3(0, 0, 150), 0.3, 1.2, parts, new Dictionary<string, PartDragCubes>(), physics,
                liftingSurfacesByPartName: new Dictionary<string, LiftingSurfaceEntry> { ["fin"] = entry }, angularVelocityBody: w);
            var change = Run(new Vec3(0, omega, 0)).NetTorque.Y - Run(Vec3.Zero).NetTorque.Y;
            _output.WriteLine($"yaw omega {omega}: yaw torque change {change:F1}");
            Assert.True(change * omega < 0.0, $"yaw torque change {change} should oppose omega {omega}");
        }
    }
}
