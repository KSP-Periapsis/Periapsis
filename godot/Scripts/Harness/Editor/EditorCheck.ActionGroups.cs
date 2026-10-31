// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Sim.Craft;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-actiongroups</c> scenario (plan 375): the vessel editor's Action Groups mode and the flight keys, through the real input path. The standard 12-part build (a pod, a
/// tank, an engine, three radial decouplers with a booster each, two fins, a panel) is assigned in the mode: a click on the engine picks it and its actions go to Custom 01 (activate)
/// and Abort (shutdown) through the panel's buttons; the three radial decouplers (a symmetry set, picked directly because their boosters hide them from a click) go to Custom 03 with
/// one assignment, and the whole set shows in the group; an x takes an entry out and it is put back. Save, load back and the contents are the same; Launch; in flight the keys 3, 1
/// and Backspace run the groups (the boosters leave, the engine starts, then the abort shuts it down), the part window lists the groups and no HUD chip or abort button exists.
/// Arguments as for <c>editor</c>. Writes <c>harness-editor-actiongroups.json</c> and <c>actiongroups-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The plan 375 scenario.</summary>
    public const string ActionGroupsScenario = "editor-actiongroups";

    private bool _actionGroupsMode;
    private readonly Dictionary<string, object?> _ag = new();
    private string? _agEngine;
    private string? _agSaved;

    private EditorActionGroupsPanel Groups => Editor.ActionGroups;

    private void PressGroup(ActionGroupFlags group) => Groups.GroupButtons[group].EmitSignal(BaseButton.SignalName.Pressed);

    private void AddActionGroupsScript()
    {
        OpenAndWait(CraftFacility.Vab);
        Do(() => _report["actionGroups"] = _ag);
        AddBuild();

        // 1. The mode: the panels swap, the groups are listed (no Stage), defaults need no editing.
        Do(() =>
        {
            Check(!Editor.ActionGroupsMode, "the editor starts in Parts mode");
            Editor.TopBar.ActionGroupsButton!.EmitSignal(BaseButton.SignalName.Pressed);
        });
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            Check(Editor.ActionGroupsMode && Groups.Visible, "the button must switch to Action Groups mode");
            Check(!Editor.Catalogue.Visible && !Editor.ToolStrip.Visible && !Editor.StagingColumn.Visible && !Editor.Symmetry.Visible, "the catalogue, tool strip, symmetry bar and staging column must be hidden in the mode");
            _ag["groupsListed"] = Groups.GroupButtons.Keys.Select(g => g.ToString()).ToArray();
            Check(Groups.GroupButtons.Count == 16 && !Groups.GroupButtons.ContainsKey(ActionGroupFlags.Stage), "sixteen groups are listed and Stage is not one");
            Check(EditorActionGroups.Count(Editor.Draft, Editor.PartCatalogue, ActionGroupFlags.Gear) == 0, "this craft has no leg: Gear starts empty");
            var lights = EditorActionGroups.Contents(Editor.Draft, Editor.PartCatalogue, ActionGroupFlags.Light);
            _ag["defaultLightRows"] = lights.Select(r => r.PartName + ": " + r.Action.Label).ToArray();
            Check(lights.Count == 1 && lights[0].PartName == "mk1pod_v2", "the only default Light action is the pod's cabin light (no editing needed)");
            Shot("actiongroups-editor-mode.png");
        });

        // 1b. Plan 806: a career game's building level gates the groups (real FacilityLevels and limits table; the gate is the one the editor installs, fed by them).
        Do(() =>
        {
            var levels = new Periapsis.Sim.Career.FacilityLevels("Career", Periapsis.Sim.Career.CareerState.ForNewGame("Career", Periapsis.Sim.Career.DifficultyPresets.ForMode("Career")), 1,
                Periapsis.Sim.Career.FacilityPrices.None, null, null, Periapsis.Sim.Career.FacilityLimitsTable.Default);
            var original = Groups.GroupGate;
            Groups.GroupGate = g => Periapsis.Sim.Career.FacilityLimitRules.ActionGroupRefusal(levels, CraftFacility.Vab, g);
            var report = new Dictionary<string, object?>();
            _ag["facilityGate"] = report;
            foreach (var level in new[] { 1, 2, 3 })
            {
                levels.SetLevel(Periapsis.Sim.Career.FacilityBuildings.Vab, level);
                var lockedBasic = Groups.IsLocked(ActionGroupFlags.Gear);
                var lockedCustom = Groups.IsLocked(ActionGroupFlags.Custom01);
                PressGroup(ActionGroupFlags.Gear);
                Groups.Refresh(force: true);
                var basicText = Groups.LockText;
                PressGroup(ActionGroupFlags.Custom01);
                Groups.Refresh(force: true);
                var customText = Groups.LockText;
                report["level" + level] = new { lockedBasic, lockedCustom, basicText, customText };
                Check(lockedBasic == (level < 2) && lockedCustom == (level < 3), $"level {level}: basic locked={lockedBasic}, custom locked={lockedCustom}");
                Check((basicText.Length > 0) == (level < 2) && (customText.Length > 0) == (level < 3), $"level {level}: the lock message shows exactly where the group is locked");
                Check(level >= 3 || customText.Contains("upgrade the"), $"level {level}: the message says the building must be upgraded");
            }
            Groups.GroupGate = original;
            Groups.Refresh(force: true);
            Check(!Groups.IsLocked(ActionGroupFlags.Custom01) && Groups.LockText.Length == 0, "sandbox (no gate): everything is open and no message shows");
        });

        // 2. A real click on the engine picks it; its actions go to Custom 01 and Abort through the buttons.
        Do(() =>
        {
            PressGroup(ActionGroupFlags.Custom01);
            var engine = Editor.Draft.Entries.First(e => e.PartName == "liquidEngine");
            _agEngine = engine.EntryId;
            Aim(engine.AssemblyPose.Position, Front);
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Check(Groups.SelectedEntries.Count == 1 && Groups.SelectedEntries[0] == _agEngine, "a click on the engine must pick it");
            var actions = Groups.ActionsOfSelection;
            _ag["engineActions"] = actions.Select(a => a.Action.Label).ToArray();
            Check(actions.Count >= 3 && actions[0].Action.Key.Action == "ActivateAction" && actions[1].Action.Key.Action == "ShutdownAction", "the engine offers activate, shutdown and toggle");
            Check(Editor.Scene.Selected.Count == 1, "the picked part must carry the outline");
            Groups.ActionButtons[0].EmitSignal(BaseButton.SignalName.Pressed);
            PressGroup(ActionGroupFlags.Abort);
        });
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Groups.ActionButtons[1].EmitSignal(BaseButton.SignalName.Pressed);
            var c1 = EditorActionGroups.Contents(Editor.Draft, Editor.PartCatalogue, ActionGroupFlags.Custom01);
            var ab = EditorActionGroups.Contents(Editor.Draft, Editor.PartCatalogue, ActionGroupFlags.Abort);
            Check(c1.Count == 1 && c1[0].Action.Key.Action == "ActivateAction", "Custom 01 holds the engine's activate action");
            Check(ab.Count == 1 && ab[0].Action.Key.Action == "ShutdownAction", "Abort holds the engine's shutdown action");
            Check(Groups.ContentTexts.Count == 1, "the contents list shows one row for Abort");
            // An x takes it out, a second click on the picked part's button puts it back.
            Groups.RemoveButtons[0].EmitSignal(BaseButton.SignalName.Pressed);
            Check(EditorActionGroups.Count(Editor.Draft, Editor.PartCatalogue, ActionGroupFlags.Abort) == 0, "the x must take the entry out of the group");
            Groups.ActionButtons[1].EmitSignal(BaseButton.SignalName.Pressed);
            Check(EditorActionGroups.Count(Editor.Draft, Editor.PartCatalogue, ActionGroupFlags.Abort) == 1, "the button puts it back");
        });

        // 3. The decoupler set: one assignment fills all three.
        Do(() =>
        {
            PressGroup(ActionGroupFlags.Custom03);
            var decouplers = Editor.Draft.Entries.Where(e => e.PartName == "radialDecoupler").ToList();
            Check(decouplers.Count == 3, "the build has three radial decouplers");
            Groups.SelectEntry(decouplers[0].EntryId);
            Check(Groups.SelectedEntries.Count == 3, "picking one decoupler picks its whole symmetry set");
            Groups.ActionButtons[0].EmitSignal(BaseButton.SignalName.Pressed);
        });
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            var rows = EditorActionGroups.Contents(Editor.Draft, Editor.PartCatalogue, ActionGroupFlags.Custom03);
            _ag["custom03"] = rows.Select(r => r.Action.Label + " x" + r.EntryIds.Count).ToArray();
            Check(rows.Count == 1 && rows[0].EntryIds.Count == 3, "Custom 03 holds one row standing for all three decouplers");
            foreach (var d in Editor.Draft.Entries.Where(e => e.PartName == "radialDecoupler"))
                Check(Editor.Draft.ActionAssignmentsOf(d.EntryId) is { IsEmpty: false }, "every decoupler of the set carries the assignment: " + d.EntryId);
            Check(Groups.ContentTexts.Count == 1 && Groups.ContentTexts[0].Contains("x3"), "the row reads x3");
            Check(Groups.GroupButtons[ActionGroupFlags.Custom03].Text.Contains("(1)"), "the group list counts the group");
            Editor.Scene.Camera.ClearFreeView();
            Editor.FrameDraft();
            Editor.Scene.Camera.Distance = 11;
            Shot("actiongroups-editor-assigned.png");
        });

        // 4. Save, load back, the same contents; then back to Parts and launch.
        Do(() =>
        {
            _agSaved = Editor.Save("AG harness");
            Check(_agSaved is not null && File.Exists(_agSaved), "the craft must save");
            var text = _agSaved is not null && File.Exists(_agSaved) ? File.ReadAllText(_agSaved) : "";
            Check(text.Contains("actionGroup = Custom03"), "the file carries Custom03");
            Check(text.Contains("actionGroup = Custom01") && text.Contains("actionGroup = Abort"), "the file carries Custom01 and Abort");
            _ag["decouplerGroupLines"] = text.Split('\n').Count(l => l.Trim() == "actionGroup = Custom03");
            Check(Editor.LoadFile(_agSaved!), "the saved craft must load back");
            var rows = EditorActionGroups.Contents(Editor.Draft, Editor.PartCatalogue, ActionGroupFlags.Custom03);
            Check(rows.Count == 1 && rows[0].EntryIds.Count == 3, "after load Custom 03 is still the three decouplers");
            Check(EditorActionGroups.Count(Editor.Draft, Editor.PartCatalogue, ActionGroupFlags.Custom01) == 1 && EditorActionGroups.Count(Editor.Draft, Editor.PartCatalogue, ActionGroupFlags.Abort) == 1,
                "after load Custom 01 and Abort hold the engine's actions");
            Editor.TopBar.ActionGroupsButton!.EmitSignal(BaseButton.SignalName.Pressed);
        });
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Check(!Editor.ActionGroupsMode && Editor.Catalogue.Visible && Editor.ToolStrip.Visible && Editor.StagingColumn.Visible, "the button must bring Parts mode back");
            Editor.Scene.Camera.ClearFreeView();
            Editor.TopBar.LaunchButton!.EmitSignal(BaseButton.SignalName.Pressed);
        });
        Add(() => Flight is { HubActive: false } && Flight.Session!.VesselCount == 1 && _stepSeconds > 4.0);

        // 5. Flight: the keys run the groups.
        Do(() =>
        {
            var s = Flight!.Session!;
            var vessel = s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex];
            Check(vessel.ActionAssignmentsByPart is { Count: > 0 }, "the launched craft carries the assignments");
            Check(s.ActionGroupEntries(DemoFreePlaySession.PrimaryVesselIndex, ActionGroupFlags.Custom03).Count == 3, "Custom 03 holds the three decouplers in flight");
            var engine = vessel.AssemblyParts!.First(p => p.PartName == "liquidEngine").PartInstanceId;
            _agEngine = engine;
            var lines = s.PartGroupLines(DemoFreePlaySession.PrimaryVesselIndex, engine);
            _ag["engineWindowLines"] = lines.ToArray();
            Check(lines.Any(l => l.Contains("Custom 01")) && lines.Any(l => l.Contains("Abort")), "the engine's window lists its groups");
            Check(Flight.FlightKeys!.Bindings.Resolve("flight.action_group_03") == Key.Key3 && Flight.FlightKeys.Bindings.Resolve("flight.abort") == Key.Backspace, "keys 3 and Backspace are the group keys");
            Check(Flight.FlightKeys.Bindings.Resolve("camera.clear_focus") == Key.Delete && Flight.FlightKeys.Bindings.Resolve("camera.focus_primary_craft") == Key.End, "the camera keys moved to Delete and End");
            Check(s.World.Vessels.Count == 1, "one vessel before the keys");
            Shot("actiongroups-flight-start.png");
            FlowCheckInput.Key(Key.Key3, true);
        });
        Add(() => _stepSeconds > 0.25);
        Do(() => FlowCheckInput.Key(Key.Key3, false));
        Add(() => _stepSeconds > 0.8);
        Do(() =>
        {
            var s = Flight!.Session!;
            _ag["vesselsAfterKey3"] = s.World.Vessels.Count;
            Check(s.World.Vessels.Count == 4, $"key 3 must let the three boosters go (4 vessels), there are {s.World.Vessels.Count}");
            Check(s.ActionGroupState(ActionGroupFlags.Custom03), "Custom 03 reads on");
            Shot("actiongroups-flight-key3.png");
            FlowCheckInput.Key(Key.Key1, true);
        });
        Add(() => _stepSeconds > 0.25);
        Do(() => FlowCheckInput.Key(Key.Key1, false));
        Add(() => _stepSeconds > 0.5);
        Do(() =>
        {
            var s = Flight!.Session!;
            var running = s.GetPartInfo(DemoFreePlaySession.PrimaryVesselIndex, _agEngine!)?.Engine?.IsActive == true;
            Check(running, "key 1 must start the engine");
            FlowCheckInput.Key(Key.Backspace, true);
        });
        Add(() => _stepSeconds > 0.25);
        Do(() => FlowCheckInput.Key(Key.Backspace, false));
        Add(() => _stepSeconds > 0.5);
        Do(() =>
        {
            var s = Flight!.Session!;
            var running = s.GetPartInfo(DemoFreePlaySession.PrimaryVesselIndex, _agEngine!)?.Engine?.IsActive == true;
            Check(!running, "Backspace must run the Abort group and shut the engine down");
            Check(s.ActionGroupState(ActionGroupFlags.Abort), "Abort reads on");
            // Keys 2 has nothing: it flips the state and says nothing.
            Check(Flight.FlightHud!.FindChild("ActionGroupChip*", true, false) is null && Flight.FlightHud.FindChild("AbortButton", true, false) is null, "no group chip or abort button is drawn in flight");
            Shot("actiongroups-flight-abort.png");
        });
        Do(Finish);
    }
}
