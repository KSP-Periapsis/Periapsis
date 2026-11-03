// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-gizmo</c> scenario (plan 276): the plan-274 build in the assembly building, then the offset gizmo, the part windows and the building interiors.
/// <list type="bullet">
/// <item><b>Gizmo by input.</b> The Move tool is pressed on the tool strip, the first small booster is clicked (selected), the red arrow is pressed at its own pixel and dragged along its screen direction
/// (pushed mouse events); the stored offset must equal what the shared rule gives for those two cursor rays (computed here from the camera, in the assembly frame, independently of the gizmo), the
/// symmetry siblings must have moved by the same local delta, and Escape must put every pose back. The Rotate tool: a ring is pressed and dragged 47 degrees about the part; the stored turn must be 45 (the snap), the siblings turn with it.</item>
/// <item><b>Parity with the Unity head.</b> A fixed table of drags (<c>PeriapsisHarness.EditorGizmoParityProbe</c>): the camera 2 m right, 1 m up and 6 m back of the booster, 50 degree field of view, a 1600 x 900 view, each case a grab pixel and an end pixel
/// (the same pixels here: this world is the Unity one mirrored in X, and a right-handed camera looking at a mirrored scene sees the same picture). The stored poses of the booster and its two siblings are compared with the lines the Unity probe printed
/// (<c>-compare-gizmo &lt;file&gt;</c>): positions within 1 mm.</item>
/// <item><b>Part windows.</b> A still right click on the engine opens its window; the thrust slider is set to 50 %, a fuel slider and a panel's deploy toggle are used; the launch settings land in the draft (and the symmetry set); the craft is launched and the flight's
/// thrust limit of the engine must be 0.5.</item>
/// <item><b>Interiors.</b> The assembly building's and the hangar's rooms are drawn; the layout's numbers (floor, anchor height, lights, camera frame) are read back from the drawn scene and compared with the Unity editor's; the drawn floor at the layout's sample point is at the layout's floor height.</item>
/// </list>
/// Arguments: those of <c>editor</c>, and <c>-compare-gizmo</c>. Writes <c>harness-editor-gizmo.json</c> and <c>editor-gizmo-*.png</c>. Exit 1 on a failed check.
/// </summary>
public sealed partial class EditorCheck
{
    private const double ParityMetres = 1e-3;
    private const double ParityRotation = 1e-4;
    private const float ParityWidth = 1600f;

    private string? _compareGizmoPath;
    private string _boosterId = "";
    private string _engineId = "";
    private EditorAssemblyDraftEntry[] _builtSnapshot = Array.Empty<EditorAssemblyDraftEntry>();
    private Vec3 _boosterStart;

    private sealed record ParityCase(string Name, bool Rotate, int Axis, float GrabX, float GrabY, float NowX, float NowY);

    private static readonly ParityCase[] ParityCases =
    {
        new("moveX", false, 0, 800, 450, 880, 450),
        new("moveY", false, 1, 800, 450, 800, 390),
        new("moveZ", false, 2, 800, 450, 850, 480),
        new("moveXfar", false, 0, 800, 450, 1400, 450),
        new("rotY", true, 1, 850, 450, 800, 400),
        new("rotZ", true, 2, 850, 450, 850, 350),
        new("rotX", true, 0, 800, 500, 760, 420),
    };

    /// <summary>The Unity editor's numbers for the tier-1 interiors (read from its log: floor, lights kept, room size, camera distance and centre, orbit height range).</summary>
    private static readonly Dictionary<string, (double Floor, int Lights, double RoomX, double RoomY, double RoomZ, double Distance, double CentreY, double MaxY)> UnityInterior = new()
    {
        ["Vab"] = (0.02, 4, 60.68, 68.36, 69.81, 27.3, 32.0, 62.0),
        ["Sph"] = (0.08, 2, 54.22, 22.61, 82.44, 24.4, 8.0, 20.0),
    };

    private EditorGizmo Gz => Ed.Gizmo;

