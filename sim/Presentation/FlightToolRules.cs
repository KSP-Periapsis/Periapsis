// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Text and small rules the flight tools share (plan 286, moved out of the Unity head's Vessels, Docking and Transfer tools so the Godot head says the same words):
/// distances and countdowns for badges, the Vessels tool's rows, the Docking tool's target line, the Transfer tool's result.
/// </summary>
public static class FlightToolText
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>A distance for a badge or readout: "850 m", "12.4 km".</summary>
    public static string Distance(double metres) =>
        metres < 10000 ? metres.ToString("F0", Inv) + " m" : (metres / 1000.0).ToString("F1", Inv) + " km";

    /// <summary>A countdown for a badge: "T-42s", "T-3m", "T-2h", "T-4d".</summary>
    public static string Countdown(double seconds)
    {
        if (seconds < 0) seconds = 0;
        if (seconds < 60) return "T-" + seconds.ToString("F0", Inv) + "s";
        if (seconds < 3600) return "T-" + (int)(seconds / 60) + "m";
        if (seconds < 86400) return "T-" + (int)(seconds / 3600) + "h";
        return "T-" + (int)(seconds / 86400) + "d";
    }

    /// <summary>The wait before a transfer's departure burn: "42s", "3m 5s", "2h 10m", "4d 3h" (the Transfer tool's own style, no zero padding).</summary>
    public static string WaitTime(double seconds)
    {
        if (seconds < 60) return seconds.ToString("F0", Inv) + "s";
        if (seconds < 3600) return (int)(seconds / 60) + "m " + (int)(seconds % 60) + "s";
        if (seconds < 86400) return (int)(seconds / 3600) + "h " + (int)(seconds % 3600 / 60) + "m";
        return (int)(seconds / 86400) + "d " + (int)(seconds % 86400 / 3600) + "h";
    }
}

/// <summary>The camera-focus cycle over the craft of a flight (the <c>[</c> and <c>]</c> keys; plan 286, moved out of the Unity camera).</summary>
public static class VesselFocusRules
{
    /// <summary>
    /// The vessel after <paramref name="current"/> in <paramref name="direction"/> (+1 or -1), wrapping around <paramref name="count"/> vessels. With no
    /// focus yet (<paramref name="current"/> below 0) the cycle starts before the first vessel going forward and at the first going back, so the first press
    /// forward lands on vessel 0 and the first press back on vessel <c>count - 1</c>. -1 when there is no vessel.
    /// </summary>
    public static int NextCraft(int current, int direction, int count)
    {
        if (count <= 0)
            return -1;
        var from = current >= 0 ? current : (direction > 0 ? -1 : 0);
        var next = (from + direction) % count;
        if (next < 0)
            next += count;
        return next;
    }
}

/// <summary>The Vessels tool's content (plan 123 in Unity, shared since plan 286): the words of a row and the signature that says when the rows changed.</summary>
public static class VesselsToolModel
{
    /// <summary>"3 vessels" (or "1 vessel").</summary>
    public static string Header(int count) => count + (count == 1 ? " vessel" : " vessels");

    /// <summary>The rail badge: the vessel count from two vessels on, else empty.</summary>
    public static string Badge(int vesselCount) => vesselCount > 1 ? vesselCount + " ves" : "";

    /// <summary>The kind in a row's words.</summary>
    public static string KindText(VesselKind kind) => kind switch
    {
        VesselKind.Eva => "person",
        VesselKind.Flag => "flag",
        VesselKind.GroundFixture => "clamp",
        VesselKind.SpaceObject => "asteroid",
        _ => "craft",
    };

    /// <summary>The situation in a row's words.</summary>
    public static string SituationText(VesselSituation situation) => situation switch
    {
        VesselSituation.Landed => "landed",
        VesselSituation.Splashed => "splashed",
        VesselSituation.Flying => "flying",
        VesselSituation.SubOrbital => "sub-orbital",
        VesselSituation.Orbiting => "orbiting",
        _ => "escaping",
    };

    /// <summary>The part of a row's info line that does not change with the distance: kind, body, situation and biome.</summary>
    public static string InfoPrefix(VesselListEntry row) =>
        KindText(row.Kind) + "  " + row.BodyName + "  " + SituationText(row.Situation) + "  "
        + (string.IsNullOrEmpty(row.Biome) ? "" : row.Biome + "  ");

    /// <summary>The distance part of a row's info line: "controlled", "850 m", or "other body".</summary>
    public static string DistanceText(VesselListEntry row) =>
        row.IsControlled ? "controlled"
        : row.DistanceMetres.HasValue ? FlightToolText.Distance(row.DistanceMetres.Value)
        : "other body";

    /// <summary>A row's whole info line.</summary>
    public static string InfoLine(VesselListEntry row) => InfoPrefix(row) + DistanceText(row);

    /// <summary>Changes when a row appears, goes, or changes in anything but its distance (the distance is redrawn on its own, every refresh).</summary>
    public static string Signature(IReadOnlyList<VesselListEntry> rows)
    {
        var sb = new StringBuilder();
        foreach (var r in rows)
        {
            sb.Append(r.Index).Append('|').Append(r.Name).Append('|').Append(r.Kind).Append('|')
                .Append(r.BodyName).Append('|').Append(r.Situation).Append('|').Append(r.Biome).Append('|')
                .Append(r.IsControlled ? 'c' : '-').Append(r.IsTarget ? 't' : '-').Append(r.CanSwitch ? 's' : '-')
                .Append('|').Append(r.SwitchRefusal).Append(';');
        }
        return sb.ToString();
    }
}

