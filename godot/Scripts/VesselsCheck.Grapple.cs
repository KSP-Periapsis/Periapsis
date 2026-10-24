// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 606: the <c>grapple</c> scenario (<c>-site orbit</c>): two copies of a small probe with a grabbing unit (<c>GrapplingDevice</c>) on its nose, 40 m apart, noses to each other. The controlled
/// unit is armed through the part action (the player's path) and waited for; the pair closes at 0.8 m/s, the claws meet and the unit latches (the two vessels become one, the joint recorded in the docked names);
/// the save text carries the latch and the Free Pivot choice; Release lets go (two vessels again, the unit still armed). The numbers of the touch (closing speed, facing, the capture limits read from the part)
/// are in the JSON. One screenshot, of the latched pair. A craft file is written by the scenario, so the harness's <c>-craft</c> does not matter.
/// </summary>
public sealed partial class VesselsCheck
{
    public const string GrappleScenario = "grapple";

    private const string GrappleCraftText = """
        ship = Claw Probe
        version = 1.12.5
        type = VAB
        PART
        {
            part = probeCoreOcto2_v2_1
            partName = Part
            pos = 0,0,0
            rot = 0,0,0,1
            link = fuelTankSmallFlat_2
            link = GrapplingDevice_3
        }
        PART
        {
            part = fuelTankSmallFlat_2
            partName = Part
            pos = 0,-0.4,0
            rot = 0,0,0,1
        }
        PART
        {
            part = GrapplingDevice_3
            partName = Part
            pos = 0,0.27,0
            rot = 0,0,0,1
        }
        """;

    private string? ClawId(int vessel) =>
        Session.World.Vessels[vessel].AssemblyParts?.FirstOrDefault(p => p.PartName == "GrapplingDevice").PartInstanceId;

