// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-staging</c> scenario (plan 275): the plan-274 build, placed through the same input, with the staging column watching it (so the parts are auto-staged as they
/// are placed), then a crew cabin on the pod (the pod has one seat), then through the column's own controls: "+ Stage", a part chip dragged to another card, a stage header dragged
/// to another card (reorder), the stage removed, "+ Stage" and "-" again, a secondary part dragged into a stage and back to unstaged, the hover highlight on the craft, and the crew
/// window's seats pressed. Drags are pushed mouse events (press, motion past the drag threshold, motion to the target, release); a drag the engine did not turn into a drop is
/// repeated through the column's drop entry point and the report says so (<c>drags</c>). The craft is saved, the stage layout and analysis dumped in the form the Unity head's
/// <c>EditorDescribeStages</c> prints, launched, and the flight's stage stack and crew compared with the editor's.
/// Extra argument: <c>-compare-staged &lt;file&gt;</c>, a craft file the Unity editor staged, which is opened here and dumped. Writes <c>harness-editor-staging.json</c>,
/// <c>editor-staging-*.png</c>, <c>stages-godot.txt</c>, <c>crew-godot.txt</c> and (with <c>-compare-staged</c>) <c>stages-unity-file-in-godot.txt</c>. Exit 1 on a failed check.
/// </summary>
public sealed partial class EditorCheck
{
    private const string StagedShipName = "Plan275 Staged";
    private const string CabinPart = "MK1CrewCabin";
    private readonly List<string> _drags = new();
    private string _stagesAfterBuild = "";
    private string _stagesFinal = "";
    private string _crewFinal = "";
    private Dictionary<int, IReadOnlyList<string>>? _manifestAtLaunch;

    private static Vector2 Centre(Control control) => control.GetGlobalRect().GetCenter();

    private EditorStagingColumn Column => Editor.StagingColumn;

    // The editor is gone from the flight once a craft is launched; the analysis after the launch still reads its draft.
    private VesselEditor? _editorRef;
    private VesselEditor Ed => _editorRef ??= Editor;

