// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Data.Scene;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The checks of plan 309 inside the <c>editor</c> scenario (and the markers inside <c>editor-plane</c>): the centre-of-mass and centre-of-thrust markers, the autosave
/// (written on Return and on Launch, restored when the building is entered again) and the Clear button with its confirmation.
/// </summary>
public sealed partial class EditorCheck
{
    private VesselEditor? _autosaveEditor;
    private EditorAssemblyDraft? _autosaveDraft;
    private string _autosavePath = "";

    private string? _autosaveName;

    private string AutosaveFile => EditorCraftFiles.AutosavePath(new GameFolder(_flow.SavesRoot).EditorPath(Flight!.ActiveGameSlug!), EditorFacility.VAB);

    /// <summary>The thrust centre worked out here from the entries and the install's engine thrusts, not through the shared rule: the weighted mean of the engine parts' origins.</summary>
    private Vec3? IndependentThrustCentre()
    {
        var weighted = Vec3.Zero;
        var total = 0.0;
        foreach (var entry in Editor.Draft.Entries)
        {
            var thrust = Editor.Models.Definition(entry.PartName) is { } def ? DemoEngineModule.TryReadStockEngineThrust(def) : 0.0;
            if (thrust <= 0)
                continue;
            weighted += entry.AssemblyPose.Position * thrust;
            total += thrust;
        }
        return total > 0 ? weighted / total : null;
    }

    /// <summary>
    /// With the markers shown: each is where the draft snapshot's centre of mass and the independently weighted thrust centre project on screen (0.5 px), inside the view, and
    /// the picture has the marker's colour under it (yellow for mass, cyan for thrust). Writes <c>editor-centres-&lt;label&gt;.png</c>.
    /// </summary>
    private void CheckCentres(string label)
    {
        var scene = Editor.Scene;
        var camera = scene.Camera;
        var frames = scene.Frames;
        // Plan 654: the launch mass distribution: the fuel as set and the people seated, not the dry snapshot.
        var expectedCom = EditorCentres.Compute(Editor.Draft, Editor.PartCatalogue, Editor.Densities, Editor.CrewMassKgByEntry(Editor.Draft)).CentreOfMass;
        // Plan 448: the marker sits at the nozzles' thrust transforms; the part-origin mean worked out above is reported beside it (the offset is the point of the change).
        var originCot = IndependentThrustCentre();
        var expectedCot = scene.NozzleThrustCentre(Editor.Draft);
        var report = new Dictionary<string, object?>
        {
            ["shown"] = Editor.CentresShown,
            ["parts"] = Editor.Draft.Entries.Count,
            ["comAssembly"] = new[] { expectedCom.X, expectedCom.Y, expectedCom.Z },
            ["cotAssembly"] = expectedCot is { } c ? new[] { c.X, c.Y, c.Z } : null,
            ["cotPartOriginsAssembly"] = originCot is { } o ? new[] { o.X, o.Y, o.Z } : null,
            ["cotNozzleOffsetMetres"] = expectedCot is { } n && originCot is { } p ? (n - p).Magnitude : null,
        };
        Check(Editor.CentresShown, $"{label}: the markers must be shown");
        // Plan 594: the "CoM off thrust" readout shows the perpendicular distance from the CoM to the thrust line, while both markers are shown.
        if (Editor.Centres is { } shownCentres && EditorCentres.ThrustLineOffset(shownCentres) is { } offset)
        {
            var text = Editor.ToolStrip.ThrustOffsetText;
            report["thrustOffsetMetres"] = offset;
            report["thrustOffsetText"] = text;
            Check(Editor.ThrustShown && text == $"CoM off thrust {offset:0.00} m", $"{label}: the readout must read the CoM's distance from the thrust line ({offset:0.00} m), was '{text}'");
        }
        var image = GetViewport().GetTexture().GetImage();
        var imageScale = image.GetWidth() / GetViewport().GetVisibleRect().Size.X;
        Marker("com", scene.CentreOfMassMarker, expectedCom, new Color(1, 1, 0));
        Marker("cot", scene.CentreOfThrustMarker, expectedCot, new Color(0, 1, 1));
        _report["centres-" + label] = report;
        Shot($"editor-centres-{label}.png");

        void Marker(string name, MeshInstance3D marker, Vec3? expected, Color colour)
        {
            Check(marker.Visible == (expected is not null), $"{label}: the {name} marker must be shown exactly when the craft has that centre");
            if (expected is not { } point)
                return;
            var world = frames.ToGodot(point);
            var expectedScreen = camera.UnprojectPosition(world);
            var markerScreen = camera.UnprojectPosition(marker.GlobalPosition);
            var delta = (expectedScreen - markerScreen).Length();
            var inView = !camera.IsPositionBehind(world) && GetViewport().GetVisibleRect().HasPoint(expectedScreen);
            // The pixel at the marker (a unshaded sphere, 0.2 m): its colour, searched in a small box in case the sphere is a pixel off.
            var best = 0.0;
            var at = (Vector2I)(markerScreen * imageScale);
            // Plan 577: +-4 px, not 2: the centre-of-thrust arrow (plan 573) runs through the centre-of-mass sphere on this craft and covers its middle.
            for (var dy = -4; dy <= 4; dy++)
            {
                for (var dx = -4; dx <= 4; dx++)
                {
                    var x = at.X + dx;
                    var y = at.Y + dy;
                    if (x < 0 || y < 0 || x >= image.GetWidth() || y >= image.GetHeight())
                        continue;
                    var p = image.GetPixel(x, y);
                    best = Math.Max(best, 1.0 - (Math.Abs(p.R - colour.R) + Math.Abs(p.G - colour.G) + Math.Abs(p.B - colour.B)) / 3.0);
                }
            }
            report[name] = new Dictionary<string, object?>
            {
                ["expectedScreen"] = $"{expectedScreen.X:F2},{expectedScreen.Y:F2}",
                ["markerScreen"] = $"{markerScreen.X:F2},{markerScreen.Y:F2}",
                ["deltaPixels"] = Math.Round(delta, 4),
                ["inView"] = inView,
                ["colourMatch"] = Math.Round(best, 3),
            };
            Check(delta < 0.5, $"{label}: the {name} marker must be at the projected centre, {delta:F2} px off");
            Check(inView, $"{label}: the {name} marker must be inside the view");
            Check(best > 0.8, $"{label}: the picture must show the {name} marker's colour at its position (match {best:F2})");
        }
    }

