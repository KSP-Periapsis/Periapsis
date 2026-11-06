// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using SimQuat = Periapsis.Sim.Math.Quat;
using SimVec3 = Periapsis.Sim.Math.Vec3;

namespace Periapsis.GodotHead;

/// <summary>
/// A compound part's line (fuel line, strut), laid from its mount to the point it was linked to (plan 237 in the Unity head, plan 265
/// here). The stretch and aim are the shared rule (<see cref="LinkedMeshPose"/>). The maths runs in the model's own Unity-authored axes:
/// the relative transforms between the part's nodes are read back from the imported tree through the import map, and the results go
/// to the nodes through <see cref="GodotFrames.ModelNodeTransform"/>.
/// </summary>
public sealed class LinkedMeshNodes
{
    private readonly Node3D _clone;
    private readonly Node3D _line;
    private readonly Node3D? _mainAnchor;
    private readonly Node3D _targetAnchor;
    private readonly Node3D? _anchorCap;
    private readonly (Vector3 Position, Quaternion Rotation, Vector3 Scale) _lineRest, _mainRest, _targetRest;
    private readonly LinkedLineAxis _axis;
    private readonly Node3D? _targetCap;
    private readonly (Vector3 Position, Quaternion Rotation, Vector3 Scale) _anchorCapRest, _targetCapRest;
    private readonly Quaternion _anchorCapCloneRot, _targetCapCloneRot, _lineCloneRot;
    private bool _applied;
    private LinkedMeshAttachment? _lastLink;

    private LinkedMeshNodes(Node3D clone, Node3D line, Node3D? main, Node3D target, Node3D? cap, Node3D? targetCap, LinkedLineAxis axis)
    {
        // Plan 1513: the caps of a part whose caps are not round (ReStock) are turned with the line, from their rest pose.
        _targetCap = targetCap;
        _lineCloneRot = RelativeModel(line, clone).Basis.Orthonormalized().GetRotationQuaternion();
        if (cap is not null)
        {
            _anchorCapRest = GodotFrames.ToModelTrs(cap.Transform);
            _anchorCapCloneRot = RelativeModel(cap, clone).Basis.Orthonormalized().GetRotationQuaternion();
        }
        if (targetCap is not null)
        {
            _targetCapRest = GodotFrames.ToModelTrs(targetCap.Transform);
            _targetCapCloneRot = RelativeModel(targetCap, clone).Basis.Orthonormalized().GetRotationQuaternion();
        }
        _clone = clone;
        _line = line;
        _mainAnchor = main;
        _targetAnchor = target;
        _anchorCap = cap;
        _axis = axis;
        _lineRest = GodotFrames.ToModelTrs(line.Transform);
        _targetRest = GodotFrames.ToModelTrs(target.Transform);
        _mainRest = main is null ? default : GodotFrames.ToModelTrs(main.Transform);
    }

    public Node3D Line => _line;
    public Node3D TargetAnchor => _targetAnchor;
    public Node3D Clone => _clone;
    public LinkedLineAxis Axis => _axis;

    /// <summary>The line's reach along its long axis (the mesh's far end from the line's origin), in the line's unscaled units.</summary>
    public double FarDistance => _axis.FarDistance;

    /// <summary>Resolves the line, anchors and the line mesh's long axis under a freshly built part; null for a part with no linked mesh or no line.</summary>
    public static LinkedMeshNodes? Capture(Node3D clone, PartDefinition definition)
    {
        if (!LinkedMeshData.TryParse(definition, out var spec))
            return null;
        var line = GodotClipTree.Find(clone, spec.LineName);
        var target = GodotClipTree.Find(clone, spec.TargetAnchorName);
        if (line is null || target is null)
            return null;

        // The line's long axis and reach, from the mesh bounds in the line's own (unscaled) local space.
        var min = new Vector3(double.MaxValue, double.MaxValue, double.MaxValue);
        var max = new Vector3(double.MinValue, double.MinValue, double.MinValue);
        var any = false;
        foreach (var mesh in MeshesUnder(line))
        {
            var toLine = RelativeModel(mesh, line);
            var bounds = mesh.Mesh.GetAabb();
            for (var c = 0; c < 8; c++)
            {
                var corner = bounds.Position + new Vector3(
                    (c & 1) == 0 ? 0 : bounds.Size.X, (c & 2) == 0 ? 0 : bounds.Size.Y, (c & 4) == 0 ? 0 : bounds.Size.Z);
                var p = toLine * GodotFrames.ToModelVector(corner);
                min = new Vector3(Math.Min(min.X, p.X), Math.Min(min.Y, p.Y), Math.Min(min.Z, p.Z));
                max = new Vector3(Math.Max(max.X, p.X), Math.Max(max.Y, p.Y), Math.Max(max.Z, p.Z));
                any = true;
            }
        }
        if (!any)
            return null;
        var lineScale = GodotFrames.ToModelTrs(line.Transform).Scale;
        var axis = LinkedMeshPose.LongAxis(ToSim(min), ToSim(max), ToSim(lineScale));
        if (axis is null)
            return null;
        return new LinkedMeshNodes(clone, line, GodotClipTree.Find(clone, spec.MainAnchorName), target, GodotClipTree.Find(clone, spec.AnchorCapName), GodotClipTree.Find(clone, spec.TargetCapName), axis.Value);
    }

