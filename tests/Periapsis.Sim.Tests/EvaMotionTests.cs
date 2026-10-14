// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 071b Verification → <see cref="EvaMotion"/>, against quantities known independently of it.</summary>
public class EvaMotionTests
{
    private const double Mu = 3.5316e12;
    private const double R = 600_000;

    [Fact]
    public void FreeFall_NoInput_MatchesHalfGTSquared()
    {
        var r0 = new Vec3(R + 100_000, 0, 0);
        var g = Mu / r0.SqrMagnitude;
        var step = EvaMotion.StepFree(r0, Vec3.Zero, Quat.Identity, 0, Mu, EvaInput.None, 10);
        var fallen = r0.Magnitude - step.Position.Magnitude;
        Assert.InRange(fallen, 0.5 * g * 100 * 0.99, 0.5 * g * 100 * 1.01);
        Assert.Equal(0, step.PropellantUsedUnits);
    }

    [Fact]
    public void Jetpack_DeltaVIsThrustOverMassTimesTime_AndPropellantFollowsTheRate()
    {
        var start = EvaMotion.PropellantCapacityUnits;
        var step = EvaMotion.StepFree(Vec3.Zero, Vec3.Zero, Quat.Identity, start, 0, new EvaInput(Forward: 1), 2.0);
        var used = EvaMotion.PropellantUnitsPerSecond * 2.0;
        var meanMass = EvaMotion.MassKg(start - used / 2);
        var expected = EvaMotion.JetpackThrustNewtons / meanMass * 2.0;
        Assert.InRange(step.Velocity.Z, expected * 0.995, expected * 1.005);
        Assert.Equal(0, step.Velocity.X, 9);
        Assert.Equal(used, step.PropellantUsedUnits, 9);
        Assert.Equal(start - used, step.PropellantUnits, 9);
    }

    [Fact]
    public void Jetpack_StopsWhenPropellantRunsOut()
    {
        var little = EvaMotion.PropellantUnitsPerSecond * 0.5; // half a second's worth
        var step = EvaMotion.StepFree(Vec3.Zero, Vec3.Zero, Quat.Identity, little, 0, new EvaInput(Forward: 1), 2.0);
        var expected = EvaMotion.JetpackThrustNewtons / EvaMotion.MassKg(little / 2) * 0.5;
        Assert.InRange(step.Velocity.Z, expected * 0.98, expected * 1.02);
        Assert.Equal(0, step.PropellantUnits, 9);
        var coast = EvaMotion.StepFree(step.Position, step.Velocity, step.Attitude, step.PropellantUnits, 0, new EvaInput(Forward: 1), 1.0);
        Assert.Equal(step.Velocity.Z, coast.Velocity.Z, 9);
    }

    [Fact]
    public void Jetpack_ThrustsAlongThePersonsOwnAxes()
    {
        // Facing turned 90 degrees about up (+Y): their +Z is world +X.
        var attitude = Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2);
        var step = EvaMotion.StepFree(Vec3.Zero, Vec3.Zero, attitude, EvaMotion.PropellantCapacityUnits, 0, new EvaInput(Forward: 1), 1.0);
        Assert.True(step.Velocity.X > 3, $"{step.Velocity}");
        Assert.InRange(step.Velocity.Z, -1e-9, 1e-9);
    }

    [Fact]
    public void Walk_OnFlatGround_SpeedTimesTime_AtConstantHeight()
    {
        var up = Vec3.UnitX;
        var ground = up * R;
        var position = ground + up * EvaMotion.RadiusMetres;
        // Stand up along +X, facing +Z.
        var attitude = EvaMotion.AlignUp(Quat.Identity, up);
        var facing = attitude.Rotate(Vec3.UnitZ);
        var start = position;
        var velocity = Vec3.Zero;
        for (var i = 0; i < 250; i++)
        {
            var s = EvaMotion.StepGround(position, velocity, attitude, ground, up, up * -9.81, new EvaInput(Forward: 1), 0.02);
            position = s.Position;
            velocity = s.Velocity;
            attitude = s.Attitude;
            Assert.False(s.Sliding);
        }
        var moved = position - start;
        Assert.InRange(Vec3.Dot(moved, facing), EvaMotion.WalkSpeedMetresPerSecond * 5 * 0.999, EvaMotion.WalkSpeedMetresPerSecond * 5 * 1.001);
        Assert.InRange(Vec3.Dot(position - ground, up), EvaMotion.RadiusMetres - 1e-9, EvaMotion.RadiusMetres + 1e-9);
    }

    [Fact]
    public void Turn_ChangesFacingAboutTheNormal_NotTheHeight()
    {
        var up = Vec3.UnitX;
        var ground = up * R;
        var attitude = EvaMotion.AlignUp(Quat.Identity, up);
        var before = attitude.Rotate(Vec3.UnitZ);
        var s = EvaMotion.StepGround(ground + up * EvaMotion.RadiusMetres, Vec3.Zero, attitude, ground, up, up * -9.81, new EvaInput(Turn: 1), 0.5);
        var after = s.Attitude.Rotate(Vec3.UnitZ);
        var angle = System.Math.Acos(System.Math.Clamp(Vec3.Dot(before, after), -1, 1));
        Assert.InRange(angle, EvaMotion.TurnRateRadiansPerSecond * 0.5 * 0.999, EvaMotion.TurnRateRadiansPerSecond * 0.5 * 1.001);
        Assert.InRange(Vec3.Dot(after, up), -1e-9, 1e-9);
    }

    [Fact]
    public void SteepSlope_Slides_Downhill()
    {
        var radialUp = Vec3.UnitX;
        // A 60-degree slope: the normal is tilted 60 degrees from radial up toward +Z.
        var normal = new Vec3(System.Math.Cos(System.Math.PI / 3), 0, System.Math.Sin(System.Math.PI / 3));
        var ground = radialUp * R;
        var position = ground + normal * EvaMotion.RadiusMetres;
        var gravity = radialUp * -9.81;
        var s = EvaMotion.StepGround(position, Vec3.Zero, Quat.Identity, ground, normal, gravity, EvaInput.None, 1.0);
        Assert.True(s.Sliding);
        // Downhill is the tangential part of gravity.
        var downhill = gravity - normal * Vec3.Dot(gravity, normal);
        Assert.True(Vec3.Dot(s.Velocity, downhill) > 0);
    }
}
