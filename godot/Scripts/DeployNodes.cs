// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;
using ModelClip = Periapsis.Data.Model.AnimationClip;
using SimQuat = Periapsis.Sim.Math.Quat;
using SimVec3 = Periapsis.Sim.Math.Vec3;

namespace Periapsis.GodotHead;

/// <summary>
/// The deploy animation of one part (plan 265): gear, solar panels, antennas, radiators, bays, ladders and drills. The clip is sampled
/// at the sim's deploy fraction on the shared evaluator (<see cref="ClipPose"/>, with the time mapping and the target resolution of
/// <see cref="ClipTargets"/>), so the pose is the Unity head's <c>DeployAnimationPresenter</c> pose; the result is model-space TRS,
/// which reaches the node through <see cref="GodotFrames.ModelNodeTransform"/>. Sun tracking turns the pivot about its own axis on
/// top of the clip pose (<see cref="SunTracking"/>), only while fully extended.
/// </summary>
public sealed class DeployNodes
{
    /// <summary>The pivot's local axis tracking turns about. Not in the data: [H], the same choice as the Unity head's default.</summary>
    public static readonly SimVec3 TrackingAxisLocal = SimVec3.UnitY;

    /// <summary>The pivot's local axis that should face the sun. Not in the data: [H], the same choice as the Unity head's default.</summary>
    public static readonly SimVec3 FacingAxisLocal = SimVec3.UnitZ;

    /// <summary>One node the clip drives.</summary>
    public sealed class Target
    {
        public required string Path { get; init; }
        public required Node3D Node { get; init; }
        /// <summary>The node's transform as the model stores it, as the model's own TRS.</summary>
        public required ClipTransformPose Rest { get; init; }
        /// <summary>The clip's pose for the current fraction (no tracking, no wheel offsets).</summary>
        public Transform3D Posed { get; set; }
        /// <summary>Clip position at the deployed end minus the stowed end, in the parent's model axes.</summary>
        public SimVec3 Stroke { get; set; }
    }

    private readonly ModelClip _clip;
    private readonly DeployAnimationSpec _spec;
    private readonly List<Target> _targets = new();
    private readonly Dictionary<Node3D, Target> _byNode = new();
    private readonly Node3D? _pivot;
    private Quaternion _pivotClipRotation = Quaternion.Identity;
    private Transform3D _pivotRest;
    private double _lastFraction = -1.0;
    private double _trackAngle;

    private DeployNodes(ModelClip clip, DeployAnimationSpec spec, Node3D? pivot, double defaultFraction)
    {
        _clip = clip;
        _spec = spec;
        _pivot = pivot;
        DefaultFraction = defaultFraction;
    }

    /// <summary>The fraction used when the sim carries none for the part.</summary>
    public double DefaultFraction { get; }

    public string ClipName => _clip.Name;
    public ModelClip Clip => _clip;
    public DeployAnimationSpec Spec => _spec;
    public IReadOnlyList<Target> Targets => _targets;
    public double LastFraction => _lastFraction;
    public Node3D? Pivot => _pivot;
    public bool TracksSun => _spec.TracksSun && _pivot is not null;
    public double TrackAngleRadians => _trackAngle;

    /// <summary>
    /// World direction the sim says this panel faces, including its tracking turn. When set the pivot turns to face it at once instead of
    /// seeking the sun, so the picture matches the electric charge the sim computes (the Unity head's <c>SimFacingWorld</c>).
    /// </summary>
    public Vector3? SimFacingWorld { get; set; }

    /// <summary>Resolves the clip's targets under a freshly built part. Null when the part has no deploy clip or no target resolves.</summary>
    /// <param name="clone">The part model's clone node (the first child of the part holder).</param>
    public static DeployNodes? Capture(Node3D clone, PartDefinition definition, ModelExtract? model, double defaultFraction)
    {
        if (model is null || !DeployAnimationData.TryParse(definition, out var parsed) || parsed is not { } spec)
            return null;

        ModelClip? clip = null;
        ModelAnimation? owner = null;
        foreach (var animation in model.Animations)
        {
            clip = animation.FindClip(spec.ClipName);
            if (clip is not null)
            {
                owner = animation;
                break;
            }
        }
        if (clip is null || owner is null)
            return null;

        var tree = new GodotClipTree();
        var anchor = !string.IsNullOrEmpty(spec.AnchorTransformName)
            ? ClipTargets.FindDeep(tree, clone, spec.AnchorTransformName)
            : ClipTargets.ResolveOwner(tree, clone, owner.OwnerPath);
        if (anchor is null)
            return null;

        string? pivotName = null;
        if (spec.TracksSun)
            pivotName = !string.IsNullOrEmpty(spec.PivotName) ? spec.PivotName : "sunPivot";
        var deploy = new DeployNodes(clip, spec, pivotName is null ? null : ClipTargets.FindDeep(tree, clone, pivotName), defaultFraction);

        var paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var curve in clip.Curves)
        {
            if (curve.Kind == AnimationCurveKind.Transform && curve.Keys.Count > 0)
                paths.Add(curve.TargetPath);
        }
        foreach (var path in paths)
        {
            var node = ClipTargets.ResolveCurveTarget(tree, clone, anchor, path);
            if (node is null || deploy._byNode.ContainsKey(node))
                continue;
            var (position, rotation, scale) = GodotFrames.ToModelTrs(node.Transform);
            var target = new Target { Path = path, Node = node, Rest = ToPose(position, rotation, scale), Posed = node.Transform };
            deploy._targets.Add(target);
            deploy._byNode[node] = target;
        }
        if (deploy._targets.Count == 0)
            return null;
        deploy.MeasureStrokes();