    /// <summary>Poses the line from <paramref name="link"/> (null: the rest pose). Safe to call again: every call starts from the rest pose.</summary>
    public void Apply(LinkedMeshAttachment? link)
    {
        // Plan 456: a part a staging keeps is handed its (unchanged) link again; the pose is the same, and laying it again is six transform writes and the model-space maths of every strut and fuel line
        // (4 ms of a stage press on a 600-part craft).
        if (_applied && Nullable.Equals(_lastLink, link))
            return;
        _applied = true;
        _lastLink = link;
        _line.Transform = Node(_lineRest.Position, _lineRest.Rotation, _lineRest.Scale);
        _targetAnchor.Transform = Node(_targetRest.Position, _targetRest.Rotation, _targetRest.Scale);
        if (_mainAnchor is not null)
            _mainAnchor.Transform = Node(_mainRest.Position, _mainRest.Rotation, _mainRest.Scale);
        if (_anchorCap is not null)
            _anchorCap.Transform = Node(_anchorCapRest.Position, _anchorCapRest.Rotation, _anchorCapRest.Scale);
        if (_targetCap is not null)
            _targetCap.Transform = Node(_targetCapRest.Position, _targetCapRest.Rotation, _targetCapRest.Scale);
        if (link is not { } l)
            return;

        var end = CloneLocal(new Vector3(l.Position.X, l.Position.Y, l.Position.Z));

        // Main anchor: move it so its cap sits on the part origin.
        if (_mainAnchor is not null && _anchorCap is not null)
        {
            var capNow = RelativeModel(_anchorCap, _clone).Origin;
            var parentRel = RelativeModel(_mainAnchor.GetParent<Node3D>(), _clone);
            var position = _mainRest.Position + parentRel.Basis.Inverse() * (Vector3.Zero - capNow);
            _mainAnchor.Transform = Node(position, _mainRest.Rotation, _mainRest.Scale);
        }

        // Target anchor: at pos, turned by rot.
        var targetParentRel = RelativeModel(_targetAnchor.GetParent<Node3D>(), _clone);
        var rotation = LinkedMeshPose.TargetAnchorRotation(
            ToSim(targetParentRel.Basis.Orthonormalized().GetRotationQuaternion()), new SimQuat(l.Rotation.X, l.Rotation.Y, l.Rotation.Z, l.Rotation.W));
        _targetAnchor.Transform = Node(targetParentRel.AffineInverse() * end, new Quaternion(rotation.X, rotation.Y, rotation.Z, rotation.W), _targetRest.Scale);

        // Line: from the origin to pos, stretched so its far end meets pos.
        var lineParentRel = RelativeModel(_line.GetParent<Node3D>(), _clone);
        var inverse = lineParentRel.AffineInverse();
        var pose = LinkedMeshPose.Line(
            ToSim(inverse * Vector3.Zero), ToSim(inverse * end),
            new SimQuat(_lineRest.Rotation.X, _lineRest.Rotation.Y, _lineRest.Rotation.Z, _lineRest.Rotation.W), ToSim(_lineRest.Scale), _axis);
        _line.Transform = Node(
            new Vector3(pose.Position.X, pose.Position.Y, pose.Position.Z),
            new Quaternion(pose.Rotation.X, pose.Rotation.Y, pose.Rotation.Z, pose.Rotation.W),
            new Vector3(pose.Scale.X, pose.Scale.Y, pose.Scale.Z));

        // Plan 1513: each cap faces along the line: it takes the turn the line took from its rest pose, about its own origin.
        var turn = RelativeModel(_line, _clone).Basis.Orthonormalized().GetRotationQuaternion() * _lineCloneRot.Inverse();
        TurnCap(_anchorCap, _anchorCapRest, _anchorCapCloneRot, turn);
        TurnCap(_targetCap, _targetCapRest, _targetCapCloneRot, turn);
    }

