// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Parts;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.GodotHead;

/// <summary>
/// The offset gizmo of the vessel editor (plan 276), the counterpart of the Unity <c>EditorOffsetGizmo</c>: with the Move tool a selected part shows three arrows (red X, green Y, blue
/// back Z, along the part's own axes, or the assembly's when the local/absolute toggle is off, plan 1433), with Rotate three rings (likewise). A left press on a handle starts a drag; the part follows the cursor until the button is released
/// (Escape cancels it). This class owns only the handles, the pick and the input: every rule is the shared <see cref="EditorGizmoDrag"/> / <see cref="EditorGizmoRules"/> (axis projection, ring angle and its
/// snap, the pivot, the offset clamp, the symmetry set following), which work in the assembly frame, so the cursor ray and the camera's axes are converted through <see cref="EditorFrames"/> first.
/// <para>The handle cluster sits beside the part, not on it: pushed past the part's box along the diagonal away from it, so no arrow starts inside the stack. It is drawn unshaded over everything, in the
/// kit's axis colours, at a size that follows the camera's distance.</para>
/// </summary>
public sealed partial class EditorGizmo : Node3D
{
    private readonly EditorScene _scene;
    private readonly Func<EditorAssemblyDraft> _draft;
    private readonly MeshRayCast _rays = new();
    private readonly Node3D[] _arrows = new Node3D[3];
    private readonly Node3D[] _rings = new Node3D[3];

    private string? _selected;
    private EditorGizmoDrag? _drag;
    private Vector2 _cursor;

    public EditorGizmo(EditorScene scene, Func<EditorAssemblyDraft> draft)
    {
        _scene = scene;
        _draft = draft;
        Name = "Gizmo";
        var colours = new[] { UiTheme.GizmoX, UiTheme.GizmoY, UiTheme.GizmoZ };
        var names = new[] { "X", "Y", "Z" };
        for (var i = 0; i < 3; i++)
        {
            _arrows[i] = BuildArrow("Move" + names[i], colours[i]);
            _rings[i] = BuildRing("Rot" + names[i], colours[i]);
            AddChild(_arrows[i]);
            AddChild(_rings[i]);
        }
        HideAll();
    }

    /// <summary>The selected part's entry id, or null.</summary>
    public string? Selected => _selected;

    /// <summary>True while a handle is being dragged.</summary>
    public bool Dragging => _drag is not null;

    /// <summary>The drag in progress, or null (the harness reads its amount).</summary>
    public EditorGizmoDrag? Drag => _drag;

    /// <summary>False while a window has the keyboard and the mouse: no handle can be picked.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Raised after a drag (or its cancel) changed the draft's poses.</summary>
    public event Action? Changed;

    /// <summary>The handle nodes by name (the harness projects them to the screen): MoveX, MoveY, MoveZ, RotX, RotY, RotZ.</summary>
    public Node3D Handle(bool rotate, int axis) => rotate ? _rings[axis] : _arrows[axis];

    /// <summary>True when the handle of the current tool is drawn.</summary>
    public bool HandlesVisible => Visible && (_arrows[0].Visible || _rings[0].Visible);

    // ---- selection --------------------------------------------------------------------------------------------------------------

    /// <summary>Selects a part of the draft: its handles are drawn beside it while the Move or Rotate tool is on.</summary>
    public void Select(string entryId)
    {
        CancelDrag();
        _selected = entryId;
        Follow();
    }

    /// <summary>Clears the selection and any drag.</summary>
    public void ClearSelection()
    {
        CancelDrag();
        _selected = null;
        HideAll();
    }

    // ---- the pick and the drag --------------------------------------------------------------------------------------------------

    /// <summary>
    /// A left press at a cursor position (viewport pixels): when it lands on a handle of the tool in use, begins the drag and returns true. The press is the ray at the grab; the part then follows the
    /// cursor ray until <see cref="End"/>.
    /// </summary>
    public bool TryBegin(Vector2 cursor)
    {
        _cursor = cursor;
        var draft = _draft();
        if (!Enabled || _selected is null || draft.HangarTool is EditorHangarTool.Place or EditorHangarTool.ReRoot || !HandlesVisible)
            return false;
        var rotate = draft.HangarTool == EditorHangarTool.Rotate;
        var camera = _scene.Camera;
        var origin = camera.ProjectRayOrigin(cursor);
        var direction = camera.ProjectRayNormal(cursor);
        var handles = rotate ? _rings : _arrows;
        var meshes = new List<MeshInstance3D>();
        foreach (var handle in handles)
            meshes.AddRange(EditorPartModels.Meshes(handle));
        if (!_rays.TryCast(meshes, origin, direction, out _, out var hit, out _) || hit is null)
            return false;
        var axis = Array.IndexOf(handles, hit.GetParent());
        return axis >= 0 && BeginDrag(rotate, axis, cursor);
    }

