// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 2127: <c>-harness hub -pad-vessel</c>, the vessel on the pad as the space centre offers it. The flow of the hub scenario launches Kerbal X from the pad's craft list and returns to the hub; from there
/// the check goes on at local noon (the sun high over the site): a marker stands over the pad and none over the empty runway; a click on it opens the question without opening the craft list; Leave it changes
/// nothing; Fly goes into that flight; back in the hub a launch from the craft list onto the occupied pad asks first (Abort leaves everything, Recover clears the pad and launches); Recover from the marker
/// removes the vessel, frees its crew and takes the marker away. Writes the same <c>harness-hub.json</c> and <c>hub-pad-*.png</c>.
/// </summary>
public sealed partial class HubCheck
{
    private bool _padVessel;
    private bool _noMarkers;
    private IReadOnlyList<string> _padCrew = Array.Empty<string>();
    private int _padRemovalsBefore;

    private static bool PadVesselArg(string[] args) => Array.IndexOf(args, "-pad-vessel") >= 0;

    private Vector2 CentreOf(Control control) => control.GetGlobalRect().GetCenter();

    /// <summary>The hub is back from the pad flight with Kerbal X standing on the pad: the clock goes to local noon and the pad-vessel steps begin.</summary>
    private void BeginPadVesselSteps(Boot flight)
    {
        _padCrew = flight.Session!.PrimaryCrew.Values.SelectMany(n => n).Distinct(StringComparer.Ordinal).ToList();
        _report["padCrewBeforeRecovery"] = _padCrew.ToArray();
        Check(_padCrew.Count > 0, "Kerbal X must carry a crew so recovery has someone to free");
        // The negative control (-no-site-markers): the marker is told every site is clear, so the check must fail at the marker.
        if (_noMarkers)
            flight.Hub!.Markers.VesselsOn = _ => Array.Empty<LaunchSiteVessel>();
        flight.WarpHubToSolarFraction(0.5);
        Next(Step.PvNoon);
    }

