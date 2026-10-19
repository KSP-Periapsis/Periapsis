// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;
using Periapsis.Sim.Resources;
using SysMath = System.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Which RCS nozzles fire, and how hard (plan 376). Each nozzle's duty is how much its own thrust helps the command: the dot product of its push direction with the
/// commanded translation, plus the dot product of its torque direction (lever arm from the centre of mass crossed with the push) with the commanded rotation,
/// clamped to 0..1. A nozzle that pushes against the command stays off, so opposing nozzles never fire together. One rule for the thrust, the propellant and the
/// jets the head draws.
/// </summary>
public static class RcsAllocation
{
    /// <summary>The least cosine between a nozzle's thrust (or torque) direction and the command for the nozzle to serve it.</summary>
    public const double MinimumAlignment = 0.25;

    /// <summary>
    /// The duty (0..1) of every thruster for a body-frame translation command (magnitude at most 1) and a rotation command (per axis, -1..1: pitch, yaw, roll as
    /// the torque axes X, Y, Z). A thruster with no thrust has duty 0. A thruster with no direction (the omnidirectional fallback) takes the larger of the two
    /// command magnitudes.
    /// </summary>
    public static double[] Duties(IReadOnlyList<FlightControls.RcsThruster> thrusters, Vec3 translation, Vec3 rotation)
    {
        var duty = new double[thrusters.Count];
        for (var i = 0; i < thrusters.Count; i++)
        {
            var t = thrusters[i];
            if (t.ThrustNewtons <= 0)
                continue;
            if (t.Direction.SqrMagnitude <= 0)
            {
                duty[i] = SysMath.Clamp(SysMath.Max(translation.Magnitude, rotation.Magnitude), 0.0, 1.0);
                continue;
            }
            var d = t.Direction.Normalized;
            // The signed sum, so opposing nozzles cancel out of it (one is positive, the other negative). A nozzle must also be genuinely aligned with one of
            // the commands to serve it: below a quarter of a command's size (about 75 degrees off) it stays off, so a small off-axis share of a command does
            // not light every nozzle in the craft at a sliver of duty.
            var ts = Vec3.Dot(d, translation);
            var torque = Vec3.Cross(t.ComRelativePosition, d);
            var qs = torque.SqrMagnitude > 1e-12 ? Vec3.Dot(torque.Normalized, rotation) : 0.0;
            var aligned = ts >= MinimumAlignment * translation.Magnitude && translation.SqrMagnitude > 0
                || qs >= MinimumAlignment * rotation.Magnitude && rotation.SqrMagnitude > 0;
            duty[i] = aligned ? SysMath.Clamp(ts + qs, 0.0, 1.0) : 0.0;
        }
        return duty;
    }

    /// <summary>The body-frame force the duties give, newtons.</summary>
    public static Vec3 Force(IReadOnlyList<FlightControls.RcsThruster> thrusters, double[] duty)
    {
        var force = Vec3.Zero;
        for (var i = 0; i < thrusters.Count; i++)
        {
            if (duty[i] > 0 && thrusters[i].Direction.SqrMagnitude > 0)
                force += thrusters[i].Direction.Normalized * (thrusters[i].ThrustNewtons * duty[i]);
        }
        return force;
    }

    /// <summary>Propellant mass flow the duties burn, kg/s: each nozzle's fired thrust over its own Isp.</summary>
    public static double MassFlow(IReadOnlyList<FlightControls.RcsThruster> thrusters, double[] duty)
    {
        var flow = 0.0;
        for (var i = 0; i < thrusters.Count; i++)
        {
            if (duty[i] <= 0 || thrusters[i].ThrustNewtons <= 0)
                continue;
            var isp = thrusters[i].VacuumIspSeconds > 0 ? thrusters[i].VacuumIspSeconds : RcsData.DefaultVacuumIspSeconds;
            flow += thrusters[i].ThrustNewtons * duty[i] / (isp * SimpleThruster.StandardGravity);
        }
        return flow;
    }
}
