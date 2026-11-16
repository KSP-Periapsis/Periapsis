// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The animated transforms of one part (plan 264): gimbal nozzles, a wheel's steering hinge, spin axle and suspension strut, and (plan 282) a control surface's hinge.
/// The rest transform of each is captured when the part is built; every frame the shared rule
/// (<see cref="PartPoseRules"/>, deltas in the model's own Unity-authored axes) is composed onto it through
/// <see cref="GodotFrames.ModelRotationDelta"/>, so the pose is exactly what the Unity head's <c>PartVesselRenderer</c> composes.
/// </summary>
public sealed class PartPoseNodes
{
    /// <summary>One posed transform: the node and the transform it had when the part was built.</summary>
    public readonly record struct Posed(string ModelName, Node3D Node, Transform3D Rest, Periapsis.Sim.Math.Quat? PartToNode = null);

    private readonly IReadOnlyList<GimbalSpec>? _gimbals;
    private readonly WheelSpec? _wheel;
    private readonly List<Posed> _gimbalNodes = new();
    private Posed? _steering, _spin, _suspension, _surface;
    private ControlSurfaceHinge? _surfaceHinge;
    private readonly Dictionary<string, Periapsis.Sim.Math.Quat> _gimbalPartToNode = new();
    private bool _gimbalPosed;
    private double _lastPitch, _lastYaw;
    private PartControlAxes _lastAxes;

    /// <summary>Gimbal nodes of the part, in the order of the part definition's gimbal modules.</summary>
    public IReadOnlyList<Posed> GimbalNodes => _gimbalNodes;

    /// <summary>Plan 282: per gimbal transform name, the rotation from the part's model-root frame into that transform's local frame (<see cref="ModelFrames"/>).</summary>
    public IReadOnlyDictionary<string, Periapsis.Sim.Math.Quat> GimbalPartToNode => _gimbalPartToNode;

    public Posed? Steering => _steering;
    public Posed? Spin => _spin;
    public Posed? Suspension => _suspension;

    /// <summary>Plan 282: the deflecting control-surface transform, or null when the part has none (or it is an airbrake or a blade).</summary>
    public Posed? Surface => _surface;

    /// <summary>Plan 282 harness only: a surface the callback names is turned the wrong way on purpose (the <c>surfaces</c> scenario's <c>-surfaces-fault</c>), to show its check fails on a mirrored pair.</summary>
    public static Func<Node3D, bool>? SurfaceFault { get; set; }

    /// <summary>Plan 282: the hinge the shared rule found for <see cref="Surface"/>.</summary>
    public ControlSurfaceHinge? SurfaceHinge => _surfaceHinge;
    public WheelSpec? Wheel => _wheel;

    /// <summary>
    /// Plan 265: a deploy animation that has posed a transform returns its clip-posed transform here (<see cref="DeployNodes.PosedRest"/>), and
    /// the wheel offsets compose onto it instead of the stored rest pose, as in the Unity head (docs/21 section 3.5).
    /// </summary>
    public Func<Node3D, Transform3D?>? DeployPosedRest { get; set; }

    /// <summary>
    /// Plan 265: the stroke a deploy clip slides a strut along, in the strut parent's model axes, when it slides it at least 1 cm
    /// (<see cref="DeployNodes.StrokeOf"/>). The suspension then compresses back along it, never past its stowed end.
    /// </summary>
    public Func<Node3D, Periapsis.Sim.Math.Vec3?>? DeployStroke { get; set; }

    private PartPoseNodes(IReadOnlyList<GimbalSpec>? gimbals, WheelSpec? wheel)
    {
        _gimbals = gimbals;
        _wheel = wheel;
    }

