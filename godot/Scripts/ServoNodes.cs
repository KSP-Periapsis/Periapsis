// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Parts;
using Periapsis.Data.Robotics;

namespace Periapsis.GodotHead;

/// <summary>
/// The moving node of a hinge, piston or rotation servo (plan 432, robotics step 4): the model's servo transform (<c>TopJoint</c>) and, for the two telescoping pistons, the sleeves that follow it. The model is drawn
/// at its authored pose; the sim hands over the joint's pose relative to it (<see cref="Periapsis.Sim.Robotics.ServoPose.JointLocal"/>, in the part's own model axes), and this puts it on the node: the node's
/// transform becomes <c>P⁻¹·J·P·rest</c>, with <c>P</c> the node's parent chain inside the part and <c>J</c> the joint pose carried into Godot's frame by the same reflecting import map every model node uses
/// (<see cref="GodotFrames.ModelNodeTransform"/>), so a turn about the part's +X in the sim is the same turn on screen. The children of the servo are other parts: they are posed by the sim's part list, not here.
/// </summary>
public sealed class ServoNodes
{
    private sealed record Posed(Node3D Node, Transform3D Rest, Transform3D Parent, Transform3D ParentInverse, double Fraction);

    private readonly List<Posed> _nodes = new();
    private bool _posed;
    private Periapsis.Sim.Math.Pose _last;

    private ServoNodes()
    {
    }

    /// <summary>The nodes this moves: the servo transform first, then any telescoping sleeves.</summary>
    public IReadOnlyList<Node3D> Nodes
    {
        get
        {
            var list = new List<Node3D>();
            foreach (var p in _nodes)
                list.Add(p.Node);
            return list;
        }
    }

    /// <summary>The nodes of a freshly built part, or null when the part is not a posable servo or its model has no servo transform.</summary>
    public static ServoNodes? Capture(Node3D holder, PartDefinition definition)
    {
        // plan 458: a rotor's hub (its servo transform) spins about the axis like a hinge turns.
        if (definition.Robotics?.Servo is not { } spec || (!spec.IsPositionServo && spec.Kind != RoboticKind.Rotor) || string.IsNullOrEmpty(spec.ServoTransformName))
            return null;
        var servo = new List<Node3D>();
        CollectByName(holder, spec.ServoTransformName!, servo);
        if (servo.Count == 0)
            return null;
        var result = new ServoNodes();
        foreach (var node in servo)
            result.Add(holder, node, 1.0);
        // The telescoping sleeves of a piston (piston_03, piston_04: Sleave0, Sleave1) follow the extension, evenly spaced between the base and the top (1/3 and 2/3 for two) [H].
        var slaves = spec.SlaveTransformNames;
        for (var i = 0; i < slaves.Count; i++)
        {
            var found = new List<Node3D>();
            CollectByName(holder, slaves[i], found);
            foreach (var node in found)
                result.Add(holder, node, (i + 1.0) / (slaves.Count + 1.0));
        }
        return result;
    }

    private void Add(Node3D holder, Node3D node, double fraction)
    {
        // The node's parent chain inside the part: the product of the local transforms from the holder's child down to the node's parent.
        var chain = Transform3D.Identity;
        var path = new List<Node3D>();
        for (var at = node.GetParent() as Node3D; at is not null && !ReferenceEquals(at, holder); at = at.GetParent() as Node3D)
            path.Add(at);
        for (var i = path.Count - 1; i >= 0; i--)
            chain *= path[i].Transform;
        _nodes.Add(new Posed(node, node.Transform, chain, chain.AffineInverse(), fraction));
    }

    /// <summary>
    /// Puts the joint pose (null: the authored pose) on the nodes. The servo transform takes the whole pose; a sleeve takes its share of a slide (a piston's pose is a translation). The same pose twice writes nothing.
    /// </summary>
    public void Apply(Periapsis.Sim.Math.Pose? joint)
    {
        var pose = joint ?? Periapsis.Sim.Math.Pose.Identity;
        if (_posed && pose.Equals(_last))
            return;
        _posed = true;
        _last = pose;
        var rotation = new Quaternion((float)pose.Rotation.X, (float)pose.Rotation.Y, (float)pose.Rotation.Z, (float)pose.Rotation.W);
        foreach (var p in _nodes)
        {
            Transform3D carried;
            if (Math.Abs(p.Fraction - 1.0) < 1e-9)
            {
                carried = new Transform3D(GodotFrames.ModelRotationDelta(rotation), GodotFrames.ModelPoint(new Vector3((float)pose.Position.X, (float)pose.Position.Y, (float)pose.Position.Z)));
            }
            else
            {
                var slide = pose.Position * p.Fraction;
                carried = new Transform3D(Basis.Identity, GodotFrames.ModelPoint(new Vector3((float)slide.X, (float)slide.Y, (float)slide.Z)));
            }
            p.Node.Transform = p.ParentInverse * carried * p.Parent * p.Rest;
        }
    }

    private static void CollectByName(Node3D node, string name, List<Node3D> into)
    {
        if (node.HasMeta(ModelBuilder.ModelNodeNameMeta) && node.GetMeta(ModelBuilder.ModelNodeNameMeta).AsString() == name)
            into.Add(node);
        foreach (var child in node.GetChildren())
        {
            if (child is Node3D n && n.HasMeta(ModelBuilder.ModelNodeNameMeta))
                CollectByName(n, name, into);
        }
    }
}
