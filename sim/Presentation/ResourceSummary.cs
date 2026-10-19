// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Read-only snapshot of the primary vessel's resource state for UI tools (plan 077 Block B).
/// Built on demand from the session's inventory and EC state. No layout, no Unity references.
/// </summary>
public sealed class ResourceSummary
{
    /// <summary>Per-resource totals: whole vessel and "this stage".</summary>
    public IReadOnlyList<ResourceRow> Rows { get; }

    /// <summary>EC net rate (generation − draw) in EC units per second. Positive = charging.</summary>
    public double EcNetRate { get; }

    /// <summary>Seconds until EC is empty at the current net rate, or null if steady/charging/zero.</summary>
    public double? EcTimeToEmpty { get; }

    /// <summary>Seconds until EC is full at the current net rate, or null if steady/discharging/zero.</summary>
    public double? EcTimeToFull { get; }

    /// <summary>True when EC net rate is zero and charge is stable (no generation, no draw, or balanced).</summary>
    public bool EcSteady { get; }

    /// <summary>The tank stage (istg) "this stage" covers: the highest still aboard (decision 6). [H]</summary>
    public int ThisStage { get; }

    /// <summary>Plan 369: the craft's air-breathing engines as one readout in place of the intake-air rows (null without a lit jet).</summary>
    public JetAirInfo? JetAir { get; init; }

    /// <summary>Whole-vessel EC row, or null when the vessel holds no EC.</summary>
    public ResourceRow? ElectricCharge
    {
        get
        {
            foreach (var r in Rows)
                if (r.IsElectricCharge) return r;
            return null;
        }
    }

    /// <summary>
    /// The badge alert: the worse of whole-vessel EC and every propellant in this stage
    /// (our choice: any this-stage resource, not a guessed "main" one).
    /// </summary>
    public LowLevel BadgeLevel
    {
        get
        {
            var level = LowLevel.Ok;
            foreach (var r in Rows)
            {
                var l = r.IsElectricCharge ? r.WholeLevel : r.StageLevel;
                if (l > level) level = l;
            }
            return level;
        }
    }

    public ResourceSummary(
        IReadOnlyList<ResourceRow> rows,
        double ecNetRate,
        double? ecTimeToEmpty,
        double? ecTimeToFull,
        bool ecSteady,
        int thisStage = 0)
    {
        ThisStage = thisStage;
        Rows = rows;
        EcNetRate = ecNetRate;
        EcTimeToEmpty = ecTimeToEmpty;
        EcTimeToFull = ecTimeToFull;
        EcSteady = ecSteady;
    }

    /// <summary>This summary with the jet-air readout set (plan 369).</summary>
    public ResourceSummary WithJetAir(JetAirInfo jetAir) =>
        new(Rows, EcNetRate, EcTimeToEmpty, EcTimeToFull, EcSteady, ThisStage) { JetAir = jetAir };

    /// <summary>
    /// Build a summary from the session's current state.
    /// </summary>
    public static ResourceSummary Build(
        ResourceInventory? inventory,
        EcState ecState,
        double ecGenerationRate,
        double ecDrawRate)
    {
        if (inventory is null || inventory.Tanks.Count == 0)
            return new ResourceSummary(Array.Empty<ResourceRow>(), 0, null, null, ecSteady: true);

        // Group tanks by resource name.
        var byName = new Dictionary<string, List<ResourceTank>>();
        foreach (var tank in inventory.Tanks)
        {
            if (!byName.TryGetValue(tank.Definition.Name, out var list))
            {
                list = new List<ResourceTank>();
                byName[tank.Definition.Name] = list;
            }
            list.Add(tank);
        }

        // Determine the "this stage" cutoff: highest remaining tank Stage.
        var highestStage = 0;
        foreach (var tank in inventory.Tanks)
            if (tank.Stage > highestStage)
                highestStage = tank.Stage;

        var rows = new List<ResourceRow>(byName.Count);
        foreach (var pair in byName)
        {
            var name = pair.Key;
            var tanks = pair.Value;
            var density = tanks[0].Definition.DensityKgPerUnit;

            // Whole vessel totals.
            double wholeAmount = 0, wholeCapacity = 0;
            foreach (var t in tanks)
            {
                wholeAmount += t.Amount;
                wholeCapacity += t.MaxAmount;
            }

            // "This stage" = tanks at the highest remaining Stage (decision 6).
            double stageAmount = 0, stageCapacity = 0;
            foreach (var t in tanks)
            {
                if (t.Stage == highestStage)
                {
                    stageAmount += t.Amount;
                    stageCapacity += t.MaxAmount;
                }
            }

            // Resources the vessel cannot hold at all are not shown.
            if (wholeCapacity <= 0)
                continue;
            // Plan 369: a full intake buffer says nothing about the engines (the readout is JetAir); the buffer stays in the sim.
            if (string.Equals(name, IntakeAir.ResourceName, StringComparison.Ordinal))
                continue;

            var wholeMassKg = wholeAmount * density;
            var stageMassKg = stageAmount * density;

            var isEc = string.Equals(name, ResourceDefinition.ElectricCharge.Name, StringComparison.Ordinal);
            var wholeFraction = wholeCapacity > 0 ? wholeAmount / wholeCapacity : 1.0;
            var stageFraction = stageCapacity > 0 ? stageAmount / stageCapacity : 1.0;

            rows.Add(new ResourceRow(
                name,
                wholeAmount, wholeCapacity, wholeMassKg, wholeFraction,
                stageAmount, stageCapacity, stageMassKg, stageFraction,
                isEc));
        }

        // Sort: EC first, then by name.
        rows.Sort((a, b) =>
        {
            if (a.IsElectricCharge != b.IsElectricCharge)
                return a.IsElectricCharge ? -1 : 1;
            return string.Compare(a.Name, b.Name, StringComparison.Ordinal);
        });

        // EC times.
        var netRate = ecGenerationRate - ecDrawRate;
        double? timeToEmpty = null;
        double? timeToFull = null;
        var steady = false;

        if (System.Math.Abs(netRate) < 1e-9)
        {
            steady = true;
        }
        else if (netRate < 0 && ecState.Ec > 0)
        {
            // Discharging: time to empty.
            timeToEmpty = ecState.Ec / -netRate;
        }
        else if (netRate > 0 && ecState.MaxEc > 0)
        {
            var remaining = ecState.MaxEc - ecState.Ec;
            if (remaining > 0)
                timeToFull = remaining / netRate;
            else
                steady = true; // Already full.
        }

        return new ResourceSummary(rows, netRate, timeToEmpty, timeToFull, steady, highestStage);
    }

