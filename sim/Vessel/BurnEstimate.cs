// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Vessel;

/// <summary>
/// Result of a burn duration estimate from the rocket equation (plan 035).
/// </summary>
/// <param name="DurationSeconds">
/// Estimated burn duration at full throttle. When <see cref="StagingRequired"/> is true
/// this is a lower bound covering only the active stage.
/// </param>
/// <param name="StageDeltaVCapacity">
/// Maximum Δv the active stage can deliver (m/s). From
/// <c>vₑ · ln(m₀ / (m₀ − m_propellant))</c>.
/// </param>
/// <param name="StagingRequired">
/// True when the requested Δv exceeds <see cref="StageDeltaVCapacity"/>. The duration is
/// then a lower bound — the burn cannot complete without staging.
/// </param>
public readonly record struct BurnEstimateResult(
    double DurationSeconds,
    double StageDeltaVCapacity,
    bool StagingRequired);

/// <summary>
/// Pure rocket-equation burn duration and stage capacity estimate (plan 035, Block 1).
/// No state, no side effects — a static helper of thruster + inventory + Δv.
/// </summary>
public static class BurnEstimate
{
    /// <summary>
    /// Estimate burn duration and active-stage Δv capacity.
    /// </summary>
    /// <param name="thruster">The active thruster (supplies Isp and mass flow).</param>
    /// <param name="inventory">The current resource inventory (supplies wet mass and propellant).</param>
    /// <param name="deltaVMagnitude">Requested Δv magnitude (m/s). Must be non-negative.</param>
    /// <param name="feedTankIndices">
    /// Optional set of tank indices the activated engines can feed from (plan 061 §B).
    /// When non-null, capacity is restricted to those tanks (feed-section capacity).
    /// When null, falls back to AllVessel mode (legacy behaviour).
    /// </param>
    /// <returns>
    /// A <see cref="BurnEstimateResult"/> with duration, capacity, and staging flag.
    /// Returns <c>DurationSeconds = 0</c> for degenerate inputs (zero Δv, zero flow, zero mass).
    /// </returns>
    public static BurnEstimateResult Compute(
        SimpleThruster thruster,
        ResourceInventory inventory,
        double deltaVMagnitude,
        HashSet<int>? feedTankIndices = null)
    {
        if (deltaVMagnitude < 1e-12)
            return new BurnEstimateResult(0, 0, false);

        var mdot = thruster.IspPropellantMassFlowKgPerSec; // fuel flow only for a jet (plan 091)
        var m0 = inventory.TotalMassKg;
        if (mdot <= 0 || m0 <= 0)
            return new BurnEstimateResult(0, 0, false);

        var ve = thruster.VacuumIspSeconds * SimpleThruster.StandardGravity;
        if (ve <= 0)
            return new BurnEstimateResult(0, 0, false);

        // Active-stage Δv capacity: use mix-aware burn time restricted to feed tanks
        // (plan 061 §B). This replaces the old AllVessel capacity which over-counted
        // propellant behind decouplers. If the feed set is empty, capacity is 0 —
        // the engines can't reach any fuel.
        double burnTime;
        if (feedTankIndices is not null)
        {
            if (feedTankIndices.Count == 0)
                burnTime = 0;
            else
                burnTime = inventory.MixBurnTimeAvailable(thruster.IspPropellantMix, mdot, feedTankIndices);
        }
        else
        {
            burnTime = inventory.MixBurnTimeAvailable(thruster.IspPropellantMix, mdot);
        }

        var mProp = burnTime * mdot;
        var mDry = m0 - mProp;
        double dvMax;
        if (mDry > 0 && mProp > 0)
        {
            dvMax = ve * System.Math.Log(m0 / mDry);
        }
        else
        {
            dvMax = 0;
        }

        var stagingRequired = dvMax > 0 && deltaVMagnitude > dvMax;

        // Burn duration: t = (m₀ / ṁ) · (1 − e^(−Δv / vₑ)).
        var duration = (m0 / mdot) * (1.0 - System.Math.Exp(-deltaVMagnitude / ve));

        return new BurnEstimateResult(duration, dvMax, stagingRequired);
    }

    /// <summary>
    /// Burn start time, centred on the node: <c>t_node − t/2</c>.
    /// Centring the burn avoids the systematic overshoot that starting *at* the node produces.
    /// </summary>
    public static double BurnStartUniversalTime(double nodeUniversalTime, double durationSeconds)
        => nodeUniversalTime - durationSeconds * 0.5;
}
