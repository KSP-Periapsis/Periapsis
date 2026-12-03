// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using ModelClip = Periapsis.Data.Model.AnimationClip;
using SimQuat = Periapsis.Sim.Math.Quat;
using SimVec3 = Periapsis.Sim.Math.Vec3;

namespace Periapsis.GodotHead;

/// <summary>
/// One parachute part's cap and canopy (plan 265, the Unity head's <c>ChuteCanopyPresenter</c>). Visibility and clip choice come from
/// <see cref="ChuteCanopyPose"/>, the canopy's scale is the model's own deploy clip sampled on the shared evaluator, and the open
/// canopy trails along the surface-relative airflow (the smoothing is <see cref="ChuteCanopyPose.TrailDirection"/>).
/// </summary>
public sealed class ChuteNodes
{
    private readonly Node3D? _cap;
    private readonly Node3D _canopy;
    private readonly string _canopyName;
    private readonly ModelClip? _semi;
    private readonly ModelClip? _full;
    private readonly Transform3D _canopyRest;
    private readonly (Vector3 Position, Quaternion Rotation, Vector3 Scale) _canopyRestTrs;
    private SimVec3? _trail;
    private bool? _capShown;
    private bool? _canopyShown;
    private bool _atRest;
    // Plan 2169: the last skinned-canopy pose written (the clip, its fraction and the canopy object's own local transform), so an unchanged one is not sampled and written again.
    private ModelClip? _sampledClip;
    private double _sampledFraction;
    private Transform3D _sampledLocal;

    private ChuteNodes(Node3D canopy, Node3D? cap, string canopyName, ModelClip? semi, ModelClip? full)
    {
        _canopy = canopy;
        _cap = cap;
        _canopyName = canopyName;
        _semi = semi;
        _full = full;
        _canopyRest = canopy.Transform;
        _canopyRestTrs = GodotFrames.ToModelTrs(canopy.Transform);
    }

    public Node3D Canopy => _canopy;

    /// <summary>How many shroud lines are drawn as pixel-wide ribbons (plan 766, <see cref="ChuteCords"/>); 0 when the canopy has none or the diagnostic switch is off.</summary>
    public int CordRibbons { get; private init; }
    public Node3D? Cap => _cap;
    public ModelClip? SemiClip => _semi;
    public ModelClip? FullClip => _full;
    public string CanopyName => _canopyName;

    /// <summary>The canopy's scale as the model stores it, in the model's own axes.</summary>
    public Vector3 CanopyRestScale => _canopyRestTrs.Scale;

    /// <summary>The scale the canopy shows now, read back into the model's own axes (for the harness).</summary>
    public Vector3 CanopyScaleNow => GodotFrames.ToModelTrs(_canopy.Transform).Scale;

    /// <summary>The direction the canopy trails now (Godot world), or null before the first usable airflow.</summary>
    public Vector3? TrailWorld => _trail is { } t ? new Vector3(t.X, t.Y, t.Z) : null;