    private void AddCentresAndAutosave()
    {
        // 1. The markers: off until the CoM/CoT button is pressed, then on the shared centres of the loaded 12-part craft.
        Do(() =>
        {
            Editor.Scene.Camera.ClearFreeView();
            Editor.FrameDraft();
            Editor.Scene.Camera.Distance = 14;
            Check(!Editor.CentresShown && !Editor.ThrustShown && !Editor.Scene.CentreOfMassMarker.Visible && !Editor.Scene.CentreOfThrustMarker.Visible, "the markers must start hidden");
            // Plan 573: every toolbar button has an icon and a tooltip naming it; the CoM and CoT buttons are separate toggles.
            var strip = Editor.ToolStrip;
            var buttons = new (string Name, Button? Button)[] { ("Clear", strip.ClearButton), ("CoM", strip.MarkersButton), ("CoT", strip.ThrustButton), ("CoL", strip.LiftButton) };
            var buttonReport = new List<string>();
            foreach (var (name, button) in buttons)
            {
                var ok = button is not null && button.Icon is not null && button.TooltipText.StartsWith(name, StringComparison.Ordinal);
                buttonReport.Add($"{name}: icon={(button?.Icon is { } icon ? $"{icon.GetWidth()}x{icon.GetHeight()}" : "none")} text='{button?.Text}' tooltip='{button?.TooltipText}'");
                Check(ok, $"the {name} button must have an icon and a tooltip that names it");
            }
            _report["editorToolbarButtons"] = buttonReport;
            strip.ThrustButton!.EmitSignal(BaseButton.SignalName.Pressed);
            Check(Editor.ThrustShown && !Editor.CentresShown && Editor.Scene.CentreOfThrustMarker.Visible && Editor.Scene.CentreOfThrustArrow.Visible && !Editor.Scene.CentreOfMassMarker.Visible, "CoT alone must show the thrust marker and its arrow, not the CoM marker");
            var cot = Editor.Centres!.Value;
            _report["cotAlone"] = new { Centre = cot.CentreOfThrust?.ToString(), Direction = cot.ThrustDirection?.ToString(), Arrow = Editor.Scene.CentreOfThrustArrow.GlobalPosition.ToString(), ArrowUp = (Editor.Scene.CentreOfThrustArrow.GlobalTransform.Basis.Y).ToString() };
            // Plan 573: a loose (ghost) part moves no centre.
            var comBefore = cot.CentreOfMass;
            Editor.Draft.PlaceFree("fuelTank", new Pose(new Vec3(30, -5, 0), Quat.Identity), 40.0);
            Editor.RefreshCentres();
            var comAfter = Editor.Centres!.Value.CentreOfMass;
            _report["looseCentreShift"] = (comAfter - comBefore).Magnitude;
            Check((comAfter - comBefore).Magnitude < 1e-9, "a loose part must not move the centre of mass");
            Editor.Draft.Detach(Editor.Draft.Entries[Editor.Draft.Entries.Count - 1].EntryId);
            Editor.RefreshCentres();
            strip.MarkersButton!.EmitSignal(BaseButton.SignalName.Pressed);
            Check(Editor.CentresShown && Editor.ThrustShown, "both markers must be on");
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => CheckCentres("built"));
        // A change of the draft moves them: a tank nudged up 0.5 m through the draft's own move operation.
        Do(() =>
        {
            var before = Editor.Draft.Snapshot(Editor.PartCatalogue.ByName).CentreOfMass;
            var tank = Editor.Draft.Entries.ToList().FindIndex(e => e.PartName == "fuelTank");
            Check(tank >= 0, "the built craft must hold a fuel tank");
            Check(Editor.Draft.TryApplyLocalDelta(Editor.Draft.Entries[tank].EntryId, new Pose(new Vec3(0, 0.5, 0), Quat.Identity), clampTranslation: false), "a tank nudge must apply");
            Editor.Scene.RefreshPoses(Editor.Draft);
            Editor.RefreshCentres();
            var after = Editor.Centres!.Value.CentreOfMass;
            _report["centresMovedByNudge"] = (after - before).Magnitude;
            Check((after - before).Magnitude > 1e-4, "moving a part must move the centre of mass marker's target");
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => CheckCentres("nudged"));
        Do(() => Check(Editor.LoadFile(_savedPath!), "the saved craft must reload after the nudge"));

        // 2. Clear: the button asks first; Cancel keeps the craft, Clear empties the draft, the scene and the staging column.
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == 12, "twelve parts before Clear");
            Editor.ToolStrip.ClearButton!.EmitSignal(BaseButton.SignalName.Pressed);
            Check(Editor.OpenConfirm is not null, "Clear must ask before it empties the draft");
            _report["clearPrompt"] = Editor.OpenConfirm?.Message;
        });
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Shot("editor-clear-confirm.png");
            Editor.OpenConfirm?.CancelButton?.EmitSignal(BaseButton.SignalName.Pressed);
            Check(Editor.OpenConfirm is null && Editor.Draft.Entries.Count == 12 && Editor.Scene.PlacedCount == 12, "Cancel must keep the craft");
            Editor.ToolStrip.ClearButton!.EmitSignal(BaseButton.SignalName.Pressed);
            Editor.OpenConfirm?.ConfirmButton?.EmitSignal(BaseButton.SignalName.Pressed);
        });
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            _report["clearedParts"] = Editor.Draft.Entries.Count;
            _report["clearedPlaced"] = Editor.Scene.PlacedCount;
            _report["clearedStagingChips"] = Editor.StagingColumn.Cards.Sum(c => c.Chips.Count) + Editor.StagingColumn.Unstaged.Count;
            _report["clearedStatus"] = Editor.TopBar.StatusText;
            Check(Editor.OpenConfirm is null && Editor.Draft.Entries.Count == 0, "Clear must empty the draft");
            Check(Editor.Scene.PlacedCount == 0, "Clear must empty the scene");
            Check(Editor.StagingColumn.Cards.Sum(c => c.Chips.Count) + Editor.StagingColumn.Unstaged.Count == 0, "Clear must empty the staging column");
            Check(!Editor.Scene.CentreOfMassMarker.Visible && !Editor.Scene.CentreOfThrustMarker.Visible && Editor.Centres is null, "an empty craft shows no centre markers");
            Shot("editor-cleared.png");
        });
        Do(() =>
        {
            Editor.ToolStrip.MarkersButton!.EmitSignal(BaseButton.SignalName.Pressed);
            Editor.ToolStrip.ThrustButton!.EmitSignal(BaseButton.SignalName.Pressed);
        });

        // 3. Autosave: Return writes it, a new editor on re-entry restores an equal draft.
        Do(() =>
        {
            Check(Editor.LoadFile(_savedPath!), "the saved craft must load for the autosave check");
            _autosaveEditor = Editor;
            _autosaveDraft = Editor.Draft;
            _autosavePath = AutosaveFile;
            _autosaveName = Editor.TypedShipName;
            Check(!string.IsNullOrEmpty(_autosaveName), "the loaded craft must show a name before Return");
            _report["autosavePath"] = _autosavePath;
            if (File.Exists(_autosavePath))
                File.Delete(_autosavePath);
            Editor.TopBar.ReturnButton!.EmitSignal(BaseButton.SignalName.Pressed);
        });
        Do(() =>
        {
            Check(Flight!.ActiveEditor is null, "Return must give the screen back to the hub");
            Check(File.Exists(_autosavePath), "Return must write " + Path.GetFileName(_autosavePath));
            var back = EditorCraftFiles.Load(_autosavePath, _catalogue, out _, out var error);
            Check(back is not null, "the autosave must load: " + error);
            if (back is not null)
            {
                var difference = Compare(_autosaveDraft!, back, Tolerance, out var largest);
                _report["autosaveOnReturn"] = difference ?? "equal";
                _report["autosaveOnReturnLargestDelta"] = largest;
                Check(difference is null, "the Return autosave must equal the draft: " + difference);
            }
            _report["autosaveBytes"] = File.Exists(_autosavePath) ? new FileInfo(_autosavePath).Length : 0;
            Flight.ForgetEditors();
        });
        // A new editor: the game's next session. It must open with the craft left behind.
        OpenAndWait(CraftFacility.Vab);
        Do(() =>
        {
            Check(!ReferenceEquals(Editor, _autosaveEditor), "re-entry must build a fresh editor");
            var difference = Compare(_autosaveDraft!, Editor.Draft, Tolerance, out var largest);
            _report["autosaveRestored"] = difference ?? "equal";
            _report["autosaveRestoredParts"] = Editor.Draft.Entries.Count;
            _report["autosaveRestoredLargestDelta"] = largest;
            _report["autosaveRestoredStatus"] = Editor.TopBar.StatusText;
            Check(Editor.Draft.Entries.Count == 12 && difference is null, "entering the building must restore the autosaved craft: " + difference);
            Check(Editor.Scene.PlacedCount == 12, "the restored craft must be drawn");
            _report["autosaveNameBeforeReturn"] = _autosaveName;
            _report["autosaveNameRestored"] = Editor.TypedShipName;
            Check(Editor.TypedShipName == _autosaveName, $"re-entry must restore the ship name '{_autosaveName}', the name field holds '{Editor.TypedShipName}'");
            // The launch file is what the next step spawns; the autosave must follow it.
            File.Delete(_autosavePath);
        });
    }

    /// <summary>After the launch: the autosave exists and is the launched craft's file.</summary>
    private void CheckAutosaveAfterLaunch()
    {
        var exists = File.Exists(_autosavePath);
        _report["autosaveOnLaunch"] = exists;
        Check(exists, "Launch must write " + Path.GetFileName(_autosavePath));
        if (!exists || Flight!.LastLaunchedCraft is not { } launched)
            return;
        var same = File.ReadAllText(_autosavePath) == File.ReadAllText(launched);
        _report["autosaveOnLaunchEqualsLaunchFile"] = same;
        Check(same, "the Launch autosave must be the launch file");
        var launchedName = EditorCraftFiles.ShipNameOf(File.ReadAllText(_autosavePath));
        _report["autosaveNameOnLaunch"] = launchedName;
        Check(!string.IsNullOrEmpty(_autosaveName) && launchedName == _autosaveName, $"the Launch autosave must carry the ship name '{_autosaveName}', it has '{launchedName}'");
    }
}
