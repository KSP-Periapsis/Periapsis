// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// The cradle a capsule sheds when its integrated decoupler fires (plan 890), drawn as a free piece: a copy of the model object, drifting away along the stack axis and tumbling slowly in
/// the vessel's frame for <see cref="LifetimeSeconds"/>, then gone. It is presentation only (the sim keeps the cradle's mass on the capsule). It follows the vessel's root, not the world, so it
/// stays beside the craft at any speed; it is a child of the root's parent because the root's children are exactly the parts.
/// </summary>
public sealed partial class CradleDebris : Node3D
{
    public const double LifetimeSeconds = 20.0;

    /// <summary>The scene group every piece joins (the harness counts it).</summary>
    public const string Group = "cradle_debris";

    /// <summary>Drift speed relative to the vessel, m/s (the decoupler's ejection push on a part of about the cradle's mass, <c>[H]</c>).</summary>
    public const float DriftSpeed = 1.5f;

    private Node3D? _root;
    private Transform3D _local;
    private Vector3 _driftLocal;
    private Vector3 _spinAxis;
    private double _age;

    /// <summary>Copies <paramref name="cradle"/> into a new piece under <paramref name="vesselRoot"/>'s parent and starts it drifting along <paramref name="downLocal"/> (a direction in the root's frame).</summary>
    public static CradleDebris? Spawn(Node3D vesselRoot, Node3D cradle, Vector3 downWorld)
    {
        if (vesselRoot.GetParent() is not { } parent || !vesselRoot.IsInsideTree() || !cradle.IsInsideTree())
            return null;
        var piece = new CradleDebris { Name = "CradleDebris" };
        piece.AddToGroup(Group);
        var copy = (Node3D)cradle.Duplicate();
        copy.Visible = true;
        piece.AddChild(copy);
        piece._root = vesselRoot;
        piece._local = vesselRoot.GlobalTransform.AffineInverse() * cradle.GlobalTransform;
        copy.Transform = Transform3D.Identity;
        piece._driftLocal = (vesselRoot.GlobalBasis.Inverse() * downWorld).Normalized() * DriftSpeed;
        var perpendicular = piece._driftLocal.Cross(Vector3.Up);
        piece._spinAxis = perpendicular.LengthSquared() < 1e-6f ? Vector3.Right : perpendicular.Normalized();
        parent.AddChild(piece);
        piece.GlobalTransform = vesselRoot.GlobalTransform * piece._local;
        return piece;
    }

    public override void _Process(double delta)
    {
        _age += delta;
        if (_root is null || !IsInstanceValid(_root) || _age > LifetimeSeconds)
        {
            QueueFree();
            return;
        }
        var d = (float)delta;
        var turned = new Basis(_spinAxis, 0.5f * d) * _local.Basis;
        _local = new Transform3D(turned, _local.Origin + _driftLocal * d);
        GlobalTransform = _root.GlobalTransform * _local;
    }
}