    /// <summary>Begins a drag on a handle's axis with the cursor at a position (the pick's second half; the harness may call it with a given axis).</summary>
    public bool BeginDrag(bool rotate, int axis, Vector2 cursor)
    {
        if (_selected is null)
            return false;
        _cursor = cursor;
        var draft = _draft();
        if (!draft.TryGetEntry(_selected, out var entry))
            return false;
        var (origin, direction, forward, right) = Rays(cursor);
        Vec3? pivotNode = rotate ? PivotNodeLocal(entry) : null;
        _drag = EditorGizmoDrag.Begin(draft, _selected, rotate, axis, origin, direction, forward, right, pivotNode, draft.GizmoLocalAxes);
        return _drag is not null;
    }

    /// <summary>The cursor moved while a drag is on: the part follows (the shared rule, then every holder is posed again).</summary>
    public void Move(Vector2 cursor)
    {
        _cursor = cursor;
        if (_drag is null)
            return;
        using var whole = Periapsis.Sim.Diagnostics.FrameProfiler.Begin("ed.gizmo-move"); // plan 2076
        var (origin, direction, forward, right) = Rays(cursor);
        using (Periapsis.Sim.Diagnostics.FrameProfiler.Begin("ed.gizmo-drag-update"))
            _drag.Update(origin, direction, forward, right, _draft().SurfaceSnap);
        using (Periapsis.Sim.Diagnostics.FrameProfiler.Begin("ed.gizmo-poses"))
            _scene.RefreshPoses(_draft());
        using (Periapsis.Sim.Diagnostics.FrameProfiler.Begin("ed.gizmo-follow"))
            Follow();
        using (Periapsis.Sim.Diagnostics.FrameProfiler.Begin("ed.gizmo-changed"))
            Changed?.Invoke();
    }

    /// <summary>The button was released: the drag ends and the poses stay.</summary>
    public void End() => _drag = null;

    /// <summary>Escape during a drag: every pose goes back to what it was at the press.</summary>
    public void CancelDrag()
    {
        if (_drag is null)
            return;
        _drag.Cancel();
        _drag = null;
        _scene.RefreshPoses(_draft());
        Changed?.Invoke();
    }

    /// <summary>The cursor ray and the camera's forward and right in the assembly frame.</summary>
    private (Vec3 Origin, Vec3 Direction, Vec3 Forward, Vec3 Right) Rays(Vector2 cursor)
    {
        var camera = _scene.Camera;
        var frames = _scene.Frames;
        return (
            frames.ToAssembly(camera.ProjectRayOrigin(cursor)),
            frames.DirectionToAssembly(camera.ProjectRayNormal(cursor)).Normalized,
            frames.DirectionToAssembly(-camera.GlobalBasis.Z).Normalized,
            frames.DirectionToAssembly(camera.GlobalBasis.X).Normalized);
    }

    /// <summary>
    /// The node the part is attached to its parent by, in the part's own frame, as the Unity gizmo finds it: the model's own transform of that name when it has one (the rotation then swings about
    /// the joint), else null (the part's origin).
    /// </summary>
    private Vec3? PivotNodeLocal(EditorAssemblyDraftEntry entry)
    {
        if (string.IsNullOrEmpty(entry.ChildNodeKey))
            return null;
        // Plan 769: the node the part attaches by is the config node (the shared rule). The model has a transform of that name only for a few parts, and a part without one turned about its centre.
        if (EditorGizmoRules.ChildNodeLocal(entry, _scene.DefinitionOf(entry.PartName)) is { } configured)
            return configured;
        if (IndexOf(entry.EntryId) is not { } index || _scene.HolderAt(index) is not { } holder)
            return null;
        if (holder.FindChild(entry.ChildNodeKey, recursive: true, owned: false) is not Node3D node)
            return null;
        var world = _scene.Frames.ToAssembly(node.GlobalPosition);
        return entry.AssemblyPose.Inverse.TransformPoint(world);
    }

    private int? IndexOf(string entryId)
    {
        var entries = _draft().Entries;
        for (var i = 0; i < entries.Count; i++)
        {
            if (string.Equals(entries[i].EntryId, entryId, StringComparison.Ordinal))
                return i;
        }
        return null;
    }

    // ---- input --------------------------------------------------------------------------------------------------------------------