    /// <summary>Captures the rest poses under a freshly built part, or null when the part has nothing to pose.</summary>
    public static PartPoseNodes? Capture(Node3D holder, PartDefinition definition, ModelExtract? model = null)
    {
        var hasGimbal = EnginePartData.TryParseGimbal(definition, out var gimbals);
        var hasWheel = WheelPartData.TryParseWheel(definition, out var wheel);
        var hasSurface = model is not null && LiftingSurfaceData.TryReadEntry(definition, out var entry)
            && ControlSurfaceHinges.TryResolve(entry, model, out var surfaceHinge);
        // Plan 432: a hinge, piston or rotation servo has a moving node of its own.
        var servo = ServoNodes.Capture(holder, definition);
        var constraints = CaptureConstraints(holder, definition);
        if (!hasGimbal && !hasWheel && !hasSurface && servo is null && constraints.Count == 0)
            return null;

        var poses = new PartPoseNodes(hasGimbal ? gimbals : null, hasWheel ? wheel : null) { _servo = servo };
        poses._constraints = constraints;
        if (hasGimbal)
        {
            foreach (var spec in gimbals)
            {
                if (string.IsNullOrEmpty(spec.GimbalTransformName))
                    continue;
                // Plan 397: every node of the name (a twin or quad engine has one per nozzle), each with the frame of its own place in the model tree.
                var found = new List<Node3D>();
                CollectByName(holder, spec.GimbalTransformName, found);
                if (found.Count == 0 && poses.Find(holder, spec.GimbalTransformName) is { } byName)
                    found.Add(byName.Node);
                var frames = new List<Periapsis.Sim.Math.Quat>();
                var haveFrames = model is not null && ModelFrames.TryPartToNodes(model, spec.GimbalTransformName, out frames) && frames.Count == found.Count;
                for (var k = 0; k < found.Count; k++)
                {
                    Periapsis.Sim.Math.Quat? toNode = haveFrames ? frames[k] : null;
                    poses._gimbalNodes.Add(new Posed(spec.GimbalTransformName, found[k], found[k].Transform, toNode));
                    if (k == 0 && toNode is { } first)
                        poses._gimbalPartToNode[spec.GimbalTransformName] = first;
                }
            }
        }
        if (hasWheel)
        {
            poses._steering = poses.Find(holder, wheel.SteeringTransformName);
            poses._spin = poses.Find(holder, wheel.WheelName);
            poses._suspension = poses.Find(holder, wheel.SuspensionTransformName);
            poses._damaged = poses.Find(holder, wheel.DamagedTransformName);
            poses._undamaged = poses.Find(holder, wheel.UndamagedTransformName);
            if (poses._damaged is { } hiddenDamage)
                hiddenDamage.Node.Visible = false;
        }
        if (hasSurface && LiftingSurfaceData.TryReadEntry(definition, out var surfaceEntry) && ControlSurfaceHinges.TryResolve(surfaceEntry, model!, out var hinge)
            && poses.Find(holder, hinge.TransformName) is { } surfaceNode)
        {
            poses._surface = surfaceNode;
            poses._surfaceHinge = hinge;
        }
        return poses._gimbalNodes.Count > 0 || poses._steering is not null || poses._spin is not null || poses._suspension is not null || poses._surface is not null || poses._servo is not null || poses._constraints.Count > 0
            ? poses
            : null;
    }

    private ServoNodes? _servo;

    /// <summary>One resolved <c>FXModuleConstrainPosition</c> pair (plan 732): the mover node follows the target node's world position and/or rotation.</summary>
    public readonly record struct Constraint(string TargetName, string MoverName, Node3D Target, Node3D Mover, bool MatchPosition, bool MatchRotation);

    private IReadOnlyList<Constraint> _constraints = Array.Empty<Constraint>();

    /// <summary>Plan 732: the part's position/rotation constraints (the nozzle that follows the gimballed nozzle point, a gear's steering link), empty when it has none.</summary>
    public IReadOnlyList<Constraint> Constraints => _constraints;