        if (deploy._pivot is { } pivot)
        {
            deploy._pivotRest = pivot.Transform;
            deploy._pivotClipRotation = GodotFrames.ToModelTrs(pivot.Transform).Rotation;
        }
        return deploy;
    }

    private static ClipTransformPose ToPose(Vector3 position, Quaternion rotation, Vector3 scale) =>
        new(new SimVec3(position.X, position.Y, position.Z), new SimQuat(rotation.X, rotation.Y, rotation.Z, rotation.W), new SimVec3(scale.X, scale.Y, scale.Z));

    private Dictionary<string, ClipTransformPose> RestPoses() => _targets.ToDictionary(t => t.Path, t => t.Rest, StringComparer.Ordinal);

    private void MeasureStrokes()
    {
        var rest = RestPoses();
        var start = ClipPose.SampleAll(_clip, 0.0, rest, out _);
        var end = ClipPose.SampleAll(_clip, _clip.Duration, rest, out _);
        foreach (var target in _targets)
        {
            if (start.TryGetValue(target.Path, out var a) && end.TryGetValue(target.Path, out var b))
                target.Stroke = ClipTargets.Stroke(a.Position, b.Position, _spec.DeployedPosition);
        }
    }

    /// <summary>The clip-posed transform of <paramref name="node"/> when the clip drives it (wheels compose their offsets onto it), else null.</summary>
    public Transform3D? PosedRest(Node3D node) =>
        _lastFraction >= 0 && _byNode.TryGetValue(node, out var target) ? target.Posed : null;

    /// <summary>The deploy stroke of <paramref name="node"/> in its parent's model axes, when the clip slides it at least 1 cm.</summary>
    public SimVec3? StrokeOf(Node3D node) =>
        _byNode.TryGetValue(node, out var target) && target.Stroke.SqrMagnitude > 1e-4 ? target.Stroke : null;

    /// <summary>The clip time of a deploy fraction (the shared mapping).</summary>
    public double ClipTimeFor(double fraction) => ClipTargets.ClipTime(_spec.DeployedPosition, fraction, _clip.Duration);

    /// <summary>
    /// Poses the part for this frame: the clip sample at the sim's fraction (<paramref name="deployFraction"/>, null for the launch default),
    /// then sun tracking. Call before the wheel offsets, which compose onto <see cref="PosedRest"/>.
    /// </summary>
    /// <param name="sunWorld">Direction to the sun in the Godot world, if known.</param>
    /// <param name="deltaSeconds">Frame time, for the tracking rate.</param>
    public void Apply(double? deployFraction, Vector3? sunWorld, double deltaSeconds)
    {
        var fraction = Math.Clamp(deployFraction ?? DefaultFraction, 0.0, 1.0);
        if (Math.Abs(fraction - _lastFraction) >= 1e-9)
        {
            _lastFraction = fraction;
            SampleClip(fraction);
        }
        if (TracksSun)
            ApplyTracking(fraction, sunWorld, deltaSeconds);
    }

    private void SampleClip(double fraction)
    {
        var sampled = ClipPose.SampleAll(_clip, ClipTimeFor(fraction), RestPoses(), out _);
        foreach (var target in _targets)
        {
            if (!sampled.TryGetValue(target.Path, out var pose))
                continue;
            target.Posed = GodotFrames.ModelNodeTransform(
                new Vector3(pose.Position.X, pose.Position.Y, pose.Position.Z),
                new Quaternion(pose.Rotation.X, pose.Rotation.Y, pose.Rotation.Z, pose.Rotation.W),
                new Vector3(pose.Scale.X, pose.Scale.Y, pose.Scale.Z));
            target.Node.Transform = target.Posed;
        }
        if (_pivot is { } pivot)
        {
            if (_byNode.TryGetValue(pivot, out var driven))
                _pivotRest = driven.Posed;
            _pivotClipRotation = GodotFrames.ToModelTrs(_pivotRest).Rotation;
            // The clip just rewrote the pivot, if it drives it; put the tracking turn back on top.
            if (_trackAngle != 0.0)
                pivot.Transform = Turned(_trackAngle);
        }
    }

    private void ApplyTracking(double fraction, Vector3? sunWorld, double deltaSeconds)
    {
        if (_lastFraction < 0 || _pivot is not { } pivot)
            return;
        var extended = fraction >= 1.0 - 1e-9;
        var target = 0.0;
        var sun = SimFacingWorld ?? sunWorld;
        if (extended && sun is { } direction && direction.LengthSquared() > 1e-12)
        {
            var angle = SunTracking.TargetAngle(SunInParentModelAxes(pivot, direction), ToSim(_pivotClipRotation), TrackingAxisLocal, FacingAxisLocal);
            if (angle.HasValue)
                target = angle.Value;
        }
        TargetAngleRadians = target;
        var rate = SimFacingWorld.HasValue
            ? double.MaxValue
            : (_spec.TrackingSpeed > 0 ? _spec.TrackingSpeed : SunTracking.DefaultPanelTrackingRate) * TrackingRateScale;
        if (Math.Abs(SunTracking.WrapPi(target - _trackAngle)) < 1e-6 && Math.Abs(_trackAngle - target) < 1e-12)
            return;
        _trackAngle = SunTracking.StepToward(_trackAngle, target, rate * deltaSeconds);
        pivot.Transform = Turned(_trackAngle);
    }

    /// <summary>Harness: turns the pivot away from where it tracks by <paramref name="radians"/>, so the tracking has something to undo.</summary>
    public void DisturbTracking(double radians)
    {
        if (_pivot is not { } pivot)
            return;
        _trackAngle = SunTracking.WrapPi(_trackAngle + radians);
        pivot.Transform = Turned(_trackAngle);
    }

    /// <summary>The angle tracking is turning toward (radians), for the harness.</summary>
    public double TargetAngleRadians { get; private set; }

    /// <summary>Harness switch: scales the tracking rate so a screenshot settles quickly. 1 is normal.</summary>
    public static double TrackingRateScale { get; set; } = 1.0;

    /// <summary>The pivot's transform with a tracking turn of <paramref name="angle"/> about the tracking axis on top of the clip pose.</summary>
    private Transform3D Turned(double angle)
    {
        var axis = TrackingAxisLocal;
        var delta = new Quaternion(new Vector3(axis.X, axis.Y, axis.Z).Normalized(), angle);
        return new Transform3D(_pivotRest.Basis * GodotFrames.ModelRotationDelta(delta), _pivotRest.Origin);
    }

    /// <summary>
    /// A world direction in the Godot world as the pivot's parent sees it in the model's own axes (rotation only, like the Unity head's
    /// <c>parent.rotation</c>): the rotation of every ancestor down from the part holder is composed from the local rotations, the holder
    /// carries the part's pose in the Godot world, and the part's own axes are read back through the import map.
    /// </summary>
    private static SimVec3 SunInParentModelAxes(Node3D pivot, Vector3 worldDirection)
    {
        var chain = Basis.Identity;
        Node3D? node = pivot.GetParentOrNull<Node3D>();
        Node3D? holder = null;
        while (node is not null)
        {
            // The part holder is the first ancestor that is not a model object: its parent is the vessel root.
            if (!node.HasMeta(ModelBuilder.ModelNodeNameMeta))
            {
                holder = node;
                break;
            }
            chain = node.Transform.Basis.Orthonormalized() * chain;
            node = node.GetParentOrNull<Node3D>();
        }
        var holderRotation = (holder ?? pivot).GlobalTransform.Basis.Orthonormalized();
        var inParentGodot = chain.Inverse() * (holderRotation.Inverse() * worldDirection.Normalized());
        var model = GodotFrames.ToModelVector(inParentGodot);
        return new SimVec3(model.X, model.Y, model.Z);
    }

    private static SimQuat ToSim(Quaternion q) => new(q.X, q.Y, q.Z, q.W);

    /// <summary>
    /// Direction the pivot's facing axis points in the Godot world, for the harness (the model axis through the import map and the
    /// pivot's world rotation).
    /// </summary>
    public Vector3? FacingWorld()
    {
        if (_pivot is not { } pivot)
            return null;
        var local = GodotFrames.ModelTranslationDelta(new Vector3(FacingAxisLocal.X, FacingAxisLocal.Y, FacingAxisLocal.Z));
        return (pivot.GlobalTransform.Basis.Orthonormalized() * local).Normalized();
    }

    /// <summary>The pivot's tracking axis in the Godot world, for the harness.</summary>
    public Vector3? PivotAxisWorld()
    {
        if (_pivot is not { } pivot)
            return null;
        var local = GodotFrames.ModelTranslationDelta(new Vector3(TrackingAxisLocal.X, TrackingAxisLocal.Y, TrackingAxisLocal.Z));
        return (pivot.GlobalTransform.Basis.Orthonormalized() * local).Normalized();
    }
}
