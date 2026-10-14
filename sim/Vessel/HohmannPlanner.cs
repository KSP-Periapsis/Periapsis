// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Vessel;

/// <summary>
/// Plan and execute coplanar Hohmann transfers for near-circular vessels using existing manoeuvre APIs.
/// </summary>
public static class HohmannPlanner
{
    /// <summary>Maximum eccentricity treated as circular for planning.</summary>
    public const double CircularEccentricityTolerance = 1e-6;

    /// <summary>
    /// Eccentricity ceiling for piloted Hohmann planning. Wider than CircularEccentricityTolerance
    /// (1e-6) because hand-flown circularisation lands at e ≈ 1e-3…1e-2. At e = 0.02 the circular
    /// approximation admits ~2% Δv error — acceptable because 023d nodes are editable.
    /// </summary>
    public const double PilotedEccentricityTolerance = 0.02;

    /// <summary>
    /// Mutual-inclination ceiling for piloted Hohmann planning (5° in radians).
    /// Wider than DefaultCoplanarToleranceRadians (1e-6) because hand-flown launches are a few
    /// degrees off any given plane. Plane change is still ignored — the transfer stays coplanar
    /// with the chaser. Documented as "coplanar approximation" in the HUD.
    /// </summary>
    public const double PilotedCoplanarToleranceRadians = 5.0 * System.Math.PI / 180.0;

    /// <summary>
    /// Plan two local-prograde manoeuvre nodes: burn 1 at current UT, burn 2 at UT + T_t.
    /// Vessel must be nearly circular about its dominant body.
    /// </summary>
    public static (ManoeuvreNode Node1, ManoeuvreNode Node2, HohmannTransferResult Transfer) Plan(
        RailsVessel vessel,
        IReadOnlyList<BodyRecord> bodies,
        double targetRadius)
    {
        Guard.ThrowIfNull(vessel);
        Guard.ThrowIfNull(bodies);

        var body = FindBody(bodies, vessel.DominantBodyId);
        if (vessel.Elements.Eccentricity > CircularEccentricityTolerance)
            throw new InvalidOperationException(
                $"Hohmann planner requires near-circular orbit (e ≤ {CircularEccentricityTolerance}); e={vessel.Elements.Eccentricity}.");

        if (vessel.Elements.SemiMajorAxis <= 0)
            throw new InvalidOperationException("Hohmann planner requires elliptical a > 0.");

        // For e ≈ 0, circular radius ≈ a (also ≈ |r| at any anomaly)
        var r1 = vessel.Elements.SemiMajorAxis;
        var transfer = HohmannTransfer.Plan(body.Mu, r1, targetRadius);

        var node1 = new ManoeuvreNode(
            vessel.UniversalTime,
            transfer.DeltaV1Prograde,
            DeltaVNormal: 0,
            DeltaVRadial: 0);

        var node2 = new ManoeuvreNode(
            vessel.UniversalTime + transfer.TransferTime,
            transfer.DeltaV2Prograde,
            DeltaVNormal: 0,
            DeltaVRadial: 0);

        return (node1, node2, transfer);
    }

    /// <summary>
    /// Plan then execute both Hohmann burns via <see cref="RailsPropagator.ExecuteManoeuvre"/>.
    /// </summary>
    public static RailsVessel Execute(
        RailsVessel vessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial,
        double targetRadius,
        double maxStep,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial = null)
    {
        var (node1, node2, _) = Plan(vessel, bodies, targetRadius);
        var after1 = RailsPropagator.ExecuteManoeuvre(
            vessel, bodies, bodyPositionsInertial, node1, maxStep, bodyVelocitiesInertial);
        return RailsPropagator.ExecuteManoeuvre(
            after1, bodies, bodyPositionsInertial, node2, maxStep, bodyVelocitiesInertial);
    }