    private static List<Constraint> CaptureConstraints(Node3D holder, PartDefinition definition)
    {
        var result = new List<Constraint>();
        if (!ConstrainPositionData.TryParse(definition, out var specs))
            return result;
        foreach (var spec in specs)
        {
            var targets = new List<Node3D>();
            var movers = new List<Node3D>();
            CollectByName(holder, spec.TargetName, targets);
            CollectByName(holder, spec.MoverName, movers);
            if (targets.Count == 0 || movers.Count == 0)
                continue;
            // A twin part has one of each per nozzle: pair them in model order; otherwise every mover follows the first target.
            for (var k = 0; k < movers.Count; k++)
                result.Add(new Constraint(spec.TargetName, spec.MoverName, targets.Count == movers.Count ? targets[k] : targets[0], movers[k], spec.MatchPosition, spec.MatchRotation));
        }
        return result;
    }

    /// <summary>
    /// Plan 732: carries each constrained mover with its target, as the original does after every animation and pose of the frame (so it runs last). The match is in the
    /// world: the mover's local transform is worked out through its parent's, so a flipped part (plan 638) and a retracting gear need no case of their own.
    /// A transform is written only when it changed (a write notifies the node's subtree).
    /// </summary>
    public void ApplyConstraints()
    {
        foreach (var c in _constraints)
        {
            if (!GodotObject.IsInstanceValid(c.Mover) || !GodotObject.IsInstanceValid(c.Target) || !c.Mover.IsInsideTree() || !c.Target.IsInsideTree())
                continue;
            var parent = c.Mover.GetParentOrNull<Node3D>();
            var parentGlobal = parent?.GlobalTransform ?? Transform3D.Identity;
            var local = c.Mover.Transform;
            var inverse = parentGlobal.AffineInverse();
            if (c.MatchRotation)
            {
                var wanted = inverse.Basis * c.Target.GlobalBasis;
                var scale = local.Basis.Scale;
                local.Basis = wanted.Orthonormalized().Scaled(scale);
            }
            if (c.MatchPosition)
                local.Origin = inverse * c.Target.GlobalPosition;
            if (!local.IsEqualApprox(c.Mover.Transform))
                c.Mover.Transform = local;
        }
    }

    /// <summary>Plan 432: the servo's own moving node and sleeves, or null for a part that is not a servo.</summary>
    public ServoNodes? Servo => _servo;

    /// <summary>Plan 432: puts the servo's joint pose (the snapshot's <see cref="RenderPartSnapshot.ServoJoint"/>; null is the authored pose) on its moving node.</summary>
    public void ApplyServo(Periapsis.Sim.Math.Pose? joint) => _servo?.Apply(joint);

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

    private Posed? Find(Node3D holder, string? name)
    {
        if (string.IsNullOrEmpty(name))
            return null;
        return holder.FindChild(name, true, false) is Node3D node ? new Posed(name, node, node.Transform) : null;
    }

    /// <summary>Poses the gimbal nozzles from the vessel-wide deflection (zero for a part that is not burning) about the vessel's own axes (<paramref name="axes"/>, plan 282).</summary>
    public void ApplyGimbal(double pitchRadians, double yawRadians, PartControlAxes axes = default)
    {
        if (_gimbals is null)
            return;
        // Plan 391: the same deflection about the same axes poses the same nodes the same way, and a transform write notifies the node's whole subtree; a part that is not
        // burning is asked for the rest pose every frame.
        if (_gimbalPosed && pitchRadians == _lastPitch && yawRadians == _lastYaw && axes.Equals(_lastAxes))
            return;
        _gimbalPosed = true;
        _lastPitch = pitchRadians;
        _lastYaw = yawRadians;
        _lastAxes = axes;
        // Plan 282: about the vessel's pitch and yaw axes as they lie in each node's own frame (the older rule turned about the node's own X and Y).
        var deltas = PartPoseRules.Gimbal(_gimbals, pitchRadians, yawRadians, axes, _gimbalPartToNode);
        foreach (var delta in deltas)
        {
            foreach (var posed in _gimbalNodes)
            {
                if (posed.ModelName != delta.TransformName)
                    continue;
                var rotation = delta.Rotation;
                // Plan 397: a further nozzle of the same name turns about the axes as they lie in its own frame.
                if (posed.PartToNode is { } own && _gimbalPartToNode.TryGetValue(posed.ModelName, out var firstFrame) && Math.Abs(own.X * firstFrame.X + own.Y * firstFrame.Y + own.Z * firstFrame.Z + own.W * firstFrame.W) < 1.0 - 1e-9)
                {
                    var spec = _gimbals.First(g => g.GimbalTransformName == posed.ModelName);
                    rotation = PartPoseRules.Gimbal(new[] { spec }, pitchRadians, yawRadians, axes, new Dictionary<string, Periapsis.Sim.Math.Quat> { [posed.ModelName] = own })[0].Rotation;
                }
                posed.Node.Transform = Rotated(posed.Node, posed.Rest, rotation);
            }
        }
    }