    private void TurnCap(Node3D? cap, (Vector3 Position, Quaternion Rotation, Vector3 Scale) rest, Quaternion restCloneRot, Quaternion turn)
    {
        if (cap is null || cap.GetParentOrNull<Node3D>() is not { } parent || parent == _line)
            return;
        var parentRot = RelativeModel(parent, _clone).Basis.Orthonormalized().GetRotationQuaternion();
        cap.Transform = Node(rest.Position, parentRot.Inverse() * turn * restCloneRot, rest.Scale);
    }

    /// <summary>
    /// The line's far end in the Godot world: the point at the mesh's reach along its long axis, from the node's own transform.
    /// </summary>
    public Vector3 FarEndWorld()
    {
        var reach = _axis.Sign * _axis.FarDistance;
        var local = _axis.Axis == 0 ? new Vector3(reach, 0, 0) : _axis.Axis == 1 ? new Vector3(0, reach, 0) : new Vector3(0, 0, reach);
        return _line.GlobalTransform * GodotFrames.ModelPoint(local);
    }

    /// <summary>
    /// Where the link's far end should be in the Godot world: the part's holder frame at the link position, in metres (plan 336).
    /// </summary>
    public Vector3 LinkEndWorld(LinkedMeshAttachment link) =>
        _clone.GlobalTransform * GodotFrames.ModelPoint(CloneLocal(new Vector3(link.Position.X, link.Position.Y, link.Position.Z)));

    /// <summary>
    /// A point given in the part's own frame in metres (the craft file's <c>PARTDATA pos</c>, in the frame the part is posed in), as the clone-local point whose image under
    /// the clone's own transform (the model's root rotation and <c>RootScale x ModelScale</c>, 1.25 for a part with no <c>rescaleFactor</c>) is that point. Plans 237 and 265
    /// treated <c>pos</c> as a clone-local point, which draws every line 1.25 times as long as its link: the stock links end on the target part's surface in metres (Kerbal X, six
    /// lines: the end within 2 cm of the drawn target surface), so a scaled line ran 25 % into the target.
    /// </summary>
    private Vector3 CloneLocal(Vector3 craftLocal)
    {
        var (_, rotation, scale) = GodotFrames.ToModelTrs(_clone.Transform);
        var v = rotation.Inverse() * craftLocal;
        return new Vector3(
            System.Math.Abs(scale.X) > 1e-9 ? v.X / scale.X : v.X,
            System.Math.Abs(scale.Y) > 1e-9 ? v.Y / scale.Y : v.Y,
            System.Math.Abs(scale.Z) > 1e-9 ? v.Z / scale.Z : v.Z);
    }

    private static Transform3D Node(Vector3 position, Quaternion rotation, Vector3 scale) =>
        GodotFrames.ModelNodeTransform(position, rotation, scale);

    private static SimVec3 ToSim(Vector3 v) => new(v.X, v.Y, v.Z);

    private static SimQuat ToSim(Quaternion q) => new(q.X, q.Y, q.Z, q.W);

    /// <summary>
    /// The transform that maps <paramref name="node"/>'s local space into <paramref name="root"/>'s local space, in the model's own
    /// axes: the product of the nodes' local transforms read back through the import map. The root's own transform is not included,
    /// as the Unity head's relative transform.
    /// </summary>
    private static Transform3D RelativeModel(Node3D node, Node3D root)
    {
        var result = Transform3D.Identity;
        Node3D? current = node;
        while (current is not null && current != root)
        {
            var local = current.Transform;
            var model = new Transform3D(GodotFrames.ToModelBasis(local.Basis), GodotFrames.ToModelVector(local.Origin));
            result = model * result;
            current = current.GetParentOrNull<Node3D>();
        }
        return result;
    }

    private static System.Collections.Generic.IEnumerable<MeshInstance3D> MeshesUnder(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D { Mesh: not null } mesh)
                yield return mesh;
            foreach (var deeper in MeshesUnder(child))
                yield return deeper;
        }
    }
}
