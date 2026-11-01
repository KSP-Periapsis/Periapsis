// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 416: the <c>targeting</c> scenario (<c>-site orbit</c> with a craft that has a docking port, <c>Ships/VAB/Space Station Core.craft</c>): the pair of the docking scenario, the view left on Auto.
/// <list type="bullet">
/// <item>Within 2 km of a vessel target the ball is the target view by itself (chip TARGET, caption TARGET VELOCITY), the HUD readout names the target with its distance and speeds (the shared
/// <c>HudText.TargetReadout</c>), the target marker is in front, the anti-target behind, and the prograde marker has moved off the orbit's prograde by the angle the sim gives between the craft's
/// velocity and its velocity relative to the target.</item>
/// <item>A right click on a part of the other vessel opens the vessel popup (Set as target, Clear target, Switch to vessel), and its buttons set and clear the target.</item>
/// <item>A moon as the target: the readout reads "(body)" with the next closest approach, the markers sit at the angles the sim's frame gives, the chip stays ORBIT; the Docking tool says it is a body and
/// refuses to dock; the Transfer tool has the moon chosen and plans to it with the target left set.</item>
/// </list>
/// </summary>
public sealed partial class VesselsCheck
{
    public const string TargetingScenario = "targeting";

    /// <summary>
    /// Plan 416, item 3: <c>burnbands</c> (<c>-site orbit</c>, Kerbal X): a manoeuvre node a few seconds out with a burn over two stages. The navball's burn arc (the one burn indicator since plan 791) has the stage that fires
    /// next at the top (read from the arc's own spans); then the burn is flown and the arc's top comes down while the later stage's share keeps its place.
    /// </summary>
    public const string BurnBandsScenario = "burnbands";

    private static double AngleBetweenDegrees(Periapsis.Sim.Math.Vec3 a, Periapsis.Sim.Math.Vec3 b) =>
        Math.Acos(Math.Clamp(Periapsis.Sim.Math.Vec3.Dot(a.Normalized, b.Normalized), -1.0, 1.0)) * 180.0 / Math.PI;

    private void RightClickAt(Vector2 position)
    {
        var viewport = _boot.GetViewport();
        viewport.PushInput(new InputEventMouseMotion { Position = position, GlobalPosition = position });
        viewport.PushInput(new InputEventMouseButton { Position = position, GlobalPosition = position, ButtonIndex = MouseButton.Right, Pressed = true, ButtonMask = MouseButtonMask.Right });
        viewport.PushInput(new InputEventMouseButton { Position = position, GlobalPosition = position, ButtonIndex = MouseButton.Right, Pressed = false });
    }

    /// <summary>Right clicks the other vessel's parts one by one until its popup opens; true when it did.</summary>
    private IEnumerable<int> OpenVesselMenuByRightClick(Action<bool> result)
    {
        var camera = _boot.FlightCamera!;
        var nodes = _boot.OtherVessels?.NodesFor(1);
        var size = camera.GetViewport().GetVisibleRect().Size;
        var tried = 0;
        if (nodes is not null)
        {
            foreach (var part in nodes.PartNodes)
            {
                var world = part.GlobalPosition;
                if (camera.IsPositionBehind(world))
                    continue;
                var screen = camera.UnprojectPosition(world);
                if (screen.X < size.X * 0.25f || screen.X > size.X * 0.75f || screen.Y < size.Y * 0.15f || screen.Y > size.Y * 0.6f)
                    continue;
                RightClickAt(screen);
                tried++;
                yield return 3;
                if (Hud.TargetPopup!.Visible)
                {
                    result(true);
                    yield break;
                }
            }
        }
        _log($"[Periapsis.Godot] targeting: no right click opened the vessel popup ({tried} parts tried)");
        result(false);
    }

