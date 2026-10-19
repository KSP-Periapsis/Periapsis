// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 142: a rotation command fires the RCS thrusters that make torque; with an off-centre CoM or an asymmetric layout
/// their forces do not cancel and the craft drifts. The drift is computed (<c>ResidualTranslationForce</c>) and must
/// reach the vessel's velocity.
/// </summary>
/// <remarks>
/// Layout used throughout (body frame, +Z is the stack axis): four blocks at radius <c>R</c> on the ±X and ±Y axes, all at
/// axial offset <c>zb</c> from the CoM (zero = symmetric about the CoM, nonzero = the CoM moved along the stack). Each
/// block has six nozzles, one per ±X, ±Y, ±Z, thrust <c>T</c> each (24 thrusters).
/// <para>
/// A nozzle's torque axis is <c>a × d</c> with <c>a = (x, y, zb)</c>. The control law fires every nozzle whose torque axis
/// has a component along the demanded torque, in the direction that makes that torque (so a nozzle pointed away from
/// the demand is fired "backwards", as the law models each nozzle as able to push either way). Net force is the sum.
/// </para>
/// </remarks>
public sealed class RcsRotationResidual142Tests
{
    private const double R = 1.0;
    private const double T = 100.0;

    private static readonly AttitudeState AtRest = new(Quat.Identity, Vec3.Zero);

    private static FlightControls.RcsThruster[] Ring(double zb)
    {
        var positions = new[] { new Vec3(R, 0, zb), new Vec3(-R, 0, zb), new Vec3(0, R, zb), new Vec3(0, -R, zb) };
        var directions = new[]
        {
            Vec3.UnitX, new Vec3(-1, 0, 0), Vec3.UnitY, new Vec3(0, -1, 0), Vec3.UnitZ, new Vec3(0, 0, -1),
        };
        var list = new List<FlightControls.RcsThruster>();
        foreach (var p in positions)
            foreach (var d in directions)
                list.Add(new FlightControls.RcsThruster(p, T, 240, "MonoPropellant", Direction: d));
        return list.ToArray();
    }

    private static FlightControls.ControlTorqueResult Law(string axis, double zb, double inertia = 1e6)
    {
        var controls = axis switch
        {
            "pitch" => new FlightControls(0, Quat.Identity, PitchRate: 1.0),
            // Plan 278: a positive YawRate turns the nose to the pilot's right, a rotation about -Y; this layout test wants the +Y demand, so it commands -1.
            "yaw" => new FlightControls(0, Quat.Identity, YawRate: -1.0),
            _ => new FlightControls(0, Quat.Identity, RollRate: 1.0),
        };
        return FlightControls.ControlTorque(
            controls, AtRest, inertia, default, Ring(zb), rcsEnabled: true);
    }

    [Theory]
    [InlineData("pitch")]
    [InlineData("yaw")]
    [InlineData("roll")]
    public void Symmetric_ring_about_the_com_leaves_no_net_force(string axis)
    {
        var result = Law(axis, zb: 0.0);

        // The torque really is produced (otherwise a zero force proves nothing).
        var torque = result.RcsTorque;
        var about = axis == "pitch" ? torque.X : axis == "yaw" ? torque.Y : torque.Z;
        Assert.True(about > 100.0, $"{axis} torque {about} N.m should be produced");

        // Opposite blocks fire equal and opposite forces: cancels to rounding (1e-9 N out of hundreds).
        Assert.True(
            result.ResidualTranslationForce.Magnitude < 1e-9,
            $"{axis}: residual force {result.ResidualTranslationForce} N should cancel");
    }

    [Fact]
    public void Moving_the_com_along_the_stack_does_not_unbalance_roll()
    {
        // Roll nozzle forces are paired across the ring (X nozzles of the Y blocks, Y nozzles of the X blocks), whatever
        // the axial offset.
        Assert.True(Law("roll", zb: 2.0).ResidualTranslationForce.Magnitude < 1e-9);
    }

    [Fact]
    public void Moving_the_com_along_the_stack_makes_yaw_drift_along_plus_X()
    {
        // Plan 376: only the nozzles whose own torque helps the demand fire, each at (torque direction . demand). Yaw demand +Y saturated (fraction 1):
        // the +X nozzles of the two X blocks have torque axis (0, zb, 0): duty 1; of the two Y blocks (0, zb, -/+R): duty zb / sqrt(zb^2 + R^2) = 2 / sqrt(5).
        // The +/-Z nozzles that make yaw cancel in force. Net force along +X: T (2 + 4 / sqrt 5).
        var f = Law("yaw", zb: 2.0).ResidualTranslationForce;
        Assert.Equal(T * (2.0 + 4.0 / System.Math.Sqrt(5.0)), f.X, 6);
        Assert.True(System.Math.Abs(f.Y) < 1e-9, $"Y {f.Y}");
        Assert.True(System.Math.Abs(f.Z) < 1e-9, $"Z {f.Z}");
    }