    /// <summary>
    /// Plan a Hohmann transfer from a chaser vessel to another body (moon/planet) orbiting the same parent.
    /// Returns false with a <paramref name="failureReason"/> for player-facing errors (bad target, out of tolerance).
    /// Programmer errors (null args) still throw.
    /// </summary>
    public static bool TryPlanToBody(
        RailsVessel chaser,
        IReadOnlyList<BodyRecord> bodies,
        int targetBodyId,
        out HohmannPlanToBodyResult? result,
        out string? failureReason)
    {
        Guard.ThrowIfNull(chaser);
        Guard.ThrowIfNull(bodies);

        result = null;
        failureReason = null;

        // 1. Target body exists
        BodyRecord? targetBody = null;
        foreach (var b in bodies)
        {
            if (b.Id == targetBodyId) { targetBody = b; break; }
        }
        if (targetBody is null)
        {
            failureReason = $"Target body id {targetBodyId} not found in catalogue.";
            return false;
        }

        // 2. Target has an ephemeris
        if (targetBody.Value.Ephemeris is not { } eph)
        {
            failureReason = $"Target body id {targetBodyId} has no ephemeris (root body?).";
            return false;
        }

        // 3. Find common ancestor for the transfer
        // Intra-SOI: target orbits the chaser's dominant body (e.g., moon-to-moon around a planet)
        // Interplanetary: target is a sibling of the chaser's dominant body (e.g., planet-to-planet around the star)
        int transferCenterId;
        OrbitalElements chaserElementsAboutCenter;
        OrbitalElements targetElementsAboutCenter;
        double centerMu;

        if (targetBody.Value.ParentId == chaser.DominantBodyId)
        {
            // Intra-SOI transfer: both orbit the dominant body
            transferCenterId = chaser.DominantBodyId;
            chaserElementsAboutCenter = chaser.Elements;
            targetElementsAboutCenter = eph.Elements;
            var centerBody = FindBody(bodies, transferCenterId);
            centerMu = centerBody.Mu;
        }
        else
        {
            // Interplanetary transfer: both orbit the common ancestor (the star)
            var dominantBody = FindBody(bodies, chaser.DominantBodyId);
            if (!dominantBody.ParentId.HasValue)
            {
                failureReason = $"Cannot plan interplanetary transfer: dominant body {chaser.DominantBodyId} has no parent.";
                return false;
            }
            transferCenterId = dominantBody.ParentId.Value;

            // Get the dominant body's elements about the star
            if (dominantBody.Ephemeris is not { } dominantEph)
            {
                failureReason = $"Dominant body {chaser.DominantBodyId} has no ephemeris.";
                return false;
            }
            chaserElementsAboutCenter = dominantEph.Elements;
            targetElementsAboutCenter = eph.Elements;
            var centerBody = FindBody(bodies, transferCenterId);
            centerMu = centerBody.Mu;
        }

        // Eccentricity ignored — plan using semi-major axis as circular radius.
        // The transfer will be approximate for eccentric orbits, but usable.

        // 4. Mutual inclination check — derive state vectors from elements
        var chaserState = TwoBody.StateFromElements(centerMu, chaserElementsAboutCenter, chaser.UniversalTime);
        var targetState = TwoBody.StateFromElements(centerMu, targetElementsAboutCenter, chaser.UniversalTime);

        try
        {
            RelativePhase.EnsureCoplanar(
                chaserState.Position, chaserState.Velocity,
                targetState.Position, targetState.Velocity,
                PilotedCoplanarToleranceRadians);
        }
        catch (InvalidOperationException ex)
        {
            failureReason = ex.Message;
            return false;
        }

        // 7. Compute Hohmann transfer
        var r1 = chaserElementsAboutCenter.SemiMajorAxis;
        var r2 = targetElementsAboutCenter.SemiMajorAxis;
        var transfer = HohmannTransfer.Plan(centerMu, r1, r2);

        // 8. Compute wait time using the new piloted tolerance parameter
        var wait = HohmannPhase.TimeToHohmannPhase(
            chaserElementsAboutCenter, targetElementsAboutCenter, centerMu,
            eccentricityTolerance: PilotedEccentricityTolerance);

        // 9. Build manoeuvre nodes
        // For interplanetary transfers the Hohmann Δv is heliocentric (the velocity
        // change at the planet's orbital radius in the star's gravity field).  The
        // vessel, however, is in a parking orbit around the planet and must escape
        // the planet's gravity well first.  The patched-conic method converts the
        // heliocentric Δv into the actual burn magnitude from the parking orbit:
        //   v_inf  = |Δv_helio|   (hyperbolic excess speed needed)
        //   v_burn = √(v_inf² + 2μ_planet/r_park) − v_circular
        double burnDeltaV = transfer.DeltaV1Prograde;
        if (targetBody.Value.ParentId != chaser.DominantBodyId)
        {
            var dominantBody = FindBody(bodies, chaser.DominantBodyId);
            var vInf = System.Math.Abs(transfer.DeltaV1Prograde);
            var vCirc = System.Math.Sqrt(dominantBody.Mu / chaser.Elements.SemiMajorAxis);
            var vBurn = System.Math.Sqrt(
                vInf * vInf + 2.0 * dominantBody.Mu / chaser.Elements.SemiMajorAxis);
            burnDeltaV = vBurn - vCirc;
        }

        var node1 = new ManoeuvreNode(
            chaser.UniversalTime + wait,
            burnDeltaV,
            DeltaVNormal: 0,
            DeltaVRadial: 0);

        var node2 = new ManoeuvreNode(
            node1.UniversalTime + transfer.TransferTime,
            transfer.DeltaV2Prograde,
            DeltaVNormal: 0,
            DeltaVRadial: 0);

        result = new HohmannPlanToBodyResult(node1, node2, transfer, wait, targetBodyId);
        return true;
    }

    private static BodyRecord FindBody(IReadOnlyList<BodyRecord> bodies, int id)
    {
        foreach (var b in bodies)
        {
            if (b.Id == id)
                return b;
        }

        throw new InvalidOperationException($"Unknown body id {id}.");
    }
}

/// <summary>
/// Successful result of <see cref="HohmannPlanner.TryPlanToBody"/>: two manoeuvre nodes,
/// the underlying Hohmann transfer, the phasing wait time, and the target body id.
/// </summary>
public readonly record struct HohmannPlanToBodyResult(
    ManoeuvreNode Node1,
    ManoeuvreNode Node2,
    HohmannTransferResult Transfer,
    double WaitTime,
    int TargetBodyId);

/// <summary>
/// Player-facing failure from <see cref="HohmannPlanner.TryPlanToBody"/> (bad target, out of tolerance, etc.).
/// </summary>
public readonly record struct HohmannPlanToBodyFailure(string Reason);