    private IEnumerator<int> BurnBandsScript()
    {
        yield return 30;
        Session.StabilityAssistEnabled = true;
        // The craft starts in orbit with nothing lit; the first stage lights the engine the burn is flown with.
        _keys.Stage = true;
        yield return 10;
        var added = Session.TryAddManoeuvreNodeAtUt(Session.UniversalTime + 25.0, out var reason);
        Session.ManoeuvrePlan.SetSelectedDeltaV(500.0, 0.0, 0.0);
        foreach (var wait in Until(() => Hud.BurnModel.Bands.Count >= 2, 15.0))
            yield return wait;
        yield return 10;
        var navball = Hud.Navball!;
        var bands = Hud.BurnModel.Bands;
        var arc = navball.BurnArcSegments();
        var snapshot = HudNow()!.Value;
        var firstFiring = snapshot.BurnStageShares is { Count: > 0 } shares ? shares[0].Stage : int.MinValue;
        Step("before", new Dictionary<string, object?>
        {
            ["nodeAdded"] = added,
            ["reason"] = reason,
            ["bandStages"] = bands.Select(b => b.Stage.ToString()).ToList(),
            ["bandFractions"] = bands.Select(b => Round(b.Fraction, 3).ToString()).ToList(),
            ["arcBottomToTop"] = arc.Select(s => $"{s.Stage}:{Round(s.From, 3)}..{Round(s.To, 3)}").ToList(),
            ["arcFill"] = navball.BurnArcFraction is { } f ? Round(f, 3) : null,
            ["firstToFire"] = firstFiring,
            ["burnText"] = Hud.Burn!.LineTexts.ToList(),
            ["burnReadoutChildren"] = Hud.Burn.GetChildCount(),
        }, added && Hud.Burn.Visible && Hud.Burn.LineTexts.Any(l => l.StartsWith("T-", StringComparison.Ordinal)) && Hud.Burn.GetChildCount() == 1
            && bands.Count >= 2 && arc.Count == bands.Count && bands[0].Stage == firstFiring
            && arc[^1].Stage == firstFiring && arc[0].Stage == bands[^1].Stage && arc[^1].To > arc[0].To);
        Shot("burnbands-before.png");

        // Fly the burn: prograde held, full throttle, until a good part of it is done (or the time is up).
        Session.StabilityHoldMode = StabilityHoldMode.Prograde;
        var startedAt = _now;
        var progress = new List<(double Left, double Top)>();
        foreach (var wait in Until(() =>
        {
            _keys.ThrottleMax = true;
            var h = HudNow();
            if (h is { BurnActive: true, BurnRemainingDeltaV: { } left, BurnOriginalDeltaV: { } original } && left < 0.6 * original)
                return true;
            return false;
        }, 120.0))
            yield return wait;
        var after = HudNow()!.Value;
        var arcAfter = navball.BurnArcSegments();
        var firstNow = after.BurnStageShares is { Count: > 0 } s2 ? s2[0].Stage : int.MinValue;
        Step("burning", new Dictionary<string, object?>
        {
            ["burnActive"] = after.BurnActive,
            ["remaining"] = after.BurnRemainingDeltaV is { } r ? Round(r, 1) : null,
            ["original"] = after.BurnOriginalDeltaV is { } o ? Round(o, 1) : null,
            ["arcBottomToTop"] = arcAfter.Select(s => $"{s.Stage}:{Round(s.From, 3)}..{Round(s.To, 3)}").ToList(),
            ["firstToFire"] = firstNow,
            ["seconds"] = Round(_now - startedAt, 1),
            ["burnText"] = Hud.Burn!.LineTexts.ToList(),
        }, after.BurnActive && arcAfter.Count > 0 && arcAfter[^1].Stage == firstNow && Hud.Burn.Visible && Hud.Burn.LineTexts.Count > 0);
        Shot("burnbands-burning.png");
        // Plan 435: the throttle cut mid-burn keeps the progress (remaining against the original, bar and arc at the same fill); thrust again carries on from it.
        _keys.ThrottleMax = false;
        _keys.ThrottleCut = true;
        yield return 20;
        _keys.ThrottleCut = false;
        var held0 = HudNow()!.Value;
        var arcHeld0 = navball.BurnArcFraction;
        yield return 40;
        var held1 = HudNow()!.Value;
        var arcHeld1 = navball.BurnArcFraction;
        Step("throttleCut", new Dictionary<string, object?>
        {
            ["burnActive"] = held1.BurnActive,
            ["remainingAtCut"] = held0.BurnRemainingDeltaV is { } a ? Round(a, 2) : null,
            ["remainingLater"] = held1.BurnRemainingDeltaV is { } b ? Round(b, 2) : null,
            ["original"] = held1.BurnOriginalDeltaV is { } c ? Round(c, 1) : null,
            ["arcAtCut"] = arcHeld0 is { } f0 ? Round(f0, 3) : null,
            ["arcLater"] = arcHeld1 is { } f1 ? Round(f1, 3) : null,
        }, held1.BurnActive && held0.BurnRemainingDeltaV is { } r0 && held1.BurnRemainingDeltaV is { } r1 && Math.Abs(r0 - r1) < 0.5
            && held1.BurnOriginalDeltaV == after.BurnOriginalDeltaV && arcHeld0 is { } g0 && arcHeld1 is { } g1 && Math.Abs(g0 - g1) < 0.01);
        Shot("burnbands-paused.png");
        foreach (var wait in Until(() =>
        {
            _keys.ThrottleMax = true;
            return HudNow() is { BurnRemainingDeltaV: { } left } && left < held1.BurnRemainingDeltaV - 10.0;
        }, 60.0))
            yield return wait;
        var resumed = HudNow()!.Value;
        Step("resumed", new Dictionary<string, object?>
        {
            ["burnActive"] = resumed.BurnActive,
            ["remaining"] = resumed.BurnRemainingDeltaV is { } rr ? Round(rr, 1) : null,
            ["original"] = resumed.BurnOriginalDeltaV is { } oo ? Round(oo, 1) : null,
        }, resumed.BurnActive && resumed.BurnOriginalDeltaV == after.BurnOriginalDeltaV && resumed.BurnRemainingDeltaV < held1.BurnRemainingDeltaV);
        _keys.ThrottleMax = false;
        yield return 3;
    }