    [Fact]
    public void Moving_the_com_along_the_stack_makes_pitch_drift_along_minus_Y()
    {
        // zb = +2 m (blocks forward of the CoM), R = 1 m, T = 100 N, I = 1e6 so the command saturates the RCS. Pitch demand is +X.
        // Only nozzles whose torque has a +X part fire (plan 376): the -Y nozzle of each block (torque axis (zb, 0, -/+R) or (zb, 0, 0)), at duty
        // zb / sqrt(zb^2 + R^2) = 2 / sqrt(5) on the two X blocks and 1 on the two Y blocks; the +Y nozzles (torque -X) stay off. The Z nozzles of the Y
        // blocks that make pitch cancel in force. Net force T (2 + 4 / sqrt 5) along -Y; the physical sign check: a -Y push at z = +2 m gives tau_x > 0.
        var result = Law("pitch", zb: 2.0);

        Assert.Equal(2000.0, result.RcsTorque.X, 6);
        var f = result.ResidualTranslationForce;
        Assert.Equal(-T * (2.0 + 4.0 / System.Math.Sqrt(5.0)), f.Y, 6);
        Assert.True(System.Math.Abs(f.X) < 1e-9, $"X {f.X}");
        Assert.True(System.Math.Abs(f.Z) < 1e-9, $"Z {f.Z}");
    }

    [Fact]
    public void Pitch_residual_force_reaches_the_vessel_velocity_through_the_flight_step()
    {
        // The same ring, CoM moved (zb = 2), in a vacuum orbit, 10 steps of 0.05 s with a pitch command. Compare with an
        // identical run with RCS off: the velocity difference is the RCS drift.
        //   a = F / m = 378.9 N / ~1200 kg = 0.316 m/s^2 along -Y, over 0.5 s: dv = 0.158 m/s.
        // Mass: 1000 kg dry + 50 units x 4 kg = 1200 kg; the propellant burn (~0.4 kg/s) changes it by under 0.1%.
        var withRcs = Fly(rcsEnabled: true);
        var without = Fly(rcsEnabled: false);

        var dv = withRcs - without;
        Assert.InRange(dv.Y, -0.1579 * 1.05, -0.1579 * 0.95);
        Assert.True(System.Math.Abs(dv.X) < 0.002, $"dv.X {dv.X}");
        Assert.True(System.Math.Abs(dv.Z) < 0.002, $"dv.Z {dv.Z}");
    }

    private static Vec3 Fly(bool rcsEnabled)
    {
        const double radius = 700_000.0;
        const double mu = 3.5316e12;
        var speed = System.Math.Sqrt(mu / radius);

        var parts = new List<CraftAssemblyPart>
        {
            new("core_1", "core", new Pose(new Vec3(0, 0, 0), Quat.Identity), 1000),
        };
        var inventory = new ResourceInventory(
            1000, new[] { new ResourceTank(new ResourceDefinition("MonoPropellant", 4.0), 50, 50) });

        var bodies = new[] { new BodyRecord(1, mu, 1e12, null) };
        var positions = new Dictionary<int, Vec3> { [1] = Vec3.Zero };
        var state = new PhysicsState(1, new Vec3(radius, 0, 0), new Vec3(0, speed, 0), 0, inventory.TotalMassKg);
        var attitude = new AttitudeState(Quat.Identity, Vec3.Zero);
        var session = FlightSession.FromPhysics(state, HandoffPolicy.Default, "ring", attitude);
        var controls = new FlightControls(0, Quat.Identity, PitchRate: 1.0);

        for (var i = 0; i < 10; i++)
        {
            (session, inventory) = session.AdvancePowered(
                0.05, 0.05, bodies, positions, inventory, thruster: null, throttle: 0,
                tryRailsHandoffWhenCoasting: false, atmosphere: null,
                attitude: session.Attitude, bodyFrameParts: parts,
                dragCubesByPartName: new Dictionary<string, Periapsis.Data.Parts.PartDragCubes>(),
                vesselPhysics: DragCubeSamplerTests.Fixture(), momentOfInertia: 1e6, controls: controls,
                reactionWheelTorque: new Data.Parts.ReactionWheelData.TorquePerAxis(0, 0, 0),
                rcsThrusters: Ring(2.0), rcsEnabled: rcsEnabled);
        }

        return session.ActivePhysics!.Value.Velocity;
    }
}
