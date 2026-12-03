// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-tools</c> scenario (plan 393): the assembly building's undo and redo, the Re-root tool, lifting the whole craft by its root and the hover outline, all through pushed mouse and
/// key events. The <c>editor</c> build (12 parts, symmetry and all) is made first. Then:
/// <list type="bullet">
/// <item><b>Hover outline.</b> The cursor on the root pod (green outline, every mesh of it), the engine (blue), a fin (blue on both fins of its pair), the selected part under the Move tool (the selection
/// keeps the accent colour, the hover is left off it), empty space and a panel (cleared).</item>
/// <item><b>Whole craft.</b> The root clicked with the Place tool: the draft keeps all its parts, the ghost is the whole craft, the grip point of the craft stays under the pointer (within 2 px) as the pointer moves,
/// the box of the craft stays above the floor and inside the hall from far away at every edge of the view (and rests on the floor at the bottom one); put down, every part moved rigidly with its id, parent, symmetry group
/// and stage unchanged. The craft saved and loaded keeps its position, and lifting and putting it down without moving the pointer moves it by nothing. Escape puts the draft back exactly.</item>
/// <item><b>Re-root.</b> The tool button pressed, the tank clicked: the tank is the root and first entry, the pod hangs under it by the swapped nodes, the poses, symmetry groups and stages are what they were, the
/// root is green under the pointer, a second click on the root changes nothing; saved and loaded the tree is the same; Ctrl+Z puts the pod back as root, Ctrl+Y and Ctrl+Shift+Z do it again.</item>
/// <item><b>Undo and redo.</b> From an empty craft: the root, a tank, an engine, an engine variant, a pair of fins, a stage, an action group, the whole craft moved, a part turned and a part removed, each one step
/// (a checkpoint after each); ten Ctrl+Z walk back through every checkpoint to the empty craft and an eleventh does nothing; Ctrl+Y and Ctrl+Shift+Z walk forward to the last.</item>
/// <item><b>Save over its own file.</b> A craft loaded with its file and name is saved over that file (the folder keeps one file); another name is another file.</item>
/// </list>
/// Arguments as for <c>editor</c> (no <c>-compare</c>). Writes <c>harness-editor-tools.json</c>, <c>editor-tools-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The undo, re-root, whole-craft move and hover outline scenario (plan 393, <c>EditorCheck.Tools.cs</c>).</summary>
    public const string ToolsScenario = "editor-tools";

    private bool _toolsMode;
    private readonly Dictionary<string, object?> _tools = new();
    private EditorAssemblyDraftEntry[] _toolsSnapshot = Array.Empty<EditorAssemblyDraftEntry>();
    private EditorDraftState? _toolsState;
    private readonly List<EditorDraftState> _checkpoints = new();
    private Vector2 _toolsCursor;
    private Aabb _toolsBox0;
    private Vec3 _toolsHeld;
    private int _toolsBaseDepth;
    private string _toolsSavedPath = "";

    private void Wait(double seconds, [System.Runtime.CompilerServices.CallerFilePath] string file = "", [System.Runtime.CompilerServices.CallerLineNumber] int line = 0) =>
        Add(() => _stepSeconds > seconds, file, line);

    /// <summary>
    /// Deleting the root (the whole craft lifted by its root, then dropped on the catalogue) takes the root's own tree and leaves loose parts and loose branches where they are.
    /// A tank root and two loose tanks far off to the side.
    /// </summary>
    private void AddRootDeleteKeepsLooseScript()
    {
        ResetHangar("fuelTank");
        Do(() =>
        {
            Editor.Scene.Camera.ClearFreeView();
            Editor.Placement.Cancel();
            var rootId = Entry(0).EntryId;
            var loose = Editor.Draft.PlaceFree("fuelTank", new Pose(new Vec3(30, 0, 0), Quat.Identity), 40.0);
            var branchTop = Editor.Draft.PlaceFree("fuelTank", new Pose(new Vec3(40, 0, 0), Quat.Identity), 40.0);
            _report["rootDeleteBefore"] = Editor.Draft.Entries.Count;
            _fixes["rootDeleteIds"] = new { rootId, loose = loose?.ToString(), branchTop = branchTop?.ToString() };
            Editor.Scene.Rebuild(Editor.Draft);
            Aim(Entry(0).AssemblyPose.Position, Front);
        });
        Wait(0.25);
        Do(() => ClickAim());
        Wait(0.3);
        Do(() =>
        {
            Check(Editor.Placement.Placing && Editor.Placement.Hand?.Name == "fuelTank", "a click on the root must lift the craft");
            Editor.Placement.Discard();
        });
        Wait(0.2);
        Do(() =>
        {
            var left = Editor.Draft.Entries.Count;
            _fixes["rootDeleteLeft"] = left;
            Check(left == 2, $"deleting the root must leave the two loose tanks, {left} parts are left");
        });
    }

    /// <summary>
    /// A copy (Shift) of a part of a loose assembly is that one part. A cockpit root, a loose tank and a second tank stacked under it (a loose branch of two): the lower tank is copied
    /// and put down free; the draft grows by exactly one part.
    /// </summary>
    private int _looseLower;

    private void AddLooseCopySingleScript()
    {
        var before = 0;
        ResetHangar("Mark1Cockpit");
        Place("attached top", "fuelTank", () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "fuelTank", "node_stack_top"), () => Front);
        Place("attached under", "fuelTank", () => NodeWorld(1, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "fuelTank", "node_stack_top"), () => Front);
        // Lift the upper tank (its branch comes along) and put it down far away: a loose branch of two.
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == 3 && Entry(2).ParentEntryId == Entry(1).EntryId && Editor.Draft.IsConnectedToRoot(Entry(2).EntryId), "the setup must stack two tanks under the cockpit");
            Aim(Centre(BoundsOf(1)), Front);
        });
        Wait(0.3);
        Do(() => ClickAim());
        Wait(0.3);
        Do(() => Aim(Entry(0).AssemblyPose.Position + ScreenRightAssembly() * 6.4, Front));
        Wait(0.3);
        Do(() => ClickAim());
        Wait(0.3);
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == 3, $"the loose branch must hold the three parts, {Editor.Draft.Entries.Count}");
            var lower = Editor.Draft.Entries.ToList().FindIndex(e => e.ParentEntryId is not null && Editor.Draft.TryGetEntry(e.ParentEntryId, out var p) && p.PartName == "fuelTank");
            Check(lower >= 0 && !Editor.Draft.IsConnectedToRoot(Editor.Draft.Entries[lower].EntryId), "the lower tank must hang under a loose tank");
            _looseLower = lower;
            before = Editor.Draft.Entries.Count;
            Editor.Scene.Camera.ClearFreeView();
            Aim(Centre(BoundsOf(_looseLower)), Front);
        });
        Wait(0.3);
        Do(() =>
        {
            Check(Editor.Placement.PickOff(duplicate: true), "Shift on a loose part must copy it");
            Check(Editor.Draft.Entries.Count == before, "a copy leaves the original");
            Aim(Entry(0).AssemblyPose.Position + Editor.Scene.Frames.Up * 3.2 - ScreenRightAssembly() * 3.2, Front);
        });
        Wait(0.3);
        Do(() => ClickAim());
        Wait(0.3);
        Do(() =>
        {
            var after = Editor.Draft.Entries.Count;
            _fixes["looseCopy"] = new { before, after };
            Check(after == before + 1, $"a copy of a loose part must be that part alone: {before} parts became {after}");
        });
    }

    private void AddToolsScript()
    {
        OpenAndWait(CraftFacility.Vab);
        Do(() => _report["tools"] = _tools);
        AddBuild();
        AddToolsHover();
        AddToolsMove();
        AddToolsReRoot();
        AddToolsUndo();
        AddToolsSaveOver();
        AddToolsNameField();
        AddToolsAllowRoot();
        AddToolsAltPick();
        Do(Finish);
    }

    /// <summary>
    /// Plan 1483: the craft name field, through pushed mouse and key events. A click on the default name clears it; Escape or focus lost without typing puts the name back; typing and Enter keeps the new
    /// name; a click on any other name only places the caret (the text stays) and leaving it changes nothing.
    /// </summary>
    private void AddToolsNameField()
    {
        void ClickField()
        {
            var field = Editor.TopBar.NameField!;
            FlowCheckInput.Click(View, field.GetGlobalRect().GetCenter());
        }
        void PressKey(Godot.Key key, char unicode = '\0')
        {
            View.PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = unicode, Pressed = true });
            View.PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
        }
        var nameState = new Dictionary<string, object?>();
        Do(() =>
        {
            Editor.TopBar.NameField!.ReleaseFocus();
            Editor.TopBar.SetShipName(EditorCraftFiles.DefaultNewCraftName);
            ClickField();
        });
        Wait(0.2);
        Do(() =>
        {
            var field = Editor.TopBar.NameField!;
            nameState["afterClickDefault"] = new { field.Text, focus = field.HasFocus() };
            Check(field.HasFocus() && field.Text.Length == 0, $"a click on the default name must clear it and focus the field (text '{field.Text}', focus {field.HasFocus()})");
            PressKey(Godot.Key.Escape);
        });
        Wait(0.2);
        Do(() =>
        {
            var field = Editor.TopBar.NameField!;
            nameState["afterEscape"] = new { field.Text, focus = field.HasFocus() };
            Check(!field.HasFocus() && field.Text == EditorCraftFiles.DefaultNewCraftName, $"Escape without typing must put the default name back (text '{field.Text}')");
            ClickField();
        });
        Wait(0.2);
        Do(() =>
        {
            var field = Editor.TopBar.NameField!;
            Check(field.HasFocus() && field.Text.Length == 0, "a second click must clear the default name again");
            field.ReleaseFocus(); // focus lost without typing
        });
        Wait(0.2);
        Do(() =>
        {
            var field = Editor.TopBar.NameField!;
            nameState["afterFocusLost"] = new { field.Text, focus = field.HasFocus() };
            Check(field.Text == EditorCraftFiles.DefaultNewCraftName, $"focus lost without typing must put the default name back (text '{field.Text}')");
            ClickField();
        });
        Wait(0.2);
        Do(() =>
        {
            PressKey(Godot.Key.R, 'R');
            PressKey(Godot.Key.K, 'k');
            PressKey(Godot.Key.Enter);
        });
        Wait(0.2);
        Do(() =>
        {
            var field = Editor.TopBar.NameField!;
            nameState["afterTypeEnter"] = new { field.Text, focus = field.HasFocus() };
            Check(field.Text == "Rk" && !field.HasFocus(), $"typing and Enter must keep the new name (text '{field.Text}', focus {field.HasFocus()})");
            ClickField(); // another name: the caret only
        });
        Wait(0.2);
        Do(() =>
        {
            var field = Editor.TopBar.NameField!;
            nameState["afterClickOther"] = new { field.Text, focus = field.HasFocus() };
            Check(field.HasFocus() && field.Text == "Rk", $"a click on any other name must keep it and focus the field (text '{field.Text}')");
            PressKey(Godot.Key.Escape);
        });
        Wait(0.2);
        Do(() =>
        {
            var field = Editor.TopBar.NameField!;
            Check(!field.HasFocus() && field.Text == "Rk", $"leaving another name without typing must keep it (text '{field.Text}')");
            nameState["afterEscapeOther"] = new { field.Text, focus = field.HasFocus() };
            _tools["nameField"] = nameState;
        });
    }

    /// <summary>Plan 1475: a landing gear (attachRules allowRoot 0) picked as the very first part is refused with the status line saying why; a command pod is then taken as usual.</summary>
    private void AddToolsAllowRoot()
    {
        Do(() =>
        {
            Editor.Placement.Cancel();
            Editor.Draft.Clear();
            Editor.Scene.Rebuild(Editor.Draft);
            Check(Editor.Models.Definition("GearFixed") is { AllowRoot: false }, "the stock GearFixed must carry allowRoot = 0");
            PickFromCatalogue("GearFixed");
        });
        Wait(0.2);
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == 0 && !Editor.Placement.Placing, "a landing gear as the first part must be refused: nothing placed, nothing in hand");
            var why = Periapsis.Data.Localization.OwnText.Get("#PERI_ed_cannot_be_the_first_part");
            Check(Editor.TopBar.StatusText.Contains(why, StringComparison.Ordinal), $"the status line must say the gear cannot be the first part: {Editor.TopBar.StatusText}");
            _tools["allowRoot"] = new { entries = Editor.Draft.Entries.Count, status = Editor.TopBar.StatusText };
            PickFromCatalogue("Mark1Cockpit");
        });
        Wait(0.2);
        Do(() => Check(Editor.Draft.Entries.Count == 1 && Editor.Draft.Entries[0].PartName == "Mark1Cockpit", "a command pod must still go on as the first part"));
    }

    /// <summary>
    /// Plan 1717: Alt with a click on a part of the craft (not the root) takes the whole craft, as the root does. A command pod, a fuel tank and a second tank under it; the lower tank is
    /// clicked first without Alt (a branch of one comes into the hand, Escape puts it back), then with Alt, dragged and put down. Every part moves by the same offset, and keeps its id,
    /// parent, symmetry group, stage and place relative to the root.
    /// </summary>
    private void AddToolsAltPick()
    {
        ResetHangar("Mark1Cockpit");
        Place("altpick top", "fuelTank", () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "fuelTank", "node_stack_top"), () => Front);
        Place("altpick under", "fuelTank", () => NodeWorld(1, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "fuelTank", "node_stack_top"), () => Front);
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == 3 && Entry(2).ParentEntryId == Entry(1).EntryId && Editor.Draft.IsConnectedToRoot(Entry(2).EntryId), "the altpick setup must stack two tanks under the pod");
            Editor.Placement.Cancel();
            Editor.Scene.Camera.ClearFreeView();
            _toolsState = Editor.Draft.CaptureState();
            _toolsSnapshot = Editor.Draft.Entries.ToArray();
            Aim(Centre(BoundsOf(2)), Front);
        });
        Wait(0.3);
        // Control: a plain click on the lower tank takes that branch alone; Escape puts it back.
        Do(() => ClickAim());
        Wait(0.3);
        Do(() =>
        {
            Check(Editor.Placement.Placing && !Editor.Placement.HoldingWholeCraft && Editor.Placement.Hand?.Name == "fuelTank", "a plain click on an attached part must take its branch, not the craft");
            Check(Editor.Scene.Ghosts.Count == 1, $"the branch of the lower tank is one part, the ghost has {Editor.Scene.Ghosts.Count}");
            PressKey(Key.Escape);
        });
        Wait(1.0); // past the double-click window, so the next click is a pick and not a centring
        Do(() =>
        {
            Check(!Editor.Placement.Placing && Editor.Draft.MatchesState(_toolsState!), "Escape must put the branch back exactly");
            Aim(Centre(BoundsOf(2)), Front);
        });
        Wait(0.3);
        // Alt-click the same tank: the whole craft comes into the hand, held where it was taken.
        Do(() => AltClickAim());
        Wait(0.3);
        Do(() =>
        {
            var placement = Editor.Placement;
            Check(placement.HoldingWholeCraft && placement.Placing, "an Alt-click on a part of the craft must take the whole craft into the hand");
            Check(Editor.Draft.MatchesState(_toolsState!), "taking the craft by a part must leave the draft as it is (no part detached)");
            Check(Editor.Scene.Ghosts.Count == _toolsSnapshot.Length, $"the ghost must be the whole craft ({Editor.Scene.Ghosts.Count} of {_toolsSnapshot.Length} parts)");
            var held = placement.HeldRootPosition!.Value;
            NearPose("taking the craft by a part must not move it", _toolsSnapshot[0].AssemblyPose.Position, held, 1e-3, Check);
            _toolsCursor = placement.Cursor;
        });

        // The pointer moves: the craft follows it, and the grip point stays under the pointer.
        Do(() => PushCursor(_toolsCursor + new Vector2(150, -70)));
        Wait(0.25);
        Do(() =>
        {
            var placement = Editor.Placement;
            var error = (Pixel(placement.GripPoint!.Value) - placement.Cursor).Length();
            var moved = (placement.HeldRootPosition!.Value - _toolsSnapshot[0].AssemblyPose.Position).Magnitude;
            _tools["altPick"] = new { gripPixelError = error, movedMetres = moved };
            Check(error < 2f, $"the grip point must stay under the pointer, it is {error:F2} px away");
            Check(moved > 0.3, $"the craft must follow the pointer, it moved {moved:F3} m");
            Shot("editor-alt-pick-lifted.png");
        });
        Wait(0.2);
        // Put down with a plain click, as the root's whole-craft move is.
        Do(() =>
        {
            Editor.Placement.Hover();
            FlowCheckInput.Click(View, Editor.Placement.Cursor);
        });
        Wait(0.3);
        Do(() =>
        {
            Check(!Editor.Placement.Placing, "the click must put the craft down");
            var now = Editor.Draft.Entries;
            Check(now.Count == _toolsSnapshot.Length, $"the craft must keep its {_toolsSnapshot.Length} parts, it has {now.Count}");
            var first = now[0].AssemblyPose.Position - _toolsSnapshot[0].AssemblyPose.Position;
            Check(first.Magnitude > 0.3, $"the craft must have moved, the root moved {first.Magnitude:F3} m");
            for (var i = 0; i < _toolsSnapshot.Length; i++)
            {
                var a = _toolsSnapshot[i];
                var b = now[i];
                Check(a.EntryId == b.EntryId && a.ParentEntryId == b.ParentEntryId && a.SymmetryGroupId == b.SymmetryGroupId && a.Stage == b.Stage && a.ParentNodeKey == b.ParentNodeKey,
                    $"part {i} ({a.PartName}) must keep its id, parent, nodes, symmetry group and stage");
                var offset = (b.AssemblyPose.Position - a.AssemblyPose.Position) - first;
                Check(offset.Magnitude < 1e-6, $"part {i} ({a.PartName}) must move by the same offset as the root, it is off by {offset.Magnitude:E2} m");
                var relativeBefore = _toolsSnapshot[0].AssemblyPose.Inverse.Compose(a.AssemblyPose);
                var relativeAfter = now[0].AssemblyPose.Inverse.Compose(b.AssemblyPose);
                Check((relativeBefore.Position - relativeAfter.Position).Magnitude < 1e-6, $"part {i} ({a.PartName}) must keep its place relative to the root");
                Check(Editor.Draft.IsConnectedToRoot(b.EntryId), $"part {i} ({a.PartName}) must still be connected to the root");
            }
            var hidden = Enumerable.Range(0, Editor.Scene.PlacedCount).Count(i => Editor.Scene.HolderAt(i) is { Visible: false });
            Check(hidden == 0, $"every part must be drawn again after the craft is put down ({hidden} hidden)");
            _tools["altPickPutDown"] = new { parts = now.Count, movedMetres = first.Magnitude };
            Shot("editor-alt-pick-put-down.png");
        });
    }

    /// <summary>Alt held with a left click on the aim target (plan 1717): the press and the release carry AltPressed, as a keyboard's Alt does.</summary>
    private void AltClickAim()
    {
        var screen = Editor.Scene.Camera.UnprojectPosition(Editor.Scene.Frames.ToGodot(_aimTarget));
        FlowCheckInput.Motion(View, screen);
        View.PushInput(new InputEventMouseButton { Position = screen, GlobalPosition = screen, ButtonIndex = MouseButton.Left, Pressed = true, AltPressed = true, ButtonMask = MouseButtonMask.Left });
        View.PushInput(new InputEventMouseButton { Position = screen, GlobalPosition = screen, ButtonIndex = MouseButton.Left, Pressed = false, AltPressed = true });
    }

    private static bool Close(Color a, Color b) => Math.Abs(a.R - b.R) < 0.02f && Math.Abs(a.G - b.G) < 0.02f && Math.Abs(a.B - b.B) < 0.02f;

    private static void CollectNamed(Node node, string name, List<MeshInstance3D> into)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D mesh && mesh.Name == name)
                into.Add(mesh);
            CollectNamed(child, name, into);
        }
    }

    private int OutlineCopies(string name)
    {
        var found = new List<MeshInstance3D>();
        for (var i = 0; i < Editor.Scene.PlacedCount; i++)
        {
            if (Editor.Scene.HolderAt(i) is { } holder)
                CollectNamed(holder, name, found);
        }
        return found.Count;
    }

    private static Color OutlineColour(MeshInstance3D outline) => (Color)((ShaderMaterial)outline.MaterialOverride).GetShaderParameter("outline_colour");

    private void PushCursor(Vector2 at)
    {
        FlowCheckInput.Motion(View, at);
        Editor.Placement.Cursor = at;
    }

    private void CtrlKey(Key key, bool shift = false)
    {
        View.PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true, CtrlPressed = true, ShiftPressed = shift });
        View.PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false, CtrlPressed = true, ShiftPressed = shift });
    }

    private static void NearPose(string what, Vec3 expected, Vec3 actual, double tolerance, Action<bool, string> check) =>
        check((expected - actual).Magnitude <= tolerance, $"{what}: expected {expected.X:F4},{expected.Y:F4},{expected.Z:F4} got {actual.X:F4},{actual.Y:F4},{actual.Z:F4}");

    // ---- hover outline --------------------------------------------------------------------------------------------------------------

    private void HoverAt(string label, Func<int> index, Func<Vec3> from, Func<IEnumerable<int>> expected, Color colour, string? shot = null)
    {
        Do(() => Aim(Entry(index()).AssemblyPose.Position, from()));
        Wait(0.25);
        Do(() =>
        {
            Editor.RefreshHoverNow();
            var want = expected().OrderBy(i => i).ToArray();
            var got = Editor.Scene.Hovered.OrderBy(i => i).ToArray();
            Check(got.SequenceEqual(want), $"hover {label}: outlined parts [{string.Join(",", got)}], expected [{string.Join(",", want)}] (under the cursor: {Editor.HoveredEntry})");
            Check(Close(Editor.Scene.HoverColour, colour), $"hover {label}: the outline colour must be {colour}, it is {Editor.Scene.HoverColour}");
            var meshes = want.Sum(i => EditorPartModels.Meshes(Editor.Scene.HolderAt(i)!).Count());
            var copies = OutlineCopies(EditorScene.HoverOutlineName);
            Check(copies == meshes && meshes > 0, $"hover {label}: every mesh of the outlined parts must carry an outline copy ({copies} of {meshes}) and no other part may");
            var found = new List<MeshInstance3D>();
            if (want.Length > 0)
                CollectNamed(Editor.Scene.HolderAt(want[0])!, EditorScene.HoverOutlineName, found);
            Check(found.Count > 0 && found.All(o => Close(OutlineColour(o), colour)), $"hover {label}: the drawn outline's own colour must be {colour}");
            _tools["hover " + label] = new { outlined = got, colour = $"{colour.R:F2},{colour.G:F2},{colour.B:F2}", copies, hovered = Editor.HoveredEntry };
        });
        // Plan 412: the picture waits for a rendered frame (the shell was added in the step above, and a shot reads the last frame drawn).
        if (shot is not null)
        {
            // The editor clears a hover the real pointer is not over on its next look, so the picture sets it again and takes the frame right after.
            Do(() => Editor.Scene.SetHoverOutline(expected().ToList(), colour));
            Wait(0.04);
            Do(() => Shot(shot));
        }
    }

    private void AddToolsHover()
    {
        Do(() =>
        {
            Editor.ToolStrip.Choose(EditorHangarTool.Place);
        });
        HoverAt("root", () => 0, () => Front, () => new[] { 0 }, EditorScene.HoverRootColour, "editor-tools-hover-root.png");
        HoverAt("engine", () => IndexOf("liquidEngine"), () => Front, () => new[] { IndexOf("liquidEngine") }, EditorScene.HoverPartColour, "editor-tools-hover-engine.png");
        // Plan 554: held under the cursor for a moment, the placed engine shows its info beside the cursor, inside the window.
        Wait(0.8);
        Do(() =>
        {
            var text = Editor.PartInfoText;
            _tools["hover info"] = new { text };
            Check(text is not null && text.Contains("Thrust") && text.Contains("Crash tolerance") && text.Contains("Max temperature"), $"hovering the placed engine must show its info, text: {text}");
            var tip = Editor.FindChild("PartInfoTip", true, false) as Control;
            Check(tip is not null && tip.GetGlobalRect().End.X <= View.GetVisibleRect().Size.X + 1 && tip.GetGlobalRect().End.Y <= View.GetVisibleRect().Size.Y + 1, "the info panel must stay on screen");
            Shot("editor-tools-hover-info.png");
        });
        HoverAt("fin pair", () => IndexOf("basicFin"), () => OutwardFrom(Entry(IndexOf("basicFin")).AssemblyPose.Position, Entry(1).AssemblyPose.Position),
            () => Editor.Draft.Entries.Select((e, i) => (e, i)).Where(x => x.e.PartName == "basicFin").Select(x => x.i), EditorScene.HoverPartColour, "editor-tools-hover-fins.png");

        // Plan 412: the highlight is a tinted shell over the whole part: a fuel tank shows it on its large side faces, not only at its ends.
        int TankIndex() => Editor.Draft.Entries.Select((e, i) => (e, i)).First(x => x.e.PartName.StartsWith("fuelTank", StringComparison.Ordinal)).i;
        HoverAt("tank", TankIndex, () => Front, () => new[] { TankIndex() }, EditorScene.HoverPartColour, "editor-tools-hover-tank.png");

        // The selection keeps its colour: the engine selected under the Move tool, the pod hovered, then the engine hovered (it is left out of the hover).
        Do(() => Editor.ToolStrip.Choose(EditorHangarTool.Move));
        Do(() => Aim(Entry(IndexOf("liquidEngine")).AssemblyPose.Position, Front));
        Wait(0.25);
        Do(() => ClickAim());
        Wait(0.3);
        Do(() =>
        {
            Check(Editor.Scene.Selected.Count == 1 && Editor.Scene.Selected[0] == IndexOf("liquidEngine"), $"the Move tool must select the engine, selected [{string.Join(",", Editor.Scene.Selected)}]");
            var selected = new List<MeshInstance3D>();
            CollectNamed(Editor.Scene.HolderAt(IndexOf("liquidEngine"))!, EditorScene.OutlineName, selected);
            Check(selected.Count > 0 && selected.All(o => Close(OutlineColour(o), UiTheme.Accent)), "the selection outline must keep the accent colour");
        });
        HoverAt("pod while the engine is selected", () => 0, () => Front, () => new[] { 0 }, EditorScene.HoverRootColour);
        Do(() =>
        {
            var selected = new List<MeshInstance3D>();
            CollectNamed(Editor.Scene.HolderAt(IndexOf("liquidEngine"))!, EditorScene.OutlineName, selected);
            Check(selected.Count > 0 && selected.All(o => Close(OutlineColour(o), UiTheme.Accent)), "the selection outline must still be the accent colour with the hover elsewhere");
            Aim(Entry(IndexOf("liquidEngine")).AssemblyPose.Position, Front);
        });
        Wait(0.25);
        Do(() =>
        {
            Editor.RefreshHoverNow();
            Check(Editor.Scene.Hovered.Count == 0, $"the selected engine must not also carry the hover outline, hovered [{string.Join(",", Editor.Scene.Hovered)}]");
            Check(Editor.Scene.Selected.Count == 1, "the selection outline must stay");
            Shot("editor-tools-hover-selected.png");
            Editor.ToolStrip.Choose(EditorHangarTool.Place);
        });
        Wait(0.25);

        // Empty space and a panel clear it.
        Do(() => Aim(Entry(0).AssemblyPose.Position + new Vec3(0, 40, 0), Front));
        Wait(0.25);
        Do(() =>
        {
            Editor.RefreshHoverNow();
            Check(Editor.Scene.Hovered.Count == 0 && Editor.HoveredEntry is null, "the cursor on empty space must outline nothing");
        });
        Do(() => Aim(Entry(0).AssemblyPose.Position, Front));
        Wait(0.25);
        Do(() =>
        {
            Editor.RefreshHoverNow();
            Check(Editor.Scene.Hovered.Count == 1, "the pod must be outlined again");
            var panel = Editor.Catalogue.SearchField!.GetGlobalRect().GetCenter();
            PushCursor(panel);
        });
        Wait(0.25);
        Do(() =>
        {
            Editor.RefreshHoverNow();
            Check(Editor.Scene.Hovered.Count == 0 && Editor.HoveredEntry is null, "the cursor over a panel must outline nothing");
        });
    }

    // ---- the whole craft --------------------------------------------------------------------------------------------------------------

    private void FarCamera(Vec3 target, Vec3 from, double distance)
    {
        var scene = Editor.Scene;
        var frames = scene.Frames;
        scene.Camera.SetFreeView(frames.ToGodot(target + from.Normalized * distance), frames.ToGodot(target));
        scene.Camera.Pose();
    }

    private (Vector3 Low, Vector3 High) Allowed()
    {
        var hall = Editor.Scene.HallBounds()!.Value;
        var low = hall.Position;
        low.Y = Math.Max(low.Y, (float)Editor.Scene.GroundHeight);
        var high = hall.End;
        return (new Vector3(Math.Min(low.X, _toolsBox0.Position.X), Math.Min(low.Y, _toolsBox0.Position.Y), Math.Min(low.Z, _toolsBox0.Position.Z)),
            new Vector3(Math.Max(high.X, _toolsBox0.End.X), Math.Max(high.Y, _toolsBox0.End.Y), Math.Max(high.Z, _toolsBox0.End.Z)));
    }

    private void ClampCase(string label, Func<Vector2> cursor, bool onFloor = false)
    {
        Do(() => PushCursor(cursor()));
        Wait(0.2);
        Do(() =>
        {
            Editor.Placement.Hover();
            var box = Editor.Scene.GhostBounds()!.Value;
            var (low, high) = Allowed();
            const float eps = 0.002f;
            var inside = box.Position.X >= low.X - eps && box.Position.Y >= low.Y - eps && box.Position.Z >= low.Z - eps
                && box.End.X <= high.X + eps && box.End.Y <= high.Y + eps && box.End.Z <= high.Z + eps;
            Check(inside, $"clamp {label}: the craft's box {box.Position}..{box.End} must stay inside the hall {low}..{high}");
            if (onFloor)
                Check(Math.Abs(box.Position.Y - low.Y) < 0.01f, $"clamp {label}: the craft must rest on the floor ({box.Position.Y:F3} against {low.Y:F3})");
            _tools["clamp " + label] = new { boxLow = new[] { box.Position.X, box.Position.Y, box.Position.Z }, boxHigh = new[] { box.End.X, box.End.Y, box.End.Z }, floor = low.Y, inside };
        });
    }

    private void AddToolsMove()
    {
        Do(() =>
        {
            Editor.ToolStrip.Choose(EditorHangarTool.Place);
            Editor.Scene.Camera.ClearFreeView();
            _toolsState = Editor.Draft.CaptureState();
            _toolsSnapshot = Editor.Draft.Entries.ToArray();
            Aim(Entry(0).AssemblyPose.Position, Front);
        });
        Wait(0.25);
        Do(() => ClickAim());
        Wait(0.3);
        Do(() =>
        {
            var placement = Editor.Placement;
            Check(placement.HoldingWholeCraft && placement.Placing, "a click on the root with the Place tool must take the whole craft into the hand");
            Check(Editor.Draft.MatchesState(_toolsState!), "taking the root must leave the draft as it is (no part detached, stages and symmetry kept)");
            Check(Editor.Scene.Ghosts.Count == _toolsSnapshot.Length, $"the ghost must be the whole craft ({Editor.Scene.Ghosts.Count} of {_toolsSnapshot.Length} parts)");
            var held = placement.HeldRootPosition!.Value;
            NearPose("lifting the craft must not move it", _toolsSnapshot[0].AssemblyPose.Position, held, 1e-3, Check);
            _toolsCursor = placement.Cursor;
            _toolsBox0 = Editor.Scene.GhostBounds()!.Value;
            Shot("editor-tools-lifted.png");
        });

        // The pointer moves: the point of the craft that was taken stays under it.
        Do(() => PushCursor(_toolsCursor + new Vector2(180, -90)));
        Wait(0.25);
        Do(() =>
        {
            var placement = Editor.Placement;
            var pixel = Pixel(placement.GripPoint!.Value);
            var error = (pixel - placement.Cursor).Length();
            var moved = (placement.HeldRootPosition!.Value - _toolsSnapshot[0].AssemblyPose.Position).Magnitude;
            _tools["move"] = new { gripPixelError = error, movedMetres = moved };
            var (aLow, aHigh) = Allowed();
            var gBox = Editor.Scene.GhostBounds()!.Value;
            Check(error < 2f, $"the grip point of the craft must stay under the pointer, it is {error:F2} px away (box {gBox.Position}..{gBox.End}, first box {_toolsBox0.Position}..{_toolsBox0.End}, allowed {aLow}..{aHigh}, hall {Editor.Scene.HallBounds()})");
            Check(moved > 0.3, $"the craft must follow the pointer, it moved {moved:F3} m");
            Shot("editor-tools-moved.png");
            _toolsHeld = placement.HeldRootPosition!.Value;
        });

        // From far away every edge of the view lies outside the hall: the box stays in, and rests on the floor at the bottom one.
        Do(() => FarCamera(_toolsSnapshot[0].AssemblyPose.Position, Front, 160));
        Wait(0.2);
        var size = new Func<Vector2>(() => View.GetVisibleRect().Size);
        ClampCase("bottom edge", () => new Vector2(size().X * 0.5f, size().Y - 2), onFloor: true);
        ClampCase("top edge", () => new Vector2(size().X * 0.5f, 2));
        ClampCase("left edge", () => new Vector2(2, size().Y * 0.5f));
        ClampCase("right edge", () => new Vector2(size().X - 2, size().Y * 0.5f));
        ClampCase("far corner", () => new Vector2(size().X - 2, size().Y - 2), onFloor: true);
        Do(() => Shot("editor-tools-clamped.png"));

        // Back to the first camera and the first spot, put down.
        Do(() =>
        {
            Editor.Scene.Camera.ClearFreeView();
            Aim(_toolsSnapshot[0].AssemblyPose.Position, Front);
            PushCursor(_toolsCursor + new Vector2(180, -90));
        });
        Wait(0.3);
        Do(() =>
        {
            Editor.Placement.Hover();
            _toolsHeld = Editor.Placement.HeldRootPosition!.Value;
            FlowCheckInput.Click(View, Editor.Placement.Cursor);
        });
        Wait(0.3);
        Do(() =>
        {
            Check(!Editor.Placement.Placing, "the click must put the craft down");
            var now = Editor.Draft.Entries;
            Check(now.Count == _toolsSnapshot.Length, $"the craft must keep its {_toolsSnapshot.Length} parts, it has {now.Count}");
            var back = _toolsSnapshot[0].AssemblyPose.Inverse;
            for (var i = 0; i < Math.Min(now.Count, _toolsSnapshot.Length); i++)
            {
                var a = _toolsSnapshot[i];
                var b = now[i];
                Check(a.EntryId == b.EntryId && a.ParentEntryId == b.ParentEntryId && a.SymmetryGroupId == b.SymmetryGroupId && a.Stage == b.Stage && a.ParentNodeKey == b.ParentNodeKey,
                    $"part {i} ({a.PartName}) must keep its id, parent, nodes, symmetry group and stage");
                var relativeBefore = back.Compose(a.AssemblyPose);
                var relativeAfter = now[0].AssemblyPose.Inverse.Compose(b.AssemblyPose);
                Check((relativeBefore.Position - relativeAfter.Position).Magnitude < 1e-6, $"part {i} ({a.PartName}) must keep its place relative to the root");
            }
            NearPose("the root must be where the craft was held", _toolsHeld, now[0].AssemblyPose.Position, 1e-6, Check);
            Check((now[0].AssemblyPose.Position - _toolsSnapshot[0].AssemblyPose.Position).Magnitude > 0.3, "the craft must have moved");
            var hidden = Enumerable.Range(0, Editor.Scene.PlacedCount).Count(i => Editor.Scene.HolderAt(i) is { Visible: false });
            Check(hidden == 0, $"every part must be drawn again after the craft is put down ({hidden} hidden)");
            Shot("editor-tools-put-down.png");
        });

        // A saved craft keeps its position through a load, and lifting it and putting it down on the spot moves it by nothing.
        Do(() =>
        {
            _toolsSavedPath = Editor.Save("Plan393 Move") ?? "";
            _toolsSnapshot = Editor.Draft.Entries.ToArray();
            Check(_toolsSavedPath.Length > 0 && Editor.LoadFile(_toolsSavedPath, "Plan393 Move", _toolsSavedPath), "the moved craft must save and load");
            NearPose("a loaded craft keeps its saved position", _toolsSnapshot[0].AssemblyPose.Position, Entry(0).AssemblyPose.Position, 1e-4, Check);
            Aim(Entry(0).AssemblyPose.Position, Front);
        });
        Wait(0.3);
        Do(() => ClickAim());
        Wait(0.3);
        Do(() =>
        {
            Check(Editor.Placement.HoldingWholeCraft, "the loaded craft's root must lift the whole craft");
            ClickAim();
        });
        Wait(0.3);
        Do(() =>
        {
            Check(!Editor.Placement.Placing, "the second click must put the craft down");
            NearPose("lifting a loaded craft and putting it down on the spot must not move it", _toolsSnapshot[0].AssemblyPose.Position, Entry(0).AssemblyPose.Position, 2e-3, Check);
            _toolsState = Editor.Draft.CaptureState();
            Aim(Entry(0).AssemblyPose.Position, Front);
        });
        Wait(0.3);
        Do(() => ClickAim());
        Wait(0.3);
        Do(() =>
        {
            Check(Editor.Placement.HoldingWholeCraft, "the root must lift the craft again");
            PressKey(Key.Escape);
        });
        Wait(0.3);
        Do(() =>
        {
            Check(!Editor.Placement.Placing, "Escape must put the craft back");
            Check(Editor.Draft.MatchesState(_toolsState!), "a cancelled lift must leave the draft exactly as it was");
            var hidden = Enumerable.Range(0, Editor.Scene.PlacedCount).Count(i => Editor.Scene.HolderAt(i) is { Visible: false });
            Check(hidden == 0, $"every part must be drawn after Escape ({hidden} hidden)");
        });
    }

    // ---- re-root ---------------------------------------------------------------------------------------------------------------------

    private void AddToolsReRoot()
    {
        Do(() =>
        {
            PressSegment(Editor.ToolStrip.Row, 3);
            Check(Editor.Draft.HangarTool == EditorHangarTool.ReRoot, "the Re-root button must set the Re-root tool");
            _toolsState = Editor.Draft.CaptureState();
            _toolsSnapshot = Editor.Draft.Entries.ToArray();
            Aim(Entry(IndexOf("fuelTank")).AssemblyPose.Position, Front);
        });
        Wait(0.25);
        Do(() =>
        {
            Editor.RefreshHoverNow();
            Check(Editor.Scene.Hovered.Count == 1 && Close(Editor.Scene.HoverColour, EditorScene.HoverPartColour), "with the Re-root tool the tank must be outlined blue (it is not the root)");
        });
        Do(() => ClickAim());
        Wait(0.4);
        Do(() =>
        {
            var tank = _toolsSnapshot.First(e => e.PartName == "fuelTank");
            var pod = _toolsSnapshot[0];
            var draft = Editor.Draft;
            Check(draft.RootEntryId == tank.EntryId && draft.Entries[0].EntryId == tank.EntryId, "the clicked tank must be the root and the first entry");
            Check(draft.Entries.Count == _toolsSnapshot.Length, "re-rooting must keep every part");
            var podNow = draft.Entries.First(e => e.EntryId == pod.EntryId);
            Check(podNow.ParentEntryId == tank.EntryId && podNow.ParentNodeKey == tank.ChildNodeKey && podNow.ChildNodeKey == tank.ParentNodeKey,
                $"the pod must hang under the tank by the swapped nodes (parent {podNow.ParentEntryId}, nodes {podNow.ParentNodeKey}/{podNow.ChildNodeKey})");
            Check(draft.Entries.First(e => e.EntryId == tank.EntryId).ParentEntryId is null, "the new root has no parent");
            foreach (var before in _toolsSnapshot)
            {
                var after = draft.Entries.First(e => e.EntryId == before.EntryId);
                Check(after.AssemblyPose.Equals(before.AssemblyPose) && after.SymmetryGroupId == before.SymmetryGroupId && after.Stage == before.Stage, $"{before.PartName} must keep its pose, symmetry group and stage");
                Check(draft.IsConnectedToRoot(before.EntryId), $"{before.PartName} must stay connected");
            }
            Check(Editor.Scene.PlacedCount == draft.Entries.Count, "the scene must be drawn again");
            Check(draft.HangarTool == EditorHangarTool.Place, $"after re-rooting the editor must be back in place mode, the tool is {draft.HangarTool} (plan 628)");
            Check(Editor.TopBar.StatusText.Contains("Re-rooted", StringComparison.Ordinal), $"the status line must say so: {Editor.TopBar.StatusText}");
            _tools["reroot"] = new { root = draft.Entries[0].PartName, podParent = podNow.ParentEntryId, podNodes = podNow.ParentNodeKey + "/" + podNow.ChildNodeKey };
            Shot("editor-tools-rerooted.png");
            Aim(Entry(0).AssemblyPose.Position, Front);
        });
        Wait(0.25);
        Do(() =>
        {
            PressSegment(Editor.ToolStrip.Row, 3); // plan 628: re-rooting left the Re-root tool
            Editor.RefreshHoverNow();
            Check(Editor.Scene.Hovered.Count == 1 && Close(Editor.Scene.HoverColour, EditorScene.HoverRootColour), "the new root must be outlined green");
            _toolsState = Editor.Draft.CaptureState();
            ClickAim();
        });
        Wait(0.3);
        Do(() =>
        {
            Check(Editor.Draft.MatchesState(_toolsState!), "a click on the root with the Re-root tool must change nothing");
            Check(Editor.TopBar.StatusText.Contains("already", StringComparison.Ordinal), $"the status line must say the part already is the root: {Editor.TopBar.StatusText}");
        });

        // Saved and loaded the tree is the same.
        Do(() =>
        {
            var path = Editor.Save("Plan393 Reroot");
            Check(path is not null, "the re-rooted craft must save");
            var loaded = path is null ? null : EditorCraftFiles.Load(path, Editor.PartCatalogue, out _, out _);
            Check(loaded is not null, "the re-rooted craft must load back");
            if (loaded is null)
                return;
            var draft = Editor.Draft;
            Check(loaded.Entries.Count == draft.Entries.Count && loaded.Entries[0].PartName == "fuelTank", "the loaded craft must have the tank as its root");
            Check(loaded.Entries.Select(e => e.Stage).SequenceEqual(draft.Entries.Select(e => e.Stage)), "the stages must survive");
            Check(loaded.Entries.Count(e => e.SymmetryGroupId is not null) == draft.Entries.Count(e => e.SymmetryGroupId is not null), "the symmetry groups must survive");
            for (var i = 0; i < Math.Min(loaded.Entries.Count, draft.Entries.Count); i++)
            {
                var a = draft.Entries[i];
                var b = loaded.Entries[i];
                var parentA = a.ParentEntryId is null ? "" : draft.Entries.First(e => e.EntryId == a.ParentEntryId).PartName + draft.Entries.ToList().FindIndex(e => e.EntryId == a.ParentEntryId);
                var parentB = b.ParentEntryId is null ? "" : loaded.Entries.First(e => e.EntryId == b.ParentEntryId).PartName + loaded.Entries.ToList().FindIndex(e => e.EntryId == b.ParentEntryId);
                Check(a.PartName == b.PartName && parentA == parentB && (a.AssemblyPose.Position - b.AssemblyPose.Position).Magnitude < 1e-4, $"part {i} ({a.PartName}) must load with the same parent and place");
            }
            _toolsState = Editor.Draft.CaptureState();
            Editor.CommitHistory();
        });

        // Undo and redo put the pod back as the root and the tank again.
        Do(() => CtrlKey(Key.Z));
        Wait(0.2);
        Do(() =>
        {
            Check(Editor.Draft.RootEntryId == _toolsSnapshot[0].EntryId, "Ctrl+Z must make the pod the root again");
            var undone = Editor.Draft.Entries.ToArray();
            Check(undone.Select(e => (e.EntryId, e.ParentEntryId, e.ParentNodeKey, e.ChildNodeKey)).SequenceEqual(_toolsSnapshot.Select(e => (e.EntryId, e.ParentEntryId, e.ParentNodeKey, e.ChildNodeKey))), "Ctrl+Z must restore every link as it was");
        });
        Do(() => CtrlKey(Key.Y));
        Wait(0.2);
        Do(() => Check(Editor.Draft.Entries[0].PartName == "fuelTank", "Ctrl+Y must make the tank the root again"));
        Do(() => CtrlKey(Key.Z));
        Wait(0.2);
        Do(() =>
        {
            Check(Editor.Draft.Entries[0].EntryId == _toolsSnapshot[0].EntryId, "Ctrl+Z again must put the pod back");
            CtrlKey(Key.Z, shift: true);
        });
        Wait(0.2);
        Do(() =>
        {
            Check(Editor.Draft.Entries[0].PartName == "fuelTank", "Ctrl+Shift+Z must redo the re-root");
            Editor.ToolStrip.Choose(EditorHangarTool.Place);
        });
    }

    // ---- undo and redo -----------------------------------------------------------------------------------------------------------------

    private void Step(string label)
    {
        Wait(0.5);
        Do(() =>
        {
            var depth = Editor.History.UndoDepth - _toolsBaseDepth;
            _checkpoints.Add(Editor.Draft.CaptureState());
            Check(depth == _checkpoints.Count - 1, $"undo step '{label}': the history must hold {_checkpoints.Count - 1} steps beyond the start, it holds {depth}");
            _tools["step " + label] = new { parts = Editor.Draft.Entries.Count, undoDepth = Editor.History.UndoDepth };
        });
    }

    /// <summary>How many edits the undo sequence makes (the script is built before it runs, so the loops cannot read the checkpoints).</summary>
    private const int UndoSteps = 10;

    private void AddToolsUndo()
    {
        Do(() =>
        {
            _tools["beforeClear"] = new { parts = Editor.Draft.Entries.Count, root = Editor.Draft.Entries[0].PartName, depth = Editor.History.UndoDepth };
            Editor.Placement.Cancel();
            Editor.Clear();
            Editor.ToolStrip.Choose(EditorHangarTool.Place);
            Editor.Scene.Camera.ClearFreeView();
            Editor.FrameDraft();
        });
        Wait(0.5);
        Do(() =>
        {
            _checkpoints.Clear();
            _checkpoints.Add(Editor.Draft.CaptureState());
            _toolsBaseDepth = Editor.History.UndoDepth;
            Check(Editor.Draft.Entries.Count == 0, "the craft must be empty after Clear");
        });
        var engineId = "";
        var tankId = "";
        Do(() => PickFromCatalogue("mk1pod_v2"));
        Step("root");
        Place("undo tank", "fuelTank", () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "fuelTank", "node_stack_top"), () => Front);
        Do(() => tankId = Entry(1).EntryId);
        Step("tank");
        Place("undo engine", "liquidEngine2-2_v2", () => NodeWorld(1, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "liquidEngine2-2_v2", "node_stack_top"), () => Front);
        Do(() =>
        {
            engineId = Entry(2).EntryId;
            Editor.Scene.Camera.ClearFreeView();
        });
        Step("engine");
        Do(() => PressVariant(engineId, "DoubleBell"));
        Do(() => Editor.PartWindows.CloseAll());
        Step("variant");
        Do(() => PressSegment(Editor.Symmetry.CountRow, 1));
        Place("undo fin pair", "basicFin", () => Entry(1).AssemblyPose.Position + new Vec3(0, -0.6, 0), () => Az(135));
        Step("fins");
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count(e => e.PartName == "basicFin") == 2, "the fins must come as a pair");
            Editor.Draft.AddStage();
            Editor.StagingColumn.Drop("part:" + engineId, 0);
        });
        Step("stage");
        Do(() =>
        {
            Editor.SetActionGroupsMode(true);
            Editor.ActionGroups.SelectGroup(Periapsis.Sim.Craft.ActionGroupFlags.Custom01);
            Editor.ActionGroups.SelectEntry(engineId);
            Editor.ActionGroups.Toggle(0);
            Editor.SetActionGroupsMode(false);
            Check(Editor.Draft.ActionAssignmentsOf(engineId) is { IsEmpty: false }, "the action group assignment must be in the draft");
        });
        Step("action group");
        Do(() =>
        {
            Editor.Scene.Camera.ClearFreeView();
            Aim(Entry(0).AssemblyPose.Position, Front);
        });
        Wait(0.25);
        Do(() => ClickAim());
        Wait(0.3);
        Do(() => PushCursor(Editor.Placement.Cursor + new Vector2(120, -60)));
        Wait(0.25);
        Do(() => FlowCheckInput.Click(View, Editor.Placement.Cursor));
        Step("move craft");
        Do(() => Check(Editor.Draft.TryApplyLocalDelta(tankId, new Pose(Vec3.Zero, Quat.FromAxisAngle(Vec3.UnitY, 0.6)), clampTranslation: false), "the tank must turn"));
        Step("rotate");
        Do(() =>
        {
            Editor.Scene.Camera.ClearFreeView();
            Aim(Entry(2).AssemblyPose.Position + new Vec3(0, -0.6, 0), Front);
        });
        Wait(0.25);
        Do(() => ClickAim());
        Wait(0.3);
        Do(() =>
        {
            Check(Editor.Placement.Placing && Editor.Placement.Hand?.Name == "liquidEngine2-2_v2", $"a click on the engine must pick it up, the hand holds {Editor.Placement.Hand?.Name}");
            Editor.Placement.Discard();
        });
        Step("remove");
        Do(() =>
        {
            Check(Editor.Draft.Entries.All(e => e.EntryId != engineId), "the engine must be gone");
            _report["undoSteps"] = _checkpoints.Count - 1;
            Check(_checkpoints.Count - 1 == UndoSteps, $"the sequence must make {UndoSteps} steps, it made {_checkpoints.Count - 1}");
        });

        // Ten Ctrl+Z walk back through every checkpoint; one more does nothing.
        for (var k = UndoSteps; k >= 1; k--)
        {
            var index = k;
            Do(() => CtrlKey(Key.Z));
            Wait(0.2);
            Do(() =>
            {
                Check(Editor.Draft.MatchesState(_checkpoints[index - 1]), $"Ctrl+Z must restore checkpoint {index - 1} ({Editor.Draft.Entries.Count} parts)");
                Check(Editor.Scene.PlacedCount == Editor.Draft.Entries.Count, "the scene must be drawn from the restored draft");
            });
        }
        // The step before the first one is the Clear: undoing it brings back the craft that was cleared; redoing it empties the building again.
        Do(() => CtrlKey(Key.Z));
        Wait(0.2);
        Do(() =>
        {
            _tools["afterUndoClear"] = new { parts = Editor.Draft.Entries.Count, root = Editor.Draft.Entries.Count > 0 ? Editor.Draft.Entries[0].PartName : "", depth = Editor.History.UndoDepth };
            Check(Editor.Draft.Entries.Count == 12 && Editor.Draft.Entries[0].PartName == "fuelTank", $"undoing the Clear must bring the cleared craft back ({Editor.Draft.Entries.Count} parts)");
        });
        Do(() => CtrlKey(Key.Y));
        Wait(0.2);
        Do(() => Check(Editor.Draft.MatchesState(_checkpoints[0]) && Editor.Draft.Entries.Count == 0, "redoing the Clear must empty the building again")); 
        for (var k = 1; k <= UndoSteps; k++)
        {
            var index = k;
            var shift = k % 2 == 0;
            Do(() =>
            {
                if (shift)
                    CtrlKey(Key.Z, shift: true);
                else
                    CtrlKey(Key.Y);
            });
            Wait(0.2);
            Do(() => Check(Editor.Draft.MatchesState(_checkpoints[index]), $"{(shift ? "Ctrl+Shift+Z" : "Ctrl+Y")} must restore checkpoint {index} ({Editor.Draft.Entries.Count} parts)"));
        }
        Do(() =>
        {
            Check(!Editor.History.CanRedo, "everything must be redone");
            Check(Editor.Draft.Entries.Count == 4 && Editor.Draft.Entries.All(e => e.EntryId != engineId), "the last state has the pod, tank and fins");
            Shot("editor-tools-redone.png");
        });
    }

    // ---- saving over its own file ------------------------------------------------------------------------------------------------------

    private void AddToolsSaveOver()
    {
        Do(() =>
        {
            Check(_toolsSavedPath.Length > 0 && File.Exists(_toolsSavedPath), "the earlier save must be a file");
            var folder = Path.GetDirectoryName(_toolsSavedPath)!;
            var before = Directory.GetFiles(folder).Length;
            Check(Editor.LoadFile(_toolsSavedPath, "Plan393 Move", _toolsSavedPath), "the saved craft must load");
            Check(Editor.SavedPath == _toolsSavedPath && Editor.TypedShipName == "Plan393 Move", "the editor must remember the craft's file and name");
            Editor.Draft.MoveWholeCraft(new Pose(new Vec3(1, 1, 1), Entry(0).AssemblyPose.Rotation));
            var again = Editor.Save("Plan393 Move");
            Check(again == _toolsSavedPath, $"saving with the same name must write over the same file, it wrote {again}");
            Check(Directory.GetFiles(folder).Length == before, "no second file may appear");
            var other = Editor.Save("Plan393 Other");
            Check(other is not null && other != _toolsSavedPath && Directory.GetFiles(folder).Length == before + 1, "another name must make another file");
            _tools["saveOver"] = new { file = Path.GetFileName(_toolsSavedPath), files = Directory.GetFiles(folder).Length };

            // Plan 1180: clearing resets the name and forgets the file, so the next save makes a new file and leaves the earlier craft alone.
            var bytesBefore = File.ReadAllBytes(_toolsSavedPath);
            var craftsBefore = Directory.GetFiles(folder, "*.craft").Length;
            Editor.Clear();
            Check(Editor.SavedPath is null, "clearing must forget the saved file");
            Check(Editor.TypedShipName == EditorCraftFiles.DefaultNewCraftName, $"the name field must read the default after a clear, it reads {Editor.TypedShipName}");
            Check(EditorCraftFiles.IsUntitled(Editor.TypedShipName), "the default name must count as unnamed");
            Check(Editor.Undo() && Editor.Draft.Entries.Count > 0, "undo must bring the cleared parts back");
            Check(Editor.Save(Editor.TypedShipName!) is null, "a craft still under the default name must not save");
            var fresh = Editor.Save("Plan393 Fresh");
            Check(fresh is not null && fresh != _toolsSavedPath && Directory.GetFiles(folder, "*.craft").Length == craftsBefore + 1, "a save after a clear must make a new file");
            _tools["clearName"] = new { name = Editor.TypedShipName, savedPathNull = Editor.SavedPath is null, craftsBefore, craftsAfter = Directory.GetFiles(folder, "*.craft").Length, earlierUnchanged = bytesBefore.AsSpan().SequenceEqual(File.ReadAllBytes(_toolsSavedPath)) };
        });
    }
}
