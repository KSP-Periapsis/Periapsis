// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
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
    public readonly record struct Posed(string ModelName, Node3D Node, Transform3D Rest);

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
        if (!hasGimbal && !hasWheel && !hasSurface)
            return null;

        var poses = new PartPoseNodes(hasGimbal ? gimbals : null, hasWheel ? wheel : null);
        if (hasGimbal)
        {
            foreach (var spec in gimbals)
            {
                if (poses.Find(holder, spec.GimbalTransformName) is { } posed)
                {
                    poses._gimbalNodes.Add(posed);
                    if (model is not null && ModelFrames.TryPartToNode(model, spec.GimbalTransformName, out var toNode))
                        poses._gimbalPartToNode[spec.GimbalTransformName] = toNode;
                }
            }
        }
        if (hasWheel)
        {
            poses._steering = poses.Find(holder, wheel.SteeringTransformName);
            poses._spin = poses.Find(holder, wheel.WheelName);
            poses._suspension = poses.Find(holder, wheel.SuspensionTransformName);
        }
        if (hasSurface && LiftingSurfaceData.TryReadEntry(definition, out var surfaceEntry) && ControlSurfaceHinges.TryResolve(surfaceEntry, model!, out var hinge)
            && poses.Find(holder, hinge.TransformName) is { } surfaceNode)
        {
            poses._surface = surfaceNode;
            poses._surfaceHinge = hinge;
        }
        return poses._gimbalNodes.Count > 0 || poses._steering is not null || poses._spin is not null || poses._suspension is not null || poses._surface is not null
            ? poses
            : null;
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
                if (posed.ModelName == delta.TransformName)
                    posed.Node.Transform = Rotated(posed.Rest, delta.Rotation);
            }
        }
    }

    /// <summary>Poses the wheel from this part's own steering and spin angles and suspension compression.</summary>
    public void ApplyWheel(double steeringRadians, double spinRadians, double compressionMetres)
    {
        if (_wheel is null)
            return;
        var pose = PartPoseRules.Wheel(_wheel, steeringRadians, spinRadians, compressionMetres);
        if (_steering is { } steer)
            steer.Node.Transform = Rotated(DeployPosedRest?.Invoke(steer.Node) ?? steer.Rest, pose.SteeringRotation);
        if (_spin is { } spin)
            spin.Node.Transform = Rotated(DeployPosedRest?.Invoke(spin.Node) ?? spin.Rest, pose.SpinRotation);
        if (_suspension is { } strut)
        {
            var rest = DeployPosedRest?.Invoke(strut.Node) ?? strut.Rest;
            // The strut moves along its local -Y by the compression in vessel metres. localPosition is in the strut parent's units,
            // which carry the part's rescale and the model's own scale, so convert along the direction of travel (the Unity head's
            // MetresPerLocalUnit): the length, in the world, of the parent's image of one local unit.
            // A strut the deploy clip slides compresses back along that stroke, never past its stowed end (docs/21 section 3.5);
            // otherwise along the model's -Y.
            var stroke = DeployStroke?.Invoke(strut.Node);
            var strokeModel = stroke is { } st ? new Vector3(st.X, st.Y, st.Z) : (Vector3?)null;
            var travelDirection = GodotFrames.ModelTranslationDelta(strokeModel is { } sm ? -sm.Normalized() : new Vector3(0, -1, 0));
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
        surface.Node.Transform = Rotated(surface.Rest, delta.Rotation);
    }

    /// <summary>The rest transform with a model-space rotation delta composed after its rotation (the origin does not move).</summary>
    private static Transform3D Rotated(Transform3D rest, Periapsis.Sim.Math.Quat delta) =>
        new(rest.Basis * GodotFrames.ModelRotationDelta(new Quaternion(delta.X, delta.Y, delta.Z, delta.W)), rest.Origin);
}