    /// <summary>Resolves the chute's nodes under a freshly built part, or null when the model has no node the module names as its canopy.</summary>
    public static ChuteNodes? Capture(Node3D clone, PartDefinition definition, ModelExtract? model)
    {
        if (!ParachuteData.TryParseVisual(definition, out var spec))
            return null;
        var canopy = GodotClipTree.Find(clone, spec.CanopyName);
        if (canopy is null)
            return null;
        // Plan 766: the shroud lines are quads far thinner than a pixel; they are drawn as ribbons the shader keeps a pixel and a half wide, so antialiasing covers them.
        var cords = ChuteCords.Apply(canopy);
        ModelClip? semi = null, full = null;
        string? semiOwner = null, fullOwner = null;
        if (model is not null)
        {
            foreach (var animation in model.Animations)
            {
                if (semi is null && animation.FindClip(spec.SemiDeployedAnimation) is { } s)
                {
                    semi = s;
                    semiOwner = animation.OwnerPath;
                }
                if (full is null && animation.FindClip(spec.FullyDeployedAnimation) is { } f)
                {
                    full = f;
                    fullOwner = animation.OwnerPath;
                }
            }
        }
        var chute = new ChuteNodes(canopy, GodotClipTree.Find(clone, spec.CapName), spec.CanopyName, semi, full) { CordRibbons = cords };
        // Plan 1472: a skinned canopy (the ReStock chutes) is deployed by its bones, which the clips move, turn and scale (position, rotation and scale curves under the canopy's root bone),
        // not by the one scale of the canopy object the stock clips animate. Every object a curve of either clip names, found in this model, is posed from the clip; the clips of the
        // pack's other chutes share the file and name bones this model does not have, which resolve to nothing.
        var tree = new GodotClipTree();
        foreach (var (clip, ownerPath) in new[] { (semi, semiOwner), (full, fullOwner) })
        {
            if (clip is null)
                continue;
            var anchor = ClipTargets.ResolveOwner(tree, clone, ownerPath);
            foreach (var curve in clip.Curves)
            {
                if (curve.Kind != AnimationCurveKind.Transform || curve.Keys.Count == 0 || chute._bonePaths.Contains(curve.TargetPath))
                    continue;
                if (ClipTargets.ResolveCurveTarget(tree, clone, anchor, curve.TargetPath) is not { } node)
                    continue;
                chute._bonePaths.Add(curve.TargetPath);
                var (position, rotation, scale) = GodotFrames.ToModelTrs(node.Transform);
                var rest = new ClipTransformPose(new SimVec3(position.X, position.Y, position.Z), new SimQuat(rotation.X, rotation.Y, rotation.Z, rotation.W), new SimVec3(scale.X, scale.Y, scale.Z));
                chute._bones.Add((curve.TargetPath, node, node.Transform, rest));
            }
        }
        if (!chute._bones.Exists(b => b.Node != canopy))
            chute._bones.Clear(); // the stock chutes (the canopy object's scale alone) keep the single-object scale path
        foreach (var bone in chute._bones)
            chute._boneRests[bone.Path] = bone.RestPose;
        return chute;
    }

    private readonly HashSet<string> _bonePaths = new(System.StringComparer.Ordinal);
    private readonly List<(string Path, Node3D Node, Transform3D RestTransform, ClipTransformPose RestPose)> _bones = new();
    private readonly Dictionary<string, ClipTransformPose> _boneRests = new(System.StringComparer.Ordinal);

    /// <summary>How many objects the deploy clips pose besides the canopy's own scale (the harness reads it; 0 for the stock chutes).</summary>
    public int BoneCount => _bones.Count;