    /// <summary>Plan 440 [H, owner design choice]: how far a broken leg's or gear's strut is bent from its rest pose, degrees about its local X.</summary>
    public const double BrokenStrutBendDegrees = 30.0;

    /// <summary>
    /// Plan 440: the broken look of a leg or wheel; the mount (the part's own node) stays drawn. A part whose config names a damaged transform
    /// (<c>damagedTransformName</c>, the rover wheels) shows it in place of the undamaged one; any other leg or gear keeps its strut, bent
    /// <see cref="BrokenStrutBendDegrees"/> and not compressed, and loses its wheel. Repair restores the rest pose and the visibility.
    /// </summary>
    /// <param name="forceReapply">Plan 1424: true when the deploy pose just wrote the strut's transform (the first frame after a load, or a deploy change), which undoes the bend.</param>
    public void ApplyBroken(bool broken, bool forceReapply = false)
    {
        if (_wheel is null || (broken == _brokenApplied && !(forceReapply && broken)))
            return;
        _brokenApplied = broken;
        var damaged = _damaged;
        if (damaged is { } d)
        {
            d.Node.Visible = broken;
            if (_undamaged is { } u)
                u.Node.Visible = !broken;
            else if (_spin is { } w)
                w.Node.Visible = !broken;
            return;
        }
        if (_spin is { } wheelNode)
            wheelNode.Node.Visible = !broken;
        if (_suspension is { } strut)
        {
            var rest = DeployPosedRest?.Invoke(strut.Node) ?? strut.Rest;
            var turn = broken ? new Basis(Vector3.Right, Mathf.DegToRad((float)BrokenStrutBendDegrees)) : Basis.Identity;
            strut.Node.Transform = new Transform3D(rest.Basis * turn, rest.Origin);
        }
    }

    /// <summary>True when the strut is held in its bent pose, so the suspension pose is not written over it.</summary>
    public bool BrokenPoseHeld => _brokenApplied && _damaged is null;

    private Posed? _damaged, _undamaged;
    private bool _brokenApplied;

