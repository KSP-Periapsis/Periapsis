// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Resources;

/// <summary>
/// One running converter module: which part it is on and what it does (the module index is on the entry). <paramref name="Efficiency"/>
/// is the thermal efficiency T of its core now (plan 394, <see cref="CoreHeatModel"/>). <paramref name="EngineerMultiplier"/> is m, the best engineer aboard
/// (<see cref="Periapsis.Data.Parts.SpecialistBonus"/>, plan 1458), 1 for a module with no crew factor (a fuel cell). Plan 1386 [P]: every input and output of the recipe scales by T * m
/// (wiki: the effective rate "affects energy, ore consumption, and fuel production"); the earlier reading scaled only the outputs, by T.
/// </summary>
public readonly record struct ConverterRun(string PartInstanceId, ResourceConverterEntry Entry, double Efficiency = 1.0, double EngineerMultiplier = 1.0);

/// <summary>
/// One running surface drill (plan 208): which part, what it digs and the abundance where the vessel sits. <paramref name="Efficiency"/>
/// is its core's thermal efficiency T now (plan 394). <paramref name="EngineerMultiplier"/> is m, the best engineer aboard (<see cref="Periapsis.Data.Parts.SpecialistBonus"/>, plans 1383, 1458);
/// the ore dug and the charge taken both scale with T * m (the earlier reading, plan 394, scaled the ore by T only and left the charge fixed).
/// </summary>
/// <remarks>
/// Plan 1385: the same run is an asteroid or comet drill. <paramref name="Abundance"/> is then the rock's ore share c, <paramref name="Key"/> is the drill's
/// <see cref="ConverterKey.AsteroidDrill"/>, <paramref name="FlatCharge"/> is true (the charge is the config's flat rate while there is room, wiki) and
/// <paramref name="Source"/> is the ore the rock still holds. Everything else (B x c x T x m, the room limit, the charge limit) is the one computation.
/// </remarks>
public readonly record struct HarvesterRun(
    string PartInstanceId, ResourceHarvesterEntry Entry, double Abundance, double Efficiency = 1.0, double EngineerMultiplier = 1.0,
    string? Key = null, bool FlatCharge = false, HarvestSource? Source = null);

/// <summary>An exhaustible source of ore shared by the drills that dig it (a held rock): its id and the units it still holds.</summary>
public readonly record struct HarvestSource(string Id, double Units);

/// <summary>What stopped a drill below full output in a step.</summary>
public enum HarvestLimit
{
    None,
    Source,
    Room,
    Charge,
}

/// <summary>What one drill did in a step: the ore units it made and what limited it, when anything did.</summary>
public readonly record struct HarvestOutcome(double Units, HarvestLimit Limit);

/// <summary>
/// Result of one converter step: the inventory after the inputs were burned and the outputs stored, each converter's output
/// fraction by part instance id (the larger of a part's modules), the electric charge made this step in units (not a rate),
/// the electric charge the converters and drills took from the pool in units, and each module's fraction by
/// <see cref="ConverterKey"/>.
/// </summary>
public readonly record struct ConverterStepResult(
    ResourceInventory Inventory,
    IReadOnlyDictionary<string, double> Fractions,
    double ElectricChargeMade,
    double ElectricChargeUsed = 0.0,
    IReadOnlyDictionary<string, double>? ModuleFractions = null,
    IReadOnlyDictionary<string, HarvestOutcome>? Harvests = null);

/// <summary>
/// Pure step of the resource converters (fuel cells, plan 195; ore processors and surface drills, plan 208). Rules:
/// <list type="number">
/// <item><c>Ratio</c> is units per second at full output, efficiency 1 [P].</item>
/// <item>The output fraction <c>f</c> in [0,1] is the smallest of: 1; each input's available amount over
/// <c>Ratio·dt</c> (an <c>ElectricCharge</c> input is available up to the pool, a tank resource up to what its tanks hold);
/// and, for each output that is not dumped, the room up to <c>FillAmount × capacity</c> over <c>Ratio·dt</c> (the pool's
/// room for <c>ElectricCharge</c>, the tanks' for a propellant). Every input and output scales by <c>f</c>, so nothing is
/// wasted [P]. An output with <c>DumpExcess</c> does not limit <c>f</c>: what does not fit is thrown away [P]. A pool at or
/// above <c>FillAmount</c>, and a craft with no storage for an output at all, burn nothing.</item>
/// <item>Inputs are drawn from the vessel's tanks under the flow mode the config names
/// (<see cref="ResourceFlowModeParser"/>): stage-priority order for <c>STAGE_PRIORITY_FLOW</c>, which reaches any tank
/// aboard, as the existing drain does.</item>
/// <item>A drill (<see cref="HarvesterRun"/>) makes <c>Efficiency × abundance</c> units per second of its resource at
/// <c>f</c> = 1 (times the engineer multiplier, plan 1383), takes its charge input at <c>Ratio x T x m</c> scaled by the same <c>f</c>, and is limited by the charge
/// available and by the room in the vessel's tanks of that resource (to their full capacity: the config names no
/// <c>FillAmount</c>). Below its <c>HarvestThreshold</c>, or at abundance 0, it makes nothing [H].</item>
/// <item>Plan 394 [H]: a module's thermal efficiency (its core's temperature through its <c>ThermalEfficiency</c> curve) multiplies what it
/// makes and not what it takes, so a cold ore processor still draws its full charge and burns its full ore for a fraction of the fuel. It does
/// not change <c>f</c>.</item>
/// </list>
/// <b>The seam with the electrical pool.</b> The step never writes the pool tanks. The charge made is returned, and so is
/// the charge taken (<see cref="ConverterStepResult.ElectricChargeUsed"/>); <see cref="ElectricalSystem.StepPool"/> adds
/// the made charge as generation and the taken charge as a constant draw, so both land in the battery tanks by the same bucket
/// rules as a solar panel's generation and a command pod's draw. Inside the step a local pool figure tracks the charge
/// taken and made, so several modules share it in list order (converters first, then drills).
/// </summary>
public static class ResourceConverterSystem
{
    private static readonly IReadOnlyDictionary<string, double> NoFractions =
        new Dictionary<string, double>(StringComparer.Ordinal);