/// <summary>The Docking tool's lines (plan 077 in Unity, shared since plan 286).</summary>
public static class DockingToolModel
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>"no target" when nothing is targeted, else "target: vessel 1  40 m  0.8 m/s" (the distance and closing speed when the HUD has them).</summary>
    public static string TargetLine(int? targetIndex, double? distanceMetres, double? relativeSpeedMetresPerSecond)
    {
        if (targetIndex is not int target)
            return "no target";
        return "target: vessel " + target
            + (distanceMetres.HasValue ? "  " + FlightToolText.Distance(distanceMetres.Value) : "")
            + (relativeSpeedMetresPerSecond.HasValue ? "  " + relativeSpeedMetresPerSecond.Value.ToString("F1", Inv) + " m/s" : "");
    }

    /// <summary>The rail badge: the distance to the target, or empty without one.</summary>
    public static string Badge(int? targetIndex, double? distanceMetres) =>
        targetIndex is null || !distanceMetres.HasValue ? "" : FlightToolText.Distance(distanceMetres.Value);

    /// <summary>
    /// The target line for a session now. Plan 416: a body target reads "target: Moon (body)  12.1 km  1.2 m/s" and the dock button has nothing to dock with; a vessel target is as before
    /// (named by index, the Docking tool's own words).
    /// </summary>
    public static string TargetLine(DemoFreePlaySession session)
    {
        if (session.TargetKind == TargetKind.None)
            return "no target";
        var hud = session.BuildFlightHudSnapshot();
        if (session.TargetKind is TargetKind.Body or TargetKind.Waypoint)
            return "target: " + session.TargetName + (session.TargetKind == TargetKind.Body ? " (body)" : " (waypoint)")
                + (hud?.TargetDistanceMetres is { } distance ? "  " + FlightToolText.Distance(distance) : "")
                + (hud?.TargetRelativeSpeedMetresPerSecond is { } speed ? "  " + speed.ToString("F1", Inv) + " m/s" : "");
        var line = TargetLine(session.TargetVesselIndex, hud?.TargetDistanceMetres, hud?.TargetRelativeSpeedMetresPerSecond);
        // Plan 1350: a docking port as the target: its name, and how far the two ports are from facing each other.
        if (session.TargetPortPartId is not null)
            line += "  port" + (session.TargetPortAlignmentDegrees() is { } alignment ? "  " + alignment.ToString("F0", Inv) + " deg off axis" : "");
        return line;
    }

    /// <summary>The rail badge for a session now (the distance to the target of either kind).</summary>
    public static string Badge(DemoFreePlaySession session) =>
        !session.HasTarget ? "" : Badge(1, session.BuildFlightHudSnapshot()?.TargetDistanceMetres);

    /// <summary>The last dock refusal, or empty.</summary>
    public static string FailureLine(DemoFreePlaySession session) =>
        string.IsNullOrEmpty(session.LastDockFailureReason) ? "" : session.LastDockFailureReason!;
}

/// <summary>The Transfer tool's lines (plan 077 in Unity, shared since plan 286).</summary>
public static class TransferToolModel
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The note under every planned transfer.</summary>
    public const string ApproximationNote = "aimed in your orbit plane — trim the node";

    /// <summary>The label of the row that plans to whatever is targeted (plan 870): a body or a vessel.</summary>
    public const string TargetRowLabel = "Target";

    /// <summary>The Transfer tool's option label (plan 1191): off plans the first window, on waits for the window where no plane change is needed.</summary>
    public const string InPlaneOptionLabel = "Wait for an in-plane window";

    /// <summary>The option's tooltip.</summary>
    public const string InPlaneOptionHint = "Off: depart at the first window. On: wait until the target crosses your orbit plane at arrival, so no plane change is needed (a longer wait, less delta-v).";

    /// <summary>The empty-list message.</summary>
    public const string NoTargets = "no sibling bodies";

    /// <summary>What the target button shows before a body is chosen.</summary>
    public const string SelectPrompt = "select target";

    /// <summary>The refusal for a plan press with no body chosen.</summary>
    public const string SelectFirst = "select a target first";

    /// <summary>The result text of a planned transfer, with the approximation note.</summary>
    public static string Result(string targetName, double waitSeconds, double deltaVMetresPerSecond) =>
        "transfer to " + targetName + "\nwait: " + FlightToolText.WaitTime(waitSeconds) + "  Dv: "
        + deltaVMetresPerSecond.ToString("F1", Inv) + " m/s\n" + ApproximationNote;

    /// <summary>Plan 384: the warning for a target whose orbit plane differs from the craft (not a refusal), or empty when the planes agree to within a tenth of a degree.</summary>
    public static string PlaneWarning(double relativeInclinationRadians)
    {
        var degrees = relativeInclinationRadians * 180.0 / System.Math.PI;
        return degrees < 0.1 ? "" : "planes differ by " + degrees.ToString("F1", Inv) + "°, correct later";
    }

    /// <summary>Plan 384: the closest-approach line of a planned transfer that meets the target, or empty when the plan has no encounter.</summary>
    public static string ClosestApproachLine(double? closestApproachMetres, double bodyRadiusMetres)
    {
        if (closestApproachMetres is not double c)
            return "";
        return "closest approach: " + HudText.FormatDistance(System.Math.Max(0.0, c - bodyRadiusMetres)) + " above the surface";
    }

    /// <summary>The rail badge: counts down to the last planned transfer's departure burn while it is still in the plan.</summary>
    public static string Badge(double? departureUt, double universalTime) =>
        departureUt is null ? "" : FlightToolText.Countdown(departureUt.Value - universalTime);
}