    private void AddGizmoScript()
    {
        Do(() =>
        {
            _editorRef = Editor;
            _builtSnapshot = Editor.Draft.Entries.ToArray();
            _boosterId = Editor.Draft.Entries.First(e => e.PartName == "fuelTankSmall").EntryId;
            _engineId = Editor.Draft.Entries.First(e => e.PartName == "liquidEngine").EntryId;
            _boosterStart = Editor.Draft.Entries.First(e => e.EntryId == _boosterId).AssemblyPose.Position;
            Check(Math.Abs(View.GetVisibleRect().Size.X - ParityWidth) < 0.5f && Math.Abs(View.GetVisibleRect().Size.Y - 900f) < 0.5f, $"the parity drags need a 1600 x 900 view, got {View.GetVisibleRect().Size}");
            Check(Editor.InteriorReady, "the interior must be ready before the gizmo is used");
        });

        // The Move tool, by input. These checks read the assembly's X, so they run in absolute mode (plan 1433); the local mode has its own step below.
        Do(() => Ed.Draft.GizmoLocalAxes = false);
        Do(() => PressTool(1));
        Do(() =>
        {
            Check(Ed.Draft.HangarTool == EditorHangarTool.Move, "the Move button must set the Move tool");
            ParityCamera();
        });
        Add(() => _stepSeconds > 0.1);
        Do(() => FlowCheckInput.Click(View, Pixel(_boosterStart)));
        Do(() =>
        {
            Check(Gz.Selected == _boosterId, $"a click on the booster with the Move tool must select it (gizmo: {Gz.Selected})");
            Check(Gz.HandlesVisible, "the arrows must be drawn for a selected part");
            Shot("editor-gizmo-move.png");
        });
        Do(DragArrowByInput);
        Add(() => _stepSeconds > 0.1);
        Do(() => Shot("editor-gizmo-dragging.png"));
        Do(FinishArrowDrag);
        Do(EscapeCheck);
        Do(() => Restore());

        // The Rotate tool, by input.
        Do(() => Ed.Draft.GizmoLocalAxes = true);
        Do(() => PressTool(2));
        Do(() => Check(Ed.Draft.HangarTool == EditorHangarTool.Rotate, "the Rotate button must set the Rotate tool"));
        Add(() => _stepSeconds > 0.1);
        Do(() => Shot("editor-gizmo-rotate.png"));
        Do(DragRingByInput);
        Add(() => _stepSeconds > 0.1);
        Do(() => Shot("editor-gizmo-rotating.png"));
        Do(FinishRingDrag);
        Do(() => Restore());

        // Plan 1433: local and absolute axes on a turned sibling.
        Do(() => PressTool(1));
        Do(LocalAxesLocal);
        Add(() => _stepSeconds > 0.1);
        Do(() => Shot("editor-gizmo-axes-local.png"));
        Do(LocalAxesLocalDrag);
        Do(LocalAxesAbsolute);
        Add(() => _stepSeconds > 0.1);
        Do(() => Shot("editor-gizmo-axes-absolute.png"));
        Do(LocalAxesAbsoluteDrag);
        Do(() => Restore());

        // Parity with the Unity head.
        Do(RunParity);
        Do(() => Restore());

        // The part windows.
        Do(() => PressTool(0));
        Do(() =>
        {
            Check(Ed.Draft.HangarTool == EditorHangarTool.Place && Gz.Selected is null, "the Place button must set the Place tool and clear the gizmo selection");
            Check(!Gz.HandlesVisible, "no handle is drawn with the Place tool");
            Ed.Scene.Camera.ClearFreeView();
            Ed.FrameDraft();
            Ed.Scene.Camera.Distance = 9;
            Ed.Scene.Camera.YawDegrees = 28;
            Ed.Scene.Camera.PitchDegrees = 12;
        });
        Add(() => _stepSeconds > 0.2);
        Do(RightClickEngine);
        Do(WindowChecks);
        Do(() => Shot("editor-gizmo-windows.png"));

        // The interiors.
        // Plan 1455: the Unity numbers below are the first tier's rooms; a game with no career now builds the top tier (plan 546/550), so the measured rooms are built at tier 1 on purpose.
        Do(() => Shot("editor-gizmo-vab-interior.png"));
        Do(() =>
        {
            Ed.Scene.Camera.CentreOn(Ed.Scene.Frames.ToGodot(_boosterStart));
            Ed.Scene.Camera.Distance = 7;
            Ed.PartWindows.CloseAll();
        });
        Add(() => _stepSeconds > 0.2);
        Do(() => Shot("editor-gizmo-vab-craft.png"));
        Do(() => Flight!.CloseEditor());
        Do(() => System.Environment.SetEnvironmentVariable(VesselEditor.TierVariable, "1"));
        OpenAndWait(CraftFacility.Sph);
        AddSphStack();
        Do(() => InteriorChecks("Sph", Editor));
        Do(() => System.Environment.SetEnvironmentVariable(VesselEditor.TierVariable, null));
        Add(() => _stepSeconds > 0.3);
        Do(() => Shot("editor-gizmo-sph-interior.png"));
        Do(() => Flight!.CloseEditor());

        // The launch: the editor's thrust limit is the flight's.
        OpenAndWait(CraftFacility.Vab);
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == 12, "the assembly building keeps its draft while the hub is shown");
            Editor.Scene.Camera.ClearFreeView();
            _report["editorStageDv"] = Analysis().Select(r => new[] { r.Stage, r.DeltaVMetresPerSecond }).ToArray();
            Editor.TopBar.LaunchButton!.EmitSignal(BaseButton.SignalName.Pressed);
        });
        Add(() => Flight is { HubActive: false } && Flight.Session!.VesselCount == 1 && _stepSeconds > 4.0);
        Do(LaunchChecks);
        Do(() => Shot("editor-gizmo-launched.png"));
    }

    // ---- input helpers ------------------------------------------------------------------------------------------------------------

    private void PressTool(int index)
    {
        if (Ed.ToolStrip.Row is { } row && index < row.GetChildCount() && row.GetChild(index) is Button button)
            button.EmitSignal(BaseButton.SignalName.Pressed);
        else
            Fail("the tool strip's buttons are missing");
    }

    private Vector2 Pixel(Vec3 assembly) => Ed.Scene.Camera.UnprojectPosition(Ed.Scene.Frames.ToGodot(assembly));

    private void LeftDown(Vector2 at)
    {
        FlowCheckInput.Motion(View, at);
        View.PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = true, ButtonMask = MouseButtonMask.Left });
    }

    private void LeftMove(Vector2 at) =>
        View.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at, ButtonMask = MouseButtonMask.Left });

    private void LeftUp(Vector2 at) =>
        View.PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = false });

    private void RightClick(Vector2 at)
    {
        FlowCheckInput.Motion(View, at);
        View.PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Right, Pressed = true, ButtonMask = MouseButtonMask.Right });
        View.PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Right, Pressed = false });
    }

    /// <summary>The parity camera: 2 m right, 1 m up and 6 m back of the booster in the assembly frame, looking at it (the Unity probe's).</summary>
    private void ParityCamera()
    {
        var frames = Ed.Scene.Frames;
        Ed.Scene.Camera.SetFreeView(frames.ToGodot(_boosterStart + new Vec3(2, 1, -6)), frames.ToGodot(_boosterStart));
        Ed.Scene.Camera.Fov = 50f;
        Ed.Scene.Camera.Pose();
    }

    /// <summary>The cursor ray and the camera's forward and right in the assembly frame, computed here from the camera alone.</summary>
    private (Vec3 Origin, Vec3 Direction, Vec3 Forward, Vec3 Right) CameraRays(Vector2 cursor)
    {
        var camera = Ed.Scene.Camera;
        var frames = Ed.Scene.Frames;
        return (frames.ToAssembly(camera.ProjectRayOrigin(cursor)), frames.DirectionToAssembly(camera.ProjectRayNormal(cursor)).Normalized,
            frames.DirectionToAssembly(-camera.GlobalBasis.Z).Normalized, frames.DirectionToAssembly(camera.GlobalBasis.X).Normalized);
    }

    private EditorAssemblyDraftEntry Booster => Ed.Draft.Entries.First(e => e.EntryId == _boosterId);

    /// <summary>The group's other members' entries (the booster's two siblings), in draft order.</summary>
    private List<EditorAssemblyDraftEntry> Siblings() => Ed.Draft.Entries.Where(e => e.SymmetryGroupId == Booster.SymmetryGroupId && e.EntryId != _boosterId).ToList();

    private void Restore()
    {
        Gz.CancelDrag();
        Ed.Draft.ResetAssemblyPoses(_builtSnapshot);
        Ed.Scene.RefreshPoses(Ed.Draft);
        Check(Compare(Ed.Draft, DraftOf(_builtSnapshot), 1e-12, out _) is null, "the draft must be back at the built poses");
    }

    private EditorAssemblyDraft DraftOf(EditorAssemblyDraftEntry[] entries)
    {
        var draft = new EditorAssemblyDraft(Ed.Facility);
        draft.RestoreEntries(entries, true);
        return draft;
    }

    // ---- the Move tool: a real drag of the red arrow -----------------------------------------------------------------------------

    private Vector2 _dragGrab;
    private Vector2 _dragNow;
    private Pose _siblingBefore;
    private Pose _boosterBefore;
    private Vec3 _ringStart;
    private Vec3 _ringPivot;

    private void DragArrowByInput()
    {
        var handle = Gz.Handle(false, 0);
        var g = handle.GlobalTransform;
        var mid = Ed.Scene.Camera.UnprojectPosition(g * new Vector3(0, UiTheme.GizmoShaftLength * 0.5f, 0));
        var tip = Ed.Scene.Camera.UnprojectPosition(g * new Vector3(0, UiTheme.GizmoShaftLength, 0));
        var along = (tip - mid).Normalized();
        _dragGrab = mid;
        _dragNow = mid + along * 60f;
        _boosterBefore = Booster.AssemblyPose;
        _siblingBefore = Siblings()[0].AssemblyPose;
        LeftDown(_dragGrab);
        Check(Gz.Dragging && Gz.Drag is { IsRotate: false, Axis: 0 }, "a press on the red arrow must begin a move drag along X");
        LeftMove(_dragNow);
    }

    private void FinishArrowDrag()
    {
        // What the shared rule says for these two cursor rays, computed here from the camera.
        var (o1, d1, f1, _) = CameraRays(_dragGrab);
        var (o2, d2, f2, _) = CameraRays(_dragNow);
        var axis = EditorGizmoRules.MoveAxis(0);
        var expected = EditorGizmoRules.AxisParameter(o2, d2, _boosterBefore.Position, axis, f2) - EditorGizmoRules.AxisParameter(o1, d1, _boosterBefore.Position, axis, f1);
        var amount = Gz.Drag?.Amount ?? double.NaN;
        LeftUp(_dragNow);
        Check(!Gz.Dragging, "releasing the button must end the drag");
        var moved = Booster.AssemblyPose.Position - _boosterBefore.Position;
        _report["arrowDragExpectedMetres"] = expected;
        _report["arrowDragAmountMetres"] = amount;
        _report["arrowDragStoredOffset"] = new[] { moved.X, moved.Y, moved.Z };
        Check(Math.Abs(expected) < EditorAssemblyDraft.OffsetLimitMetres * 0.95, $"the harness drag must stay under the offset limit, got {expected:F3} m");
        Check(Math.Abs(amount - expected) < 1e-6, $"the drag's amount {amount} must be the shared rule's {expected}");
        Check(Math.Abs(moved.X - expected) < 1e-6 && Math.Abs(moved.Y) < 1e-9 && Math.Abs(moved.Z) < 1e-9, $"the booster must move {expected:F6} m along X and nowhere else, moved {moved}");
        Check(Math.Abs(expected) > 0.01, "the drag must move the part");
        // The symmetry siblings take the same local delta in their own frames.
        var applied = _boosterBefore.Inverse.Compose(Booster.AssemblyPose);
        var sibling = Siblings()[0].AssemblyPose;
        var wanted = _siblingBefore.Compose(applied);
        var siblingError = (sibling.Position - wanted.Position).Magnitude;
        _report["arrowDragSiblingError"] = siblingError;
        Check(siblingError < 1e-9, $"a symmetry sibling must follow by the same local delta, off by {siblingError}");
        Check((sibling.Position - _siblingBefore.Position).Magnitude > 0.01, "the sibling must have moved");
        Shot("editor-gizmo-moved.png");
    }

    private void CheckArrowAxes(bool local)
    {
        var entry = Siblings()[0];
        var frames = Ed.Scene.Frames;
        for (var i = 0; i < 3; i++)
        {
            var want = frames.DirectionToGodot(EditorGizmoRules.MoveAxis(entry.AssemblyPose.Rotation, i, local)).Normalized();
            var got = Gz.Handle(false, i).GlobalTransform.Basis.Y.Normalized();
            Check((want - got).Length() < 1e-4, $"{(local ? "local" : "absolute")}: arrow {i} must point {want}, points {got}");
        }
        var turned = Math.Abs(Vec3.Dot(EditorGizmoRules.MoveAxis(entry.AssemblyPose.Rotation, 0, true), Vec3.UnitX)) < 0.999;
        _report["axesSiblingTurned"] = turned;
    }

    private void LocalAxesLocal()
    {
        Ed.Draft.GizmoLocalAxes = true;
        Gz.Select(Siblings()[0].EntryId);
        CheckArrowAxes(true);
    }

    private void LocalAxesLocalDrag()
    {
        // A real move drag on the local X arrow slides the sibling along its own X (the pose rotation's X), nowhere else.
        var before = Siblings()[0].AssemblyPose;
        var g = Gz.Handle(false, 0).GlobalTransform;
        var mid = Ed.Scene.Camera.UnprojectPosition(g * new Vector3(0, UiTheme.GizmoShaftLength * 0.5f, 0));
        var tip = Ed.Scene.Camera.UnprojectPosition(g * new Vector3(0, UiTheme.GizmoShaftLength, 0));
        var now = mid + (tip - mid).Normalized() * 40f;
        LeftDown(mid);
        Check(Gz.Dragging && Gz.Drag is { IsRotate: false, Axis: 0 }, "a press on the local X arrow must begin a move drag");
        LeftMove(now);
        var axis = EditorGizmoRules.MoveAxis(before.Rotation, 0, true);
        Check((Gz.Drag!.DragAxis - axis).Magnitude < 1e-9, "the drag line must be the part's own X");
        LeftUp(now);
        var moved = Siblings()[0].AssemblyPose.Position - before.Position;
        var along = Vec3.Dot(moved, axis);
        var off = (moved - axis * along).Magnitude;
        _report["axesLocalDragAlong"] = along;
        _report["axesLocalDragOff"] = off;
        Check(Math.Abs(along) > 0.01 && off < 1e-9, $"the local drag must move the part {along:F4} m along its own X and nowhere else (off by {off})");
        Gz.Select(Siblings()[0].EntryId);
    }

    private void LocalAxesAbsolute()
    {
        Restore();
        Ed.Draft.GizmoLocalAxes = false;
        Gz.Select(Siblings()[0].EntryId);
        CheckArrowAxes(false);
    }

    private void LocalAxesAbsoluteDrag()
    {
        var before = Siblings()[0].AssemblyPose;
        var g = Gz.Handle(false, 0).GlobalTransform;
        var mid = Ed.Scene.Camera.UnprojectPosition(g * new Vector3(0, UiTheme.GizmoShaftLength * 0.5f, 0));
        var tip = Ed.Scene.Camera.UnprojectPosition(g * new Vector3(0, UiTheme.GizmoShaftLength, 0));
        var now = mid + (tip - mid).Normalized() * 40f;
        LeftDown(mid);
        LeftMove(now);
        LeftUp(now);
        var moved = Siblings()[0].AssemblyPose.Position - before.Position;
        Check(Math.Abs(moved.X) > 0.01 && Math.Abs(moved.Y) < 1e-9 && Math.Abs(moved.Z) < 1e-9, $"the absolute drag must move the part along world X only, moved {moved}");
        Ed.Draft.GizmoLocalAxes = true;
    }

    private void EscapeCheck()
    {
        var handle = Gz.Handle(false, 0);
        var g = handle.GlobalTransform;
        var mid = Ed.Scene.Camera.UnprojectPosition(g * new Vector3(0, UiTheme.GizmoShaftLength * 0.5f, 0));
        var before = Booster.AssemblyPose;
        LeftDown(mid);
        Check(Gz.Dragging, "a second press on the arrow must begin a drag");
        LeftMove(mid + new Vector2(30, 0));
        Check((Booster.AssemblyPose.Position - before.Position).Magnitude > 1e-6, "the part follows the cursor while the button is down");
        // Pushed into the viewport (the input singleton buffers a key until the frame's end).
        View.PushInput(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = true });
        View.PushInput(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = false });
        Check(!Gz.Dragging, "Escape must end the drag");
        var after = Booster.AssemblyPose;
        Check((after.Position - before.Position).Magnitude < 1e-9, "Escape must put the part back where the press found it");
        _report["escapeRestored"] = (after.Position - before.Position).Magnitude < 1e-9;
    }

    // ---- the Rotate tool: a real drag of a ring ---------------------------------------------------------------------------------------

    private void DragRingByInput()
    {
        Check(Gz.Selected == _boosterId, "the booster stays selected across a tool change");
        var camera = Ed.Scene.Camera;
        // A press must land on the ring itself (the other two cross it): the points round the green ring are tried until one is picked.
        var ring = Gz.Handle(true, 1);
        var g = ring.GlobalTransform;
        var centre = g.Origin;
        var axis = g.Basis.Y.Normalized();
        var radius = UiTheme.GizmoRingRadius * g.Basis.Y.Length();
        var toward = camera.GlobalBasis.X - axis * camera.GlobalBasis.X.Dot(axis);
        var u = toward.Normalized();
        var w = axis.Cross(u).Normalized();
        _boosterBefore = Booster.AssemblyPose;
        _siblingBefore = Siblings()[0].AssemblyPose;
        var grab = Vector2.Zero;
        for (var step = 0; step < 24 && !(Gz.Dragging && Gz.Drag is { IsRotate: true, Axis: 1 }); step++)
        {
            if (Gz.Dragging)
                LeftUp(grab);
            var angle = Mathf.Pi * 2f * step / 24f;
            grab = camera.UnprojectPosition(centre + (u * Mathf.Cos(angle) + w * Mathf.Sin(angle)) * radius);
            LeftDown(grab);
        }
        Check(Gz.Dragging && Gz.Drag is { IsRotate: true, Axis: 1 }, "a press on the green ring must begin a rotation about Y");
        if (Gz.Drag is not { } drag)
            return;
        // The start vector the shared rule took (the grab ray's meeting with the plane through the pivot), turned 47 degrees about the ring's axis.
        var (o, d, _, right) = CameraRays(grab);
        _ringPivot = drag.Pivot;
        var hit = EditorGizmoRules.RayPlane(o, d, _ringPivot, drag.DragAxis) ?? _ringPivot + right;
        _ringStart = hit - _ringPivot;
        var turned = Quat.FromAxisAngle(drag.DragAxis, 47.0 * Math.PI / 180.0).Rotate(_ringStart);
        _dragGrab = grab;
        _dragNow = Pixel(_ringPivot + turned);
        LeftMove(_dragNow);
    }

    private void FinishRingDrag()
    {
        var amount = Gz.Drag?.Amount ?? double.NaN;
        var axis = Gz.Drag?.DragAxis ?? Vec3.UnitY;
        LeftUp(_dragNow);
        _report["ringDragSnappedDegrees"] = amount;
        Check(Math.Abs(amount - 45.0) < 1e-6, $"a 47 degree ring drag must snap to 45, got {amount}");
        Check(Math.Abs(amount / EditorGizmoRules.RotationSnapDegrees - Math.Round(amount / EditorGizmoRules.RotationSnapDegrees)) < 1e-9, "the ring angle is a multiple of the snap step");
        var wanted = Quat.FromAxisAngle(axis, Math.PI / 4) * _boosterBefore.Rotation;
        var rotationError = RotationDifference(Booster.AssemblyPose.Rotation, wanted);
        _report["ringDragRotationError"] = rotationError;
        Check(rotationError < 1e-9, $"the booster must turn 45 degrees about the ring's axis, off by {rotationError}");
        // Plan 769: the turn is about the node the booster attaches by, so that node stays where it was (it is off the part's centre).
        var pivotNode = EditorGizmoRules.ChildNodeLocal(Booster, Ed.Scene.DefinitionOf(Booster.PartName));
        Check(pivotNode is not null, "the booster attaches by a node the rule can find");
        if (pivotNode is { } nodeLocal)
        {
            var nodeMoved = (_boosterBefore.TransformPoint(nodeLocal) - Booster.AssemblyPose.TransformPoint(nodeLocal)).Magnitude;
            var centreMoved = (_boosterBefore.Position - Booster.AssemblyPose.Position).Magnitude;
            _report["ringDragNodeMovedMetres"] = nodeMoved;
            _report["ringDragCentreMovedMetres"] = centreMoved;
            Check(nodeMoved < 1e-9, $"the attach node must stay put through a ring turn, it moved {nodeMoved} m");
            Check(nodeLocal.Magnitude < 1e-6 || centreMoved > 1e-3, "an off-centre node means the part's centre swings");
        }
        var applied = _boosterBefore.Inverse.Compose(Booster.AssemblyPose);
        var wantedSibling = _siblingBefore.Compose(applied);
        var sibling = Siblings()[0].AssemblyPose;
        Check((sibling.Position - wantedSibling.Position).Magnitude < 1e-9 && RotationDifference(sibling.Rotation, wantedSibling.Rotation) < 1e-9, "a symmetry sibling must turn by the same local delta");
        Shot("editor-gizmo-rotated.png");
    }

    /// <summary>The largest difference of any component of two unit quaternions, taking the sign that fits (q and -q are one rotation).</summary>
    private static double RotationDifference(Quat a, Quat b)
    {
        var minus = Math.Max(Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)), Math.Max(Math.Abs(a.Z - b.Z), Math.Abs(a.W - b.W)));
        var plus = Math.Max(Math.Max(Math.Abs(a.X + b.X), Math.Abs(a.Y + b.Y)), Math.Max(Math.Abs(a.Z + b.Z), Math.Abs(a.W + b.W)));
        return Math.Min(minus, plus);
    }

    // ---- parity with the Unity head --------------------------------------------------------------------------------------------------

    private void RunParity()
    {
        var unity = ParseUnityParity(_compareGizmoPath);
        if (unity is null)
        {
            _report["gizmoParity"] = "not run: no -compare-gizmo file";
            return;
        }
        ParityCamera();
        var results = new List<string>();
        double largestPosition = 0, largestRotation = 0;
        foreach (var c in ParityCases)
        {
            if (!unity.TryGetValue(c.Name, out var expected))
            {
                Check(false, $"the Unity file has no case {c.Name}");
                continue;
            }
            Gz.Select(_boosterId);
            Ed.Draft.HangarTool = c.Rotate ? EditorHangarTool.Rotate : EditorHangarTool.Move;
            var grab = new Vector2(c.GrabX, c.GrabY);
            var now = new Vector2(c.NowX, c.NowY);
            Check(Gz.BeginDrag(c.Rotate, c.Axis, grab), $"{c.Name}: the drag must begin");
            Gz.Move(now);
            var amount = Gz.Drag?.Amount ?? double.NaN;
            Gz.End();
            var booster = Booster.AssemblyPose;
            var siblings = Siblings();
            // Unity's three boosters are the draft's entries 6, 7 and 8: the same order here (the build order).
            var dPositions = new[]
            {
                (booster.Position - expected.Position).Magnitude,
                (siblings[0].AssemblyPose.Position - expected.Sibling1).Magnitude,
                (siblings[1].AssemblyPose.Position - expected.Sibling2).Magnitude,
            };
            var dRotation = RotationDifference(booster.Rotation, expected.Rotation);
            largestPosition = Math.Max(largestPosition, dPositions.Max());
            largestRotation = Math.Max(largestRotation, dRotation);
            results.Add(string.Format(CultureInfo.InvariantCulture, "{0}: amount {1:F6}, position difference {2:E2} / {3:E2} / {4:E2} m, rotation difference {5:E2}", c.Name, amount, dPositions[0], dPositions[1], dPositions[2], dRotation));
            Check(dPositions.Max() < ParityMetres, $"{c.Name}: the stored positions must be within 1 mm of the Unity head's, off by {dPositions.Max():E2}");
            Check(dRotation < ParityRotation, $"{c.Name}: the stored rotation must match the Unity head's, off by {dRotation:E2}");
            if (c.Rotate)
                Check(Math.Abs(amount / EditorGizmoRules.RotationSnapDegrees - Math.Round(amount / EditorGizmoRules.RotationSnapDegrees)) < 1e-9, $"{c.Name}: the ring angle must be a multiple of 15 degrees, got {amount}");
            if (c.Name == "moveXfar")
                Check(Math.Abs((booster.Position - _boosterStart).Magnitude - EditorAssemblyDraft.OffsetLimitMetres) < 1e-6, "a long move must stop at the offset limit of 1 m");
            Gz.ClearSelection();
            Ed.Draft.ResetAssemblyPoses(_builtSnapshot);
            Ed.Scene.RefreshPoses(Ed.Draft);
        }
        _report["gizmoParity"] = results.ToArray();
        _report["gizmoParityLargestPositionMetres"] = largestPosition;
        _report["gizmoParityLargestRotation"] = largestRotation;
    }

    private sealed record UnityCase(Vec3 Position, Quat Rotation, Vec3 Sibling1, Vec3 Sibling2);

    private static Dictionary<string, UnityCase>? ParseUnityParity(string? path)
    {
        if (path is null || !File.Exists(path))
            return null;
        var map = new Dictionary<string, UnityCase>();
        const string number = @"(-?\d+\.\d+)";
        var line = new Regex($@"^(\w+): \w+ pos={number},{number},{number} rot={number},{number},{number},{number} \| sib1={number},{number},{number} \| sib2={number},{number},{number}");
        foreach (var text in File.ReadAllLines(path))
        {
            var m = line.Match(text.Trim());
            if (!m.Success)
                continue;
            double V(int i) => double.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture);
            map[m.Groups[1].Value] = new UnityCase(new Vec3(V(2), V(3), V(4)), new Quat(V(5), V(6), V(7), V(8)), new Vec3(V(9), V(10), V(11)), new Vec3(V(12), V(13), V(14)));
        }
        return map;
    }

    // ---- the part windows ------------------------------------------------------------------------------------------------------------

    private void RightClickEngine()
    {
        var engine = Ed.Draft.Entries.First(e => e.EntryId == _engineId).AssemblyPose.Position;
        Ed.Scene.Camera.CentreOn(Ed.Scene.Frames.ToGodot(engine));
        Ed.Scene.Camera.Pose();
        RightClick(Pixel(engine));
    }

    private void WindowChecks()
    {
        var windows = Ed.PartWindows;
        Check(windows.Windows.Count == 1 && windows.Find(_engineId) is not null, $"a still right click on the engine must open its window (open: {windows.Windows.Count})");
        var window = windows.Find(_engineId);
        if (window is null)
            return;
        _report["engineWindowTitle"] = window.Title;
        Check(window.ThrustSlider is not null && window.ThrustText == "100%", "the engine window has a thrust slider at 100 %");
        Check(window.DeployButton is null, "an engine has nothing to deploy");
        window.ThrustSlider!.Value = 0.5; // the slider's own value_changed handler runs
        var settings = Ed.Draft.Entries.First(e => e.EntryId == _engineId).LaunchSettings;
        Check(settings?.ThrustLimit is { } limit && Math.Abs(limit - 0.5) < 1e-9, $"the thrust limit must land in the draft as 0.5, got {settings?.ThrustLimit}");
        Check(window.ThrustText == "50%", $"the window must read 50 %, reads {window.ThrustText}");
        _report["engineThrustLimitInDraft"] = settings?.ThrustLimit;

        // A fuel tank: a resource row is an editable slider; its value lands in the draft in units.
        var tankId = Ed.Draft.Entries.First(e => e.PartName == "fuelTank").EntryId;
        Check(windows.Open(tankId, new Vector2(40, 560)) == "opened", "the tank's window must open");
        var tank = windows.Find(tankId);
        var fuel = tank?.ResourceControl("LiquidFuel") as HSlider;
        Check(fuel is not null, "the tank's LiquidFuel row must be a slider");
        if (fuel is not null)
        {
            fuel.Value = 0.25;
            var fills = Ed.Draft.Entries.First(e => e.EntryId == tankId).LaunchSettings?.ResourceFills;
            var capacity = CraftResourceBuilder.ParseResourceNodes(Ed.PartCatalogue.ByName["fuelTank"].SourceNode).First(r => r.Name == "LiquidFuel").MaxAmount;
            Check(fills is not null && fills.TryGetValue("LiquidFuel", out var amount) && Math.Abs(amount - 0.25 * capacity) < 1e-3, $"the fuel slider at 25 % must store a quarter of {capacity}");
            _report["tankFuelFillInDraft"] = fills is not null && fills.TryGetValue("LiquidFuel", out var stored) ? stored : double.NaN;
        }

        // A panel: the deploy toggle names what the part launches as and flips it.
        var panelId = Ed.Draft.Entries.First(e => e.PartName == "solarPanels4").EntryId;
        Check(windows.Open(panelId, new Vector2(420, 560)) == "opened", "the panel's window must open");
        var panel = windows.Find(panelId);
        var before = panel?.DeployButton?.Text;
        panel?.DeployButton?.EmitSignal(BaseButton.SignalName.Pressed);
        var after = windows.Find(panelId)?.DeployButton?.Text;
        _report["panelDeployToggle"] = new[] { before, after };
        Check(before is not null && after is not null && before != after && before.Contains("launch") && after.Contains("launch"), $"the deploy toggle must flip between two launch states: '{before}' -> '{after}'");

        // A booster: its settings apply to the symmetry set, and the window says so.
        var model = PartWindowModel.BuildEditor(Ed.Draft, _boosterId, Ed.Models.Definition("fuelTankSmall")!, "Booster");
        Check(model.Note == "Applies to 2 symmetry parts", $"the booster window's note must count the other two, got '{model.Note}'");
        // The toggle: a second right click on the engine closes its window.
        var count = windows.Windows.Count;
        _report["editorWindowsOpen"] = count;
        Check(count == 3, $"three windows are open (engine, tank, panel), got {count}");
        Check(windows.Toggle(_engineId, new Vector2(300, 300)) == "closed" && windows.Windows.Count == 2, "opening a part's window again closes it");
        Check(windows.Open(_engineId, new Vector2(800, 120)) == "opened", "the engine's window opens again");
        Check(windows.Find(_engineId)?.ThrustText == "50%", "the reopened window shows the stored limit");
    }

    // ---- the interiors -----------------------------------------------------------------------------------------------------------------

    private void InteriorChecks(string building, VesselEditor editor)
    {
        var interior = editor.Interior;
        var plan = interior.Plan;
        Check(interior.IsReady && plan is not null && plan.HasRoom, $"{building}: the interior must be drawn");
        if (plan is null)
            return;
        var ci = CultureInfo.InvariantCulture;
        var frame = plan.Camera!;
        var size = plan.RoomSize;
        var (uFloor, uLights, uX, uY, uZ, uDistance, uCentre, uMaxY) = UnityInterior[building];
        _report[building + "Interior"] = new Dictionary<string, object?>
        {
            ["objects"] = interior.Objects,
            ["floorHeightInteriorFrame"] = plan.FloorHeight,
            ["floorFromSurface"] = plan.FloorFromSurface,
            ["offset"] = new[] { plan.OffsetX, plan.OffsetY, plan.OffsetZ },
            ["roomSize"] = new[] { size.X, size.Y, size.Z },
            ["anchorY"] = plan.AnchorY,
            ["lightsKept"] = plan.KeptLights.Count,
            ["lightsAuthored"] = plan.LightCount,
            ["lightsDrawn"] = interior.Lights.Count,
            ["intensityScale"] = plan.IntensityScale,
            ["cameraDistance"] = frame.Distance,
            ["cameraOrbitCentreY"] = frame.OrbitCentreY,
            ["cameraMaxOrbitY"] = frame.MaxOrbitY,
            ["readySeconds"] = interior.ReadySeconds,
        };
        _report[building + "InteriorUnity"] = $"floor {uFloor}, {uLights} lights, room {uX} x {uY} x {uZ}, distance {uDistance}, centre {uCentre}, max orbit {uMaxY}";
        Check(Math.Abs(plan.FloorHeight - uFloor) < 0.01, $"{building}: the floor height must be the Unity editor's {uFloor}, got {plan.FloorHeight:F3}");
        Check(plan.KeptLights.Count == uLights, $"{building}: the kept lights must be the Unity editor's {uLights}, got {plan.KeptLights.Count}");
        Check(Math.Abs(size.X - uX) < 0.05 && Math.Abs(size.Y - uY) < 0.05 && Math.Abs(size.Z - uZ) < 0.05, $"{building}: the room must be {uX} x {uY} x {uZ}, got {size.X:F2} x {size.Y:F2} x {size.Z:F2}");
        Check(Math.Abs(frame.Distance - uDistance) < 0.06 && Math.Abs(frame.OrbitCentreY - uCentre) < 0.01 && Math.Abs(frame.MaxOrbitY - uMaxY) < 0.6, $"{building}: the camera frame must be the Unity editor's");
        Check(interior.Lights.Count == Periapsis.Data.Scene.EditorLightRules.Select(plan.AllLights).Count + interior.Rig.Count + interior.KeyLights.Count(l => l.Name == "KeyOblique"), $"{building}: every chosen light and the rig and the oblique key must be drawn");
        Check(Math.Abs(editor.Scene.Frames.Origin.Y - plan.AnchorY) < 1e-6, $"{building}: the assembly origin must stand at the build volume's centre height {plan.AnchorY}");

        // The floor, drawn: a ray down from half a metre above the floor at the layout's sample point (the interior frame's origin, mirrored into this world)
        // must meet the floor surface at height 0, the layout's floor height after its shift.
        var rays = new MeshRayCast();
        var sample = new Vector3(-(float)plan.OffsetX, 0.5f, (float)plan.OffsetZ);
        var found = rays.TryCast(interior.Meshes(), sample, Vector3.Down, out var hit, out _);
        _report[building + "DrawnFloorY"] = found ? hit.Y : double.NaN;
        Check(found && Math.Abs(hit.Y) < 0.02, $"{building}: the drawn floor under the sample point must be at 0 (the layout's {plan.FloorHeight:F2} shifted), got {(found ? hit.Y.ToString("F3", ci) : "no hit")}");

        // The craft stands at the anchor, above the floor.
        var lowest = editor.Draft.Entries.Count == 0 ? double.NaN : editor.Scene.PlacedMeshes().Min(m => (m.GlobalTransform * m.Mesh.GetAabb()).Position.Y);
        _report[building + "CraftLowestY"] = lowest;
        _report[building + "OriginY"] = editor.Scene.Frames.Origin.Y;
        if (!double.IsNaN(lowest))
            Check(lowest > 0, $"{building}: the craft must be above the floor, lowest point {lowest:F2}");

        // The camera is held to the room.
        var camera = editor.Scene.Camera;
        camera.Distance = 1e6;
        var farthest = camera.Distance;
        camera.Distance = 1e-3;
        var nearest = camera.Distance;
        camera.Target = new Vector3(0, 1e6, 0);
        var highest = camera.Target.Y;
        camera.Target = new Vector3(0, -1e6, 0);
        var lowestTarget = camera.Target.Y;
        _report[building + "CameraLimits"] = new[] { nearest, farthest, lowestTarget, highest };
        Check(Math.Abs(farthest - frame.MaxDistance) < 1e-9 && Math.Abs(nearest - frame.MinDistance) < 1e-9, $"{building}: the camera's distance is held to {frame.MinDistance}..{frame.MaxDistance}");
        // Plan 1455: since plans 556/559 the target is also kept TargetMargin inside the building's shell, so the lowest height is the frame's minimum plus at most that margin (the floor's
        // shell bounds); the highest is still the frame's maximum (the roof is higher).
        Check(Math.Abs(highest - frame.MaxOrbitY) < 1e-9 && lowestTarget >= frame.MinOrbitY - 1e-9 && lowestTarget <= frame.MinOrbitY + EditorCamera.TargetMargin + 1e-9,
            $"{building}: the orbit target is held to {frame.MinOrbitY}..{frame.MaxOrbitY} m (the low end up to {EditorCamera.TargetMargin} m inside the shell), got {lowestTarget:F3}..{highest:F3}");
        camera.Distance = frame.Distance;
        camera.Target = new Vector3(0, frame.OrbitCentreY, 0);
    }

    // ---- the launch -----------------------------------------------------------------------------------------------------------------------

    private void LaunchChecks()
    {
        var session = Flight!.Session!;
        var limits = session.World.Vessels[0].ThrustLimits;
        _report["flightThrustLimits"] = limits?.ToDictionary(p => p.Key, p => p.Value);
        Check(limits is { Count: 1 }, $"exactly one engine carries a thrust limit in flight, got {limits?.Count ?? 0}");
        if (limits is { Count: 1 })
        {
            var (id, value) = limits.First();
            var info = session.GetPartInfo(0, id);
            Check(info is not null && info.Value.Engine is not null, "the limited part must be an engine");
            Check(Math.Abs(session.GetThrustLimit(0, id) - 0.5) < 1e-9 && Math.Abs(value - 0.5) < 1e-9, $"the editor's 50 % thrust limit must be 0.5 in flight, got {session.GetThrustLimit(0, id)}");
        }
        _report["flightStageDv"] = (session.BuildFlightHudSnapshot()?.StageStack ?? Array.Empty<StageStackRow>()).Select(r => new[] { r.Stage, r.DeltaVMetresPerSecond }).ToArray();
        _report["flightParts"] = Flight.Vessel?.PartNodes.Count ?? 0;
        Check(session.IsLanded && session.VesselCount == 1, "the launched craft stands on the pad");
    }
}
