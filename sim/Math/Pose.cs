// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Math;

/// <summary>
/// Rigid pose: position + rotation (double precision).
/// Composition: <c>a.Compose(b)</c> applies <b> then a</b> (b local in a's frame).
/// </summary>
public readonly struct Pose : IEquatable<Pose>
{
    public Vec3 Position { get; }
    public Quat Rotation { get; }

    public Pose(Vec3 position, Quat rotation)
    {
        Position = position;
        Rotation = rotation;
    }

    public static Pose Identity => new(Vec3.Zero, Quat.Identity);

    /// <summary>Transform a point from local frame of this pose into parent frame.</summary>
    public Vec3 TransformPoint(Vec3 local) => Position + Rotation.Rotate(local);

    /// <summary>Compose: result maps local-of-b into parent-of-a: p' = a.R*(b.R*p + b.t) + a.t.</summary>
    public Pose Compose(Pose local) =>
        new(
            Position + Rotation.Rotate(local.Position),
            (Rotation * local.Rotation).Normalized);

    /// <summary>
    /// Inverse pose: maps parent-frame points back into this pose's local frame.
    /// <c>p.Compose(p.Inverse)</c> and <c>p.Inverse.Compose(p)</c> are identity.
    /// </summary>
    public Pose Inverse
    {
        get
        {
            var invR = Rotation.Inverse;
            return new Pose(-(invR.Rotate(Position)), invR);
        }
    }

    public bool Equals(Pose other) => Position.Equals(other.Position) && Rotation.Equals(other.Rotation);
    public override bool Equals(object? obj) => obj is Pose o && Equals(o);
    public override int GetHashCode() => HashCode.Combine(Position, Rotation);
    public override string ToString() => $"{Position} * {Rotation}";
}
