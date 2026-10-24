// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Craft;

/// <summary>
/// One burn segment of the stage walk (plan 365): the live engine groups burn from the current tank contents, each drawing from the highest-priority
/// tanks its feed set holds (the tank that is separated soonest first, tanks of equal priority sharing in proportion to what they hold: the same rule as
/// <see cref="ResourceInventory.Drain(string, double, HashSet{int})"/> with a <see cref="FeedTankSet"/>), until the engines are all dry or until every
/// tank the next stage will take away is empty (the moment the player stages). The burn is stepped from one tank-empties event to the next, so the
/// result is exact for the constant flow between events: delta-v = sum of ve ln(m0/m1) over the intervals.
/// </summary>
internal static class StageBurn
{
    /// <summary>What a segment did: delta-v, the opening thrust and flow, the mass burned, and what each tank gave up.</summary>
    internal sealed class Result
    {
        public double DeltaVMetresPerSecond;
        public double ThrustNewtons;
        public double SeaLevelThrustNewtons;
        public double MassFlowKgPerSec;
        public double ExhaustVelocityMetresPerSecond;
        public double BurnedMassKg;
        public double BurnSeconds;

        /// <summary>Per tank index: units drawn.</summary>
        public Dictionary<int, double> DrawnUnitsByTank { get; } = new();
    }

    private const double Epsilon = 1e-9;