    public override void _Input(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseMotion motion:
                _cursor = motion.Position;
                if (_drag is not null)
                    Move(motion.Position);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } when _drag is not null:
                End();
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } when _drag is not null:
                CancelDrag();
                GetViewport().SetInputAsHandled();
                break;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && _selected is not null && _drag is null)
        {
            ClearSelection();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        using var _ = Periapsis.Sim.Diagnostics.FrameProfiler.Begin("ed.gizmo");
        Follow();
    }

    // ---- the handles ----------------------------------------------------------------------------------------------------------------

    private void HideAll()
    {
        foreach (var node in _arrows)
            node.Visible = false;
        foreach (var node in _rings)
            node.Visible = false;
    }

    /// <summary>Places the cluster beside the selected part for the tool in use, sized for the camera's distance; hides it with the Place tool or nothing selected.</summary>
    private void Follow()
    {
        var draft = _draft();
        var tool = draft.HangarTool;
        if (_selected is null || tool is EditorHangarTool.Place or EditorHangarTool.ReRoot || !draft.TryGetEntry(_selected, out var entry) || IndexOf(_selected) is not { } index
            || _scene.HolderAt(index) is not { } holder)
        {
            HideAll();
            return;
        }
        var frames = _scene.Frames;
        var pose = entry.AssemblyPose;
        var centre = Vec3.Zero;
        var half = 0.0;
        if (EditorPartModels.MeshBoundsLocal(holder) is { } bounds)
        {
            centre = bounds.Centre;
            half = System.Math.Max(bounds.Size.X, System.Math.Max(bounds.Size.Y, bounds.Size.Z)) * 0.5;
        }
        // Past the part's box along the diagonal away from it (in the part's own frame), so no arrow starts inside the stack.
        var push = half * UiTheme.GizmoClearance;
        var anchor = frames.ToGodot(pose.Position + pose.Rotation.Rotate(centre + new Vec3(push, push, push)));
        var distance = _scene.Camera.GlobalPosition.DistanceTo(frames.ToGodot(pose.Position));
        var scale = Mathf.Clamp((float)distance * UiTheme.GizmoDistanceFraction, UiTheme.GizmoMinScale, UiTheme.GizmoMaxScale);
        var move = tool == EditorHangarTool.Move;
        for (var i = 0; i < 3; i++)
        {
            Orient(_arrows[i], frames.DirectionToGodot(EditorGizmoRules.MoveAxis(pose.Rotation, i, draft.GizmoLocalAxes)), anchor, scale);
            Orient(_rings[i], frames.DirectionToGodot(EditorGizmoRules.RingAxis(pose.Rotation, i, draft.GizmoLocalAxes)), anchor, scale);
            _arrows[i].Visible = move;
            _rings[i].Visible = !move;
        }
    }

    /// <summary>Turns a handle built along +Y so that +Y points along <paramref name="direction"/>, at a place and size.</summary>
    private static void Orient(Node3D node, Vector3 direction, Vector3 position, float scale)
    {
        var d = direction.Normalized();
        var basis = new Basis(new Quaternion(Vector3.Up, d));
        node.Transform = new Transform3D(basis.Scaled(new Vector3(scale, scale, scale)), position);
    }

    private static Node3D BuildArrow(string name, Color colour)
    {
        var root = new Node3D { Name = name };
        var shaft = new MeshInstance3D
        {
            Name = "Shaft",
            Mesh = new CylinderMesh { TopRadius = UiTheme.GizmoShaftRadius, BottomRadius = UiTheme.GizmoShaftRadius, Height = UiTheme.GizmoShaftLength, RadialSegments = 12 },
            Position = new Vector3(0, UiTheme.GizmoShaftLength * 0.5f, 0),
            MaterialOverride = Material(colour),
            Layers = EditorPartModels.EditorLayer,
        };
        var head = new MeshInstance3D
        {
            Name = "Head",
            Mesh = new BoxMesh { Size = new Vector3(UiTheme.GizmoHeadSize, UiTheme.GizmoHeadSize, UiTheme.GizmoHeadSize) },
            Position = new Vector3(0, UiTheme.GizmoShaftLength + UiTheme.GizmoHeadSize * 0.5f, 0),
            MaterialOverride = Material(colour),
            Layers = EditorPartModels.EditorLayer,
        };
        root.AddChild(shaft);
        root.AddChild(head);
        return root;
    }

    private static Node3D BuildRing(string name, Color colour)
    {
        var root = new Node3D { Name = name };
        var ring = new MeshInstance3D
        {
            Name = "Ring",
            Mesh = new TorusMesh
            {
                InnerRadius = UiTheme.GizmoRingRadius - UiTheme.GizmoRingThickness,
                OuterRadius = UiTheme.GizmoRingRadius + UiTheme.GizmoRingThickness,
                Rings = 48,
                RingSegments = 8,
            },
            MaterialOverride = Material(colour),
            Layers = EditorPartModels.EditorLayer,
        };
        root.AddChild(ring);
        return root;
    }

    private static StandardMaterial3D Material(Color colour) => new()
    {
        AlbedoColor = colour,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        NoDepthTest = true,
        RenderPriority = 10,
    };
}
