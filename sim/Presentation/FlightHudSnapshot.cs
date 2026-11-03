// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Immutable per-frame snapshot of the flight HUD state (plan 023a, Block 3).
/// Contains everything a navball and instrument strip need to render the player's current
/// flight state. No Unity types; sim-side only. Built by <see cref="DemoFreePlaySession"/>
/// and consumed by the Unity presentation layer without querying the session.
/// </summary>
public readonly record struct FlightHudSnapshot
{
    /// <summary>Where the controlled vessel is: landed, flying, sub-orbital, orbiting or escaping (plan 210).</summary>
    public VesselSituation Situation { get; init; }

    /// <summary>Plan 600: the situation science files the vessel under (landed, flying low/high, in space low/high), or null when the session has no body table; the situation line reads it.</summary>
    public Periapsis.Sim.Science.ScienceSituation? ScienceSituationNow { get; init; }

    /// <summary>Plan 600: the name of the body the vessel is at, for the "in space high over body" line.</summary>
    public string? BodyName { get; init; }

    /// <summary>The localized biome under the controlled vessel, or null over a body without a biome map (plan 210).</summary>
    public string? BiomeDisplayName { get; init; }

    /// <summary>Radar altitude in metres (|r| − contact height).</summary>
    public double RadarAltitudeMetres { get; init; }

    /// <summary>Latitude of the point under the vessel in degrees, north positive (plan 337, a debugging readout).</summary>
    public double LatitudeDegrees { get; init; }

    /// <summary>Longitude of the point under the vessel in degrees, east positive, -180 to 180 (plan 337).</summary>
    public double LongitudeDegrees { get; init; }

    /// <summary>Plan 386: when a full-thrust burn must start to stop over the predicted landing on this airless body; null without a landing, an atmosphere, or thrust.</summary>
    public Periapsis.Sim.Orbit.SuicideBurnTiming? SuicideBurn { get; init; }

    /// <summary>Plan 386: seconds to the predicted landing of the present path on this body (the suicide burn's reference); null when there is none.</summary>
    public double? LandingSeconds { get; init; }

    /// <summary>Height over the drawn terrain in metres (|r| minus the terrain radius, which may lie under the sea; plan 337).</summary>
    public double AboveTerrainMetres { get; init; }

    /// <summary>Sea-level altitude in metres (|r| − equatorial radius).</summary>
    public double SeaLevelAltitudeMetres { get; init; }

    /// <summary>Speed relative to the body surface in m/s (body rotation subtracted).</summary>
    public double SurfaceSpeedMetresPerSecond { get; init; }

    /// <summary>
    /// Climb rate in m/s, positive up: the component of the surface-relative velocity along the radius (plan 259).
    /// Zero on the pad; negative while falling.
    /// </summary>
    public double VerticalSpeedMetresPerSecond { get; init; }

    /// <summary>Inertial orbital speed in m/s.</summary>
    public double OrbitalSpeedMetresPerSecond { get; init; }

    /// <summary>
    /// Speed relative to the target in m/s, or null when there is no target.
    /// </summary>
    public double? TargetRelativeSpeedMetresPerSecond { get; init; }

    /// <summary>Distance to the target in metres, or null when there is no target.</summary>
    public double? TargetDistanceMetres { get; init; }

    /// <summary>Plan 416: what the target is (none, a vessel, a body).</summary>
    public TargetKind TargetKind { get; init; }

    /// <summary>Plan 416: the target's name, or null with none.</summary>
    public string? TargetName { get; init; }

    /// <summary>Plan 484: for a waypoint target, the ground distance to it in metres; null for any other target or when the vessel is not over its body.</summary>
    public double? TargetWaypointSurfaceMetres { get; init; }

    /// <summary>Plan 484: for a waypoint target, the distance within which the contract counts the vessel as there, metres.</summary>
    public double? TargetWaypointRangeMetres { get; init; }

    /// <summary>Plan 416: how fast the distance to the target is closing, m/s (negative while it opens); null with no target.</summary>
    public double? TargetClosingSpeedMetresPerSecond { get; init; }

    /// <summary>Plan 416: distance of the next closest approach of the current orbit to the target (metres), or null when there is none ahead.</summary>
    public double? TargetClosestApproachMetres { get; init; }

    /// <summary>Plan 416: seconds until that closest approach, or null.</summary>
    public double? TargetClosestApproachSeconds { get; init; }

    /// <summary>Plan 738: the launch windows to a vessel target in orbit while the craft is landed (<see cref="Orbit.PadRendezvous"/>); null otherwise.</summary>
    public Orbit.PadRendezvous.Result? PadRendezvous { get; init; }

    /// <summary>Plan 738: the universal time the snapshot was made at, for the countdowns of <see cref="PadRendezvous"/>.</summary>
    public double PadRendezvousUniversalTime { get; init; }

    /// <summary>
    /// Unit direction to the target in the vessel body frame (+X right, +Y up, +Z forward),
    /// or null when there is no target.
    /// </summary>
    public Vec3? TargetDirectionBodyFrame { get; init; }

    /// <summary>
    /// True when a target is set and the synthetic proximity gate would allow <c>TryDock</c>.
    /// </summary>
    public bool CanDock { get; init; }

    /// <summary>
    /// Vessel heading in degrees in the active reference frame (0 = frame forward, 90 = frame right).
    /// Will be 0 when any component would be NaN rather than emitting NaN.
    /// </summary>
    public double HeadingDegrees { get; init; }

    /// <summary>
    /// Vessel pitch in degrees in the active reference frame (0 = frame horizontal, 90 = frame up).
    /// Will be 0 when any component would be NaN rather than emitting NaN.
    /// </summary>
    public double PitchDegrees { get; init; }

    /// <summary>
    /// Vessel roll in degrees about the vessel's own forward axis.
    /// Will be 0 when any component would be NaN rather than emitting NaN.
    /// </summary>
    public double RollDegrees { get; init; }

    /// <summary>Current throttle setting, 0 to 1 (read from <see cref="FlightControls.Throttle"/>).</summary>
    public double Throttle { get; init; }

    /// <summary>Thrust-to-weight ratio at full throttle. Infinite thrust or zero mass returns 0.</summary>
    public double ThrustToWeightRatio { get; init; }

    /// <summary>Apoapsis altitude in metres, or null when escaping (e ≥ 1 or a ≤ 0).</summary>
    public double? ApoapsisAltitudeMetres { get; init; }

    /// <summary>Periapsis altitude in metres. Finite even when escaping (e ≥ 1).</summary>
    public double PeriapsisAltitudeMetres { get; init; }

    /// <summary>True when the orbit is hyperbolic or parabolic (e ≥ 1, or SMA ≤ 0). No Ap in this case.</summary>
    public bool Escaping { get; init; }

    /// <summary>Plan 375: the action groups that are on (the controlled craft's: SAS, RCS, brakes, gear and lights read live, the rest latched).</summary>
    public Periapsis.Sim.Craft.ActionGroupFlags ActionGroupsOn { get; init; }

    /// <summary>True when RCS thrusters are enabled (read from <see cref="DemoFreePlaySession.RcsEnabled"/>).</summary>
    public bool RcsEnabled { get; init; }

    /// <summary>True when stability-assist/SAS is enabled (read from <see cref="DemoFreePlaySession.StabilityAssistEnabled"/>).</summary>
    public bool StabilityAssistEnabled { get; init; }

    /// <summary>Plan 408: the craft has stability assist at all (a pilot aboard or a part with <c>ModuleSAS</c>); false greys every assist button.</summary>
    public bool SasAvailable => !SasUnavailable;

    /// <summary>Plan 408: the inverse of <see cref="SasAvailable"/>, so a default snapshot has assist (a struct cannot default a property to true).</summary>
    public bool SasUnavailable { get; init; }

    /// <summary>Plan 408: why assist is unavailable, or null.</summary>
    public string? SasRefusal { get; init; }

    /// <summary>Plan 408: the service level of the craft's assist (the best of the pilot's level and the parts' levels).</summary>
    public int SasServiceLevel { get; init; }

    /// <summary>Plan 1457: the hold modes are limited by <see cref="SasServiceLevel"/> (false in a default snapshot: every mode open).</summary>
    public bool SasModesLimited { get; init; }

    /// <summary>Plan 340: the brake is applied (key held or latched).</summary>
    public bool BrakesOn { get; init; }

    /// <summary>Plan 340: landing gear down (true) or up (false); null when the craft has none.</summary>
    public bool? GearDown { get; init; }

    /// <summary>Plan 340: any light on (true) or all off (false); null when the craft has none.</summary>
    public bool? LightsOn { get; init; }

    /// <summary>
    /// Why the craft cannot be steered ("No power — no control", plan 121), or null when it can. The HUD shows it.
    /// </summary>
    public string? ControlLostReason { get; init; }

    /// <summary>Plan 668: the vision cue of g blackout, 0 clear to 1 out (the worst of the people aboard); 0 with the option off.</summary>
    public double CrewDimming { get; init; }

    /// <summary>Plan 671: the g the craft feels (plan 668's <c>CrewGLoad</c>), for the g mode of the box above the navball.</summary>
    public double GForce { get; init; }

    /// <summary>Plan 671: the lowest sustainable g among the people aboard when g limits are on, else 0 (the box's tone reads it).</summary>
    public double GToleranceG { get; init; }

    /// <summary>The view frame this snapshot was built in (Surface, Orbit, or Docking; never Auto).</summary>
    public FlightViewMode EffectiveViewMode { get; init; }

    /// <summary>Remaining stage-block count. Zero when there is no assembly or no valid staging (probe fallback).</summary>
    public int RemainingStageBlockCount { get; init; }

    /// <summary>
    /// Current-stage fuel fraction (sum Amount / sum MaxAmount for burnable resources at CurrentStage).
    /// Zero when there are no tanks or all are empty. Used to drive the fuel bar.
    /// </summary>
    public double CurrentStageFuelFraction { get; init; }

    /// <summary>
    /// Per-stage stack rows (plan 051 Block 4), highest stage first: counts of all stageable parts
    /// (engines, decouplers, parachutes) per stage, fuel fraction, and the next-stage-to-fire marker.
    /// Replaces the engine-only snapshot with a unified view of all stageable parts.
    /// </summary>
    public IReadOnlyList<Craft.StageStackRow>? StageStack { get; init; }

    /// <summary>
    /// Navball frame and marker directions for the active flight state.
    /// Contains Right, Up, Forward (the rendering frame), plus Prograde, Radial, Normal, and VesselForward markers.
    /// </summary>
    public NavReferenceFrame NavReference { get; init; }

    /// <summary>
    /// The vessel's nose in <b>navball-frame coordinates</b>: <c>(x, y, z)</c> along the frame's
    /// <see cref="NavReferenceFrame.Right"/> / <see cref="NavReferenceFrame.Up"/> /
    /// <see cref="NavReferenceFrame.Forward"/> axes, matching the vessel body convention
    /// (+X right, +Y up, +Z forward).
    /// <para>
    /// A navball renderer needs the vessel's attitude <i>relative to the frame</i> to orient the ball —
    /// the frame triad alone is not enough, because it does not change when the craft rotates. This is
    /// supplied as a pair of frame-local unit vectors rather than a quaternion on purpose: sim space is
    /// Z-up right-handed and Unity is Y-up left-handed, and transporting a quaternion across that
    /// handedness change is far easier to get subtly wrong than converting two direction vectors with
    /// the renderer's existing per-vector conversion.
    /// </para>
    /// </summary>
    public Vec3 VesselForwardInFrame { get; init; }

    /// <summary>
    /// The vessel's up axis in navball-frame coordinates. See <see cref="VesselForwardInFrame"/> for
    /// why this is a vector pair rather than a quaternion. Together the two give the renderer a full
    /// attitude basis: the ball is oriented by the <i>inverse</i> of this rotation, since the ball
    /// depicts the surrounding frame as seen from the craft.
    /// </summary>
    public Vec3 VesselUpInFrame { get; init; }

    /// <summary>
    /// The active stability assist hold mode (plan 023b). Used by the selector panel to highlight
    /// the currently armed mode and to update when the player clicks a button.
    /// </summary>
    public StabilityHoldMode ActiveHoldMode { get; init; }

    /// <summary>
    /// True when a directional hold (any mode other than Current) can produce a hold quaternion
    /// this frame — i.e. when the resolver would not decline. Used by the selector panel to grey
    /// the directional buttons when no direction is available (e.g. on the pad, or at zero speed).
    /// </summary>
    public bool DirectionalHoldAvailable { get; init; }

    /// <summary>
    /// Selected manoeuvre node's Δv components (prograde, normal, radial) in m/s,
    /// or null when no node is selected.
    /// </summary>
    public (double Prograde, double Normal, double Radial)? ManoeuvreNodeDeltaV { get; init; }

    /// <summary>Selected manoeuvre node's burn epoch (seconds), or null when no node is selected.</summary>
    public double? ManoeuvreNodeUt { get; init; }

    /// <summary>
    /// Selected manoeuvre node's remaining Δv magnitude (m/s).
    /// During a burn this is the live value from <c>BurnExecution</c>; when no burn is active
    /// it equals the planned |Δv|. Null when no node is selected.
    /// </summary>
    public double? ManoeuvreNodeRemainingDeltaV { get; init; }

    /// <summary>
    /// Total number of nodes in the manoeuvre plan (plan 033, Block 2).
    /// </summary>
    public int ManoeuvreNodeCount { get; init; }

    /// <summary>
    /// Index of the selected manoeuvre node (0 to NodeCount-1), or −1 when none is selected (plan 033, Block 2).
    /// </summary>
    public int ManoeuvreNodeSelectedIndex { get; init; }

    // ── Burn execution (plan 035) ──

    /// <summary>
    /// Estimated burn duration at full throttle (seconds). Null when no node is selected or
    /// no thruster/inventory data is available. When <see cref="BurnStagingRequired"/> is true
    /// this is a lower bound covering only the active stage.
    /// </summary>
    public double? BurnDurationSeconds { get; init; }

    /// <summary>
    /// Countdown to burn start (seconds). Burn start is centred on the node: <c>t_node − t/2</c>.
    /// Negative when the burn should have already started (i.e. the player is late).
    /// Null when no node is selected or no burn estimate is available.
    /// </summary>
    public double? BurnCountdownSeconds { get; init; }

    /// <summary>
    /// Live remaining Δv magnitude from the burn execution tracker (m/s).
    /// Null when no burn is active. The bar's fill ratio is this divided by the original.
    /// </summary>
    public double? BurnRemainingDeltaV { get; init; }

    /// <summary>
    /// Original Δv magnitude at burn start (m/s). The bar's full width.
    /// Null when no burn is active.
    /// </summary>
    public double? BurnOriginalDeltaV { get; init; }

    /// <summary>
    /// True when the node's Δv exceeds the active stage's capacity. The duration is a lower bound.
    /// </summary>
    public bool BurnStagingRequired { get; init; }

    /// <summary>
    /// True when a burn is actively being executed (thrust is on and the tracker is live).
    /// </summary>
    public bool BurnActive { get; init; }

    /// <summary>
    /// Active stage's Δv capacity (m/s) from the flight stage analysis (plan 061 §B).
    /// Replaces the old AllVessel capacity from <see cref="Vessel.BurnEstimate"/>.
    /// </summary>
    public double BurnActiveStageDeltaV { get; init; }

    /// <summary>
    /// Total craft Δv (m/s) from the flight stage analysis — sum of all remaining stages.
    /// </summary>
    public double CraftTotalDeltaV { get; init; }

    /// <summary>
    /// Plan 385: the selected node's burn split over the stages in firing order, each with the Δv it flies and the burn time from that stage's own thrust, Isp and mass
    /// (<see cref="Periapsis.Sim.Craft.FlightStageAnalysis.BurnStageShares"/>), for the Δv still to fly. Null with no node or no analysis.
    /// </summary>
    public IReadOnlyList<Periapsis.Sim.Craft.FlightStageAnalysis.BurnStageShare>? BurnStageShares { get; init; }

    /// <summary>Plan 385: the Δv of the selected node's burn that no stage can supply (the red band).</summary>
    public double BurnShortfallDeltaV { get; init; }
}