    private void AddStagingScript()
    {
        // The build is done: the column watched every placement, so the stage layout is the auto-staged one.
        Do(() => _editorRef = Editor);
        Do(() => Shot("editor-staging-built.png"));
        Do(CheckAutoStaged);

        // The pod has one seat: a crew cabin on its top node gives the crew window a part with several.
        Place("cabin", CabinPart,
            () => NodeWorld(0, "node_stack_top") - NodeLocal(Editor.PartCatalogue, CabinPart, "node_stack_bottom"), () => Front,
            text => Check(text.StartsWith("candidate=0/node_stack_top<-node_stack_bottom"), "the crew cabin must snap to the pod's top node: " + text));
        Do(() =>
        {
            Editor.Scene.Camera.ClearFreeView();
            Check(Editor.Draft.Entries.Count == 13, $"the staged build holds 13 parts with the cabin, got {Editor.Draft.Entries.Count}");
            Editor.FrameDraft();
            Editor.Scene.Camera.Distance = 12;
        });
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            _stagesAfterBuild = DumpStages();
            _report["stagesAfterBuild"] = _stagesAfterBuild.Split('\n');
            Check(Editor.Draft.StageCount == 2, "the cabin (no stage action) must not change the stage count");
        });

        // + Stage, through the button.
        Do(() => Editor.StagingColumn.AddStageButton!.EmitSignal(BaseButton.SignalName.Pressed));
        Add(() => _stepSeconds > 0.2);
        Do(() =>
        {
            Check(Editor.Draft.StageCount == 3 && Column.Cards.Count == 3, $"+ Stage must add a card, got {Editor.Draft.StageCount} stages and {Column.Cards.Count} cards");
            Check(Column.Cards[^1].RawStage == 2 && Column.Cards[^1].Chips.Count == 0, "the new stage is the top raw stage (the bottom card, it fires first) and is empty");
            Shot("editor-staging-added.png");
        });

        // A booster decoupler chip dragged to the new stage: its symmetry set (all three) goes with it.
        AddDrag("decoupler chip to the new stage",
            () => Column.ChipOf(ChipId("radialDecoupler")), () => Column.ZoneOf(2),
            () => StagesOf("radialDecoupler").All(s => s == 2),
            () => Column.Drop("part:" + ChipId("radialDecoupler"), 2));
        Do(() =>
        {
            Check(StagesOf("radialDecoupler").All(s => s == 2) && StagesOf("liquidEngine").All(s => s == 1), "all three decouplers must be in stage 2, the engine still in 1");
            Shot("editor-staging-moved.png");
        });

        // Plan 494: a whole stage dragged over a card shows an insertion line on the edge it will land at and does not glow the card; a part chip over it joins it (no line).
        Do(() =>
        {
            var zone = Column.ZoneOf(1)!;
            Check(zone._CanDropData(Vector2.Zero, "stage:2"), "a stage must be accepted over the engine's card");
            Check(zone.LineEdge == -1, $"stage 2 (the bottom card) dropped on card 1 moves up and lands above it: the line is on its top edge, got {zone.LineEdge}");
            Check(EditorStagingColumn.InsertionSide("stage:2", 1) == -1 && EditorStagingColumn.InsertionSide("stage:0", 1) == 1 && EditorStagingColumn.InsertionSide("stage:1", 1) == 0 && EditorStagingColumn.InsertionSide("part:x", 1) is null,
                "the insertion side: a stage from a higher number (lower in the column) lands above the card, from a lower one below, on itself none, a part joins");
        });
        Add(() => _stepSeconds > 0.2);
        Do(() =>
        {
            Shot("editor-staging-insertion-line.png");
            var zone = Column.ZoneOf(1)!;
            zone.Notification((int)Control.NotificationMouseExit);
            Check(zone.LineEdge == 0, "the line goes when the drag leaves the card");
            Check(zone._CanDropData(Vector2.Zero, "part:" + ChipId("radialDecoupler")) && zone.LineEdge == 0, "a part chip over a card shows no insertion line");
            zone.Notification((int)Control.NotificationMouseExit);
        });

        // Plan 707: the line above the top card (it has no gap above it, so the line is drawn on the card's own top edge, inside the scroll area), and the join highlight of a part chip.
        Do(() =>
        {
            var top = Enumerable.Range(0, 12).Select(i => Column.ZoneOf(i)).First(z => z is not null && z.GetIndex() == 0)!;
            var topRaw = Enumerable.Range(0, 12).First(i => Column.ZoneOf(i) == top);
            var lower = Enumerable.Range(0, 12).Where(i => Column.ZoneOf(i) is not null && i != topRaw).DefaultIfEmpty(-1).Max();
            Check(lower >= 0 && top._CanDropData(Vector2.Zero, "stage:" + lower) && top.LineEdge == -1, $"a stage dragged over the top card (stage {topRaw}) from {lower} must draw the line on its top edge, got {top.LineEdge}");
            Check(top.Size.Y > 0 && top.GetRect().Position.Y >= 0, "the top card must lie inside the list so its own top edge is not clipped");
        });
        Add(() => _stepSeconds > 0.2);
        Do(() =>
        {
            Shot("editor-staging-top-line.png");
            var top = Enumerable.Range(0, 12).Select(i => Column.ZoneOf(i)).First(z => z is not null && z.GetIndex() == 0)!;
            top.Notification((int)Control.NotificationMouseExit);
            Check(top._CanDropData(Vector2.Zero, "part:" + ChipId("radialDecoupler")) && top.LineEdge == 0, "a part chip over the top card joins it (no line)");
        });
        Add(() => _stepSeconds > 0.2);
        Do(() =>
        {
            Shot("editor-staging-join-highlight.png");
            Enumerable.Range(0, 12).Select(i => Column.ZoneOf(i)).First(z => z is not null && z.GetIndex() == 0)!.Notification((int)Control.NotificationMouseExit);
            Column.BodyChoice!.ShowPopup();
        });
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            Shot("editor-staging-dropdown-open.png");
            Column.BodyChoice!.GetPopup().Hide();
        });

        // Reorder: the decouplers' stage header dragged onto the engine's card (plan 411's layout: the engine is raw 1 and the stage the chips left, raw 0, is empty).
        AddDrag("stage header reorder",
            () => Column.HeaderOf(2), () => Column.ZoneOf(1),
            () => StagesOf("radialDecoupler").All(s => s == 1) && StagesOf("liquidEngine").All(s => s == 2),
            () => Column.Drop("stage:2", 1));
        Do(() =>
        {
            Check(StagesOf("radialDecoupler").All(s => s == 1) && StagesOf("liquidEngine").All(s => s == 2), "the reorder must put the decouplers at 1 and the engine at 2");
            Check(Editor.Draft.StageCount == 3 && Column.Cards[0].Chips.Count == 0, "the empty stage is still there, the bottom raw one (0), after the reorder");
        });

        // Remove the empty stage (raw 0) with its "-": the layout is the auto-staged one again.
        Do(() => Column.RemoveButtonOf(0)!.EmitSignal(BaseButton.SignalName.Pressed));
        Add(() => _stepSeconds > 0.2);
        Do(() =>
        {
            Check(Editor.Draft.StageCount == 2 && Column.Cards.Count == 2, $"removing the empty stage must leave 2, got {Editor.Draft.StageCount}");
            Check(Column.Cards[^1].Title == "Stage 0 (current)" && Column.Cards[^1].Chips.Select(c => c.PartName).SequenceEqual(new[] { "liquidEngine" }), "the engine's stage is now the current one");
            Shot("editor-staging-reordered.png");
        });

        // + Stage and - again: an empty stage added and removed leaves everything as it was.
        Do(() => Column.AddStageButton!.EmitSignal(BaseButton.SignalName.Pressed));
        Add(() => _stepSeconds > 0.2);
        Do(() => Check(Column.Cards.Count == 3, "+ Stage must add a third card"));
        Do(() => Column.RemoveButtonOf(2)!.EmitSignal(BaseButton.SignalName.Pressed));
        Add(() => _stepSeconds > 0.2);
        Do(() => Check(Column.Cards.Count == 2 && StagesOf("liquidEngine").All(s => s == 1), "an added and removed empty stage leaves the stages as they were"));

        // A secondary part (the solar panel, unstaged and dimmed) into a stage, and back to unstaged.
        AddDrag("panel chip into the engine's stage",
            () => Column.ChipOf(ChipId("solarPanels4")), () => Column.ZoneOf(1),
            () => StagesOf("solarPanels4").All(s => s == 1),
            () => Column.Drop("part:" + ChipId("solarPanels4"), 1));
        Do(() =>
        {
            Check(StagesOf("solarPanels4").All(s => s == 1), "the panel must be in stage 1");
            Check(Column.Cards.First(c => c.RawStage == 1).Chips.Any(c => c.PartName == "solarPanels4" && c.Secondary), "the panel's chip is secondary (dimmed)");
        });
        AddDrag("panel chip back to unstaged",
            () => Column.ChipOf(ChipId("solarPanels4")), () => Column.UnstagedZone,
            () => StagesOf("solarPanels4").All(s => s == -1),
            () => Column.Drop("part:" + ChipId("solarPanels4"), null));
        Do(() => Check(StagesOf("solarPanels4").All(s => s == -1), "the panel must be unstaged again"));

        AddBodyChoiceChecks();
        AddHoverChecks();
        AddCrewChecks();
        AddSaveChecks();
        AddStagedLaunch();
    }

    private string ChipId(string partName) => Editor.Draft.Entries.First(e => e.PartName == partName).EntryId;

    /// <summary>The stage of every entry of a part (-1 for unstaged).</summary>
    private IEnumerable<int> StagesOf(string partName) => Editor.Draft.Entries.Where(e => e.PartName == partName).Select(e => e.Stage ?? -1);

    // ---- the auto-staged layout ----------------------------------------------------------------------------------------------------

    private void CheckAutoStaged()
    {
        var draft = Editor.Draft;
        // The Unity head's staging panel, on the same craft added part by part (PeriapsisHarness.EditorStageProbeFill), staged: stage 0 the engine, stage 1 the three decouplers, the rest unstaged;
        // stage 0 delta-v 3148.0 and thrust-to-weight 3.156, stage 1 none. Plan 319: that is the craft with each booster mounted on the tank behind its decoupler (Unity's pick rule); here each booster
        // sits on its decoupler (the nearest drawn hit), is jettisoned with it, and stage 0 reads 1855.7 m/s and vacuum TWR 5.589 (plan 330: the card now shows the sea-level value) (the shared analysis on the new structure; same layout of stages).
        // Plan 411 (boosters): the engine fires first and each decoupler one stage later, and a higher raw stage fires first, so the engine is raw stage 1 and the three decouplers raw stage 0.
        // The engine stage now burns with the boosters still on (they drop with the later stage), so it reads 897.0 m/s and sea-level TWR 2.672 (hand check from the part masses: about 8.0 t
        // wet, 2.0 t of propellant, vacuum Isp 320 s: 320 x 9.807 x ln(8.0/6.0) = 903 m/s, thrust over weight about 2.6); the decoupler stage has no engine and reads 0.
        Check(draft.StageCount == 2, $"the build must be auto-staged into 2 stages, got {draft.StageCount}");
        Check(StagesOf("liquidEngine").SequenceEqual(new[] { 1 }), "the engine is auto-staged to raw stage 1 (fires first)");
        Check(StagesOf("radialDecoupler").SequenceEqual(new[] { 0, 0, 0 }), "the three decouplers are auto-staged to raw stage 0 (fire after the engine)");
        Check(draft.Entries.Where(e => e.PartName is not ("liquidEngine" or "radialDecoupler")).All(e => e.Stage is null), "every other part is unstaged");
        var dump = DumpStages();
        _report["stagesAfterBuildFirst"] = dump.Split('\n');
        var rows = Analysis();
        var s0 = rows.First(r => r.Stage == 1);
        _report["unityProbeStage0"] = new[] { 3148.0, 3.156 };
        _report["godotEngineStage"] = new[] { s0.DeltaVMetresPerSecond, s0.ThrustToWeightRatio };
        Check(Math.Abs(s0.DeltaVMetresPerSecond - 897.0) < 1.0 && Math.Abs(s0.ThrustToWeightRatio - 2.672) < 0.01, $"the engine stage must read about 897.0 m/s and sea-level TWR 2.672 (boosters still on), got {s0.DeltaVMetresPerSecond:F1} and {s0.ThrustToWeightRatio:F3}");
        Check(Column.Cards.Count == 2 && Column.Cards[0].RawStage == 0 && Column.Cards[0].Title == "Stage 1" && Column.Cards[1].RawStage == 1 && Column.Cards[1].Title == "Stage 0 (current)", "the column shows the stage that fires first at the bottom: cards top to bottom are raw 0 then raw 1");
        // The card truncates (896.97 reads "dV 896").
        // Plan 592: the card is for the chosen body and altitude (the home body at sea level by default: the engines' sea-level Isp, a little under the vacuum 897.0 above).
        var cardRow = Analysis(Ed.Staging.Body!.PressureAtm(Ed.Staging.Condition)).First(r => r.Stage == 1);
        Check(Column.Cards[1].Readout.StartsWith("dV " + ((int)cardRow.DeltaVMetresPerSecond).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal) && cardRow.DeltaVMetresPerSecond < s0.DeltaVMetresPerSecond,
            $"the engine card (raw 1, the one at the bottom) reads the home body's sea-level dV {cardRow.DeltaVMetresPerSecond:F1}: " + Column.Cards[1].Readout);
        Check(Column.Unstaged.Any(c => c.PartName == "solarPanels4" && c.Secondary), "the solar panel is an unstaged secondary chip");
        Check(!Column.Unstaged.Any(c => c.PartName is "fuelTank" or "fuelTankSmall" or "basicFin"), "dead mass (tanks, fins) is not shown in the column");
    }

    // ---- dump and analysis ----------------------------------------------------------------------------------------------------------

    private IReadOnlyList<EditorStageAnalysis.StageAnalysisRow> Analysis(double? ambientPressureAtm = null, EditorBodyChoice? body = null)
    {
        var catalogue = Ed.PartCatalogue;
        var decouplers = new HashSet<string>(catalogue.Parts.Where(PartStagingEligibility.IsDecouplerOrClamp).Select(p => p.Name), StringComparer.Ordinal);
        var chutes = new HashSet<string>(catalogue.Parts.Where(PartStagingEligibility.IsParachute).Select(p => p.Name), StringComparer.Ordinal);
        return EditorStageAnalysis.Analyse(Ed.Draft, catalogue.ByName, Ed.Densities, body?.Mu ?? 3.5316e12, body?.RadiusMetres ?? 600000, decouplers, chutes, crewMassKgByEntryId: Ed.CrewMassKgByEntry(Ed.Draft), ambientPressureAtm: ambientPressureAtm);
    }

    /// <summary>Plan 592: the body and altitude dropdowns of the staging column drive the cards' thrust-to-weight and delta-v (the Mun in vacuum against the home body at sea level).</summary>
    private void AddBodyChoiceChecks()
    {
        Do(() =>
        {
            var bodies = Ed.Staging.Bodies;
            Check(Column.BodyChoice is not null && Column.ConditionChoice is not null && bodies.Count > 10, $"the column must offer a body and an altitude dropdown ({bodies.Count} bodies)");
            Check(Column.BodyChoice!.GetItemText(0) == "Kerbin" && Column.BodyChoice.Selected == 0 && Column.ConditionChoice!.GetItemText(Column.ConditionChoice.Selected) == "Sea level", "the default is the home body at sea level");
            var home = Column.Cards.Last().Readout;
            _report["bodyChoiceHomeReadout"] = home;
            var mun = Enumerable.Range(0, Column.BodyChoice.ItemCount).First(i => Column.BodyChoice.GetItemText(i) == "Mun");
            Column.BodyChoice.Select(mun);
            Column.BodyChoice.EmitSignal(OptionButton.SignalName.ItemSelected, mun);
            var vacuum = Column.ConditionChoice!.ItemCount - 1;
            Check(Column.ConditionChoice.GetItemText(vacuum) == "Vacuum", "the last altitude choice is vacuum");
            Column.ConditionChoice.Select(vacuum);
            Column.ConditionChoice.EmitSignal(OptionButton.SignalName.ItemSelected, vacuum);
        });
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Check(Ed.Staging.Body?.Name == "Mun" && Ed.Staging.Condition.AltitudeMetres is null, "the staging holds the Mun in vacuum");
            var munCard = Column.Cards.Last();
            var munRow = Analysis(0.0, Ed.Staging.Body).First(r => r.Stage == 1);
            var munGravity = Ed.Staging.Body!.SurfaceGravity;
            var homeRow = Analysis(1.0, Ed.Staging.Bodies[0]).First(r => r.Stage == 1);
            _report["bodyChoiceMun"] = new[] { munRow.DeltaVMetresPerSecond, munRow.ThrustToWeightRatio, munGravity };
            _report["bodyChoiceMunReadout"] = munCard.Readout;
            Check(munCard.Readout.Contains("TWR " + munRow.ThrustToWeightRatio.ToString("F1", CultureInfo.InvariantCulture), StringComparison.Ordinal), $"the card reads the Mun TWR {munRow.ThrustToWeightRatio:F1}: " + munCard.Readout);
            Check(munRow.ThrustToWeightRatio > homeRow.ThrustToWeightRatio * 3.0 && munRow.DeltaVMetresPerSecond > homeRow.DeltaVMetresPerSecond, $"the Mun in vacuum reads a higher TWR and dV than the home body at sea level ({munRow.ThrustToWeightRatio:F2} / {munRow.DeltaVMetresPerSecond:F0} against {homeRow.ThrustToWeightRatio:F2} / {homeRow.DeltaVMetresPerSecond:F0})");
            Shot("editor-staging-mun.png");
        });
        // Back to the default so the checks that follow compare with the home body.
        Do(() =>
        {
            Column.BodyChoice!.Select(0);
            Column.BodyChoice.EmitSignal(OptionButton.SignalName.ItemSelected, 0);
            Column.ConditionChoice!.Select(0);
            Column.ConditionChoice.EmitSignal(OptionButton.SignalName.ItemSelected, 0);
        });
        Add(() => _stepSeconds > 0.3);
    }

    /// <summary>The stage layout and analysis in the form the Unity head's <c>PeriapsisHarness.EditorDescribeStages</c> prints (one line per stage, then the analysis rows).</summary>
    private string DumpStages()
    {
        var draft = Ed.Draft;
        var sb = new StringBuilder();
        sb.AppendLine($"stages={draft.StageCount} entries={draft.Entries.Count}");
        var byStage = new SortedDictionary<int, List<string>>();
        foreach (var e in draft.Entries)
        {
            var key = e.Stage ?? -1;
            if (!byStage.TryGetValue(key, out var list))
                byStage[key] = list = new List<string>();
            list.Add(e.PartName);
        }
        foreach (var kv in byStage)
            sb.AppendLine($"  stage {kv.Key}: {string.Join(", ", kv.Value)}");
        foreach (var row in Analysis())
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"  analysis S{row.Stage}: dV={row.DeltaVMetresPerSecond:F1} TWR={row.ThrustToWeightRatio:F3}"));
        return sb.ToString().TrimEnd('\n', '\r');
    }

    // ---- synthetic drag ---------------------------------------------------------------------------------------------------------------

    private void AddDrag(string label, Func<Control?> from, Func<Control?> to, Func<bool> achieved, Action direct)
    {
        Vector2 start = default, end = default;
        Do(() =>
        {
            var source = from();
            var target = to();
            if (source is null || target is null)
            {
                Check(false, $"{label}: the source or the target control is missing");
                return;
            }
            start = Centre(source);
            end = Centre(target);
            FlowCheckInput.Motion(View, start);
        });
        Do(() => View.PushInput(new InputEventMouseButton { Position = start, GlobalPosition = start, ButtonIndex = MouseButton.Left, Pressed = true, ButtonMask = MouseButtonMask.Left }));
        Do(() => View.PushInput(new InputEventMouseMotion { Position = start + new Vector2(14, 14), GlobalPosition = start + new Vector2(14, 14), Relative = new Vector2(14, 14), ButtonMask = MouseButtonMask.Left }));
        Do(() => View.PushInput(new InputEventMouseMotion { Position = end, GlobalPosition = end, ButtonMask = MouseButtonMask.Left }));
        Do(() => View.PushInput(new InputEventMouseMotion { Position = end, GlobalPosition = end, ButtonMask = MouseButtonMask.Left }));
        Do(() => View.PushInput(new InputEventMouseButton { Position = end, GlobalPosition = end, ButtonIndex = MouseButton.Left, Pressed = false }));
        Add(() => _stepSeconds > 0.25);
        Do(() =>
        {
            if (achieved())
            {
                _drags.Add($"{label}: pushed mouse events (press, motion, release)");
            }
            else
            {
                direct();
                _drags.Add($"{label}: the pushed events did not drop (drags started {StagingDragSource.DragsStarted}, zones asked {StagingDropZone.Asked}, drops {StagingDropZone.DropsLanded}); applied through EditorStagingColumn.Drop");
            }
            _report["drags"] = _drags.ToArray();
        });
        Add(() => _stepSeconds > 0.25);
    }

    // ---- hover highlight --------------------------------------------------------------------------------------------------------------

    private void AddHoverChecks()
    {
        Do(() =>
        {
            var chip = Column.ChipOf(ChipId("liquidEngine"))!;
            FlowCheckInput.Motion(View, Centre(chip));
        });
        Add(() => _stepSeconds > 0.2);
        Do(() =>
        {
            var expected = Editor.Draft.Entries.ToList().FindIndex(e => e.PartName == "liquidEngine");
            _report["hoverChipHighlighted"] = Editor.Scene.Highlighted.ToArray();
            Check(Editor.Scene.Highlighted.SequenceEqual(new[] { expected }), $"hovering the engine chip must light exactly that part (index {expected}), got [{string.Join(",", Editor.Scene.Highlighted)}]");
            Check(Editor.Scene.MeshesOf(expected).All(m => m.MaterialOverlay is not null), "the lit part's meshes carry the highlight overlay");
            Shot("editor-staging-hover-chip.png");
        });
        Do(() => FlowCheckInput.Motion(View, Centre(Column.HeaderOf(0)!)));
        Add(() => _stepSeconds > 0.2);
        Do(() =>
        {
            var set = EditorStaging.HighlightIds(Editor.Draft, 0);
            _report["hoverHeaderHighlighted"] = Editor.Scene.Highlighted.ToArray();
            Check(set.Count >= 3 && Editor.Scene.Highlighted.Count == set.Count, $"hovering a stage header must light its parts and the passive parts up to the next stage ({set.Count}), got {Editor.Scene.Highlighted.Count}");
            Shot("editor-staging-hover-stage.png");
        });
        Do(() => FlowCheckInput.Motion(View, new Vector2(700, 600)));
        Add(() => _stepSeconds > 0.2);
        Do(() => Check(Editor.Scene.Highlighted.Count == 0, $"the highlight must clear when the pointer leaves, got {Editor.Scene.Highlighted.Count}"));
    }

    // ---- crew ---------------------------------------------------------------------------------------------------------------------------

    private void AddCrewChecks()
    {
        Do(() => Editor.TopBar.CrewButton!.EmitSignal(BaseButton.SignalName.Pressed));
        Add(() => _stepSeconds > 0.3);
        // Plan 745: hovering a seat row (or the part's seat group title) lights exactly that part on the craft; leaving clears it.
        var hoverParts = new List<int>();
        Do(() =>
        {
            hoverParts.Add(0);
            hoverParts.Add(Editor.Draft.Entries.ToList().FindIndex(e => e.PartName == CabinPart));
        });
        for (var step = 0; step < 4; step++)
        {
            var which = step;
            Do(() =>
            {
                var part = hoverParts[which % 2];
                Control row = which < 2 ? Editor.CrewWindow.SeatButton(part, 0)! : Editor.CrewWindow.Panel!.FindChild($"SeatGroup_{part}", true, false) as Control ?? throw new InvalidOperationException("no seat group title");
                FlowCheckInput.Motion(View, row.GetGlobalRect().GetCenter());
            });
            Add(() => _stepSeconds > 0.25);
            Do(() =>
            {
                var part = hoverParts[which % 2];
                var lit = Editor.Scene.Highlighted;
                Check(lit.Count == 1 && lit[0] == part, $"hover {(which < 2 ? "seat" : "group")} of part {part}: highlighted [{string.Join(",", lit)}]");
                _report[$"crewHover{which}"] = lit.ToArray();
                if (which == 0)
                    Shot("editor-crew-seat-hover.png");
            });
            Do(() => FlowCheckInput.Motion(View, new Vector2(60, 400)));
            Add(() => _stepSeconds > 0.25);
            Do(() => Check(Editor.Scene.Highlighted.Count == 0, $"the highlight must clear when the pointer leaves a seat row, got {Editor.Scene.Highlighted.Count}"));
        }
        Do(() =>
        {
            Check(Editor.CrewWindow.IsOpen, "the Crew button must open the crew window");
            Check(Editor.CrewWindow.StatusText == "Crew: default fill", "no seat chosen yet: " + Editor.CrewWindow.StatusText);
            Check(Editor.CrewManifest is null, "no manifest while every seat is the default");
            var pod = 0;
            var cabin = Editor.Draft.Entries.ToList().FindIndex(e => e.PartName == CabinPart);
            _report["crewParts"] = new[] { pod, cabin };
            Check(Editor.CrewWindow.SeatButton(pod, 0) is not null && Editor.CrewWindow.SeatButton(cabin, 1) is not null, "the window must have the pod's seat and the cabin's two seats");
            _report["eligibleCrew"] = Editor.Crew.Eligible().ToArray();
            // Plan 640: a press on a seat opens the list of who can sit there; a pick from it seats the person. The pod's seat takes the first person, the cabin's seats the next two.
            // A tourist of an accepted tour is in the roster before any save: the list offers them, marked as a tourist, after the professions.
            Check(Flight!.Session!.AddTourists(new[] { "Tilly Tourist" }), "the tourist can join the roster");
            Editor.CrewWindow.SeatButton(pod, 0)!.EmitSignal(BaseButton.SignalName.Pressed);
            var choices = Editor.CrewWindow.PickChoices;
            _report["pickChoices"] = choices.ToArray();
            Check(choices.Contains("Tilly Tourist"), "the seat list must offer the tourist: " + string.Join(", ", choices));
            Check(choices[0] == EditorCrewAssignment.Auto && choices[^1] == EditorCrewAssignment.Empty && choices[^2] == "Tilly Tourist", "the list is the default, the professions, the tourists, empty: " + string.Join(", ", choices));
            Check(Editor.CrewWindow.PickButton("Tilly Tourist")!.Text.Contains("Tourist (Tourist)", StringComparison.Ordinal), "the tourist's row names the trait: " + Editor.CrewWindow.PickButton("Tilly Tourist")!.Text);
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => Editor.CrewWindow.ScrollPickTo("Tilly Tourist"));
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Shot("editor-crew-pick.png");
            Editor.CrewWindow.ClosePick();
            var pod = 0;
            var cabin = Editor.Draft.Entries.ToList().FindIndex(e => e.PartName == CabinPart);
            var eligibleNow = Editor.Crew.Eligible();
            foreach (var (part, seat, who) in new[] { (pod, 0, eligibleNow[0]), (cabin, 0, eligibleNow[1]), (cabin, 1, eligibleNow[2]) })
            {
                Editor.CrewWindow.SeatButton(part, seat)!.EmitSignal(BaseButton.SignalName.Pressed);
                Check(Editor.CrewWindow.PickOpen, "a press on a seat must open the list of who can sit there");
                Editor.CrewWindow.PickButton(who)?.EmitSignal(BaseButton.SignalName.Pressed);
                Check(!Editor.CrewWindow.PickOpen, "a pick must close the list");
            }
        });
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            var eligible = Editor.Crew.Eligible();
            var cabin = Editor.Draft.Entries.ToList().FindIndex(e => e.PartName == CabinPart);
            var manifest = Editor.CrewManifest;
            Check(manifest is not null, "a chosen seat makes a manifest");
            if (manifest is not null)
            {
                Check(manifest[0].SequenceEqual(new[] { eligible[0] }), $"the pod seat must hold {eligible[0]}, got {string.Join(",", manifest[0])}");
                Check(manifest[cabin].SequenceEqual(new[] { eligible[1], eligible[2] }), $"the cabin seats must hold {eligible[1]} and {eligible[2]}, got {string.Join(",", manifest[cabin])}");
                _manifestAtLaunch = manifest.ToDictionary(kv => kv.Key, kv => kv.Value);
            }
            Check(Editor.CrewWindow.StatusText == "Crew: as chosen", "the status reads as chosen: " + Editor.CrewWindow.StatusText);
            Check(Editor.CrewWindow.SeatButton(0, 0)!.Text.StartsWith(eligible[0], StringComparison.Ordinal), "the pod's seat button shows the person");
            _crewFinal = EditorCrewAssignment.Describe(manifest, Editor.Draft);
            _report["crewManifest"] = _crewFinal.Split('\n');
            Shot("editor-staging-crew.png");
        });
    }

    // ---- save and open the staged file ---------------------------------------------------------------------------------------------------

    private void AddSaveChecks()
    {
        Do(() =>
        {
            Editor.CrewWindow.Close();
            _stagesFinal = DumpStages();
            _report["stagesFinal"] = _stagesFinal.Split('\n');
            Editor.TopBar.SetShipName(StagedShipName);
            Editor.TopBar.SaveButton!.EmitSignal(BaseButton.SignalName.Pressed);
            _savedPath = Path.Combine(new GameFolder(_flow.SavesRoot).ShipsVabPath(Flight!.ActiveGameSlug!), StagedShipName + ".craft");
            _report["savedPath"] = _savedPath;
            Check(File.Exists(_savedPath), "Save must write the staged craft: " + _savedPath);
            File.WriteAllText(Path.Combine(_outDir, "stages-godot.txt"), _stagesFinal + "\n");
            File.WriteAllText(Path.Combine(_outDir, "crew-godot.txt"), _crewFinal + "\n");
            Shot("editor-staging-saved.png");
        });
        Do(() =>
        {
            var saved = EditorCraftFiles.Load(_savedPath!, Editor.PartCatalogue, out _, out var error);
            Check(saved is not null, "the staged file must load back: " + error);
            if (saved is null)
                return;
            var a = Editor.Draft.Entries.Select(e => $"{e.PartName}:{e.Stage?.ToString(CultureInfo.InvariantCulture) ?? "u"}").OrderBy(x => x, StringComparer.Ordinal).ToList();
            var b = saved.Entries.Select(e => $"{e.PartName}:{e.Stage?.ToString(CultureInfo.InvariantCulture) ?? "u"}").OrderBy(x => x, StringComparer.Ordinal).ToList();
            _report["savedStagesEqual"] = a.SequenceEqual(b) && saved.StageCount == Editor.Draft.StageCount;
            Check(a.SequenceEqual(b), "the saved file must carry the same stage of every part: " + string.Join(" ", a) + " against " + string.Join(" ", b));
            Check(saved.StageCount == Editor.Draft.StageCount, $"the saved file's stage count {saved.StageCount} must equal the editor's {Editor.Draft.StageCount}");
        });

        // A craft the Unity editor staged opens here with the same stages.
        Do(() =>
        {
            if (_compareStagedPath is null || !File.Exists(_compareStagedPath))
            {
                _report["unityStagedFile"] = "not run: no -compare-staged file";
                return;
            }
            Check(Editor.LoadFile(_compareStagedPath), "the Unity-staged craft must open in the Godot editor");
        });
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            if (_compareStagedPath is null || !File.Exists(_compareStagedPath))
                return;
            var dump = DumpStages();
            _report["unityStagedFile"] = dump.Split('\n');
            File.WriteAllText(Path.Combine(_outDir, "stages-unity-file-in-godot.txt"), dump + "\n");
            Check(Column.Cards.Count == Editor.Draft.StageCount, "the column shows a card per stage of the opened file");
            Shot("editor-staging-unity-file.png");
        });
        // Back to the staged build for the launch.
        Do(() => Check(Editor.LoadFile(_savedPath!), "the staged craft must reload for the launch"));
        Do(() =>
        {
            // Loading a craft clears the seats (they are by part index); the same choices go to the launch.
            Check(Editor.CrewManifest is null, "a loaded craft starts with the default seats");
            var cabin = Editor.Draft.Entries.ToList().FindIndex(e => e.PartName == CabinPart);
            var pod = Editor.Draft.Entries.ToList().FindIndex(e => e.PartName == "mk1pod_v2");
            var eligible = Editor.Crew.Eligible();
            Check(Editor.Crew.Choose(pod, 0, 1, eligible[0]) && Editor.Crew.Choose(cabin, 0, 2, eligible[1]) && Editor.Crew.Choose(cabin, 1, 2, eligible[2]), "the same people are seated on the reloaded craft");
            _manifestAtLaunch = Editor.CrewManifest!.ToDictionary(kv => kv.Key, kv => kv.Value);
            _crewFinal = EditorCrewAssignment.Describe(Editor.CrewManifest, Editor.Draft);
        });
    }

    // ---- launch: the flight's stage stack and crew ----------------------------------------------------------------------------------

    private void AddStagedLaunch()
    {
        Do(() =>
        {
            _report["launchStagesBefore"] = DumpStages().Split('\n');
            Editor.TopBar.LaunchButton!.EmitSignal(BaseButton.SignalName.Pressed);
        });
        Add(() => Flight is { HubActive: false } && Flight.Session!.VesselCount == 1 && _stepSeconds > 4.0);
        Do(() =>
        {
            var session = Flight!.Session!;
            Check(session.IsLanded && session.PrimaryLaunchSite == "Pad", "the staged craft must stand on the pad");
            var snapshot = session.BuildFlightHudSnapshot();
            var rows = snapshot?.StageStack ?? Array.Empty<StageStackRow>();
            var editorRows = Analysis();
            var flight = rows.Select(r => string.Create(CultureInfo.InvariantCulture, $"stage {r.Stage}: dV={r.DeltaVMetresPerSecond:F1} engines={r.EngineCount} decouplers={r.DecouplerCount}")).ToArray();
            var editor = editorRows.Select(r => string.Create(CultureInfo.InvariantCulture, $"raw {r.Stage} (stage {EditorStagingNumber(r.Stage)}): dV={r.DeltaVMetresPerSecond:F1}")).ToArray();
            _report["flightStageStack"] = flight;
            _report["editorStageAnalysis"] = editor;
            _report["flightDrawnCards"] = Flight.FlightHud?.Stack?.Cards.Select(c => $"{c.Title} {c.DeltaVText}").ToArray();
            var flightTotal = rows.Sum(r => r.DeltaVMetresPerSecond);
            var editorTotal = editorRows.Sum(r => r.DeltaVMetresPerSecond);
            _report["flightTotalDeltaV"] = flightTotal;
            _report["editorTotalDeltaV"] = editorTotal;
            Check(Math.Abs(flightTotal - editorTotal) < 1.0, $"the flight stage stack's total delta-v {flightTotal:F1} must equal the editor's {editorTotal:F1}");
            // Stage by stage: the editor's raw stage against the flight row of the same stage (the flight rows carry the file's stage number).
            foreach (var r in editorRows)
            {
                var number = EditorStagingNumber(r.Stage);
                var match = rows.FirstOrDefault(f => f.Stage == r.Stage); // the flight rows carry the file's (raw) stage number
                var flightDv = match.DeltaVMetresPerSecond;
                Check(Math.Abs(flightDv - r.DeltaVMetresPerSecond) < 1.0, $"raw stage {r.Stage} (card {number}): the flight's {flightDv:F1} m/s must equal the editor's {r.DeltaVMetresPerSecond:F1}");
            }
            // Crew: everyone the manifest named is aboard, in the part they were seated in.
            var aboard = session.PrimaryCrew.Values.SelectMany(n => n).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            var chosen = _manifestAtLaunch!.Values.SelectMany(n => n).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            _report["crewAboard"] = session.PrimaryCrew.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray());
            _report["crewChosen"] = chosen;
            Check(aboard.SequenceEqual(chosen), $"the people aboard {string.Join(",", aboard)} must be the ones chosen {string.Join(",", chosen)}");
            Check(session.PrimaryCrew.Count == _manifestAtLaunch.Count, $"the crew sits in {_manifestAtLaunch.Count} parts, got {session.PrimaryCrew.Count}");
        });
        Do(() => Shot("editor-staging-launched.png"));
    }

    /// <summary>The number the card shows for a raw stage of the editor's draft (the one that fires first is 0).</summary>
    private int EditorStagingNumber(int rawStage) => EditorStaging.DisplayNumber(Ed.Draft, rawStage);
}