    private IEnumerator<int> GrappleScript()
    {
        yield return 30;
        var craftFile = System.IO.Path.Combine(_outDir, "grapple-probe.craft");
        System.IO.File.WriteAllText(craftFile, GrappleCraftText);
        var spawned = _boot.SpawnDockingPair(craftFile);
        yield return 10;
        var claw = ClawId(0);
        var partsPerCraft = Session.VesselCount > 0 ? PartCount(0) : 0;
        var spec = claw is null ? null : Session.GrappleSpecOfPart(0, claw);
        Step("pair", new Dictionary<string, object?>
        {
            ["spawned"] = spawned,
            ["vessels"] = Session.VesselCount,
            ["partsPerCraft"] = partsPerCraft,
            ["clawFound"] = claw is not null,
            ["armedAtLaunch"] = claw is not null && Session.IsGrappleArmed(0, claw),
            ["captureRangeMetres"] = spec?.CaptureRangeMetres,
            ["captureMinFacingDot"] = spec?.MinForwardDot,
            ["captureMaxClosingMetresPerSecond"] = spec?.MaxRelativeSpeed,
            ["simDistanceMetres"] = Round(SimDistance(1)),
        }, spawned && Session.VesselCount == 2 && claw is not null && !Session.IsGrappleArmed(0, claw) && spec is not null);
        if (claw is null)
            yield break;

        // Arm through the part menu's action (the player's path); the unit latches only once the arming animation is at its end.
        var armResult = Session.ExecuteAction(0, claw, DemoFreePlaySession.ActionToggleAnimation);
        foreach (var wait in Until(() => Session.IsGrappleArmed(0, claw), 30.0))
            yield return wait;
        var actions = Session.GetAvailableActions(0, claw).Select(a => a.Label + (a.Enabled ? "" : " (off)")).ToList();
        Step("armed", new Dictionary<string, object?>
        {
            ["result"] = armResult ?? "ok",
            ["armed"] = Session.IsGrappleArmed(0, claw),
            ["menu"] = actions,
        }, armResult is null && Session.IsGrappleArmed(0, claw) && actions.Any(a => a.StartsWith("Release", StringComparison.Ordinal)));

        // Close and touch: the pair is brought to 6 m between the centres of mass, closing at 0.4 m/s (an approach from the pair's 40 m drifts off the line in orbit: the orbital
        // relative motion bends a straight 0.8 m/s course by metres in the time it takes). The latch itself is the sim's own contact path, nothing is placed.
        if (Session.TryPrimaryPhys(out var primaryPhys, out var primaryBody))
        {
            var otherState = Session.World.Vessels[1].Vessel.RelativeState(primaryBody.Mu);
            var toOther = otherState.Position - primaryPhys.Position;
            var along = toOther.Normalized;
            Session.NudgePrimary(along * (toOther.Magnitude - 6.0), otherState.Velocity - primaryPhys.Velocity + along * 0.4);
        }
        _boot.FlightCamera!.Distance = 25.0;
        var startUt = Session.UniversalTime;
        var partsBefore = Enumerable.Range(0, Session.VesselCount).Sum(PartCount);
        foreach (var wait in Until(() => Session.GrappleLatchCount > 0 || Session.VesselCount < 2, 160.0))
            yield return wait;
        yield return 5;
        var latched = Session.GrappleLatchCount > 0;
        var vessel = Session.World.Vessels[0];
        var cutId = GrappleCapture.LatchCutId(vessel.AssemblyParts, vessel.DockedNames, claw);
        Step("latched", new Dictionary<string, object?>
        {
            ["latched"] = latched,
            ["seconds"] = Round(Session.UniversalTime - startUt, 1),
            ["vessels"] = Session.VesselCount,
            ["partsBefore"] = partsBefore,
            ["parts"] = PartCount(0),
            ["drawnParts"] = _boot.Vessel?.PartNodes.Count,
            ["othersDrawn"] = _boot.OtherVessels?.Count,
            ["closingMetresPerSecond"] = Round(Session.LastGrappleClosingSpeed, 3),
            ["facingDot"] = Round(Session.LastGrappleFacingDot, 3),
            ["joinedPart"] = cutId,
            ["event"] = Session.LastGrappleEvent,
            ["isLatched"] = Session.IsGrappleLatched(0, claw),
        }, latched && Session.VesselCount == 1 && PartCount(0) == partsBefore && cutId is not null && Session.IsGrappleLatched(0, claw)
            && _boot.OtherVessels?.Count == 0 && Session.LastGrappleClosingSpeed <= spec!.Value.MaxRelativeSpeed && Session.LastGrappleFacingDot >= spec.Value.MinForwardDot);
        yield return 3;
        Shot("grapple-latched.png");

        // Free Pivot: toggled in the menu and saved with the vessel; the latch and the choice are in the save text.
        var pivotResult = Session.ExecuteAction(0, claw, DemoFreePlaySession.ActionGrappleFreePivot);
        var saveText = Session.World.ToFlightSaveText();
        var menuAfter = Session.GetAvailableActions(0, claw).Select(a => a.Label).ToList();
        Step("saved", new Dictionary<string, object?>
        {
            ["freePivot"] = Session.GrappleFreePivotOf(0, claw),
            ["pivotResult"] = pivotResult ?? "ok",
            ["menu"] = menuAfter,
            ["saveHasDockedNames"] = saveText.Contains("PERIAPSIS_DOCKED_NAMES", StringComparison.Ordinal),
            ["saveHasFreePivot"] = saveText.Contains("PERIAPSIS_GRAPPLE_FREE_PIVOT", StringComparison.Ordinal),
        }, pivotResult is null && Session.GrappleFreePivotOf(0, claw) && menuAfter.Contains("Lock pivot") && saveText.Contains("PERIAPSIS_DOCKED_NAMES", StringComparison.Ordinal)
            && saveText.Contains("PERIAPSIS_GRAPPLE_FREE_PIVOT", StringComparison.Ordinal));

        // Release: the unit lets go; the other vessel is a vessel again, drawn, and the unit is still armed.
        var releaseResult = Session.ExecuteAction(0, claw, DemoFreePlaySession.ActionGrappleRelease);
        yield return 10;
        Step("released", new Dictionary<string, object?>
        {
            ["result"] = releaseResult ?? "ok",
            ["vessels"] = Session.VesselCount,
            ["othersDrawn"] = _boot.OtherVessels?.Count,
            ["stillArmed"] = Session.IsGrappleArmed(0, claw),
            ["latched"] = Session.IsGrappleLatched(0, claw),
            ["simDistanceMetres"] = Session.VesselCount > 1 ? Round(SimDistance(1)) : null,
            ["event"] = Session.LastGrappleEvent,
        }, releaseResult is null && Session.VesselCount == 2 && _boot.OtherVessels?.Count == 1 && Session.IsGrappleArmed(0, claw) && !Session.IsGrappleLatched(0, claw));
    }
}
