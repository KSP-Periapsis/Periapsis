// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>What the target is (Plan 416).</summary>
public enum TargetKind
{
    /// <summary>No target.</summary>
    None,

    /// <summary>Another vessel.</summary>
    Vessel,

    /// <summary>A planet, a moon or the star.</summary>
    Body,

    /// <summary>Plan 484: a survey contract's waypoint, a place on a body's surface.</summary>
    Waypoint,
}

/// <summary>
/// Plan 416: the target. It was a vessel only (the Docking and Vessels tools); it may now be any vessel, planet or moon, set from the map, the tracking station, the vessel in flight, the transfer
/// planner or the keys. Its motion relative to the controlled vessel (one source for the navball's target markers, the target view's prograde, the HUD readout, the holds and the docking tool), the
/// closest approach of the current orbit to it, the automatic switch of the navball to the target view near a vessel target, and how it is saved with the vessel.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The body that is the target (a planet, a moon or the star), or null. A vessel target and a body target are never both set.</summary>
    public int? TargetBodyId { get; private set; }

    /// <summary>What kind of target there is.</summary>
    public TargetKind TargetKind => _targetWaypoint is not null ? TargetKind.Waypoint : TargetBodyId is not null ? TargetKind.Body : TargetVesselIndex is not null ? TargetKind.Vessel : TargetKind.None;

    /// <summary>True when there is a target of any kind.</summary>
    public bool HasTarget => TargetKind != TargetKind.None;

    // ---- plan 484: a survey waypoint as the target ------------------------------------------------------------------------------------

    private ContractWaypointTarget? _targetWaypoint;
    private double _targetWaypointRadius;
    private double _targetWaypointCheckedUt = double.NaN;

    /// <summary>Seconds of game time between looks at whether the waypoint's contract is still there.</summary>
    private const double TargetWaypointCheckSeconds = 1.0;

    /// <summary>The survey waypoint that is the target, or null. A vessel, a body and a waypoint are never the target together.</summary>
    public ContractWaypointTarget? TargetWaypoint
    {
        get
        {
            if (_targetWaypoint is { } held && (double.IsNaN(_targetWaypointCheckedUt) || System.Math.Abs(UniversalTime - _targetWaypointCheckedUt) >= TargetWaypointCheckSeconds))
            {
                _targetWaypointCheckedUt = UniversalTime;
                // The contract finished, the site was done or the contract was given up: the target goes.
                if (ContractWaypointFor(held.ContractId, held.ParameterId) is { } fresh)
                    _targetWaypoint = fresh;
                else
                    ClearTarget();
            }
            return _targetWaypoint;
        }
    }

    /// <summary>
    /// Plan 484: makes survey waypoint <paramref name="parameterId"/> of contract <paramref name="contractId"/> the target (offered or accepted contracts). Returns null, or why not. The navball shows its marker,
    /// the HUD its distance and bearing, and the map marks it as the target; the vessel and body targets are dropped.
    /// </summary>
    public string? SetTargetWaypoint(int contractId, int parameterId)
    {
        if (ContractWaypointFor(contractId, parameterId) is not { } waypoint)
            return "no such waypoint";
        if (World.Vessels.Count <= PrimaryVesselIndex)
            return "no vessel to target from";
        _targetVesselIndex = null;
        _targetPartId = null;
        TargetBodyId = null;
        _targetWaypoint = waypoint;
        _targetWaypointRadius = ContractWaypointMarkerRadius(waypoint) ?? 0.0;
        _targetWaypointCheckedUt = UniversalTime;
        _targetModeLatched = false;
        ResetTargetApproachCache();
        return null;
    }

    /// <summary>
    /// Plan 484: how far the controlled vessel is from the target waypoint along the ground, metres, and the waypoint's trigger range; null unless a waypoint is the target and the vessel is over its body. The
    /// vessel is inside the range when the first is no more than the second.
    /// </summary>
    public (double SurfaceMetres, double RangeMetres)? TargetWaypointReach()
    {
        if (TargetWaypoint is not { } waypoint || PrimaryVesselIndex < 0 || PrimaryVesselIndex >= World.Vessels.Count
            || ContractObservationOf(PrimaryVesselIndex) is not { BodyFixed: { } fixedPosition } vessel
            || !string.Equals(waypoint.Body, vessel.Body, StringComparison.Ordinal) || fixedPosition.Magnitude <= 0.0)
            return null;
        var cosine = System.Math.Clamp(Vec3.Dot(fixedPosition, waypoint.BodyFixedUnit) / fixedPosition.Magnitude, -1.0, 1.0);
        return (System.Math.Acos(cosine) * fixedPosition.Magnitude, waypoint.RangeMetres);
    }

    /// <summary>The target's name (a vessel's own, a body's install name, a waypoint's number and site), or null with none.</summary>
    public string? TargetName
    {
        get
        {
            if (TargetWaypoint is { } waypoint)
                return waypoint.Label + " " + waypoint.Name;
            if (TargetBodyId is int bodyId)
            {
                foreach (var body in World.Bodies)
                {
                    if (body.Id == bodyId)
                        return DebugBodyName(body);
                }
                return "body " + bodyId.ToString(CultureInfo.InvariantCulture);
            }
            if (TargetVesselIndex is int index && index >= 0 && index < World.Vessels.Count)
            {
                var vesselName = string.IsNullOrEmpty(World.Vessels[index].Vessel.Name) ? "vessel " + index.ToString(CultureInfo.InvariantCulture) : World.Vessels[index].Vessel.Name;
                return TargetPortPartId is null ? vesselName : vesselName + " (docking port)"; // plan 1350
            }
            return null;
        }
    }

    /// <summary>
    /// Makes body <paramref name="bodyId"/> the target. Returns null, or why not (no such body, no controlled vessel). The vessel target is dropped. The controlled vessel's own body can be
    /// the target (its distance is the height from the centre).
    /// </summary>
    public string? SetTargetBody(int bodyId)
    {
        var known = false;
        foreach (var body in World.Bodies)
            known |= body.Id == bodyId;
        if (!known)
            return "no such body";
        if (World.Vessels.Count <= PrimaryVesselIndex)
            return "no vessel to target from";
        _targetVesselIndex = null;
        _targetPartId = null;
        _targetWaypoint = null;
        TargetBodyId = bodyId;
        ResetTargetApproachCache();
        return null;
    }

    /// <summary>Drop the current target (a vessel, a body or a waypoint) without removing it.</summary>
    public void ClearTarget()
    {
        _targetVesselIndex = null;
        _targetPartId = null;
        _targetWaypoint = null;
        TargetBodyId = null;
        _targetModeLatched = false;
        ResetTargetApproachCache();
    }

    /// <summary>
    /// Plan 416: the body the transfer planner should start from: the target, when it is one the craft can transfer to from here (<see cref="GetEligibleHohmannTargets"/>). Null with no target, a vessel
    /// target, or a body the planner cannot reach (the craft's own, a body with no orbit).
    /// </summary>
    public int? SuggestedTransferTarget()
    {
        if (TargetBodyId is not int id)
            return null;
        foreach (var body in GetEligibleHohmannTargets())
        {
            if (body.Id == id)
                return id;
        }
        return null;
    }

    // ---- motion relative to the target ----------------------------------------------------------------------------------------------

    /// <summary>
    /// The target's position and velocity <b>relative to the controlled vessel</b> (target minus vessel), inertial, in the frame the vessel's own state is in (axes of the world, centred on the vessel). For
    /// a vessel about the same body the two body-relative states are subtracted; for a body its position about the common ancestor comes from the ephemerides
    /// (<see cref="TargetApproach.TryBodyRelative"/>); a vessel about another body goes through the bodies' absolute positions.
    /// </summary>
    public bool TryGetTargetRelativeMotion(out Vec3 position, out Vec3 velocity)
    {
        position = Vec3.Zero;
        velocity = Vec3.Zero;
        if (!TryGetPrimaryRelativeState(out var self, out var selfBody))
            return false;

        if (TargetWaypoint is { } waypoint)
        {
            // Plan 484: the point on the ground, turning with its body.
            if (BodyNamed(waypoint.Body) is not { } waypointBody)
                return false;
            var radius = _targetWaypointRadius > 0.0 ? _targetWaypointRadius : waypointBody.EquatorialRadius ?? 0.0;
            var onBody = BodyFixedFrame.ToInertial(waypoint.BodyFixedUnit * radius, waypointBody.RotationAngleAt(UniversalTime));
            var surfaceVelocity = BodyFixedFrame.SurfaceVelocity(onBody, waypointBody.RotationPeriod);
            if (waypointBody.Id == selfBody.Id)
            {
                position = onBody - self.Position;
                velocity = surfaceVelocity - self.Velocity;
                return true;
            }
            if (!TargetApproach.TryBodyRelative(World.Bodies, selfBody.Id, waypointBody.Id, UniversalTime, out var waypointCentre, out var waypointCentreVelocity))
                return false;
            position = waypointCentre + onBody - self.Position;
            velocity = waypointCentreVelocity + surfaceVelocity - self.Velocity;
            return true;
        }

        if (TargetBodyId is int bodyId)
        {
            if (!TargetApproach.TryBodyRelative(World.Bodies, selfBody.Id, bodyId, UniversalTime, out var bodyPosition, out var bodyVelocity))
                return false;
            position = bodyPosition - self.Position;
            velocity = bodyVelocity - self.Velocity;
            return true;
        }

        if (TargetVesselIndex is not int i || i < 0 || i >= World.Vessels.Count || i == PrimaryVesselIndex)
            return false;
        var vessel = World.Vessels[i].Vessel;
        if (vessel.DominantBodyId == selfBody.Id)
        {
            var other = PositionOf(i, selfBody) is { } live
                ? new StateVector(live.Position, live.Velocity)
                : vessel.RelativeState(selfBody.Mu);
            position = other.Position + TargetPortOffset() - self.Position; // plan 1350: a docking port target is the port, not the vessel's centre
            velocity = other.Velocity - self.Velocity;
            return true;
        }

        // About another body: through the bodies about their common ancestor.
        var otherBody = FindBody(World, vessel.DominantBodyId);
        if (!TargetApproach.TryBodyRelative(World.Bodies, selfBody.Id, otherBody.Id, UniversalTime, out var centre, out var centreVelocity))
            return false;
        var state = PositionOf(i, otherBody) is { } liveOther
            ? new StateVector(liveOther.Position, liveOther.Velocity)
            : vessel.RelativeState(otherBody.Mu);
        position = centre + state.Position + TargetPortOffset() - self.Position;
        velocity = centreVelocity + state.Velocity - self.Velocity;
        return true;
    }

    /// <summary>The vessel's velocity relative to the target (its own minus the target's), the target view's prograde; null with no target or when the target's motion is unknown.</summary>
    internal Vec3? TargetRelativeVelocityOfVessel() =>
        TryGetTargetRelativeMotion(out _, out var velocity) ? velocity * -1.0 : null;

    // ---- the navball's target view ----------------------------------------------------------------------------------------------------

    /// <summary>Within this distance of a vessel target the automatic navball view is the target view (the physics bubble's ring: docking range and a good deal more).</summary>
    public const double TargetModeEnterMetres = 2000.0;

    /// <summary>Beyond this distance the automatic view goes back to orbit or surface (a margin over <see cref="TargetModeEnterMetres"/>, so a drifting distance does not chatter).</summary>
    public const double TargetModeLeaveMetres = 2500.0;

    private bool _targetModeLatched;

    /// <summary>
    /// True when the automatic view is the target view: a vessel is the target, it is about the same body and within <see cref="TargetModeEnterMetres"/> (kept until <see cref="TargetModeLeaveMetres"/>),
    /// and the controlled vessel is not on the ground. A body target never switches the view; the player can lock it with the mode key.
    /// </summary>
    private bool AutoTargetView()
    {
        if (TargetVesselIndex is not int i || i < 0 || i >= World.Vessels.Count || i == PrimaryVesselIndex || IsLanded || IsCrashed)
        {
            _targetModeLatched = false;
            return false;
        }
        if (!TryGetPrimaryRelativeState(out _, out var selfBody) || World.Vessels[i].Vessel.DominantBodyId != selfBody.Id
            || !TryGetTargetRelativeMotion(out var position, out _))
        {
            _targetModeLatched = false;
            return false;
        }
        var distance = position.Magnitude;
        _targetModeLatched = _targetModeLatched ? distance <= TargetModeLeaveMetres : distance <= TargetModeEnterMetres;
        return _targetModeLatched;
    }

    // ---- closest approach ----------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// A closest approach of the controlled vessel's current orbit to the target: when, how far, and where both are then (inertial, from the centre of the vessel's dominant body).
    /// </summary>
    public readonly record struct TargetApproachInfo(double UniversalTime, double DistanceMetres, Vec3 VesselPosition, Vec3 TargetPosition, double RelativeSpeedMetresPerSecond, int ReferenceBodyId, double SurfaceOffsetMetres = 0.0)
    {
        /// <summary>Plan 435: the distance a label shows: to a body's surface (<see cref="DistanceMetres"/> less its radius, never below zero), to a vessel the distance itself.</summary>
        public double LabelDistanceMetres => System.Math.Max(0.0, DistanceMetres - SurfaceOffsetMetres);
    }

    private double? BodyRadius(int bodyId)
    {
        foreach (var body in World.Bodies)
        {
            if (body.Id == bodyId)
                return body.EquatorialRadius ?? 0.0;
        }
        return null;
    }

    private bool _approachesEncounter;
    private IReadOnlyList<TargetApproachInfo> _plannedApproaches = Array.Empty<TargetApproachInfo>();
    private bool _plannedEncounter;
    private double _plannedUt = double.NaN;
    private string _plannedKey = "";
    private long _plannedWallMs;
    private (int, TargetKind, int?, int?, int) _plannedQuick;

    /// <summary>The shortest wall time between two time-driven looks for the planned path's approaches (plan 1190: 20 a second).</summary>
    public const long ApproachRefreshWallMilliseconds = 50;

    /// <summary>True when the path from <paramref name="vessel"/> at <paramref name="ut"/> enters the target body's sphere of influence (or the vessel is in it already).</summary>
    private bool PathEntersTargetBody(RailsVessel vessel, double ut, int bodyId)
    {
        if (vessel.DominantBodyId == bodyId)
            return true;
        if (BodyRadius(vessel.DominantBodyId) is not double radius)
            return false;
        try
        {
            var path = ForwardOrbitPath.Sample(vessel, World.Bodies, World.BodyPositions, World.BodyVelocities, ut, 180, radius);
            return path.NextBodyId == bodyId;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Plan 435: the closest approaches the map draws. With a manoeuvre node, those of the planned path (after the last node), else those of the current orbit. For a body target none when
    /// that path enters the body's sphere of influence (the encounter, escape and periapsis markers say it), else the distance to its surface. A vessel target is as before.
    /// </summary>
    public IReadOnlyList<TargetApproachInfo> MapTargetApproaches
    {
        get
        {
            if (!HasTarget)
                return Array.Empty<TargetApproachInfo>();
            if (ManoeuvrePlan.Count == 0)
            {
                var current = TargetApproaches;
                if (TargetBodyId is not null && _approachesEncounter)
                    return Array.Empty<TargetApproachInfo>();
                return CurrentMapApproaches(current);
            }
            if (ManoeuvreDragActive || World.Vessels.Count <= PrimaryVesselIndex)
                return Array.Empty<TargetApproachInfo>();
            // Plan 1190: read back from the physics state, the orbit costs a millisecond or more, and everything that asks (the map, the HUD, the Transfer panel) asks every frame: within 50 ms of the last
            // look, for the same plan, target and vessel, the answer is the cached one and the orbit is not made at all.
            var quick = (OrbitLines.ComputePlanHash(ManoeuvrePlan), TargetKind, TargetBodyId, TargetVesselIndex, PrimaryVesselIndex);
            if (quick == _plannedQuick && !double.IsNaN(_plannedUt) && UniversalTime >= _plannedUt && Environment.TickCount64 - _plannedWallMs < ApproachRefreshWallMilliseconds)
                return _plannedEncounter ? Array.Empty<TargetApproachInfo>() : _plannedApproaches;
            if (PrimaryRailsNow() is not { } vessel)
                return Array.Empty<TargetApproachInfo>();
            _plannedQuick = quick;
            var e = vessel.Elements;
            var key = string.Join("|", OrbitLines.ComputePlanHash(ManoeuvrePlan), TargetKind, TargetBodyId, TargetVesselIndex, vessel.DominantBodyId,
                e.SemiMajorAxis.ToString("G5", CultureInfo.InvariantCulture), e.Eccentricity.ToString("G3", CultureInfo.InvariantCulture),
                e.Inclination.ToString("G3", CultureInfo.InvariantCulture)); // plan 1190: the orbit's shape, not its phase or epoch (rebuilt from the physics state every frame: every frame was a new key)
            var ut = UniversalTime;
            // Plan 1190: the time-based refresh is also held to at most ~20 a second of wall time: at a warp rate the clock passes the refresh interval every frame, and the chained path walk
            // and the approach search would run at the frame rate. A change of key (a node, the target, the orbit) is always looked for at once.
            var wallMs = Environment.TickCount64;
            if (key != _plannedKey || double.IsNaN(_plannedUt) || ut < _plannedUt
                || (ut - _plannedUt >= ApproachRefreshSeconds && wallMs - _plannedWallMs >= ApproachRefreshWallMilliseconds))
            {
                _plannedKey = key;
                _plannedUt = ut;
                _plannedWallMs = wallMs;
                _plannedApproaches = Array.Empty<TargetApproachInfo>();
                _plannedEncounter = false;
                try
                {
                    var states = _chainCache.States(ManoeuvrePlan, vessel, World.Bodies, World.BodyPositions, World.BodyVelocities, PinnedBurnPlannedState); // plan 710: as planned while the first node is burned; plan 1574: kept
                    if (states is { Count: > 0 })
                    {
                        var last = states[states.Count - 1];
                        _plannedEncounter = TargetBodyId is int body && PathEntersTargetBody(last, last.UniversalTime, body);
                        if (!_plannedEncounter)
                            _plannedApproaches = CrossingApproaches(last, last.UniversalTime, "plan") ?? ComputeApproaches(last, last.UniversalTime);
                    }
                }
                catch (ArgumentException)
                {
                }
            }
            return _plannedEncounter ? Array.Empty<TargetApproachInfo>() : _plannedApproaches;
        }
    }

    private IReadOnlyList<TargetApproachInfo> _approaches = Array.Empty<TargetApproachInfo>();
    private double _approachesUt = double.NaN;
    private string _approachesKey = "";
    private long _approachesWallMs;
    private (TargetKind, int?, int?, int) _approachesQuick;

    private void ResetTargetApproachCache()
    {
        _approaches = Array.Empty<TargetApproachInfo>();
        _approachesUt = double.NaN;
        _approachesKey = "";
        _mapApproachesQuick = default;
        _crossKey = "";
    }

    // ---- plan 1585: closest-approach markers at the orbit crossing ---------------------------------------------------------------------------

    /// <summary>Plan 1585: an orbit pair counts as crossing when their curve distance is under this share of the target's semi-major axis (a body target: or inside its sphere of influence).</summary>
    public const double CrossingThresholdFraction = 0.05;

    private IReadOnlyList<TargetApproachInfo> _mapApproaches = Array.Empty<TargetApproachInfo>();
    private (TargetKind, int?, int?, int) _mapApproachesQuick;
    private long _mapApproachesWallMs;
    private string _crossKey = "";
    private string _crossScope = "";
    private long _crossWallMs;
    private double[] _crossUts = Array.Empty<double>();

    /// <summary>The approaches the map draws for the current orbit: at an orbit crossing when there is one, else <paramref name="timeBased"/>. Looked at 20 times a second at most.</summary>
    private IReadOnlyList<TargetApproachInfo> CurrentMapApproaches(IReadOnlyList<TargetApproachInfo> timeBased)
    {
        var quick = (TargetKind, TargetBodyId, TargetVesselIndex, PrimaryVesselIndex);
        var wall = Environment.TickCount64;
        if (quick == _mapApproachesQuick && wall - _mapApproachesWallMs < ApproachRefreshWallMilliseconds)
            return _mapApproaches;
        _mapApproachesQuick = quick;
        _mapApproachesWallMs = wall;
        _mapApproaches = PrimaryRailsNow() is { } vessel ? CrossingApproaches(vessel, UniversalTime, "now") ?? timeBased : timeBased;
        return _mapApproaches;
    }

    /// <summary>
    /// Plan 1585: the closest-approach markers at the place the vessel's orbit crosses (or nearly crosses) the target's: the vessel marker where it will pass that point, the target marker where the
    /// target is at that moment, so the player sees what phasing makes the two meet. Null when the target is not about the same body as a closed conic, or the orbits stay far apart.
    /// </summary>
    private IReadOnlyList<TargetApproachInfo>? CrossingApproaches(RailsVessel vessel, double ut, string scope)
    {
        if (!HasTarget || vessel.Elements.Eccentricity >= 1.0 || vessel.Elements.SemiMajorAxis <= 0.0)
            return null;
        BodyRecord? dominant = null;
        foreach (var b in World.Bodies)
        {
            if (b.Id == vessel.DominantBodyId)
                dominant = b;
        }
        if (dominant is not { } home || home.Mu <= 0.0)
            return null;
        OrbitalElements targetElements;
        double threshold;
        var surfaceOffset = 0.0;
        if (TargetBodyId is int bodyId)
        {
            BodyRecord? body = null;
            foreach (var b in World.Bodies)
            {
                if (b.Id == bodyId)
                    body = b;
            }
            if (body is not { } t || t.ParentId != vessel.DominantBodyId || t.Ephemeris is not BodyEphemeris eph)
                return null;
            targetElements = eph.Elements;
            threshold = System.Math.Max(CrossingThresholdFraction * eph.Elements.SemiMajorAxis, t.SphereOfInfluenceRadius);
            surfaceOffset = t.EquatorialRadius ?? 0.0;
        }
        else if (TargetVesselIndex is int i && i >= 0 && i < World.Vessels.Count && i != PrimaryVesselIndex && World.Vessels[i].Vessel.DominantBodyId == vessel.DominantBodyId)
        {
            targetElements = World.Vessels[i].Vessel.Elements;
            threshold = CrossingThresholdFraction * targetElements.SemiMajorAxis;
        }
        else
            return null;

        var e = vessel.Elements;
        var f = targetElements;
        var key = string.Join("|", TargetBodyId, TargetVesselIndex, vessel.DominantBodyId,
            e.SemiMajorAxis.ToString("G5", CultureInfo.InvariantCulture), e.Eccentricity.ToString("G4", CultureInfo.InvariantCulture), e.Inclination.ToString("G4", CultureInfo.InvariantCulture),
            e.ArgumentOfPeriapsis.ToString("G4", CultureInfo.InvariantCulture), e.LongitudeOfAscendingNode.ToString("G4", CultureInfo.InvariantCulture),
            f.SemiMajorAxis.ToString("G5", CultureInfo.InvariantCulture), f.Eccentricity.ToString("G4", CultureInfo.InvariantCulture), f.Inclination.ToString("G4", CultureInfo.InvariantCulture),
            f.ArgumentOfPeriapsis.ToString("G4", CultureInfo.InvariantCulture), f.LongitudeOfAscendingNode.ToString("G4", CultureInfo.InvariantCulture));
        var passed = false;
        foreach (var t in _crossUts)
        {
            if (t < ut)
                passed = true;
        }
        var wall = Environment.TickCount64;
        var changed = key != _crossKey || scope != _crossScope;
        // A change of the orbit is looked for at most 20 times a second (a burn changes it every step); a change of scope (the current orbit or the planned one) at once.
        if ((changed && (scope != _crossScope || wall - _crossWallMs >= ApproachRefreshWallMilliseconds)) || (!changed && passed))
        {
            _crossKey = key;
            _crossScope = scope;
            _crossWallMs = wall;
            var crossings = OrbitCrossing.Find(home.Mu, e, targetElements, ut, home.SphereOfInfluenceRadius < 1e14 ? home.SphereOfInfluenceRadius : double.PositiveInfinity);
            var times = new List<double>();
            foreach (var c in crossings)
            {
                if (c.CurveDistanceMetres <= threshold)
                    times.Add(ut + c.VesselOffsetSeconds);
            }
            _crossUts = times.ToArray();
        }
        if (_crossUts.Length == 0)
            return null;
        var list = new List<TargetApproachInfo>(_crossUts.Length);
        foreach (var t in _crossUts)
        {
            var self = TwoBody.StateFromElements(home.Mu, e, t);
            var other = TwoBody.StateFromElements(home.Mu, targetElements, t);
            list.Add(new TargetApproachInfo(t, (self.Position - other.Position).Magnitude, self.Position, other.Position, (self.Velocity - other.Velocity).Magnitude, vessel.DominantBodyId, surfaceOffset));
        }
        return list;
    }

    /// <summary>Seconds the cached closest approaches are served before they are looked for again (the orbit also changes them: a burn, a node).</summary>
    public const double ApproachRefreshSeconds = 0.5;

    /// <summary>
    /// The closest approaches of the current orbit to the target (at most two, in time order, all still ahead): empty with no target, when the orbit is open or the target is not about a body the
    /// walk reaches. Cached for <see cref="ApproachRefreshSeconds"/> and until the orbit or the target changes.
    /// </summary>
    public IReadOnlyList<TargetApproachInfo> TargetApproaches
    {
        get
        {
            if (!HasTarget || World.Vessels.Count <= PrimaryVesselIndex)
                return Array.Empty<TargetApproachInfo>();
            var quick = (TargetKind, TargetBodyId, TargetVesselIndex, PrimaryVesselIndex);
            if (quick == _approachesQuick && !double.IsNaN(_approachesUt) && UniversalTime >= _approachesUt && Environment.TickCount64 - _approachesWallMs < ApproachRefreshWallMilliseconds)
                return _approaches; // plan 1190: as for the planned path, the orbit is not even made inside the interval
            var vessel = PrimaryRailsNow();
            if (vessel is null)
                return Array.Empty<TargetApproachInfo>();
            _approachesQuick = quick;
            var e = vessel.Elements;
            var key = string.Join("|", TargetKind, TargetBodyId, TargetVesselIndex, vessel.DominantBodyId,
                e.SemiMajorAxis.ToString("G5", CultureInfo.InvariantCulture), e.Eccentricity.ToString("G3", CultureInfo.InvariantCulture),
                e.Inclination.ToString("G3", CultureInfo.InvariantCulture)); // plan 1190: the orbit's shape, not its phase or epoch (rebuilt from the physics state every frame: every frame was a new key)
            var ut = UniversalTime;
            var wallMs = Environment.TickCount64;
            if (key == _approachesKey && !double.IsNaN(_approachesUt) && ut >= _approachesUt
                && (ut - _approachesUt < ApproachRefreshSeconds || wallMs - _approachesWallMs < ApproachRefreshWallMilliseconds))
                return _approaches;
            _approachesKey = key;
            _approachesUt = ut;
            _approachesWallMs = wallMs;
            _approachesEncounter = TargetBodyId is int encounterBody && PathEntersTargetBody(vessel, ut, encounterBody);
            _approaches = ComputeApproaches(vessel, ut);
            return _approaches;
        }
    }

    private IReadOnlyList<TargetApproachInfo> ComputeApproaches(RailsVessel vessel, double ut)
    {
        IReadOnlyList<TargetApproach.Approach> found;
        var surfaceOffset = 0.0;
        if (TargetBodyId is int bodyId)
        {
            found = TargetApproach.Find(World.Bodies, vessel, ut, bodyId);
            surfaceOffset = BodyRadius(bodyId) ?? 0.0;
        }
        else if (TargetVesselIndex is int i && i >= 0 && i < World.Vessels.Count && i != PrimaryVesselIndex)
            found = TargetApproach.Find(World.Bodies, vessel, ut, World.Vessels[i].Vessel);
        else
            return Array.Empty<TargetApproachInfo>();
        var list = new List<TargetApproachInfo>(found.Count);
        foreach (var a in found)
        {
            if (a.UniversalTime >= ut)
                list.Add(new TargetApproachInfo(a.UniversalTime, a.DistanceMetres, a.VesselPosition, a.TargetPosition, a.RelativeSpeedMetresPerSecond, vessel.DominantBodyId, surfaceOffset));
        }
        return list;
    }

    /// <summary>The controlled vessel's orbit now: from the live physics state when one is running (a burn changes it every step), else its record.</summary>
    private RailsVessel? PrimaryRailsNow()
    {
        if (World.Vessels.Count <= PrimaryVesselIndex)
            return null;
        if (TryPrimaryPhys(out var phys, out var body))
        {
            // Plan 1190: the orbit read back from the physics state is the same for every caller of one step (the HUD readout, the map, the Transfer panel each ask), so it is made once per clock value.
            if (_primaryRailsNow is { } cached && _primaryRailsNowUt == UniversalTime && _primaryRailsNowIndex == PrimaryVesselIndex)
                return cached;
            var made = RailsFromPhysics(phys, body, null);
            _primaryRailsNow = made;
            _primaryRailsNowUt = UniversalTime;
            _primaryRailsNowIndex = PrimaryVesselIndex;
            return made;
        }
        return World.Vessels[PrimaryVesselIndex].Vessel;
    }

    private RailsVessel? _primaryRailsNow;
    private double _primaryRailsNowUt = double.NaN;
    private int _primaryRailsNowIndex = -1;

    /// <summary>The next closest approach (the earliest ahead), or null.</summary>
    public TargetApproachInfo? NextTargetApproach => TargetApproaches.Count > 0 ? TargetApproaches[0] : null;

    // ---- saved with the vessel ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The target as saved: <c>body:5</c>, or <c>vessel:Name#2</c> (the vessel's name and how many vessels of that name come before it, so two copies of a craft are told apart and a vessel list
    /// that changes order around it does not matter). Null with no target.
    /// </summary>
    public string? TargetKey
    {
        get
        {
            if (_targetWaypoint is { } waypoint)
                return "wp:" + waypoint.ContractId.ToString(CultureInfo.InvariantCulture) + ":" + waypoint.ParameterId.ToString(CultureInfo.InvariantCulture);
            if (TargetBodyId is int bodyId)
                return "body:" + bodyId.ToString(CultureInfo.InvariantCulture);
            if (TargetVesselIndex is int i && i >= 0 && i < World.Vessels.Count)
            {
                var name = World.Vessels[i].Vessel.Name ?? "";
                var before = 0;
                for (var k = 0; k < i; k++)
                {
                    if (string.Equals(World.Vessels[k].Vessel.Name ?? "", name, StringComparison.Ordinal))
                        before++;
                }
                var vesselKey = "vessel:" + name + "#" + before.ToString(CultureInfo.InvariantCulture);
                return TargetPortPartId is { } port ? vesselKey + PortKeyMarker + port : vesselKey; // plan 1350
            }
            return null;
        }
    }

    /// <summary>Plan 1350: separates a docking port's part instance id from the vessel in <see cref="TargetKey"/> (<c>vessel:Name#2|port:partId</c>).</summary>
    private const string PortKeyMarker = "|port:";

    /// <summary>Writes the controlled vessel's target onto its record (a save, a change of control).</summary>
    private void CommitTargetToWorld()
    {
        if (World.Vessels.Count > PrimaryVesselIndex)
            World.SetTarget(PrimaryVesselIndex, TargetKey);
    }

    /// <summary>Reads the controlled vessel's target from its record (a load, a change of control). Nothing found, nothing set.</summary>
    private void RestoreTargetFromWorld()
    {
        ClearTarget();
        if (World.Vessels.Count <= PrimaryVesselIndex || World.Vessels[PrimaryVesselIndex].Target is not { } key)
            return;
        ResolveTargetKey(key);
    }

    /// <summary>Makes the target of a saved key (see <see cref="TargetKey"/>) current when it still exists. False otherwise.</summary>
    public bool ResolveTargetKey(string key)
    {
        if (key.StartsWith("body:", StringComparison.Ordinal)
            && int.TryParse(key.AsSpan(5), NumberStyles.Integer, CultureInfo.InvariantCulture, out var bodyId))
            return SetTargetBody(bodyId) is null;
        if (key.StartsWith("wp:", StringComparison.Ordinal))
        {
            var parts = key.Substring(3).Split(':');
            return parts.Length == 2
                && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var contractId)
                && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parameterId)
                && SetTargetWaypoint(contractId, parameterId) is null;
        }
        if (!key.StartsWith("vessel:", StringComparison.Ordinal))
            return false;
        var rest = key.Substring(7);
        string? portId = null;
        if (rest.LastIndexOf(PortKeyMarker, StringComparison.Ordinal) is var marker and >= 0)
        {
            portId = rest.Substring(marker + PortKeyMarker.Length);
            rest = rest.Substring(0, marker);
        }
        var hash = rest.LastIndexOf('#');
        if (hash < 0 || !int.TryParse(rest.AsSpan(hash + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ordinal))
            return false;
        var name = rest.Substring(0, hash);
        var seen = 0;
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            if (!string.Equals(World.Vessels[i].Vessel.Name ?? "", name, StringComparison.Ordinal))
                continue;
            if (seen++ != ordinal)
                continue;
            if (SetTarget(i) is not null)
                return false;
            if (portId is not null)
                SetTargetPort(i, portId); // plan 1350: a port that is gone leaves the vessel as the target
            return true;
        }
        return false;
    }
}