    /// <param name="inventory">Tank contents at the start of the segment.</param>
    /// <param name="groups">Engine groups that burn (full throttle).</param>
    /// <param name="startMassKg">Total mass of the vessel at the start of the segment.</param>
    /// <param name="resourceDensities">Densities (kg per unit); the tank's own density when absent.</param>
    /// <param name="nextDropPartIds">Parts the next stage takes away, or null when nothing more will be staged.</param>
    /// <param name="ambientPressureAtm">Plan 592: the pressure the Isp and <see cref="Result.SeaLevelThrustNewtons"/> are read at; null reads the vacuum Isp and the thrust at 1 atm.</param>
    [System.Runtime.CompilerServices.MethodImpl((System.Runtime.CompilerServices.MethodImplOptions)512)] // AggressiveOptimization (not named in netstandard2.1): no tier-0 code with on-stack-replacement jits on the first stage press
    internal static Result Run(
        ResourceInventory inventory,
        IReadOnlyList<ActiveEngines.ThrusterGroup> groups,
        double startMassKg,
        IReadOnlyDictionary<string, double>? resourceDensities,
        HashSet<string>? nextDropPartIds,
        double? ambientPressureAtm = null)
    {
        var result = new Result();
        var tanks = inventory.Tanks;
        var n = tanks.Count;
        var amount = new double[n];
        var start = new double[n];
        var kgPerUnit = new double[n];
        for (var i = 0; i < n; i++)
        {
            amount[i] = tanks[i].Amount;
            start[i] = amount[i];
            var name = tanks[i].Definition.Name;
            kgPerUnit[i] = resourceDensities != null && resourceDensities.TryGetValue(name, out var d) && d > 0
                ? d
                : tanks[i].Definition.DensityKgPerUnit;
        }

        double UnitDensity(string name)
        {
            if (resourceDensities != null && resourceDensities.TryGetValue(name, out var d) && d > 0)
                return d;
            for (var i = 0; i < n; i++)
                if (string.Equals(tanks[i].Definition.Name, name, StringComparison.Ordinal) && tanks[i].Definition.DensityKgPerUnit > 0)
                    return tanks[i].Definition.DensityKgPerUnit;
            return 1.0;
        }

        bool Usable(int i, string name) =>
            string.Equals(tanks[i].Definition.Name, name, StringComparison.Ordinal)
            && tanks[i].FlowMode != ResourceFlowMode.NoFlow
            && amount[i] > Epsilon;

        bool GroupLive(ActiveEngines.ThrusterGroup g)
        {
            var mix = g.Thruster.IspPropellantMix;
            if (mix.Count == 0)
                return false;
            foreach (var entry in mix)
            {
                var any = false;
                foreach (var i in g.FeedTankIndices)
                {
                    if (i >= 0 && i < n && Usable(i, entry.Name)) { any = true; break; }
                }
                if (!any)
                    return false;
            }
            return true;
        }

        // The tanks whose emptiness is the cue to stage: reachable by a group that is live now, in the next stage's drop set, holding a propellant that group burns.
        var dropTanks = new List<int>();
        if (nextDropPartIds is { Count: > 0 })
        {
            foreach (var g in groups)
            {
                if (!GroupLive(g))
                    continue;
                foreach (var i in g.FeedTankIndices)
                {
                    if (i < 0 || i >= n || dropTanks.Contains(i) || tanks[i].MaxAmount <= 0
                        || tanks[i].FlowMode == ResourceFlowMode.NoFlow
                        || tanks[i].OwnerPartInstanceId is not { } owner || !nextDropPartIds.Contains(owner))
                        continue;
                    foreach (var entry in g.Thruster.IspPropellantMix)
                    {
                        if (string.Equals(entry.Name, tanks[i].Definition.Name, StringComparison.Ordinal))
                        {
                            dropTanks.Add(i);
                            break;
                        }
                    }
                }
            }
        }

        var mass = startMassKg;
        var first = true;
        var rate = new double[n];
        var maxIterations = n * (groups.Count + 1) + 8;
        for (var iteration = 0; iteration < maxIterations; iteration++)
        {
            var live = new List<ActiveEngines.ThrusterGroup>(groups.Count);
            foreach (var g in groups)
                if (GroupLive(g))
                    live.Add(g);
            if (live.Count == 0)
                break;
            if (dropTanks.Count > 0)
            {
                var allEmpty = true;
                foreach (var i in dropTanks)
                    if (amount[i] > Epsilon) { allEmpty = false; break; }
                if (allEmpty)
                    break;
            }

            Array.Clear(rate, 0, n);
            double thrust = 0, seaThrust = 0, mdotTotal = 0, ispFlow = 0;
            foreach (var g in live)
            {
                var mdot = g.Thruster.IspPropellantMassFlowKgPerSec;
                if (mdot <= 0)
                    continue;
                mdotTotal += mdot;
                thrust += g.Thruster.ThrustForceNewtons;
                seaThrust += g.Thruster.ThrustForceNewtonsAtPressure(ambientPressureAtm ?? 1.0);
                // Plan 592: with an ambient pressure the exhaust velocity is the one at that pressure; without one it is the vacuum value, as before.
                ispFlow += (ambientPressureAtm is double ambient ? g.Thruster.IspAtPressure(ambient) : g.Thruster.VacuumIspSeconds) * mdot;
                foreach (var entry in g.Thruster.IspPropellantMix)
                {
                    var unitsPerSecond = mdot * entry.MassFraction / UnitDensity(entry.Name);
                    if (unitsPerSecond <= 0)
                        continue;

                    // The highest-priority tier of this group's tanks that still holds the propellant.
                    var topKey = (Drop: int.MinValue, Stage: int.MinValue);
                    foreach (var i in g.FeedTankIndices)
                    {
                        if (i < 0 || i >= n || !Usable(i, entry.Name))
                            continue;
                        var key = FeedTankSet.PriorityOf(g.FeedTankIndices, i, tanks[i].Stage);
                        if (key.CompareTo(topKey) > 0)
                            topKey = key;
                    }
                    double tierTotal = 0;
                    foreach (var i in g.FeedTankIndices)
                    {
                        if (i < 0 || i >= n || !Usable(i, entry.Name)
                            || FeedTankSet.PriorityOf(g.FeedTankIndices, i, tanks[i].Stage) != topKey)
                            continue;
                        tierTotal += amount[i];
                    }
                    if (tierTotal <= 0)
                        continue;
                    foreach (var i in g.FeedTankIndices)
                    {
                        if (i < 0 || i >= n || !Usable(i, entry.Name)
                            || FeedTankSet.PriorityOf(g.FeedTankIndices, i, tanks[i].Stage) != topKey)
                            continue;
                        rate[i] += unitsPerSecond * amount[i] / tierTotal;
                    }
                }
            }
            if (mdotTotal <= 0 || ispFlow <= 0)
                break;

            // The next tank to run dry ends this interval.
            var dt = double.PositiveInfinity;
            var emptying = -1;
            for (var i = 0; i < n; i++)
            {
                if (rate[i] <= 0)
                    continue;
                var t = amount[i] / rate[i];
                if (t < dt) { dt = t; emptying = i; }
            }
            if (double.IsInfinity(dt) || dt <= 0)
                break;

            double burned = 0;
            for (var i = 0; i < n; i++)
                if (rate[i] > 0)
                    burned += System.Math.Min(amount[i], rate[i] * dt) * kgPerUnit[i];
            var after = mass - burned;
            if (after <= 0)
                break;

            var exhaustVelocity = ispFlow / mdotTotal * SimpleThruster.StandardGravity;
            if (first)
            {
                result.ThrustNewtons = thrust;
                result.SeaLevelThrustNewtons = seaThrust;
                result.MassFlowKgPerSec = mdotTotal;
                result.ExhaustVelocityMetresPerSecond = exhaustVelocity;
                first = false;
            }
            result.DeltaVMetresPerSecond += exhaustVelocity * System.Math.Log(mass / after);
            result.BurnedMassKg += burned;
            result.BurnSeconds += dt;
            mass = after;
            for (var i = 0; i < n; i++)
            {
                if (rate[i] <= 0)
                    continue;
                amount[i] = i == emptying ? 0 : System.Math.Max(0, amount[i] - rate[i] * dt);
                if (amount[i] <= Epsilon * System.Math.Max(1.0, tanks[i].MaxAmount))
                    amount[i] = 0;
            }
        }

        for (var i = 0; i < n; i++)
        {
            var used = start[i] - amount[i];
            if (used > 0)
                result.DrawnUnitsByTank[i] = used;
        }
        return result;
    }
}
