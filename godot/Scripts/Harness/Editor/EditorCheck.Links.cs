// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-links</c> scenario (plan 336): the two-click fuel line and strut in the assembly building. A pod, a tank and a radial pair of boosters on radial decouplers; a fuel line
/// is picked, the first click lands on one booster (the line follows the cursor from there, with the symmetry copy on the twin), the second on the core tank, and the line is drawn
/// between them, saved, and loaded back. A strut the same way; a strut from one booster to the other through the core is refused with the reason. Then stock craft with fuel lines
/// and struts open in the editor with every line drawn from its mount to the part it reaches (the gap between the drawn far end and the target is about 0 m), and the Kerbal X is launched and
/// each line is drawn in flight the same way. Arguments as for <c>editor</c>. Writes <c>harness-editor-links.json</c>, <c>editor-links-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The fuel line and strut scenario (plan 336, <c>EditorCheck.Links.cs</c>).</summary>
    public const string LinksScenario = "editor-links";

    private bool _linksMode;
    private Vec3 _linkFrom;
    private string _linkSavedPath = "";

    private bool _pairLines;

    /// <summary>
    /// <c>-harness editor-links -pairlines 1</c> (plan 1589): the owner's layout, a core tank with two pairs of radial boosters (pair A, then pair B a quarter turn on), a fuel line placed from
    /// a B booster to a neighbouring A booster with the pair symmetry. Its twin must reach the A booster on its own side (the twin of the primary's target), not the same one.
    /// </summary>
    private void AddPairLinesScript()
    {
        var catalogue = () => Editor.PartCatalogue;
        OpenAndWait(CraftFacility.Vab);
        Do(() => PickFromCatalogue("mk1pod_v2"));
        Place("fuelTank", "fuelTank",
            () => NodeWorld(0, "node_stack_bottom") - NodeLocal(catalogue(), "fuelTank", "node_stack_top"), () => Front,
            text => Check(text.StartsWith("candidate=0/node_stack_bottom<-node_stack_top"), "the tank must snap to the pod's bottom node: " + text));
        // The assembly building's default is Mirror; one X makes it a pair (the twin on the opposite side of the core).
        Do(() =>
        {
            PressSegment(Editor.Symmetry.MethodRow, 1);
            PressKey(Key.X);
        });
        Do(() => Check(Editor.Draft.ToolMethod == EditorSymmetryMethod.Mirror && Editor.Draft.RadialCount == 2, $"Mirror x2 must be selected, got {Editor.Draft.ToolMethod} x{Editor.Draft.RadialCount}"));
        // Pair A at -45 degrees, pair B a quarter turn on at +45 (separate placements, so two symmetry groups).
        foreach (var (azimuth, label) in new[] { (-45, "A"), (45, "B") })
        {
            var azimuthDegrees = azimuth;
            Place("decoupler " + label, "radialDecoupler",
                () => Entry(1).AssemblyPose.Position + new Vec3(0, 0.3, 0), () => Az(azimuthDegrees),
                text => Check(text.Contains("surface") && text.Contains("copies=1"), "the decoupler must lie on the tank hull with its twin: " + text));
            Place("booster " + label, "fuelTankSmall",
                () => Entry(Editor.Draft.Entries.Count - 1).AssemblyPose.Position, () => OutwardFrom(Entry(Editor.Draft.Entries.Count - 1).AssemblyPose.Position, Entry(1).AssemblyPose.Position),
                text => Check(text.Contains("surface") && text.Contains("copies=1"), "the booster must lie on a decoupler with its twin: " + text));
        }
        Do(() =>
        {
            Editor.Scene.Camera.ClearFreeView();
            var boosters = Boosters();
            Check(boosters.Count == 4, $"the build must hold four boosters, got {boosters.Count}");
            _report["pairLinesBuildParts"] = Editor.Draft.Entries.Count;
            // Boosters in placement order: A1, A2 (opposite), B1, B2. The camera looks from outside the quarter between A1 and B1 toward the core.
            var mid = (boosters[0].AssemblyPose.Position + boosters[2].AssemblyPose.Position) * 0.5 - Entry(1).AssemblyPose.Position;
            _linkFrom = new Vec3(mid.X, 0, mid.Z).Normalized + new Vec3(0, 0.15, 0);
        });
        AddLine("fuelLine", "pair line", () => Boosters()[2].AssemblyPose.Position, () => Boosters()[0].AssemblyPose.Position,
            () => Boosters()[0].EntryId, () => Boosters()[2].EntryId, "editor-links-pairs");
        Do(() =>
        {
            var boosters = Boosters();
            var lines = LinkEntries(Editor.Draft);
            Check(lines.Count == 2, $"two lines (the line and its twin) must be placed, got {lines.Count}");
            var onB1 = lines.Where(l => l.ParentEntryId == boosters[2].EntryId).Select(l => l.LinkTargetEntryId).ToList();
            var onB2 = lines.Where(l => l.ParentEntryId == boosters[3].EntryId).Select(l => l.LinkTargetEntryId).ToList();
            Check(onB1.Count == 1 && onB2.Count == 1, "one line must sit on each booster of pair B");
            Check(onB1.FirstOrDefault() == boosters[0].EntryId, "the primary line must reach A1");
            Check(onB2.FirstOrDefault() == boosters[1].EntryId, $"the twin must reach A2, the twin of A1, not the same A booster (got {onB2.FirstOrDefault()}, A1 is {boosters[0].EntryId}, A2 is {boosters[1].EntryId})");
            _report["pairLineTargets"] = new[] { onB1.FirstOrDefault(), onB2.FirstOrDefault() };
            CheckLineGaps("pair lines");
            Editor.Scene.Camera.ClearFreeView();
            Editor.FrameDraft();
            Editor.Scene.Camera.Distance = 11;
            Editor.Scene.Camera.YawDegrees = 40;
            Editor.Scene.Camera.PitchDegrees = 25;
        });
        Add(() => _stepSeconds > 0.4);
        Do(() => Shot("editor-links-pairs-final.png"));
        Do(Finish);
    }

    private void AddLinksScript()
    {
        if (_pairLines)
        {
            AddPairLinesScript();
            return;
        }
        var catalogue = () => Editor.PartCatalogue;
        OpenAndWait(CraftFacility.Vab);
        Do(() => PickFromCatalogue("mk1pod_v2"));
        Place("fuelTank", "fuelTank",
            () => NodeWorld(0, "node_stack_bottom") - NodeLocal(catalogue(), "fuelTank", "node_stack_top"), () => Front,
            text => Check(text.StartsWith("candidate=0/node_stack_bottom<-node_stack_top"), "the tank must snap to the pod's bottom node: " + text));
        // The symmetry bar's first segment is the even ring about the target (the enum's Radial); count 2 makes a pair on opposite sides of the core.
        Do(() =>
        {
            PressSegment(Editor.Symmetry.MethodRow, 0);
            PressKey(Key.X);
        });
        Do(() => Check(Editor.Draft.ToolMethod == EditorSymmetryMethod.Radial && Editor.Draft.RadialCount == 2, $"the ring of 2 must be selected, got {Editor.Draft.ToolMethod} x{Editor.Draft.RadialCount}"));
        Place("radialDecoupler", "radialDecoupler",
            () => Entry(1).AssemblyPose.Position + new Vec3(0, 0.3, 0), () => Az(-45),
            text => Check(text.Contains("surface") && text.Contains("copies=1"), "the decoupler must lie on the tank hull with its twin: " + text));
        Place("booster", "fuelTankSmall",
            () => Entry(Editor.Draft.Entries.Count - 1).AssemblyPose.Position, () => OutwardFrom(Entry(Editor.Draft.Entries.Count - 1).AssemblyPose.Position, Entry(1).AssemblyPose.Position),
            text => Check(text.Contains("surface") && text.Contains("copies=1"), "the booster must lie on a decoupler with its twin: " + text));
        Do(() =>
        {
            Editor.Scene.Camera.ClearFreeView();
            var boosters = Boosters();
            Check(boosters.Count == 2, $"the build must hold two boosters, got {boosters.Count}");
            var axis = boosters[1].AssemblyPose.Position - boosters[0].AssemblyPose.Position;
            // The camera looks across the boosters' axis, so both boosters and the core's front are in view and the core does not stand between the camera and a booster.
            _linkFrom = new Vec3(-axis.Z, 0.15, axis.X).Normalized + new Vec3(0, 0.15, 0);
            _report["linksBuildParts"] = Editor.Draft.Entries.Count;
        });

        // 1. The fuel line: start on the first booster, end on the core.
        AddLine("fuelLine", "fuel line", () => Boosters()[0].AssemblyPose.Position, () => Entry(1).AssemblyPose.Position,
            () => Entry(1).EntryId, () => Boosters()[0].EntryId, "editor-links-fuelline");
        Do(() => CheckLinkDraft("fuel line", expectedLines: 2, fuel: true));

        // 2. The strut: higher up, same pair.
        AddLine("strutConnector", "strut", () => Boosters()[0].AssemblyPose.Position + new Vec3(0, 0.5, 0), () => Entry(1).AssemblyPose.Position + new Vec3(0, 0.5, 0),
            () => Entry(1).EntryId, () => Boosters()[0].EntryId, "editor-links-strut");
        Do(() => CheckLinkDraft("strut", expectedLines: 4, fuel: false));

        // 3. A strut from one booster to the other crosses the core: refused, with the reason, and nothing is placed.
        Do(() => PickFromCatalogue("strutConnector"));
        Do(() => Aim(Boosters()[0].AssemblyPose.Position, _linkFrom));
        Add(() => _stepSeconds > 0.4);
        Do(() => _log.Add($"before the blocked strut's first click: {Editor.Placement.HoverText} | pending {Editor.Placement.CompoundPending} | cursor {Editor.Placement.Cursor}"));
        Do(() => ClickAim());
        Do(() => _log.Add($"after the first click: pending {Editor.Placement.CompoundPending} | {Editor.Placement.HoverText}"));
        Do(() => Aim(Boosters()[1].AssemblyPose.Position, _linkFrom));
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var end = Editor.Placement.CompoundEnd;
            _report["throughCoreText"] = Editor.Placement.HoverText;
            Check(Editor.Placement.CompoundPending && end is { Valid: false }, "a strut from one booster to the other must be refused: " + Editor.Placement.HoverText);
            Check(Editor.Placement.HoverText.Contains("passes through"), "the refusal must say the line passes through another part: " + Editor.Placement.HoverText);
            Shot("editor-links-blocked.png");
        });
        var before = 0;
        Do(() => before = Editor.Draft.Entries.Count);
        Do(() => ClickAim());
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == before && Editor.Placement.CompoundPending, "a click on a refused end must place nothing");
            Editor.Placement.Cancel();
            Check(!Editor.Placement.Placing && !Editor.Placement.CompoundPending && Editor.Scene.Ghosts.Count == 0 && Editor.Placement.CompoundGhosts.Count == 0, "Escape must cancel both clicks and every ghost");
        });

        // 4. Save, load back: every line keeps its end, target and fuel or strut kind.
        Do(() =>
        {
            Editor.Scene.Camera.ClearFreeView();
            var lines = LinkEntries(Editor.Draft);
            Editor.TopBar.SetShipName("Plan336 Links");
            Editor.TopBar.SaveButton!.EmitSignal(BaseButton.SignalName.Pressed);
            _linkSavedPath = Path.Combine(new GameFolder(_flow.SavesRoot).ShipsVabPath(Flight!.ActiveGameSlug!), "Plan336 Links.craft");
            Check(File.Exists(_linkSavedPath), "Save must write the craft: " + _linkSavedPath);
            var saved = File.ReadAllText(_linkSavedPath);
            _report["savedPartData"] = saved.Split("PARTDATA").Length - 1;
            Check(Editor.LoadFile(_linkSavedPath), "the saved craft must load back");
            var loaded = LinkEntries(Editor.Draft);
            Check(loaded.Count == lines.Count, $"the loaded craft must hold {lines.Count} lines, got {loaded.Count}");
            foreach (var line in loaded)
            {
                Check(line.LinkTargetEntryId is not null && Editor.Draft.TryGetEntry(line.LinkTargetEntryId, out var t) && t.PartName == "fuelTank", "a loaded line must reach the core tank");
                Check(line.LinkedMesh is not null, "a loaded line must keep its pos/rot/dir");
            }
            Check(loaded.Count(l => l.FuelLineTargetEntryId is not null) == 2 && loaded.Count(l => l.StrutTargetEntryId is not null) == 2, "two fuel lines and two struts must come back as such");
            CheckLineGaps("loaded");
            Editor.Scene.Camera.ClearFreeView();
            Editor.FrameDraft();
            Shot("editor-links-loaded.png");
            var boosters = Boosters();
            var axis = boosters[1].AssemblyPose.Position - boosters[0].AssemblyPose.Position;
            _linkFrom = new Vec3(-axis.Z, 0.15, axis.X).Normalized + new Vec3(0, 0.15, 0);
        });

        // The load put the symmetry bar back to x1: the ring of 2 again.
        Do(() =>
        {
            PressSegment(Editor.Symmetry.MethodRow, 0);
            PressSegment(Editor.Symmetry.CountRow, 1);
            Check(Editor.Draft.ToolMethod == EditorSymmetryMethod.Radial && Editor.Draft.RadialCount == 2, $"the ring of 2 must be selected again, got {Editor.Draft.ToolMethod} x{Editor.Draft.RadialCount}");
        });

        // 5. A strut on the core that reaches a booster: it goes when the booster does. Cancelling a pick-up leaves every line as it was.
        // The start is a little to the first booster's side of the core's front, off the Radial 2x mirror plane (plan 560, the plane through the core's axis): the twin is on the other side and
        // its line reaches the other booster (plan 1589, SweepEnd's reflection). The case after it starts dead centre in the plane (plan 1594).
        AddLine("strutConnector", "core strut", () =>
            {
                var toBooster = Boosters()[0].AssemblyPose.Position - Entry(1).AssemblyPose.Position;
                var sideways = new Vec3(toBooster.X, 0, toBooster.Z).Normalized * 0.45; // far enough that the surface snap (8 directions) picks the 45 degree one, not the one dead ahead
                return Entry(1).AssemblyPose.Position + new Vec3(0, -0.4, 0) + sideways;
            }, () => Boosters()[0].AssemblyPose.Position,
            () => Boosters()[0].EntryId, () => Entry(1).EntryId, "editor-links-corestrut");
        // Plan 1594 (the original's behaviour, owner): a strut started dead centre on the core's mirror plane still makes two struts. Its start is shared, its end is not: the twin's end is on the
        // second booster. (The start is a little above the first case's, so the two do not sit on one spot.)
        var linesBeforePlane = 0;
        Do(() => linesBeforePlane = LinkEntries(Editor.Draft).Count);
        AddLine("strutConnector", "plane strut", () => Entry(1).AssemblyPose.Position + new Vec3(0, 0.3, 0), () => Boosters()[0].AssemblyPose.Position,
            () => Boosters()[0].EntryId, () => Entry(1).EntryId, "editor-links-planestrut");
        Do(() =>
        {
            var planeStruts = LinkEntries(Editor.Draft).Where(l => l.StrutTargetEntryId is not null && l.ParentEntryId == Entry(1).EntryId).TakeLast(2).ToList();
            Check(LinkEntries(Editor.Draft).Count == linesBeforePlane + 2, $"plane strut: two struts expected, lines {linesBeforePlane} -> {LinkEntries(Editor.Draft).Count}");
            Check(planeStruts.Count == 2, $"plane strut: two struts on the core, got {planeStruts.Count}");
            if (planeStruts.Count == 2)
            {
                var boosters = Boosters();
                var targets = planeStruts.Select(s => s.StrutTargetEntryId).ToHashSet();
                Check(targets.Contains(boosters[0].EntryId) && targets.Contains(boosters[1].EntryId), "plane strut: the twin's end must be on the second booster, the primary's on the first");
                var gap = (planeStruts[0].AssemblyPose.Position - planeStruts[1].AssemblyPose.Position).Magnitude;
                _report["planeStrutStartGapMetres"] = Math.Round(gap, 6);
                Check(gap < 1e-3, $"plane strut: both starts are at the same point, gap {gap:0.0000} m");
            }
        });
        Do(() =>
        {
            Check(LinkEntries(Editor.Draft).Count == 8, $"the build must hold 8 lines, got {LinkEntries(Editor.Draft).Count}");
            Aim(Boosters()[0].AssemblyPose.Position + new Vec3(0, -0.3, 0), _linkFrom);
        });
        Do(() => ClickAim());
        Do(() =>
        {
            Check(Editor.Placement.Placing && Editor.Placement.Hand?.Name == "fuelTankSmall", "a click on the booster must pick it off: " + Editor.Placement.Hand?.Name);
            _report["entriesWhileBoosterInHand"] = Editor.Draft.Entries.Count;
            Shot("editor-links-pickedup.png");
            PressKey(Key.Escape);
        });
        Do(() =>
        {
            Check(!Editor.Placement.Placing, "Escape must drop the booster in hand");
            var lines = LinkEntries(Editor.Draft);
            foreach (var l in lines)
                _log.Add($"after cancel: {l.PartName} {l.EntryId} on {(Editor.Draft.TryGetEntry(l.ParentEntryId ?? "", out var lp) ? lp.PartName + " " + lp.EntryId : "?")} -> {(Editor.Draft.TryGetEntry(l.LinkTargetEntryId ?? "", out var lt) ? lt.PartName + " " + lt.EntryId : "gone " + l.LinkTargetEntryId)}");
            // Plan 393: picking one of a symmetric pair takes the others of its set off while it is in hand, and a cancel puts the whole branch back (the twin and every line that sat on it or
            // reached it), so the build holds the 6 lines it held before the pick-up.
            Check(lines.Count == 8, $"cancelling the pick-up must put everything back: 8 lines, got {lines.Count}");
            CheckLineGaps("after cancel");
            Aim(Boosters()[0].AssemblyPose.Position + new Vec3(0, -0.3, 0), _linkFrom);
        });
        Add(() => _stepSeconds > 0.6); // not a double click on the same part
        Do(() => ClickAim());
        Do(() =>
        {
            Check(Editor.Placement.Placing, "a click on the booster must pick it off again");
            Editor.Catalogue.PressBackground();
        });
        Do(() =>
        {
            var lines = LinkEntries(Editor.Draft);
            _report["linesAfterBoosterDeleted"] = lines.Count;
            _report["entriesAfterBoosterDeleted"] = Editor.Draft.Entries.Count;
            Check(lines.Count == 0, $"deleting the boosters takes every line that sits on them or reaches them, got {lines.Count}");
            Check(Editor.Scene.PlacedCount == Editor.Draft.Entries.Count, "the scene must draw exactly the draft's parts after the lines went");
        });

        // 6. Stock craft with fuel lines and struts open with every line drawn between its parts.
        foreach (var (craft, file, ends) in new[] { ("Ariane 5", "Ariane 5.craft", false), ("Kerbal X", "Kerbal X.craft", true), ("Rover + Skycrane", "Rover + Skycrane.craft", true) })
            AddStockCraftCheck(craft, file, ends);

        // 7. Launch the Kerbal X: each line is drawn between its parts in flight too.
        Do(() => Check(Editor.LoadFile(Path.Combine(_installPath, "Ships", "VAB", "Kerbal X.craft")), "the Kerbal X must open for the launch"));
        Do(() => Editor.TopBar.LaunchButton!.EmitSignal(BaseButton.SignalName.Pressed));
        Add(() => Flight is { HubActive: false } && Flight.Session!.VesselCount == 1 && _stepSeconds > 6.0);
        Do(() =>
        {
            var vessel = Flight!.Vessel!;
            var parts = Flight.Session!.CaptureFrame().Vessels[0].Parts!;
            var linked = 0;
            double worst = 0;
            for (var i = 0; i < vessel.LinkedMeshes.Count; i++)
            {
                if (vessel.LinkedMeshes[i] is not { } nodes)
                    continue;
                linked++;
                var link = i < parts.Count ? parts[i].LinkedMesh : null;
                if (link is null)
                    continue;
                worst = Math.Max(worst, (nodes.FarEndWorld() - nodes.LinkEndWorld(link.Value)).Length());
            }
            _report["flightLinkedParts"] = linked;
            _report["flightWorstGapMetres"] = Math.Round(worst, 5);
            Check(linked == 6, $"the Kerbal X must draw its 6 fuel lines in flight, got {linked}");
            Check(worst < 0.02, $"every drawn flight line must reach its target (worst gap {worst:0.0000} m)");
            Shot("editor-links-flight.png");
            _report["flightLinesBeforeStaging"] = CountFlightLines();
        });

        // 8. Stage until the boosters are away: a line whose two ends were cut apart is gone from the vessel and from its drawing, and every line still aboard reaches a part that is aboard.
        for (var press = 0; press < 9; press++)
        {
            Do(() => FlowCheckInput.Key(Key.Space, true));
            Do(() => FlowCheckInput.Key(Key.Space, false));
            Add(() => _stepSeconds > 0.8);
        }
        Do(() =>
        {
            var parts = Flight!.Session!.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!;
            var ids = parts.Select(p => p.PartInstanceId).ToHashSet(StringComparer.Ordinal);
            var dangling = parts.Count(p => p.LinkTargetInstanceId is { } t && !ids.Contains(t));
            var lines = parts.Count(p => p.FuelLineTargetInstanceId is not null);
            _report["flightVesselCount"] = Flight.Session.VesselCount;
            _report["flightPartsAfterStaging"] = parts.Count;
            _report["flightLinesAfterStaging"] = lines;
            _report["flightDanglingLinesAfterStaging"] = dangling;
            Check(Flight.Session.VesselCount > 1, $"staging must have dropped something, vessels: {Flight.Session.VesselCount}");
            Check(dangling == 0, $"no line aboard may reach a part that is gone, got {dangling}");
            Check(lines < 6, $"the boosters' fuel lines must be gone with them, {lines} of 6 remain");
            Check(Flight.Vessel!.LinkedMeshes.Count(n => n is not null) == CountFlightLines(), "the drawing must show exactly the lines aboard");
            Shot("editor-links-flight-staged.png");
        });
        Do(Finish);
    }

    /// <summary>The compound parts the primary vessel's assembly carries (fuel lines and struts).</summary>
    private int CountFlightLines() => Flight!.Session!.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!.Count(p => p.LinkedMesh is not null);

    private List<EditorAssemblyDraftEntry> Boosters() => Editor.Draft.Entries.Where(e => e.PartName == "fuelTankSmall").ToList();

    private static List<EditorAssemblyDraftEntry> LinkEntries(EditorAssemblyDraft draft) => draft.Entries.Where(e => e.LinkedMesh is not null).ToList();

    /// <summary>
    /// One two-click placement: the part is picked, the cursor aimed at a point on the start part and clicked, then aimed at a point on the end part and clicked, with checks and shots
    /// between. The line and its symmetry copy must be placed, the line mounted on the expected part and reaching the expected one.
    /// </summary>
    private void AddLine(string part, string label, Func<Vec3> startAim, Func<Vec3> endAim, Func<string> expectTarget, Func<string> expectParent, string shot)
    {
        var startEntries = 0;
        Do(() =>
        {
            startEntries = Editor.Draft.Entries.Count;
            PickFromCatalogue(part);
            Check(Editor.Catalogue.ListedPartNames.Contains(part), $"{part} must be listed in the catalogue");
        });
        Do(() => Aim(startAim(), _linkFrom));
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            Check(Editor.Placement.Candidate is { Surface: true }, $"{label}: the first hover must be a surface mount: " + Editor.Placement.HoverText);
            Check(Editor.Placement.Candidate?.ParentEntryId == expectParent(), $"{label}: the line must mount on the expected part");
            _log.Add($"{label}: first hover {Describe(Editor.Draft, Editor.Placement)} | {Editor.Placement.HoverText} | parent {(Editor.Placement.Candidate is { } cc && Editor.Draft.TryGetEntry(cc.ParentEntryId, out var pe) ? pe.PartName : "none")} | method {Editor.Draft.ToolMethod} x{Editor.Draft.RadialCount}");
            Check(Editor.Placement.Copies.Count == 1, $"{label}: the symmetry must give one copy, got {Editor.Placement.Copies.Count}");
            Shot(shot + "-1.png");
        });
        Do(() => ClickAim());
        Do(() =>
        {
            Check(Editor.Placement.CompoundPending, $"{label}: the first click must fix the start and wait for the end");
            Check(Editor.Draft.Entries.Count == startEntries, $"{label}: nothing is placed before the second click");
            Check(Editor.Scene.Ghosts.Count == 0 && Editor.Placement.CompoundGhosts.Count == 2, $"{label}: between the clicks the line and its twin are drawn, got {Editor.Placement.CompoundGhosts.Count}");
        });
        Do(() => Aim(endAim(), _linkFrom));
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var end = Editor.Placement.CompoundEnd;
            _report[label.Replace(' ', '_') + "HoverText"] = Editor.Placement.HoverText;
            Check(end is { Valid: true }, $"{label}: the end must be allowed: " + Editor.Placement.HoverText);
            Check(end?.TargetEntryId == expectTarget(), $"{label}: the end must name the expected part");
            // The end follows the cursor: the ghost line's far end is at the end point, in the editor's own frame (and its twin is drawn too).
            if (end is { } e && Editor.Placement.CompoundGhostNodes.Count > 0)
            {
                var nodes = Editor.Placement.CompoundGhostNodes[0];
                var gap = nodes is null ? double.NaN : (nodes.FarEndWorld() - Editor.Scene.Frames.ToGodot(e.End)).Length();
                _report[label.Replace(' ', '_') + "GhostGapMetres"] = Math.Round(gap, 5);
                Check(gap < 0.02, $"{label}: the ghost line must reach the end point (gap {gap:0.0000} m)");
            }
            Shot(shot + "-2.png");
        });
        Do(() => ClickAim());
        Do(() =>
        {
            Check(!Editor.Placement.Placing && !Editor.Placement.CompoundPending, $"{label}: the second click must place the part");
            Check(Editor.Draft.Entries.Count == startEntries + 2, $"{label}: the line and its twin must be placed, got {Editor.Draft.Entries.Count - startEntries} new parts");
            Editor.Scene.Camera.ClearFreeView();
            Editor.FrameDraft();
            Editor.Scene.Camera.Distance = 9;
            Editor.Scene.Camera.YawDegrees = 28;
            Editor.Scene.Camera.PitchDegrees = 12;
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => Shot(shot + "-placed.png"));
    }

    /// <summary>
    /// The lines of the draft: each reaches the core tank, has a link, the right kind (fuel or strut) and is mounted on a booster; the drawn far end meets the point its link names (0 m), which lies on the
    /// core's surface.
    /// </summary>
    private void CheckLinkDraft(string label, int expectedLines, bool fuel)
    {
        var lines = LinkEntries(Editor.Draft);
        Check(lines.Count == expectedLines, $"{label}: the draft must hold {expectedLines} lines, got {lines.Count}");
        var mine = lines.Where(l => fuel ? l.FuelLineTargetEntryId is not null : l.StrutTargetEntryId is not null).ToList();
        Check(mine.Count == 2, $"{label}: two {(fuel ? "fuel lines" : "struts")} (the line and its twin) must be placed, got {mine.Count}");
        foreach (var line in mine)
        {
            Check(line.LinkTargetEntryId == Entry(1).EntryId, $"{label}: the line must reach the core tank");
            Check(Editor.Draft.TryGetEntry(line.ParentEntryId ?? "", out var parent) && parent.PartName == "fuelTankSmall", $"{label}: the line must be mounted on a booster");
        }
        CheckLineGaps(label);
        _report[label.Replace(' ', '_') + "Lines"] = mine.Select(l => new { l.EntryId, target = l.LinkTargetEntryId, length = Math.Round(l.LinkedMesh!.Value.Position.Magnitude, 4) }).ToArray();
    }

    /// <summary>
    /// Every linked entry: the drawn far end meets the link's end point (gap near 0), the link's end is where the draft says in the editor's frame, and it lies on the target part (a probe from just outside it,
    /// along the line or along an axis, meets the target there).
    /// </summary>
    private void CheckLineGaps(string label, bool endsOnTarget = true)
    {
        var scene = Editor.Scene;
        var frames = scene.Frames;
        var rays = new MeshRayCast();
        double worstGap = 0, worstSurface = 0, worstFrame = 0;
        var entries = Editor.Draft.Entries;
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (entry.LinkedMesh is not { } link)
                continue;
            var nodes = scene.LinkedAt(i);
            if (nodes is null)
            {
                Check(false, $"{label}: {entry.PartName} must have a line to draw");
                continue;
            }
            worstGap = Math.Max(worstGap, (nodes.FarEndWorld() - nodes.LinkEndWorld(link)).Length());
            var end = entry.AssemblyPose.TransformPoint(link.Position);
            worstFrame = Math.Max(worstFrame, (nodes.LinkEndWorld(link) - frames.ToGodot(end)).Length());
            if (entry.LinkTargetEntryId is { } target && entries.ToList().FindIndex(x => x.EntryId == target) is var targetIndex && targetIndex >= 0)
            {
                // The probe starts 0.3 m outside the end along each axis and along the line, and looks at the target part: the end is on its surface when some probe hits it 0.3 m away.
                var along = entry.AssemblyPose.Rotation.Rotate(link.Direction);
                var off = 1.0;
                foreach (var direction in new[] { along, Vec3.UnitX, -Vec3.UnitX, Vec3.UnitY, -Vec3.UnitY, Vec3.UnitZ, -Vec3.UnitZ })
                {
                    var origin = frames.ToGodot(end - direction * 0.3);
                    if (rays.TryCast(scene.MeshesOf(targetIndex), origin, frames.DirectionToGodot(direction), out var hit, out _))
                        off = Math.Min(off, Math.Abs((hit - origin).Length() - 0.3));
                }
                if (off > 0.1)
                    _log.Add($"{label}: {entry.PartName} {entry.EntryId} -> {entries[targetIndex].PartName} off by {off:0.000} m (link length {link.Position.Magnitude:0.000})");
                worstSurface = Math.Max(worstSurface, off);
            }
        }
        _report[label.Replace(' ', '_') + "WorstGapMetres"] = Math.Round(worstGap, 5);
        _report[label.Replace(' ', '_') + "WorstFrameMetres"] = Math.Round(worstFrame, 5);
        _report[label.Replace(' ', '_') + "WorstSurfaceMetres"] = Math.Round(worstSurface, 5);
        Check(worstGap < 0.02, $"{label}: every drawn line must reach its link's end (worst gap {worstGap:0.0000} m)");
        Check(worstFrame < 0.02, $"{label}: the drawn link end must be where the draft says (worst {worstFrame:0.0000} m off)");
        if (endsOnTarget)
            Check(worstSurface < 0.1, $"{label}: every link's end must lie on its target part (worst {worstSurface:0.000} m off)");
    }

    /// <summary>A stock craft with lines opens in the editor: every line is there, with its target, and drawn between its parts (gap near 0, end on the target).</summary>
    private void AddStockCraftCheck(string label, string file, bool endsOnTarget)
    {
        var path = Path.Combine(_installPath, "Ships", "VAB", file);
        Do(() =>
        {
            Check(Editor.LoadFile(path), $"{label} must open in the editor");
            var lines = LinkEntries(Editor.Draft);
            var fuel = lines.Count(l => l.FuelLineTargetEntryId is not null);
            var struts = lines.Count(l => l.StrutTargetEntryId is not null);
            _report["stock_" + label.Replace(' ', '_') + "_lines"] = new[] { fuel, struts, lines.Count };
            Check(lines.Count > 0, $"{label} must carry fuel lines or struts");
            CheckLineGaps(label, endsOnTarget);
            Editor.Scene.Camera.ClearFreeView();
            Editor.FrameDraft();
            var positions = Editor.Draft.Entries.Select(e => e.AssemblyPose.Position).ToList();
            var span = (new Vec3(positions.Max(p => p.X), positions.Max(p => p.Y), positions.Max(p => p.Z)) - new Vec3(positions.Min(p => p.X), positions.Min(p => p.Y), positions.Min(p => p.Z))).Magnitude;
            Editor.Scene.Camera.Distance = span * 1.1 + 6;
            Editor.Scene.Camera.YawDegrees = 35;
            Editor.Scene.Camera.PitchDegrees = 14;
        });
        Add(() => _stepSeconds > 0.5);
        Do(() => Shot("editor-links-stock-" + label.Replace(' ', '-').Replace("+", "plus") + ".png"));
    }
}