    /// <summary>Poses the wheel from this part's own steering and spin angles and suspension compression.</summary>
    public void ApplyWheel(double steeringRadians, double spinRadians, double compressionMetres)
    {
        if (_wheel is null)
            return;
        var pose = PartPoseRules.Wheel(_wheel, steeringRadians, spinRadians, compressionMetres);
        if (_steering is { } steer)
            steer.Node.Transform = Rotated(steer.Node, DeployPosedRest?.Invoke(steer.Node) ?? steer.Rest, pose.SteeringRotation);
        if (_spin is { } spin)
            spin.Node.Transform = Rotated(spin.Node, DeployPosedRest?.Invoke(spin.Node) ?? spin.Rest, pose.SpinRotation);
        if (_suspension is { } strut && !BrokenPoseHeld)
        {
            var rest = DeployPosedRest?.Invoke(strut.Node) ?? strut.Rest;
            // The strut moves along its local -Y by the compression in vessel metres. localPosition is in the strut parent's units,
            // which carry the part's rescale and the model's own scale, so convert along the direction of travel (the Unity head's
            // MetresPerLocalUnit): the length, in the world, of the parent's image of one local unit.
            // A strut the deploy clip slides compresses back along that stroke, never past its stowed end (docs/21 section 3.5);
            // otherwise along the model's -Y.
            var stroke = DeployStroke?.Invoke(strut.Node);
            var strokeModel = stroke is { } st ? new Vector3(st.X, st.Y, st.Z) : (Vector3?)null;
            // Plan 645: the model's rest pose is the extended one (compression 0), and compressing lifts the wheel into the hull, so the generic direction is model +Y
            // (it was -Y, which pushed the wheel out of the hull as the spring compressed: a braking buggy's front springs drew as extending, and every wheel sat 2 x compression too low).
            // Plan 840: with no deploy stroke the strut slides along its OWN +Y (the damper axis), expressed in its parent's frame by the strut's rest rotation. The LY-10's pivot is turned
            // -90 degrees about X inside a parent turned +90, so the parent's +Y is the horizontal and the strut moved sideways (never along the ground axis the check measures).
            var travelDirection = strokeModel is { } sm
                ? GodotFrames.ModelTranslationDelta(-sm.Normalized())
                : rest.Basis.Orthonormalized() * GodotFrames.ModelTranslationDelta(new Vector3(0, 1, 0));
            var parent = strut.Node.GetParentOrNull<Node3D>();
            var metresPerUnit = parent is null ? 1.0 : (parent.GlobalBasis * travelDirection).Length();
            if (metresPerUnit < 1e-6)
                metresPerUnit = 1.0;
            var travel = pose.SuspensionTravelMetres / metresPerUnit;
            if (strokeModel is { } stroked)
                travel = Math.Min(travel, stroked.Length());
            strut.Node.Transform = new Transform3D(rest.Basis, rest.Origin + travelDirection * travel);
        }
    }

    /// <summary>
    /// Plan 282: poses the control surface about its hinge from the part's own deflection (the sim's angle-of-attack sense) and the vessel's forward direction in the part's
    /// model frame; the shared rule signs it. Zero deflection is the rest pose.
    /// </summary>
    public void ApplySurface(double deflectionRadians, Periapsis.Sim.Math.Vec3 forwardPart)
    {
        if (_surface is not { } surface || _surfaceHinge is not { } hinge)
            return;
        if (SurfaceFault?.Invoke(surface.Node) == true)
            deflectionRadians = -deflectionRadians;
        var delta = PartPoseRules.ControlSurface(hinge, deflectionRadians, forwardPart);
        surface.Node.Transform = Rotated(surface.Node, surface.Rest, delta.Rotation);
    }

    private int _flipAxis = -1;
    private Node3D? _flipNode;

    /// <summary>
    /// Plan 638: the part's own axis its model is drawn negated along (a Radial twin, <see cref="RenderPartSnapshot.MirrorAxis"/>), or -1, and the node that carries the negation (the part's holder).
    /// Every rotation the sim asks of a node (steering, spin, gimbal, control surface) is worked out as if the part were not flipped; a rotation inside a negated holder turns the other way in the world
    /// (the mirror image of a left turn is a right turn), so it is given conjugated by the reflection the flip makes in the node's own frame (<see cref="Rotated"/>). The world then sees the rotation the
    /// unflipped part would have made: both wheels of a pair steer the same way and roll forward.
    /// </summary>
    public void SetFlip(int axis, Node3D? holder)
    {
        if (axis == _flipAxis && ReferenceEquals(holder, _flipNode))
            return;
        _flipAxis = axis;
        _flipNode = axis >= 0 ? holder : null;
        _gimbalPosed = false;
    }