    /// <summary>Low-resource threshold: fraction below which the badge turns amber. [H] our choice.</summary>
    public static double AmberThreshold = 0.20;

    /// <summary>Low-resource threshold: fraction below which the badge turns red. [H] our choice.</summary>
    public static double RedThreshold = 0.05;

    /// <summary>The low level of a fill fraction at the public thresholds.</summary>
    public static LowLevel LevelOf(double fraction) =>
        fraction < RedThreshold ? LowLevel.Red : fraction < AmberThreshold ? LowLevel.Amber : LowLevel.Ok;
}

/// <summary>
/// The "Jet air" readout of a craft (plan 369): the lowest air thrust, as a fraction of rated, across the lit air-breathing engines, and
/// how many of them are flamed out in thin air (<see cref="Resources.JetFlameout"/>).
/// </summary>
public readonly record struct JetAirInfo(double LowestFraction, int LitCount, int FlamedOutCount)
{
    /// <summary>True when every lit jet is flamed out.</summary>
    public bool AllFlamedOut => LitCount > 0 && FlamedOutCount >= LitCount;
}

/// <summary>How low a resource is, ordered so a larger value is worse.</summary>
public enum LowLevel
{
    Ok = 0,
    Amber = 1,
    Red = 2,
}

/// <summary>
/// One row in the resource summary: whole-vessel and this-stage totals for a single resource.
/// </summary>
public sealed class ResourceRow
{
    public string Name { get; }

    // Whole vessel
    public double WholeAmount { get; }
    public double WholeCapacity { get; }
    public double WholeMassKg { get; }
    public double WholeFraction { get; }

    // This stage (highest remaining tank Stage)
    public double StageAmount { get; }
    public double StageCapacity { get; }
    public double StageMassKg { get; }
    public double StageFraction { get; }

    public bool IsElectricCharge { get; }

    /// <summary>Whole-vessel low level at the public thresholds.</summary>
    public LowLevel WholeLevel => ResourceSummary.LevelOf(WholeFraction);

    /// <summary>This-stage low level; Ok when the stage holds none of this resource.</summary>
    public LowLevel StageLevel => StageCapacity > 0 ? ResourceSummary.LevelOf(StageFraction) : LowLevel.Ok;

    /// <summary>True when the whole-vessel fraction is below the amber threshold.</summary>
    public bool IsAmber => WholeLevel >= LowLevel.Amber;

    /// <summary>True when the whole-vessel fraction is below the red threshold.</summary>
    public bool IsRed => WholeLevel == LowLevel.Red;

    public ResourceRow(
        string name,
        double wholeAmount, double wholeCapacity, double wholeMassKg, double wholeFraction,
        double stageAmount, double stageCapacity, double stageMassKg, double stageFraction,
        bool isElectricCharge)
    {
        Name = name;
        WholeAmount = wholeAmount;
        WholeCapacity = wholeCapacity;
        WholeMassKg = wholeMassKg;
        WholeFraction = wholeFraction;
        StageAmount = stageAmount;
        StageCapacity = stageCapacity;
        StageMassKg = stageMassKg;
        StageFraction = stageFraction;
        IsElectricCharge = isElectricCharge;
    }
}
