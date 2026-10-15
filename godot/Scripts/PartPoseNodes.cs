// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The animated transforms of one part (plan 264): gimbal nozzles, and a wheel's steering hinge, spin axle and suspension strut.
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
    private Posed? _steering, _spin, _suspension;

    /// <summary>Gimbal nodes of the part, in the order of the part definition's gimbal modules.</summary>
    public IReadOnlyList<Posed> GimbalNodes => _gimbalNodes;

    public Posed? Steering => _steering;
    public Posed? Spin => _spin;
    public Posed? Suspension => _suspension;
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
    public static PartPoseNodes? Capture(Node3D holder, PartDefinition definition)
    {
        var hasGimbal = EnginePartData.TryParseGimbal(definition, out var gimbals);
        var hasWheel = WheelPartData.TryParseWheel(definition, out var wheel);
        if (!hasGimbal && !hasWheel)
            return null;

        var poses = new PartPoseNodes(hasGimbal ? gimbals : null, hasWheel ? wheel : null);
        if (hasGimbal)
        {
            foreach (var spec in gimbals)
            {
                if (poses.Find(holder, spec.GimbalTransformName) is { } posed)
                    poses._gimbalNodes.Add(posed);
            }
        }
        if (hasWheel)
        {
            poses._steering = poses.Find(holder, wheel.SteeringTransformName);
            poses._spin = poses.Find(holder, wheel.WheelName);
            poses._suspension = poses.Find(holder, wheel.SuspensionTransformName);
        }
        return poses._gimbalNodes.Count > 0 || poses._steering is not null || poses._spin is not null || poses._suspension is not null
            ? poses
            : null;
    }

    private Posed? Find(Node3D holder, string? name)
    {
        if (string.IsNullOrEmpty(name))
            return null;
        return holder.FindChild(name, true, false) is Node3D node ? new Posed(name, node, node.Transform) : null;
    }

    /// <summary>Poses the gimbal nozzles from the vessel-wide deflection (zero for a part that is not burning).</summary>
    public void ApplyGimbal(double pitchRadians, double yawRadians)
    {
        if (_gimbals is null)
            return;
        var deltas = PartPoseRules.Gimbal(_gimbals, pitchRadians, yawRadians);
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

    /// <summary>The rest transform with a model-space rotation delta composed after its rotation (the origin does not move).</summary>
    private static Transform3D Rotated(Transform3D rest, Periapsis.Sim.Math.Quat delta) =>
        new(rest.Basis * GodotFrames.ModelRotationDelta(new Quaternion(delta.X, delta.Y, delta.Z, delta.W)), rest.Origin);
}