    /// <summary>
    /// The rest transform with a model-space rotation delta composed after its rotation (the origin does not move). For a flipped part the delta is conjugated by D, the reflection (in the node's own
    /// frame) across the plane the part's flip makes in the world: <c>D R(u, a) D = R(D u, -a)</c> is the rotation the node's improper frame needs to show the world rotation the unflipped part gives.
    /// </summary>
    private Transform3D Rotated(Node3D node, Transform3D rest, Periapsis.Sim.Math.Quat delta)
    {
        var turn = GodotFrames.ModelRotationDelta(new Quaternion(delta.X, delta.Y, delta.Z, delta.W));
        return new(rest.Basis * UndoFlip(node, rest, turn), rest.Origin);
    }

    /// <summary>
    /// A rotation in a node's frame conjugated by the flip's reflection (<see cref="GodotFrames.FlipConjugate"/>), or unchanged for a part that is not flipped. The conjugation is its own inverse, so it
    /// both puts the unflipped part's rotation into the flipped node (<see cref="Rotated"/>) and reads it back out (the harness's model-axes readback of a node's turn).
    /// </summary>
    public Basis UndoFlip(Node3D node, Transform3D rest, Basis turn)
    {
        if (_flipAxis is >= 0 and <= 2 && _flipNode is { } holder && holder.IsInsideTree() && node.IsInsideTree())
        {
            // The flip axis as the holder's own basis carries it: the model's X, Y, Z are the holder's X, Z, Y (the import's frame).
            var column = _flipAxis switch { 0 => holder.GlobalBasis.Column0, 1 => holder.GlobalBasis.Column2, _ => holder.GlobalBasis.Column1 };
            if (column.LengthSquared() > 1e-12f)
            {
                return GodotFrames.FlipConjugate(turn, RestFrameUnder(node, holder) * rest.Basis, column.Normalized());
            }
        }
        return turn;
    }

    /// <summary>
    /// Plan 1734: the basis of a node's parent with every animated ancestor between it and the flipped <paramref name="holder"/> at its rest. A parent's
    /// animation (a steering hinge, a suspension strut, a spin) is a rotation on the left of the child's chain, so the child's world is
    /// <c>Op · F · rest</c>; the reflection that makes a child's turn the primary's must be taken in <c>F · rest</c>. Taken in the current frame
    /// (<c>Op · F · rest</c>) the reflection moves with the parent's steer, and the child's spin axle is conjugated about the wrong axis: it tilts
    /// out of the wheel's plane as it rolls, more the further it rolls, and the tilt goes when the steer is released. An unanimated chain gives the
    /// same basis either way.
    /// </summary>
    private Basis RestFrameUnder(Node3D node, Node3D holder)
    {
        var chain = new List<Node3D>();
        Node3D? ancestor = node.GetParentOrNull<Node3D>();
        while (ancestor is not null && !ReferenceEquals(ancestor, holder))
        {
            chain.Add(ancestor);
            ancestor = ancestor.GetParentOrNull<Node3D>();
        }
        if (ancestor is null)
            return node.GetParentOrNull<Node3D>()?.GlobalBasis ?? holder.GlobalBasis;
        var basis = holder.GlobalBasis;
        for (var k = chain.Count - 1; k >= 0; k--)
            basis *= RestOf(chain[k]).Basis;
        return basis;
    }

    /// <summary>Plan 1734: a node's transform at rest: a deploy's posed rest, the stored rest of an animated node of this part, or its own transform (never animated here).</summary>
    private Transform3D RestOf(Node3D node)
    {
        if (DeployPosedRest?.Invoke(node) is { } deployed)
            return deployed;
        foreach (var posed in new[] { _steering, _spin, _suspension, _surface })
            if (posed is { } p && ReferenceEquals(p.Node, node))
                return p.Rest;
        foreach (var gimbal in _gimbalNodes)
            if (ReferenceEquals(gimbal.Node, node))
                return gimbal.Rest;
        return node.Transform;
    }
}
