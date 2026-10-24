// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 586: a landed craft that control leaves while it is rolling (a rover driven off, then a person sent outside) keeps moving
/// instead of being frozen where it stood. It stays in the bubble, rolls along the ground on its own momentum and slows by rolling
/// resistance, or by its brakes when the brake latch was set, and is held on the surface once it has stopped.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>A landed craft slower than this over the ground (m/s) is held where it stands; faster, it is left rolling.</summary>
    public const double RollingStopSpeedMetresPerSecond = 0.05;

    /// <summary>
    /// A landed craft is taken for rolling only above this speed over the ground (m/s). A parked craft on a slope creeps at a few tenths
    /// of a metre a second (low gravity, soft wheels); treating that as rolling re-seated it on the surface and made it jump (plan 604).
    /// </summary>
    public const double RollingStartSpeedMetresPerSecond = 0.5;

    /// <summary>Deceleration of a rolling craft with its brakes off (rolling resistance), m/s2. [H]</summary>
    public const double RollingResistanceDecelMetresPerSecondSquared = 0.4;

    /// <summary>Deceleration of a rolling craft with the brake latch set, m/s2. [H]</summary>
    public const double RollingBrakeDecelMetresPerSecondSquared = 3.0;

    private const double RollingMaxSubStepSeconds = 0.1;

    /// <summary>Plan 586: the vessels left rolling on the ground (by vessel index, remapped with the others).</summary>
    private readonly HashSet<int> _rolling = new();

    /// <summary>Plan 586 (tests, heads): vessel <paramref name="index"/> is a landed craft left rolling.</summary>
    public bool IsRolling(int index) => _rolling.Contains(index);

    /// <summary>Test seam (plan 586): <see cref="SetPrimaryPhysics"/>, with the craft standing on the ground (as a wheeled one rolling does) and not taken for airborne.</summary>
    public void SetPrimaryPhysicsOnGround(Periapsis.Sim.Physics.PhysicsState phys)
    {
        SetPrimaryPhysics(phys);
        IsLanded = true;
    }

    private void RemapRolling(Func<int, int> remap)
    {
        RemapLeftCrafts(remap);
        if (_rolling.Count == 0)
            return;
        var moved = _rolling.Select(remap).ToList();
        _rolling.Clear();
        foreach (var i in moved)
            _rolling.Add(i);
    }

    /// <summary>The speed over the ground (m/s) of an inertial state on <paramref name="body"/>.</summary>
    private static double GroundSpeed(Periapsis.Sim.Physics.PhysicsState phys, BodyRecord body) =>
        (phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod)).Magnitude;

    /// <summary>
    /// One bubble step of a craft left rolling: its ground velocity loses the deceleration, it moves along the surface (its centre kept at
    /// the surface plus its own clearance), and its attitude turns with the body and the ground's curvature. Sets <paramref name="stopped"/>
    /// when it has come to rest.
    /// </summary>
    private Periapsis.Sim.Physics.PhysicsState StepRollingCraft(int index, Periapsis.Sim.Physics.PhysicsState phys, BodyRecord body, double deltaTime, out bool stopped)
    {
        stopped = false;
        // Plan 607: a wheeled craft left by its crew keeps its wheel physics while the person is near.
        if (UseLeftCraftContact(index, phys, body, deltaTime, out var leftCraft))
            return StepLeftCraftContact(index, leftCraft, phys, body, deltaTime);
        var entry = World.Vessels[index];
        var braked = _craftSwitches.TryGetValue(index, out var sw) && sw.Brake;
        var decel = braked ? RollingBrakeDecelMetresPerSecondSquared : RollingResistanceDecelMetresPerSecondSquared;
        var attitude = entry.Attitude ?? Quat.Identity;
        var remaining = deltaTime;
        while (remaining > 1e-9)
        {
            var dt = System.Math.Min(remaining, RollingMaxSubStepSeconds);
            remaining -= dt;
            var ut0 = phys.UniversalTime;
            var ut1 = ut0 + dt;
            var theta0 = body.RotationAngleAt(ut0);
            var theta1 = body.RotationAngleAt(ut1);
            var posBf = BodyFixedFrame.FromInertial(phys.Position, theta0);
            var upOld = posBf.Normalized;
            var velBf = BodyFixedFrame.FromInertial(phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod), theta0);
            velBf -= upOld * Vec3.Dot(velBf, upOld);
            var speed = velBf.Magnitude;
            var newSpeed = System.Math.Max(0.0, speed - decel * dt);
            if (newSpeed < RollingStopSpeedMetresPerSecond)
            {
                stopped = true;
                newSpeed = 0.0;
            }
            var travel = 0.5 * (speed + newSpeed) * dt;
            var dir = speed > 1e-9 ? velBf / speed : Vec3.Zero;
            var moved = posBf + dir * travel;
            var up = moved.Normalized;
            var inertialGuess = BodyFixedFrame.ToInertial(moved, theta1);
            var surface = SurfaceRadiusUnder(inertialGuess, body, ut1) ?? posBf.Magnitude;
            // Plan 607: a craft that was on its wheels stays at the height it had (its wheels carry it), not re-seated on its lowest box.
            var radius = surface + (_leftHeight.TryGetValue(index, out var keptHeight) ? keptHeight : PieceClearance(entry.AssemblyParts, attitude, inertialGuess));
            var newPosBf = up * radius;
            var newVelBf = dir - up * Vec3.Dot(dir, up);
            newVelBf = newVelBf.SqrMagnitude > 1e-12 ? newVelBf.Normalized * newSpeed : Vec3.Zero;
            var position = BodyFixedFrame.ToInertial(newPosBf, theta1);

            // The attitude follows the body's turn and the tilt of local up along the path.
            var attBf = (Quat.FromAxisAngle(Vec3.UnitZ, -theta0) * attitude).Normalized;
            var axis = Vec3.Cross(upOld, up);
            if (axis.SqrMagnitude > 1e-18)
                attBf = (Quat.FromAxisAngle(axis.Normalized, System.Math.Atan2(axis.Magnitude, Vec3.Dot(upOld, up))) * attBf).Normalized;
            attitude = (Quat.FromAxisAngle(Vec3.UnitZ, theta1) * attBf).Normalized;

            phys = phys with
            {
                Position = position,
                Velocity = BodyFixedFrame.ToInertial(newVelBf, theta1) + BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod),
                UniversalTime = ut1,
            };
            if (stopped)
                break;
        }
        World.SetAttitude(index, attitude);
        return phys;
    }

    /// <summary>Plan 586: a rolling craft has come to rest (or left the bubble): it stands held on the surface where it is, with the attitude it has.</summary>
    private void HoldRollingCraft(int index, BodyRecord body)
    {
        _rolling.Remove(index);
        if (index <= PrimaryVesselIndex || index >= World.Vessels.Count)
            return;
        if (_leftBodies.TryGetValue(index, out var wheelState) && wheelState.Full && _unpacked.TryGetValue(index, out var onWheels))
            NoteLeftHeight(index, onWheels, body); // plan 607: it was on its wheels a step ago
        if (_unpacked.TryGetValue(index, out var phys))
            World.ReplaceVessel(index, phys.ToRails(body.Mu, World.Vessels[index].Vessel.Name));
        _unpacked.Remove(index);
        HoldPieceOnSurface(index, body, 0);
        _leftBodies.Remove(index);
        if (_leftHeight.Remove(index, out var keptHeight) && World.Vessels[index].LandedBodyFixed is { } heldPoint)
        {
            // Plan 607: held at the height its wheels carried it at, so boarding it again does not make it jump.
            var vessel = World.Vessels[index].Vessel;
            if (SurfaceRadiusUnder(vessel.RelativeState(body.Mu).Position, body, vessel.UniversalTime) is double surface)
                World.SetLandedBodyFixed(index, heldPoint.Normalized * (surface + keptHeight));
        }
        var theta = body.RotationAngleAt(World.Vessels[index].Vessel.UniversalTime);
        _heldAttitudeBodyFixed[index] = (Quat.FromAxisAngle(Vec3.UnitZ, -theta) * (World.Vessels[index].Attitude ?? Quat.Identity)).Normalized;
    }
}