    private IEnumerator<int> TargetingScript()
    {
        yield return 30;
        var spawned = _boot.SpawnDockingPair(_craftPath);
        yield return 10;
        // The pair fixture locks the docking view; the check is about the automatic one.
        Session.SetViewMode(FlightViewMode.Auto);
        _boot.FlightCamera!.Distance = 70.0;
        yield return 20;
        var nav = Hud.Navball!;
        var hud = HudNow()!.Value;
        var otherName = Session.TargetName;
        Step("autoTargetView", new Dictionary<string, object?>
        {
            ["spawned"] = spawned,
            ["target"] = otherName,
            ["distanceMetres"] = hud.TargetDistanceMetres is { } d ? Round(d, 2) : null,
            ["viewMode"] = Session.EffectiveViewMode.ToString(),
            ["chip"] = nav.ModeText,
            ["caption"] = nav.SpeedCaptionText,
            ["speedText"] = nav.SpeedValueText,
        }, spawned && Session.EffectiveViewMode == FlightViewMode.Docking && nav.ModeText == "TARGET" && nav.SpeedCaptionText == "TARGET VELOCITY"
            && nav.SpeedValueText == HudText.FormatSpeed(hud.TargetRelativeSpeedMetresPerSecond!.Value));

        var info = Hud.TargetInfo!;
        var expected = HudText.TargetReadout(hud)!.Value;
        Step("hudReadout", new Dictionary<string, object?>
        {
            ["visible"] = info.Visible,
            ["title"] = info.TitleText,
            ["detail"] = info.DetailText,
            ["expectedTitle"] = expected.Name,
            ["expectedDetail"] = expected.Detail,
        }, info.Visible && info.TitleText == expected.Name && info.DetailText == expected.Detail && info.TitleText.StartsWith("TARGET  ", StringComparison.Ordinal));

        // The markers: the target and anti-target are opposite on the ball, the target is where the sim's frame puts it against the (target-relative) prograde, and the prograde has moved off the orbit's.
        var targetAt = nav.MarkerOffsetPixels(NavballSymbols.Symbol.Target);
        var antiAt = nav.MarkerOffsetPixels(NavballSymbols.Symbol.AntiTarget);
        var targetDisplay = nav.MarkerDisplayDirection(NavballSymbols.Symbol.Target);
        var antiDisplay = nav.MarkerDisplayDirection(NavballSymbols.Symbol.AntiTarget);
        var simFrame = HudNow()!.Value.NavReference;
        var progradeTarget = nav.MarkerDisplayDirection(NavballSymbols.Symbol.Prograde);
        var retroTarget = nav.MarkerDisplayDirection(NavballSymbols.Symbol.Retrograde);
        Shot("targeting-target-view.png");
        Session.SetViewMode(FlightViewMode.Orbit);
        yield return 6;
        var progradeOrbit = nav.MarkerDisplayDirection(NavballSymbols.Symbol.Prograde);
        Session.TryGetPrimaryRelativeState(out var self, out _);
        Session.TryGetTargetRelativeMotion(out _, out var relative);
        // The craft's velocity relative to the target is minus the target's relative to the craft.
        var expectedAngle = AngleBetweenDegrees(self.Velocity, -relative);
        var drawnAngle = progradeTarget is { } pt && progradeOrbit is { } po ? AngleBetweenDegrees(pt, po) : double.NaN;
        Session.SetViewMode(FlightViewMode.Auto);
        yield return 3;
        var targetToProgradeSim = simFrame.TargetDirection is { } simTarget ? AngleBetweenDegrees(simTarget, simFrame.Prograde) : double.NaN;
        var targetToProgradeDrawn = targetDisplay is { } td0 && progradeTarget is { } pd0 ? AngleBetweenDegrees(td0, pd0) : double.NaN;
        Step("markers", new Dictionary<string, object?>
        {
            ["targetOffsetPixels"] = targetAt is { } t ? new[] { Round(t.X, 1), Round(t.Y, 1) } : null,
            ["antiTargetOffsetPixels"] = antiAt is { } at0 ? new[] { Round(at0.X, 1), Round(at0.Y, 1) } : null,
            ["targetVsAntiTargetDegrees"] = targetDisplay is { } tdd && antiDisplay is { } add ? Round(AngleBetweenDegrees(tdd, add), 4) : null,
            ["targetToProgradeSimDegrees"] = Round(targetToProgradeSim, 3),
            ["targetToProgradeDrawnDegrees"] = Round(targetToProgradeDrawn, 3),
            ["retrogradeOppositeProgradeDegrees"] = progradeTarget is { } p && retroTarget is { } r ? Round(AngleBetweenDegrees(p, -r), 4) : null,
            ["progradeMovedDegrees"] = Round(drawnAngle, 3),
            ["simAngleBetweenVelocityAndRelativeVelocityDegrees"] = Round(expectedAngle, 3),
        }, targetDisplay is not null && antiDisplay is not null && AngleBetweenDegrees(targetDisplay.Value, antiDisplay.Value) >= 179.9 && progradeTarget is not null && retroTarget is not null
            && Math.Abs(drawnAngle - expectedAngle) <= 0.5 && Math.Abs(targetToProgradeDrawn - targetToProgradeSim) <= 0.5);

        // The popup of a right click on the other vessel.
        Session.ClearTarget();
        yield return 3;
        var opened = false;
        foreach (var wait in OpenVesselMenuByRightClick(ok => opened = ok))
            yield return wait;
        var popup = Hud.TargetPopup!;
        var setButton = popup.TargetButton;
        var labels = popup.Buttons.Select(b => b.Text).ToList();
        var setLabel = setButton?.Text;
        Shot("targeting-vessel-menu.png");
        if (setButton is not null && !setButton.Disabled)
            Press(setButton);
        yield return 3;
        Step("rightClickMenu", new Dictionary<string, object?>
        {
            ["opened"] = opened,
            ["title"] = popup.TitleText,
            ["buttons"] = labels,
            ["targetAfterSet"] = Session.TargetVesselIndex,
            ["closedAfterPress"] = !popup.Visible,
        }, opened && popup.TitleText == otherName && labels.Count == 2 && setLabel == "Set as target" && labels[1] == "Switch to vessel" && Session.TargetVesselIndex == 1 && !popup.Visible);

        // Again: the button now clears the target.
        var reopened = false;
        foreach (var wait in OpenVesselMenuByRightClick(ok => reopened = ok))
            yield return wait;
        var clearLabel = popup.TargetButton?.Text;
        if (popup.TargetButton is not null)
            Press(popup.TargetButton);
        yield return 3;
        Step("clearFromMenu", new Dictionary<string, object?>
        {
            ["opened"] = reopened, ["label"] = clearLabel, ["targetAfter"] = Session.TargetVesselIndex, ["kind"] = Session.TargetKind.ToString(),
        }, reopened && clearLabel == "Clear target" && Session.TargetKind == TargetKind.None);

        // A moon as the target.
        var homeId = Session.World.Vessels[0].Vessel.DominantBodyId;
        var moon = Session.World.Bodies.Where(b => b.ParentId == homeId).OrderBy(b => b.Id).First();
        var setError = Session.SetTargetBody(moon.Id);
        yield return 20;
        hud = HudNow()!.Value;
        var bodyLines = HudText.TargetReadout(hud);
        var f = hud.NavReference;
        var tm = nav.MarkerDisplayDirection(NavballSymbols.Symbol.Target);
        var pm = nav.MarkerDisplayDirection(NavballSymbols.Symbol.Prograde);
        var expectedBodyAngle = f.TargetDirection is { } td ? AngleBetweenDegrees(td, f.Prograde) : double.NaN;
        var drawnBodyAngle = tm is { } a1 && pm is { } a2 ? AngleBetweenDegrees(a1, a2) : double.NaN;
        Shot("targeting-body.png");
        Step("bodyTarget", new Dictionary<string, object?>
        {
            ["error"] = setError,
            ["title"] = info.TitleText,
            ["detail"] = info.DetailText,
            ["approach"] = info.ApproachText,
            ["chip"] = nav.ModeText,
            ["targetToProgradeSimDegrees"] = Round(expectedBodyAngle, 3),
            ["targetToProgradeDrawnDegrees"] = Round(drawnBodyAngle, 3),
            ["closestApproachMetres"] = hud.TargetClosestApproachMetres,
        }, setError is null && bodyLines is { } bl && info.TitleText == bl.Name && info.TitleText.EndsWith("(body)", StringComparison.Ordinal) && info.DetailText == bl.Detail
            && info.ApproachText.StartsWith("CLOSEST ", StringComparison.Ordinal) && info.ApproachText == bl.Approach && nav.ModeText == "ORBIT"
            && Math.Abs(drawnBodyAngle - expectedBodyAngle) <= 0.5);

        // Plan 647: with the nose held on the anti-target the target is on the back of the ball and its direction is an arrow on the rim.
        // The orbiting craft's nose is not turned, so a body target that lies behind it is looked for among the bodies.
        var backVisible = true;
        foreach (var candidate in Session.World.Bodies.Where(b => b.Id != homeId).OrderBy(b => b.Id).ToList())
        {
            if (!backVisible)
                break;
            Session.SetTargetBody(candidate.Id);
            yield return 5;
            backVisible = nav.MarkerOffsetPixels(NavballSymbols.Symbol.Target) is not null;
        }
        var backDirection = nav.MarkerDisplayDirection(NavballSymbols.Symbol.Target);
        var rimAngle = backDirection is { } bd ? NavballView.RimArrowAngle(bd) : null;
        Shot("targeting-back.png");
        Session.SetTargetBody(moon.Id);
        yield return 5;
        Step("targetBehindRimArrow", new Dictionary<string, object?>
        {
            ["targetMarkerHidden"] = !backVisible, ["rimArrowAngleRad"] = rimAngle,
        }, !backVisible && rimAngle is not null);

        // The Docking tool: a body is not something to dock with.
        Press(Hud.Rail!.ButtonFor(Ui.ToolRail.DockingId));
        yield return 5;
        var docking = Hud.Docking!;
        Press(docking.DockButton);
        yield return 5;
        Step("dockingTool", new Dictionary<string, object?>
        {
            ["target"] = docking.TargetText,
            ["failure"] = docking.FailureText,
        }, docking.TargetText.StartsWith("target: " + Session.TargetName + " (body)", StringComparison.Ordinal) && docking.FailureText == "the target is a body, not a vessel");
        Press(Hud.Rail.ButtonFor(Ui.ToolRail.DockingId));

        // The Transfer tool starts from the target and plans to it.
        Press(Hud.Rail.ButtonFor(Ui.ToolRail.TransferId));
        yield return 8;
        var transfer = Hud.Transfer!;
        var chosen = transfer.SelectedTarget;
        Press(transfer.PlanButton);
        yield return 5;
        Step("transferTool", new Dictionary<string, object?>
        {
            ["chosenBody"] = chosen,
            ["targetBody"] = moon.Id,
            ["result"] = transfer.ResultText,
            ["status"] = transfer.StatusText,
            ["targetAfterPlan"] = Session.TargetBodyId,
            ["nodes"] = Session.ManoeuvrePlan.Count,
        }, chosen == moon.Id && Session.LastHohmannPlan is not null && Session.TargetBodyId == moon.Id && Session.ManoeuvrePlan.Count >= 1 && transfer.ResultText.Length > 0);
        Shot("targeting-transfer.png");

        // Plan 870: the Target row plans to whatever is targeted. A moon: the row is enabled, names it, plans one more node with the result naming the moon.
        var row = transfer.TargetRowButton;
        var rowEnabledMoon = !row.Disabled;
        var noteMoon = transfer.TargetNoteText;
        Session.ManoeuvrePlan.RemoveSelected(); // the node the moon's own row planned above, so the row's plan is not a duplicate of it
        var nodesBefore = Session.ManoeuvrePlan.Count;
        Press(row);
        yield return 3;
        var rowSelected = transfer.TargetRowSelected;
        Press(transfer.PlanButton);
        yield return 5;
        var moonName = Session.TargetName;
        var moonResult = transfer.ResultText;
        var moonNodes = Session.ManoeuvrePlan.Count;
        // No target: the row is greyed out with the reason.
        Session.ClearTarget();
        yield return 8;
        var rowDisabledNone = row.Disabled;
        var noteNone = transfer.TargetNoteText;
        var selectedNone = transfer.TargetRowSelected;
        // The other vessel (same orbit): the row is enabled; the plan is refused or planned with a reason shown, never silently nothing.
        var vesselError = Session.SetTarget(1);
        yield return 8;
        var rowEnabledVessel = !row.Disabled;
        Press(row);
        yield return 3;
        var vesselBefore = Session.ManoeuvrePlan.Count;
        Press(transfer.PlanButton);
        yield return 5;
        var vesselPlanned = Session.ManoeuvrePlan.Count > vesselBefore;
        Step("transferTargetRow", new Dictionary<string, object?>
        {
            ["moonRowEnabled"] = rowEnabledMoon, ["moonNote"] = noteMoon, ["moonRowSelected"] = rowSelected, ["moonResult"] = moonResult, ["moonNodesAdded"] = moonNodes - nodesBefore,
            ["noTargetRowDisabled"] = rowDisabledNone, ["noTargetNote"] = noteNone, ["noTargetSelected"] = selectedNone,
            ["vesselError"] = vesselError, ["vesselRowEnabled"] = rowEnabledVessel, ["vesselNodePlanned"] = vesselPlanned, ["vesselStatus"] = transfer.StatusText, ["vesselResult"] = transfer.ResultText,
        }, rowEnabledMoon && noteMoon == moonName && rowSelected && moonNodes == nodesBefore + 1 && moonResult.StartsWith("transfer to " + moonName, StringComparison.Ordinal)
            && rowDisabledNone && noteNone == "No target set" && !selectedNone
            && vesselError is null && rowEnabledVessel && (vesselPlanned || transfer.StatusText.Length > 0));
    }
}