    private void PadVesselTick(Boot flight)
    {
        var session = flight.Session!;
        var hub = flight.Hub!;
        switch (_step)
        {
            case Step.PvNoon when _stepSeconds >= 0.5 && (flight.HubSkipTargetUt is null || _stepSeconds > 90.0):
                _report["padSolarTimeAtMarker"] = session.PadSolarTimeText;
                Next(Step.PvMarker);
                break;
            case Step.PvMarker when _stepSeconds >= 1.0:
            {
                var pad = hub.Markers.ButtonFor(SpawnSite.Pad);
                Check(pad is not null, "a vessel on the pad must show a marker over the pad");
                Check(hub.Markers.ButtonFor(SpawnSite.Runway) is null, "the empty runway must show no marker (negative control)");
                _report["padMarkerShown"] = pad is not null;
                _report["runwayMarkerShown"] = hub.Markers.ButtonFor(SpawnSite.Runway) is not null;
                _report["padMarkerVessels"] = hub.Markers.VesselsAt(SpawnSite.Pad).Select(v => v.Name).ToArray();
                _report["padMarkerTooltip"] = pad?.TooltipText;
                Shot("hub-pad-marker.png");
                if (pad is null)
                {
                    Finish();
                    return;
                }
                Click(CentreOf(pad));
                Next(Step.PvDialog);
                break;
            }
            case Step.PvDialog when _frames >= 3:
            {
                var dialog = flight.SiteVesselConfirm;
                Check(dialog is not null, "a click on the marker must ask what to do with the vessel");
                Check(flight.OpenCraftPickerWindow is null, "a click on the marker must not open the craft list under it");
                _report["siteVesselQuestion"] = dialog?.Message;
                Check(dialog?.AlternateButton is not null, "the question must offer Fly beside Recover");
                Shot("hub-pad-dialog.png");
                dialog?.CancelButton?.EmitSignal(BaseButton.SignalName.Pressed);
                Next(Step.PvLeft);
                break;
            }
            case Step.PvLeft when _frames >= 3:
                Check(flight.SiteVesselConfirm is null, "Leave it must close the question");
                Check(session.VesselCount == 1 && hub.Markers.ButtonFor(SpawnSite.Pad) is not null, "Leave it must change nothing: the vessel and its marker stay");
                Check(flight.HubActive, "Leave it must stay in the hub");
                if (hub.Markers.ButtonFor(SpawnSite.Pad) is { } again)
                    Click(CentreOf(again));
                Next(Step.PvFly);
                break;
            case Step.PvFly when _frames >= 3:
                Check(flight.SiteVesselConfirm?.AlternateButton is not null, "the marker must ask again after Leave it");
                flight.SiteVesselConfirm?.AlternateButton?.EmitSignal(BaseButton.SignalName.Pressed);
                Next(Step.PvFlying);
                break;
            case Step.PvFlying when _frames >= 5:
                _report["flyFromMarker"] = new Dictionary<string, object?> { ["hubActive"] = flight.HubActive, ["frozen"] = session.Frozen, ["vessels"] = session.VesselCount, ["landed"] = session.IsLanded };
                Check(!flight.HubActive && !session.Frozen, "Fly must leave the hub for the flight of that vessel");
                Check(session.VesselCount == 1 && session.IsLanded, "Fly must go to the vessel on the pad, landed");
                Shot("hub-pad-fly.png");
                flight.FlightHud!.RequestSpaceCentre();
                Next(Step.PvBack);
                break;
            case Step.PvBack when _frames >= 3 && flight.HubActive:
                // The marker stands over the pad: the click goes to a point of the pad it does not cover.
                _padPoint = FindFacilityPoint(flight, "LaunchPad", out _);
                var covered = hub.Markers.ButtonFor(SpawnSite.Pad)?.GetGlobalRect().Grow(6f);
                var found = false;
                for (var radius = 0; radius <= 120 && !found; radius += 8)
                {
                    for (var step = 0; step < 16 && !found; step++)
                    {
                        var angle = step * Mathf.Tau / 16f;
                        var candidate = _padPoint + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                        if ((covered is not { } rect || !rect.HasPoint(candidate)) && hub.Picker.PickAt(candidate)?.Name == "LaunchPad")
                        {
                            _padPoint = candidate;
                            found = true;
                        }
                    }
                }
                Check(found, "a point of the pad outside the marker must be found to open the craft list");
                Click(_padPoint);
                Next(Step.PvLaunchPick);
                break;
            case Step.PvLaunchPick when _frames >= 5:
            {
                var picker = flight.OpenCraftPickerWindow;
                Check(picker is not null, "a click on the occupied pad must open the craft list");
                _padRemovalsBefore = session.RemovalCount;
                picker?.ButtonFor(PadCraft)?.EmitSignal(BaseButton.SignalName.Pressed);
                Next(Step.PvBlocked);
                break;
            }
            case Step.PvBlocked when _frames >= 3:
            {
                var ask = flight.LaunchSiteConfirm;
                if (ask is null)
                {
                    Fail("a launch onto the occupied pad must ask first");
                    return;
                }
                Check(flight.HubActive && session.VesselCount == 1 && session.RemovalCount == _padRemovalsBefore, "nothing may change before the question is answered");
                _report["launchOntoOccupiedPad"] = ask.Message;
                Shot("hub-pad-blocked.png");
                ask.CancelButton?.EmitSignal(BaseButton.SignalName.Pressed);
                Next(Step.PvAborted);
                break;
            }
            case Step.PvAborted when _frames >= 3:
            {
                Check(flight.LaunchSiteConfirm is null, "Abort must close the question");
                Check(flight.HubActive && session.VesselCount == 1 && session.RemovalCount == _padRemovalsBefore, "Abort the launch must leave the vessel on the pad and the hub as it was");
                Check(flight.OpenCraftPickerWindow is not null, "Abort must leave the craft list open");
                flight.OpenCraftPickerWindow?.ButtonFor(PadCraft)?.EmitSignal(BaseButton.SignalName.Pressed);
                Next(Step.PvCleared);
                break;
            }
            case Step.PvCleared when _frames >= 3:
                Check(flight.LaunchSiteConfirm is not null, "the question must come again for the next launch");
                flight.LaunchSiteConfirm?.ConfirmButton?.EmitSignal(BaseButton.SignalName.Pressed);
                Next(Step.PvLaunched);
                break;
            case Step.PvLaunched when _stepSeconds >= SettleSeconds:
                _report["launchAfterRecover"] = new Dictionary<string, object?> { ["hubActive"] = flight.HubActive, ["vessels"] = session.VesselCount, ["removals"] = session.RemovalCount, ["landed"] = session.IsLanded };
                Check(!flight.HubActive && session.VesselCount == 1 && session.IsLanded, "Recover and proceed must launch the new craft onto the cleared pad");
                Check(session.RemovalCount == _padRemovalsBefore + 1 && session.LastRemoval?.How == VesselRemoval.Recover, "the vessel that stood on the pad must have been recovered");
                _padCrew = session.PrimaryCrew.Values.SelectMany(n => n).Distinct(StringComparer.Ordinal).ToList();
                flight.FlightHud!.RequestSpaceCentre();
                Next(Step.PvBack2);
                break;
            case Step.PvBack2 when _frames >= 3 && flight.HubActive && hub.Markers.ButtonFor(SpawnSite.Pad) is { } marker:
            {
                // Debris lies on the pad beside the craft (a copy of the craft's record typed Debris, held on the pad): the marker asks about the craft first, and Remove clears the debris afterwards.
                var debris = session.World.Vessels[0] with { Pid = Periapsis.Sim.World.World.NewPid(), TypeName = "Debris", Kind = Periapsis.Sim.World.VesselKind.Craft, Crew = null, Vessel = new Periapsis.Sim.Vessel.RailsVessel(session.World.Vessels[0].Vessel.DominantBodyId, session.World.Vessels[0].Vessel.Elements, session.World.Vessels[0].Vessel.UniversalTime, "Pad Debris") };
                session.World.AddVessel(debris);
                session.World.SetLandedBodyFixed(session.World.Vessels.Count - 1, session.PadBodyFixedPosition);
                hub.Markers.Invalidate();
                Check(session.VesselsOnSite(SpawnSite.Pad).Count == 2, "the debris must stand on the pad beside the craft");
                Click(CentreOf(marker));
                Next(Step.PvRecover);
                break;
            }
            case Step.PvRecover when _frames >= 3:
                Check(flight.SiteVesselConfirm is not null, "the marker must ask again in the hub that came back");
                flight.SiteVesselConfirm?.ConfirmButton?.EmitSignal(BaseButton.SignalName.Pressed);
                Next(Step.PvRecovered);
                break;
            case Step.PvRecovered when _stepSeconds >= 1.0:
            {
                var statuses = _padCrew.ToDictionary(n => n, n => session.Roster.Find(n)?.Status.ToString() ?? "missing");
                _report["crewAfterRecovery"] = statuses;
                _report["recoveredVessels"] = session.VesselCount;
                _report["recoverySummaryShown"] = flight.RecoverySummaryView is not null;
                _report["padMarkerAfterRecovery"] = hub.Markers.ButtonFor(SpawnSite.Pad) is not null;
                Check(session.VesselCount == 1 && session.World.Vessels[0].Vessel.Name == "Pad Debris", "Recover must remove the craft and leave the debris");
                Check(_padCrew.All(n => session.Roster.Find(n)?.Status == CrewStatus.Available), "Recover must put the crew back to available");
                Check(flight.RecoverySummaryView is not null, "a recovery ends in the summary window");
                Check(hub.Markers.ButtonFor(SpawnSite.Pad) is not null, "the debris keeps the marker until it is removed");
                Shot("hub-pad-recovered.png");
                flight.CloseRecoverySummary();
                if (hub.Markers.ButtonFor(SpawnSite.Pad) is { } debrisMarker)
                    Click(CentreOf(debrisMarker));
                Next(Step.PvDebris);
                break;
            }
            case Step.PvDebris when _frames >= 5:
            {
                var dialog = flight.SiteVesselConfirm;
                Check(dialog is not null, "the marker must ask about the debris");
                var label = dialog?.ConfirmButton?.Text;
                _report["debrisQuestion"] = dialog?.Message;
                _report["debrisConfirmLabel"] = label;
                Check(label == Periapsis.Data.Localization.OwnText.Get("#PERI_hub_site_vessel_remove"), "debris must be offered Remove, not Recover");
                Shot("hub-pad-debris-dialog.png");
                dialog?.ConfirmButton?.EmitSignal(BaseButton.SignalName.Pressed);
                Next(Step.PvDebrisGone);
                break;
            }
            case Step.PvDebrisGone when _frames >= 5:
                _report["debrisRemoved"] = session.VesselCount == 0;
                Check(session.VesselCount == 0, "Remove must take the debris off the pad");
                Check(hub.Markers.ButtonFor(SpawnSite.Pad) is null, "the marker must be gone once the pad is clear");
                Check(!hub.View.ResumeButton.Visible, "with no vessel left the hub must not offer Resume flight");
                Shot("hub-pad-debris-removed.png");
                Finish();
                break;
        }
    }
}
