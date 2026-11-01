// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 334: which actions the tracking station offers for a row, and why not, one place for both heads and for the session's own remover (which refuses what this refuses).
/// Each method returns null when the action is offered, else the sentence for the button's tooltip. Decisions of the owner (2026-10-17, following the original game): Recover
/// only for a craft or person landed (or splashed) on the home body; a flag can be terminated; the controlled vessel can be terminated like any other.
/// </summary>
public static class TrackingStationRules
{
    /// <summary>Fly: the existing switch rule, except that the controlled vessel is allowed (it just resumes the flight).</summary>
    public static string? Fly(VesselListEntry row)
    {
        if (row.Stranded)
            return DemoFreePlaySession.StrandedRefusal; // plan 814: also when it only fills the world's first slot with no vessel of the player's
        if (row.IsControlled)
            return row.Kind is VesselKind.Flag or VesselKind.GroundFixture ? row.SwitchRefusal : null;
        return row.SwitchRefusal;
    }

    /// <summary>
    /// Recover: a craft or a person, not debris, not a flag, resting on the surface of the home body. (The situation set has no separate splashed state: a vessel resting in the
    /// sea is landed.)
    /// </summary>
    public static string? Recover(VesselListEntry row, int homeBodyId)
    {
        if (row.Kind == VesselKind.GroundFixture)
            return "a released clamp cannot be recovered";
        if (row.Kind == VesselKind.Flag)
            return "a flag cannot be recovered";
        if (row.Kind == VesselKind.SpaceObject)
            return (row.SpaceObject?.CometType is null ? "an asteroid" : "a comet") + " cannot be recovered";
        if (TrackingStationModel.ClassOf(row) == TrackingClass.Debris)
            return "debris cannot be recovered";
        if (row.Stranded)
            return DemoFreePlaySession.StrandedRefusal; // plan 814
        if (row.Situation is not (VesselSituation.Landed or VesselSituation.Splashed))
            return "only a vessel landed or splashed down can be recovered";
        if (row.BodyId != homeBodyId)
            return "only a vessel on the home body can be recovered";
        return null;
    }

    /// <summary>Plan 363: the fastest a vessel may move over the ground, in metres per second, and still be recovered from the flight's pause menu.</summary>
    public const double RecoverMaxSurfaceSpeedMetresPerSecond = 0.5;

    /// <summary>Plan 411: the same limit for a vessel floating in the sea, which always drifts and rocks a little.</summary>
    public const double RecoverMaxSplashedSurfaceSpeedMetresPerSecond = 2.0;

    /// <summary>
    /// Plan 363: Recover from the pause menu of the flight: <see cref="Recover"/>'s rule plus a surface speed under <see cref="RecoverMaxSurfaceSpeedMetresPerSecond"/>
    /// (a craft sliding down a slope is landed but not at rest). Null when offered, else the sentence for the button's tooltip.
    /// </summary>
    public static string? RecoverInFlight(VesselListEntry row, int homeBodyId, double surfaceSpeedMetresPerSecond)
    {
        if (Recover(row, homeBodyId) is { } refusal)
            return refusal;
        var limit = row.Situation == VesselSituation.Splashed
            ? RecoverMaxSplashedSurfaceSpeedMetresPerSecond : RecoverMaxSurfaceSpeedMetresPerSecond;
        return surfaceSpeedMetresPerSecond > limit
            ? "the vessel is still moving (" + surfaceSpeedMetresPerSecond.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " m/s); wait until it is at rest"
            : null;
    }

    /// <summary>Rename (plan 344): a craft, debris included; not a person, a flag or a clamp.</summary>
    public static string? Rename(VesselListEntry row) => null;

    /// <summary>Retype (plan 344): the same rule as <see cref="Rename"/>.</summary>
    public static string? Retype(VesselListEntry row) =>
        row.Kind == VesselKind.Craft ? null : "only a craft has a type to change";

    /// <summary>
    /// Plan 416: Set as target (from the controlled vessel, which the station keeps): any other vessel, a flag too; not the vessel the player flies, not a released clamp.
    /// </summary>
    public static string? Target(VesselListEntry row)
    {
        if (row.IsControlled)
            return "this is the vessel you fly";
        return row.Kind == VesselKind.GroundFixture ? "a released clamp cannot be targeted" : null;
    }

    /// <summary>Terminate: a craft, debris, a person or a flag; not a released clamp.</summary>
    public static string? Terminate(VesselListEntry row) =>
        row.Kind == VesselKind.GroundFixture ? "a released clamp cannot be terminated"
        : row.Kind == VesselKind.SpaceObject ? (row.SpaceObject?.CometType is null ? "an asteroid" : "a comet") + " cannot be terminated; stop tracking it instead" // plan 688 [H]
        : null;

    /// <summary>Plan 688: Track / Stop Tracking: offered for an asteroid only; the button's text says which.</summary>
    public static string? TrackText(VesselListEntry row) =>
        row.SpaceObject is { } rock ? (rock.Tracked ? "Stop tracking" : "Track") : null;
}
