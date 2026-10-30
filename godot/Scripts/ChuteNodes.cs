// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using ModelClip = Periapsis.Data.Model.AnimationClip;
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
        if (model is not null)
        {
            foreach (var animation in model.Animations)
            {
                semi ??= animation.FindClip(spec.SemiDeployedAnimation);
                full ??= animation.FindClip(spec.FullyDeployedAnimation);
            }
        }
        return new ChuteNodes(canopy, GodotClipTree.Find(clone, spec.CapName), spec.CanopyName, semi, full) { CordRibbons = cords };
    }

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
                _canopy.Transform = _canopyRest;
                _atRest = true;
            }
            _trail = null;
            return;
        }
        _atRest = false;

        var scale = _canopyRestTrs.Scale;
        var clip = pose.Clip == ChuteCanopyClip.Semi ? _semi : _full;
        if (clip is not null)
        {
            var sampled = ChuteCanopyPose.SampleScale(clip, _canopyName, pose.ClipFraction, (scale.X, scale.Y, scale.Z));
            scale = new Vector3(sampled.X, sampled.Y, sampled.Z);
        }
        var local = GodotFrames.ModelNodeTransform(_canopyRestTrs.Position, _canopyRestTrs.Rotation, scale);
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
