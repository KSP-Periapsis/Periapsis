using Periapsis.Data.Parts;

namespace Periapsis.Sim.Resources;

/// <summary>One running converter module: which part it is on and what it does.</summary>
public readonly record struct ConverterRun(string PartInstanceId, ResourceConverterEntry Entry);

/// <summary>
/// Result of one converter step: the inventory after the inputs were burned, each converter's output fraction by
/// part instance id (the larger of a part's modules), and the electric charge made this step in units (not a rate).
/// </summary>
public readonly record struct ConverterStepResult(
    ResourceInventory Inventory,
    IReadOnlyDictionary<string, double> Fractions,
    double ElectricChargeMade);

/// <summary>
/// Pure step of the resource converters, the fuel cells (plan 195 M2). Rules:
/// <list type="number">
/// <item><c>Ratio</c> is units per second at full output, efficiency 1 [P].</item>
/// <item>The output fraction <c>f</c> in [0,1] is the smallest of: 1; each input's available amount over
/// <c>Ratio·dt</c>; and, for the electric-charge output, the room up to <c>FillAmount × capacity</c> over
/// <c>Ratio·dt</c>. Every input and the output scale by <c>f</c>, so nothing is wasted (<c>DumpExcess = false</c>)
/// [P]. A pool at or above <c>FillAmount</c>, and a craft with no charge storage at all, burn nothing.</item>
/// <item>Inputs are drawn from the vessel's tanks under the flow mode the config names
/// (<see cref="ResourceFlowModeParser"/>): stage-priority order for <c>STAGE_PRIORITY_FLOW</c>, which reaches any tank
/// aboard, as the existing drain does.</item>
/// </list>
/// The charge made is returned, not written: <see cref="ElectricalSystem.StepPool"/> adds it to the pool as
/// generation, so it lands in the battery tanks by the same bucket rules as a solar panel's.
/// Several converters in one call share the pool's room in list order.
/// </summary>
public static class ResourceConverterSystem
{
    private static readonly IReadOnlyDictionary<string, double> NoFractions =
        new Dictionary<string, double>(StringComparer.Ordinal);

    /// <summary>Step the running converters over <paramref name="deltaTime"/> seconds.</summary>
    public static ConverterStepResult Step(
        ResourceInventory inventory,
        IReadOnlyList<ConverterRun> running,
        double deltaTime)
    {
        if (inventory is null)
            throw new ArgumentNullException(nameof(inventory));
        if (running is null)
            throw new ArgumentNullException(nameof(running));
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime), "Delta time must be non-negative.");
        if (deltaTime <= 0 || running.Count == 0)
            return new ConverterStepResult(inventory, NoFractions, 0.0);

        var pool = inventory.PoolElectricCharge;
        var capacity = inventory.PoolElectricChargeCapacity;
        var fractions = new Dictionary<string, double>(StringComparer.Ordinal);
        var made = 0.0;
        var inv = inventory;

        foreach (var run in running)
        {
            var entry = run.Entry;
            var f = 1.0;

            foreach (var input in entry.Inputs)
            {
                var mode = ResourceFlowModeParser.Parse(input.FlowModeToken);
                var available = Available(inv, input.ResourceName, mode);
                f = System.Math.Min(f, available / (input.Ratio * deltaTime));
            }

            foreach (var output in entry.Outputs)
            {
                // Only electric charge is modelled as an output (ResourceConverterData's scope).
                var room = System.Math.Max(0.0, entry.FillAmount * capacity - pool);
                f = System.Math.Min(f, room / (output.Ratio * deltaTime));
            }

            f = System.Math.Clamp(f, 0.0, 1.0);
            if (f <= ElectricalSystem.Epsilon)
            {
                if (!fractions.ContainsKey(run.PartInstanceId))
                    fractions[run.PartInstanceId] = 0.0;
                continue;
            }

            foreach (var input in entry.Inputs)
            {
                var mode = ResourceFlowModeParser.Parse(input.FlowModeToken);
                inv = inv.Drain(input.ResourceName, input.Ratio * deltaTime * f, mode).Inventory;
            }
            foreach (var output in entry.Outputs)
            {
                var units = output.Ratio * deltaTime * f;
                made += units;
                pool += units;
            }

            fractions[run.PartInstanceId] = fractions.TryGetValue(run.PartInstanceId, out var prior)
                ? System.Math.Max(prior, f)
                : f;
        }

        return new ConverterStepResult(inv, fractions, made);
    }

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
}
