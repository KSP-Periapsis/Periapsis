// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1447: the look-at constraints of a part (<c>ModuleAdvancedLookAtConstraint</c>, <see cref="ModuleBehaviourRegistry.LookConstraintsOf"/>): each frame, after the animations and the part's pose, the named
/// rotator transform of the part's model is turned to aim at the named target transform (<see cref="LookAtRules"/>). The node is a child of the model clone, processed after the head's own update, so a gimbal
/// or clip that moves the target is followed in the same frame. The maths is done in the model's own Unity-authored axes and carried back through the import frame
/// (<see cref="GodotFrames.ModelBasis"/>), so the reflection of the import does not mirror the aim.
/// </summary>
public sealed partial class PartLookNodes : Node3D
{
    private sealed record Pair(Node3D Rotator, Node3D Target, Basis Authored);

    /// <summary>The largest angle in degrees between a rotator's current local rotation and the one the model was authored with (harness: the constraint should keep an authored rest pose close).</summary>
    public double MaxTurnFromAuthoredDegrees
    {
        get
        {
            var largest = 0.0;
            foreach (var pair in _pairs)
                largest = System.Math.Max(largest, Mathf.RadToDeg((pair.Authored.Orthonormalized().Inverse() * pair.Rotator.Transform.Basis.Orthonormalized()).GetRotationQuaternion().GetAngle()));
            return largest;
        }
    }

    private readonly List<Pair> _pairs = new();

    /// <summary>The constraints that found both transforms (harness).</summary>
    public int Count => _pairs.Count;

    /// <summary>The aimed rotators and their targets (harness).</summary>
    public IEnumerable<(Node3D Rotator, Node3D Target)> Pairs
    {
        get
        {
            foreach (var pair in _pairs)
                yield return (pair.Rotator, pair.Target);
        }
    }

    /// <summary>Builds the constraints of <paramref name="definition"/> under <paramref name="clone"/> (the part's model root); null when it has none or none of its transforms exist.</summary>
    public static PartLookNodes? Capture(Node3D clone, PartDefinition definition)
    {
        var specs = ModuleBehaviourRegistry.LookConstraintsOf(definition);
        if (specs.Count == 0)
            return null;
        var node = new PartLookNodes { Name = "LookConstraints", ProcessPriority = 1000 };
        foreach (var spec in specs)
        {
            var rotators = new List<Node3D>();
            var targets = new List<Node3D>();
            PlumeNodes.CollectByName(clone, spec.Rotator, rotators);
            PlumeNodes.CollectByName(clone, spec.Target, targets);
            if (rotators.Count > 0 && targets.Count > 0)
                node._pairs.Add(new Pair(rotators[0], targets[0], rotators[0].Transform.Basis));
        }
        if (node._pairs.Count == 0)
        {
            node.Free();
            return null;
        }
        node._clone = clone;
        clone.AddChild(node);
        return node;
    }

    public override void _Process(double delta) => Apply();

    /// <summary>Aims every rotator at its target now.</summary>
    public void Apply()
    {
        var holder = FindHolder();
        if (holder is null)
            return;
        foreach (var pair in _pairs)
            Aim(holder, pair.Rotator, pair.Target);
    }

    private Node3D? _clone;

    private static void Aim(Node3D holder, Node3D rotator, Node3D target)
    {
        if (!GodotObject.IsInstanceValid(rotator) || !GodotObject.IsInstanceValid(target) || rotator.GetParent() is not Node3D parent || !rotator.IsInsideTree() || !target.IsInsideTree())
            return;
        // H: the frame the model hangs in (the holder above the clone); the rotator's chain is H·F·R·F⁻¹ in the world (GodotFrames.ModelNodeTransform).
        var f = GodotFrames.ModelBasis;
        var toModel = f.Inverse() * holder.GlobalBasis.Inverse();
        var direction = toModel * (target.GlobalPosition - rotator.GlobalPosition);
        var up = toModel * (target.GlobalBasis * (f * Vector3.Up));
        if (!LookAtRules.TryLookRotation(new Vec3(direction.X, direction.Y, direction.Z), new Vec3(up.X, up.Y, up.Z), out var x, out var y, out var z))
            return;
        var rotation = new Basis(new Vector3((float)x.X, (float)x.Y, (float)x.Z), new Vector3((float)y.X, (float)y.Y, (float)y.Z), new Vector3((float)z.X, (float)z.Y, (float)z.Z));
        var global = holder.GlobalBasis * f * rotation * f.Inverse();
        var local = parent.GlobalBasis.Inverse() * global;
        var scale = rotator.Transform.Basis.Scale;
        rotator.Transform = new Transform3D(local.Orthonormalized() * Basis.FromScale(scale), rotator.Transform.Origin);
    }

    // The part's holder: the parent of the model clone (the clone's own transform is a model node's, ModelBuilder).
    private Node3D? FindHolder() => _clone is not null && GodotObject.IsInstanceValid(_clone) ? _clone.GetParent() as Node3D : null;
}
