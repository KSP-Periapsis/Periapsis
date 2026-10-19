// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 376: RCS fires only the nozzles that help the command; thrust, propellant and the drawn jets share the per-nozzle duties.</summary>
public sealed class RcsPerNozzle376Tests
{
    private const double R = 1.0;
    private const double T = 250.0;
    private const double Isp = 240.0;
    private static readonly AttitudeState AtRest = new(Quat.Identity, Vec3.Zero);

    /// <summary>Four RV-105-like blocks on the +/-X and +/-Y axes at the centre of mass's height, six nozzles each (+/-X, +/-Y, +/-Z).</summary>
    private static FlightControls.RcsThruster[] Ring()
    {
        var positions = new[] { new Vec3(R, 0, 0), new Vec3(-R, 0, 0), new Vec3(0, R, 0), new Vec3(0, -R, 0) };
        var directions = new[] { Vec3.UnitX, new Vec3(-1, 0, 0), Vec3.UnitY, new Vec3(0, -1, 0), Vec3.UnitZ, new Vec3(0, 0, -1) };
        var list = new List<FlightControls.RcsThruster>();
        foreach (var p in positions)
            foreach (var d in directions)
                list.Add(new FlightControls.RcsThruster(p, T, Isp, "MonoPropellant", Direction: d));
        return list.ToArray();
    }

    [Fact]
    public void Translate_plus_X_fires_only_the_nozzles_that_push_plus_X()
    {
        var thrusters = Ring();
        // Plan 278: TranslateRight pushes toward body -X, so -1 pushes +X.
        var result = FlightControls.TranslationForce(new FlightControls(0, Quat.Identity, TranslateRight: -1.0), thrusters, true, Quat.Identity);

        Assert.NotNull(result.FiringThrusters);
        var fired = 0;
        for (var i = 0; i < thrusters.Length; i++)
        {
            var duty = result.FiringThrusters![i];
            if (thrusters[i].Direction.X > 0.5)
            {
                Assert.Equal(1.0, duty, 9);
                fired++;
            }
            else
            {
                Assert.Equal(0.0, duty, 9);
            }
        }
        Assert.Equal(4, fired);
        Assert.Equal(4 * T, result.BodyForce.X, 6);
        Assert.Equal(0.0, result.BodyForce.Y, 6);
        Assert.Equal(0.0, result.BodyForce.Z, 6);
        // Propellant is the fired thrust over Isp, not the part total.
        Assert.Equal(4 * T / (Isp * 9.80665), result.MassFlowKgPerSec, 6);
    }

    [Fact]
    public void Pure_roll_fires_only_the_tangential_nozzles_in_the_roll_sense()
    {
        var thrusters = Ring();
        var result = FlightControls.ControlTorque(
            new FlightControls(0, Quat.Identity, RollRate: 1.0), AtRest, 1e6, default, thrusters, rcsEnabled: true);

        Assert.NotNull(result.RcsFiringThrusters);
        var fired = 0;
        for (var i = 0; i < thrusters.Length; i++)
        {
            var t = thrusters[i];
            var rollTorque = Vec3.Cross(t.ComRelativePosition, t.Direction).Z;
            var duty = result.RcsFiringThrusters![i];
            if (rollTorque > 0.5)
            {
                Assert.True(duty > 0.99, $"nozzle {i} should fire for the roll, duty {duty}");
                fired++;
            }
            else
            {
                Assert.Equal(0.0, duty, 9); // opposite-sense, radial and axial nozzles stay off
            }
        }
        Assert.Equal(4, fired);
        // A pure couple: the tangential pushes cancel.
        Assert.True(result.ResidualTranslationForce.Magnitude < 1e-6, $"residual {result.ResidualTranslationForce}");
    }

    [Fact]
    public void Propellant_use_matches_the_fired_thrust_for_rotation()
    {
        var thrusters = Ring();
        var result = FlightControls.ControlTorque(
            new FlightControls(0, Quat.Identity, PitchRate: 0.5), AtRest, 1e6, default, thrusters, rcsEnabled: true);
        var duties = result.RcsFiringThrusters!;
        var thrust = 0.0;
        for (var i = 0; i < thrusters.Length; i++)
            thrust += duties[i] * T;
        Assert.True(thrust > 0);
        Assert.Equal(thrust / (Isp * 9.80665), result.RcsPropellantMassFlowKgPerSec, 9);
        // Far less than every nozzle at that duty: only a quarter of the 24 nozzles are pitch nozzles.
        Assert.True(thrust < 24 * T * 0.5);
    }

    [Theory]
    [InlineData(1.0, 0.0, 0.0, 0.3, -0.4, 0.2)]
    [InlineData(0.0, -1.0, 0.5, 0.0, 0.7, -0.9)]
    [InlineData(-0.6, 0.6, 0.0, -0.2, 0.0, 1.0)]
    public void Opposing_nozzles_never_fire_together(double tx, double ty, double tz, double rx, double ry, double rz)
    {
        var thrusters = Ring();
        var duties = RcsAllocation.Duties(thrusters, new Vec3(tx, ty, tz), new Vec3(rx, ry, rz));
        for (var i = 0; i < thrusters.Length; i++)
        {
            for (var j = i + 1; j < thrusters.Length; j++)
            {
                var same = (thrusters[i].ComRelativePosition - thrusters[j].ComRelativePosition).SqrMagnitude < 1e-12;
                var opposed = Vec3.Dot(thrusters[i].Direction, thrusters[j].Direction) < -0.99;
                if (same && opposed)
                    Assert.True(duties[i] <= 0 || duties[j] <= 0, $"nozzles {i} and {j} oppose and both fire");
            }
        }
        foreach (var d in duties)
            Assert.InRange(d, 0.0, 1.0);
    }
}