    /// <summary>Step the running converters and drills over <paramref name="deltaTime"/> seconds.</summary>
    public static ConverterStepResult Step(
        ResourceInventory inventory,
        IReadOnlyList<ConverterRun> running,
        double deltaTime,
        IReadOnlyList<HarvesterRun>? harvesters = null)
    {
        if (inventory is null)
            throw new ArgumentNullException(nameof(inventory));
        if (running is null)
            throw new ArgumentNullException(nameof(running));
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime), "Delta time must be non-negative.");
        if (deltaTime <= 0 || (running.Count == 0 && (harvesters is null || harvesters.Count == 0)))
            return new ConverterStepResult(inventory, NoFractions, 0.0);

        var pool = inventory.PoolElectricCharge;
        var capacity = inventory.PoolElectricChargeCapacity;
        var fractions = new Dictionary<string, double>(StringComparer.Ordinal);
        var moduleFractions = new Dictionary<string, double>(StringComparer.Ordinal);
        var harvests = new Dictionary<string, HarvestOutcome>(StringComparer.Ordinal);
        var sourceUnits = new Dictionary<string, double>(StringComparer.Ordinal);
        var made = 0.0;
        var used = 0.0;
        var inv = inventory;

        void Record(string partId, string key, double f)
        {
            moduleFractions[key] = f;
            fractions[partId] = fractions.TryGetValue(partId, out var prior) ? System.Math.Max(prior, f) : f;
        }

        foreach (var run in running)
        {
            var entry = run.Entry;
            var f = 1.0;
            var load = run.Efficiency * run.EngineerMultiplier; // plan 1386: T * m on inputs and outputs alike
            if (load <= ElectricalSystem.Epsilon)
            {
                Record(run.PartInstanceId, ConverterKey.Converter(run.PartInstanceId, entry.ModuleIndex), 0.0);
                continue;
            }

            foreach (var input in entry.Inputs)
                f = System.Math.Min(f, InputAvailable(inv, input, pool) / (input.Ratio * load * deltaTime));

            foreach (var output in entry.Outputs)
            {
                if (IsCharge(output.ResourceName))
                {
                    var room = System.Math.Max(0.0, entry.FillAmount * capacity - pool);
                    f = System.Math.Min(f, room / (output.Ratio * load * deltaTime));
                }
                else if (!output.DumpExcess)
                {
                    f = System.Math.Min(f, Room(inv, output.ResourceName, entry.FillAmount) / (output.Ratio * load * deltaTime));
                }
            }

            f = System.Math.Clamp(f, 0.0, 1.0);
            var key = ConverterKey.Converter(run.PartInstanceId, entry.ModuleIndex);
            if (f <= ElectricalSystem.Epsilon)
            {
                Record(run.PartInstanceId, key, 0.0);
                continue;
            }

            foreach (var input in entry.Inputs)
            {
                var units = input.Ratio * load * deltaTime * f;
                if (IsCharge(input.ResourceName))
                {
                    pool -= units;
                    used += units;
                }
                else
                {
                    var mode = ResourceFlowModeParser.Parse(input.FlowModeToken);
                    inv = inv.Drain(input.ResourceName, units, mode).Inventory;
                }
            }
            foreach (var output in entry.Outputs)
            {
                var units = output.Ratio * deltaTime * f * load;
                if (IsCharge(output.ResourceName))
                {
                    made += units;
                    pool += units;
                }
                else
                {
                    inv = Store(inv, output.ResourceName, units, entry.FillAmount);
                }
            }

            Record(run.PartInstanceId, key, f);
        }

        if (harvesters is not null)
        {
            foreach (var run in harvesters)
            {
                var entry = run.Entry;
                var key = run.Key ?? ConverterKey.Harvester(run.PartInstanceId, entry.ModuleIndex);
                // Plan 1383 [P] (wiki 'Drill-O-Matic' Mining Excavator): ore = B * c * T * m, and a planetary drill's charge scales with T * m too.
                // Plan 1385: a rock drill goes through this same code; its charge is the config's flat rate (chargeScale 1).
                var load = run.Efficiency * run.EngineerMultiplier;
                var chargeScale = run.FlatCharge ? 1.0 : load;
                var rate = entry.Efficiency * run.Abundance * load;
                if (run.Abundance <= ElectricalSystem.Epsilon || run.Abundance < entry.HarvestThreshold || rate <= 0)
                {
                    Record(run.PartInstanceId, key, 0.0);
                    harvests[key] = new HarvestOutcome(0.0, HarvestLimit.None);
                    continue;
                }

                var f = 1.0;
                var limit = HarvestLimit.None;
                void Cap(double allowed, HarvestLimit why)
                {
                    if (allowed < f)
                    {
                        f = allowed;
                        limit = why;
                    }
                }
                double sourceLeft = 0.0;
                if (run.Source is { } src)
                {
                    sourceLeft = sourceUnits.TryGetValue(src.Id, out var left) ? left : src.Units;
                    Cap(sourceLeft / (rate * deltaTime), HarvestLimit.Source);
                }
                Cap(Room(inv, entry.ResourceName, 1.0) / (rate * deltaTime), HarvestLimit.Room);
                foreach (var input in entry.Inputs)
                    Cap(InputAvailable(inv, input, pool) / (input.Ratio * chargeScale * deltaTime), HarvestLimit.Charge);

                f = System.Math.Clamp(f, 0.0, 1.0);
                if (f <= ElectricalSystem.Epsilon)
                {
                    Record(run.PartInstanceId, key, 0.0);
                    harvests[key] = new HarvestOutcome(0.0, limit);
                    continue;
                }
                var dug = rate * deltaTime * f;
                harvests[key] = new HarvestOutcome(dug, f < 1.0 - 1e-12 ? limit : HarvestLimit.None);
                if (run.Source is { } source)
                    sourceUnits[source.Id] = System.Math.Max(0.0, sourceLeft - dug);

                foreach (var input in entry.Inputs)
                {
                    var units = input.Ratio * chargeScale * deltaTime * f;
                    if (IsCharge(input.ResourceName))
                    {
                        pool -= units;
                        used += units;
                    }
                    else
                    {
                        inv = inv.Drain(input.ResourceName, units, ResourceFlowModeParser.Parse(input.FlowModeToken)).Inventory;
                    }
                }
                inv = Store(inv, entry.ResourceName, dug, 1.0);
                Record(run.PartInstanceId, key, f);
            }
        }

        return new ConverterStepResult(inv, fractions, made, used, moduleFractions, harvests);
    }

    private static bool IsCharge(string resourceName) =>
        string.Equals(resourceName, ResourceDefinition.ElectricCharge.Name, StringComparison.Ordinal);

    private static double InputAvailable(ResourceInventory inv, ConverterFlow input, double pool) =>
        IsCharge(input.ResourceName)
            ? System.Math.Max(0.0, pool)
            : Available(inv, input.ResourceName, ResourceFlowModeParser.Parse(input.FlowModeToken));

    /// <summary>Units of a resource the flow mode can reach: every tank of it that is not marked no-flow.</summary>
    private static double Available(ResourceInventory inv, string resourceName, ResourceFlowMode mode)
    {
        if (mode == ResourceFlowMode.NoFlow)
            return 0.0;
        var total = 0.0;
        for (var i = 0; i < inv.Tanks.Count; i++)
        {
            var tank = inv.Tanks[i];
            if (tank.FlowMode != ResourceFlowMode.NoFlow
                && string.Equals(tank.Definition.Name, resourceName, StringComparison.Ordinal))
                total += tank.Amount;
        }
        return total;
    }

    /// <summary>Room for a resource: the sum over its tanks of <c>fill × capacity - amount</c> (never below 0 per tank).</summary>
    private static double Room(ResourceInventory inv, string resourceName, double fill)
    {
        var room = 0.0;
        for (var i = 0; i < inv.Tanks.Count; i++)
        {
            var tank = inv.Tanks[i];
            if (string.Equals(tank.Definition.Name, resourceName, StringComparison.Ordinal))
                room += System.Math.Max(0.0, fill * tank.MaxAmount - tank.Amount);
        }
        return room;
    }

    /// <summary>Put <paramref name="units"/> of a resource into its tanks in tank order, each up to <c>fill × capacity</c>; the rest is lost.</summary>
    private static ResourceInventory Store(ResourceInventory inv, string resourceName, double units, double fill)
    {
        var remaining = units;
        List<ResourceTank>? tanks = null;
        for (var i = 0; i < inv.Tanks.Count && remaining > 0; i++)
        {
            var tank = inv.Tanks[i];
            if (!string.Equals(tank.Definition.Name, resourceName, StringComparison.Ordinal))
                continue;
            var room = System.Math.Max(0.0, fill * tank.MaxAmount - tank.Amount);
            var add = System.Math.Min(room, remaining);
            if (add <= 0)
                continue;
            tanks ??= new List<ResourceTank>(inv.Tanks);
            tanks[i] = tank.WithAmount(tank.Amount + add);
            remaining -= add;
        }
        return tanks is null ? inv : inv.WithTanks(tanks);
    }
}
