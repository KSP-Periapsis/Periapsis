// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 090: two equal pieces overlapping the primary from opposite sides get mirror-image results,
/// whichever is resolved first. The mirror symmetry and the unchanged primary coordinate are known
/// from the setup, not recomputed from the collision expression.
/// </summary>
public class SymmetricSeparation090Tests
{
    private const double Epsilon = 1e-9;

    private static PhysicsState State(double x, double vx, double mass) =>
        new(1, new Vec3(x, 0, 0), new Vec3(vx, 0, 0), 0.0, mass);

    /// <summary>Resolve each piece against the primary's start-of-pass state, apply the summed primary change once.</summary>
    private static (PhysicsState Primary, PhysicsState[] Pieces) ResolvePass(
        PhysicsState primary, PhysicsState[] pieces, double primaryRadius, double pieceRadius)
    {
        var positionSum = Vec3.Zero;
        var velocitySum = Vec3.Zero;
        var result = new PhysicsState[pieces.Length];
        for (var i = 0; i < pieces.Length; i++)
        {
            result[i] = pieces[i];
            if (!VesselActivationRanges.TryComputeSphereCollision(
                    primary, pieces[i], primaryRadius, pieceRadius,
                    out var positionA, out var velocityA, out var positionB, out var velocityB))
                continue;
            positionSum += positionA;
            velocitySum += velocityA;
            result[i] = pieces[i] with
            {
                Position = pieces[i].Position + positionB,
                Velocity = pieces[i].Velocity + velocityB,
            };
        }

        return (primary with { Position = primary.Position + positionSum, Velocity = primary.Velocity + velocitySum }, result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MirrorPieces_GetMirrorResults_InEitherOrder(bool reversed)
    {
        var primary = State(0.0, 0.0, 10000.0);
        var left = State(-4.0, 1.5, 500.0);
        var right = State(4.0, -1.5, 500.0);
        var pieces = reversed ? new[] { right, left } : new[] { left, right };

        var (after, resolved) = ResolvePass(primary, pieces, 5.0, 3.0);
        var l = resolved[reversed ? 1 : 0];
        var r = resolved[reversed ? 0 : 1];

        Assert.True(System.Math.Abs(l.Position.X + r.Position.X) < Epsilon);
        Assert.True(System.Math.Abs(l.Velocity.X + r.Velocity.X) < Epsilon);
        Assert.True(System.Math.Abs(after.Position.X) < Epsilon);
        Assert.True(System.Math.Abs(after.Velocity.X) < Epsilon);
        // The overlap was real: both pieces were pushed outward.
        Assert.True(r.Position.X > 4.0 + 1e-3);
        Assert.True(l.Position.X < -4.0 - 1e-3);
    }
}