    /// <summary>Poses the chute for this frame.</summary>
    /// <param name="state">The part's chute state; null reads as packed.</param>
    /// <param name="airflowWorld">Unit direction the air moves past the vessel, Godot world, or null.</param>
    /// <param name="airspeed">Surface-relative airspeed, m/s.</param>
    /// <param name="deltaSeconds">Frame time for the smoothing.</param>
    public void Apply(ParachuteState? state, Vector3? airflowWorld, double airspeed, double deltaSeconds)
    {
        var pose = ChuteCanopyPose.From(state ?? default);
        // Plan 618: a packed chute (most of the 95 of the benchmark craft, every frame) wrote the same visibility twice and the rest transform again, and every write of a node notifies
        // the nodes under it; only a change is written now.
        if (_cap is not null && _capShown != pose.CapVisible)
        {
            _cap.Visible = pose.CapVisible;
            _capShown = pose.CapVisible;
        }
        if (_canopyShown != pose.CanopyVisible)
        {
            _canopy.Visible = pose.CanopyVisible;
            _canopyShown = pose.CanopyVisible;
        }

        if (!pose.CanopyVisible)
        {
            if (!_atRest)
            {
                _sampledClip = null; // the bones go back to rest: the next open canopy samples again
                _canopy.Transform = _canopyRest;
                foreach (var bone in _bones)
                    bone.Node.Transform = bone.RestTransform;
                _atRest = true;
            }
            _trail = null;
            return;
        }
        _atRest = false;

        var scale = _canopyRestTrs.Scale;
        var clip = pose.Clip == ChuteCanopyClip.Semi ? _semi : _full;
        var local = GodotFrames.ModelNodeTransform(_canopyRestTrs.Position, _canopyRestTrs.Rotation, scale);
        if (clip is not null && _bones.Count > 0)
        {
            // Plan 1472: the skinned canopy's bones, all from the clip (the canopy's own object keeps the trail turn on top, below).
            // Plan 2169: the clip's pose is a function of the clip and its fraction alone, and an open canopy holds its fraction (a deployed one for minutes): the sampling (a dictionary of every bone,
            // 59 KiB a frame on the ReStock chute) and the writes of the bones run when the clip or the fraction changed, not every frame.
            var fraction = System.Math.Clamp(pose.ClipFraction, 0.0, 1.0);
            if (ReferenceEquals(clip, _sampledClip) && System.Math.Abs(fraction - _sampledFraction) < 1e-12)
                local = _sampledLocal;
            else
            {
                var sampled = ClipPose.SampleAll(clip, clip.Duration * fraction, _boneRests, out _);
                foreach (var bone in _bones)
                {
                    if (!sampled.TryGetValue(bone.Path, out var p))
                        continue;
                    var transform = GodotFrames.ModelNodeTransform(new Vector3(p.Position.X, p.Position.Y, p.Position.Z),
                        new Quaternion(p.Rotation.X, p.Rotation.Y, p.Rotation.Z, p.Rotation.W), new Vector3(p.Scale.X, p.Scale.Y, p.Scale.Z));
                    if (bone.Node == _canopy)
                        local = transform;
                    else
                        bone.Node.Transform = transform;
                }
                _sampledClip = clip;
                _sampledFraction = fraction;
                _sampledLocal = local;
            }
        }
        else if (clip is not null)
        {
            var sampled = ChuteCanopyPose.SampleScale(clip, _canopyName, pose.ClipFraction, (scale.X, scale.Y, scale.Z));
            scale = new Vector3(sampled.X, sampled.Y, sampled.Z);
            local = GodotFrames.ModelNodeTransform(_canopyRestTrs.Position, _canopyRestTrs.Rotation, scale);
        }
        _canopy.Transform = Trailed(local, airflowWorld, airspeed, deltaSeconds);
    }

    /// <summary>
    /// Turns the canopy so its long axis (model +Z: the axis the deploy clips stretch) points downstream along the airflow. The
    /// turn is applied in the world on top of the rest rotation, like the Unity head. <c>invertCanopy</c> is not applied, its
    /// meaning is unestablished ([H]).
    /// </summary>
    private Transform3D Trailed(Transform3D local, Vector3? airflowWorld, double airspeed, double deltaSeconds)
    {
        _trail = ChuteCanopyPose.TrailDirection(
            _trail, airflowWorld is { } flow ? new SimVec3(flow.X, flow.Y, flow.Z) : null, airspeed, deltaSeconds);
        if (_trail is not { } trail)
            return local;

        var parent = _canopy.GetParentOrNull<Node3D>();
        var parentRotation = parent is null ? Basis.Identity : parent.GlobalTransform.Basis.Orthonormalized();
        var restLocalRotation = _canopyRest.Basis.Orthonormalized();
        var restWorld = parentRotation * restLocalRotation;
        var restAxis = restWorld * GodotFrames.ModelTranslationDelta(new Vector3(0, 0, 1));
        var turn = new Quaternion(restAxis.Normalized(), new Vector3(trail.X, trail.Y, trail.Z).Normalized());
        var newLocalRotation = parentRotation.Inverse() * new Basis(turn) * restWorld;
        // The scale part of the local basis (local = rotation * scale) stays as the clip gave it.
        var scalePart = restLocalRotation.Inverse() * local.Basis;
        return new Transform3D(newLocalRotation * scalePart, local.Origin);
    }
}
