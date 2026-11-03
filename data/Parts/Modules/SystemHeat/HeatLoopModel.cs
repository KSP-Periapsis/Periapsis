// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Parts.Modules.SystemHeat;

/// <summary>
/// One part's membership of a coolant loop (plan 1431): a heat module of a part (<c>ModuleSystemHeat</c>) that sits in loop <see cref="Loop"/> and adds <see cref="Volume"/> of coolant.
/// </summary>
public sealed class HeatMember
{
    /// <summary>Makes a member.</summary>
    public HeatMember(string partId, string moduleId, int loop, double volume, double maxTemperature)
    {
        PartId = partId;
        ModuleId = moduleId;
        Loop = loop;
        Volume = volume;
        MaxTemperature = maxTemperature;
    }

    /// <summary>The part instance.</summary>
    public string PartId { get; }

    /// <summary>The heat module's <c>moduleID</c>.</summary>
    public string ModuleId { get; }

    /// <summary>The loop number the module is in.</summary>
    public int Loop { get; }

    /// <summary>Coolant volume this module adds, cubic metres.</summary>
    public double Volume { get; }

    /// <summary>The part's <c>maxTemp</c>, K (the loop's overheat limit through this part).</summary>
    public double MaxTemperature { get; }
}

/// <summary>
/// A producer or consumer of loop heat (plan 1431): <see cref="Flux"/> is kW at the loop's temperature, positive adds heat, negative takes it away (a radiator, a sink, an exchanger's source side).
/// <see cref="OutletTemperature"/> above zero says the device sets the loop's nominal temperature (a converter, an exchanger's destination side, later a reactor).
/// </summary>
public abstract class HeatDevice
{
    /// <summary>Makes a device on a part, linked to the heat module <paramref name="linkedModuleId"/> ("" = the first heat module of the part).</summary>
    protected HeatDevice(string partId, string linkedModuleId)
    {
        PartId = partId;
        LinkedModuleId = linkedModuleId;
    }

    /// <summary>The part instance.</summary>
    public string PartId { get; }

    /// <summary>The <c>systemHeatModuleID</c> this device links to ("" = the first heat module of the part).</summary>
    public string LinkedModuleId { get; }

    /// <summary>The device's own <c>moduleID</c>: the prefix of the values it publishes for the part window.</summary>
    public string Key { get; init; } = "";

    /// <summary>Writes the values the part window shows (<c>Key.flux</c>, <c>Key.consumed</c> by default).</summary>
    public virtual void Publish(IDictionary<string, double> values)
    {
        values[Key + ".flux"] = LastFlux;
        values[Key + ".consumed"] = LastConsumed;
    }

    /// <summary>Electric charge per second the device needs (0 by default); the session takes it from the pool.</summary>
    public virtual double EcDrawRate => 0.0;

    /// <summary>The heat module this device resolved to (set by the network).</summary>
    public HeatMember? Member { get; internal set; }

    /// <summary>The outlet temperature (K) the device gives the loop's nominal temperature; 0 for none.</summary>
    public virtual double OutletTemperature => 0.0;

    /// <summary>Priority of a consumer: lower first (list order is kept for equal).</summary>
    public int Priority { get; init; } = 1;

    /// <summary>The flux (kW) the device asks of the loop at <paramref name="loopTemperature"/>; negative asks for heat to take.</summary>
    public abstract double Flux(double loopTemperature);

    /// <summary>Called once per iteration with the (negative or zero) flux the loop gave a consumer, and the iteration's length.</summary>
    public virtual void Consumed(double consumedFlux, double dt, double loopTemperature, double nominalTemperature) { }

    /// <summary>Last flux asked (kW), for the readout.</summary>
    public double LastFlux { get; internal set; }

    /// <summary>Last flux taken (kW, negative or zero), for the readout.</summary>
    public double LastConsumed { get; internal set; }
}

/// <summary>What the loop of one heat module did in a step (plan 1431).</summary>
public readonly record struct HeatLoopResult(int Loop, double Temperature, double NominalTemperature, double NetFlux, double Volume, double OverheatLimit)
{
    /// <summary>True when the loop is hotter than the lowest <c>maxTemp</c> of its parts.</summary>
    public bool Overheated => Temperature > OverheatLimit;
}

/// <summary>
/// The loop model (plan 1431, <b>[P]</b>): loops of coolant with a temperature, heat producers and consumers as devices. Source of the rule: SystemHeat's published code (MIT),
/// https://github.com/KSPModStewards/SystemHeat (<c>HeatLoop.cs</c>, <c>Modules/*.cs</c>), read as text on 2026-11-03; no binary was opened.
/// <para>
/// Loop: temperature change per iteration is net flux times 1000 divided by (volume times density times heat capacity) times the iteration length; the number of iterations
/// is the predicted change over 25 K clamped to 1..30. Above the nominal temperature the loop heats freely and cools in proportion to the distance to nominal over 50 K; below it only
/// positive flux heats, and it is clamped to nominal; with no net flux and no producer the temperature decays to nominal at 0.15 per second. Consumers take what the producers and the cooling
/// loss give, in order. The loop never drops below the environment's temperature. <b>[H]</b> gaps: the mod's internal-heat-production factor is taken as 1 (it is set outside the published
/// files), convection to an atmosphere is not modelled (vacuum rule only), coolant is the default (density 1000, heat capacity 4).
/// </para>
/// </summary>
public static class HeatLoopModel
{
    /// <summary>Space temperature floor, K (the mod's default).</summary>
    public const double SpaceTemperature = 2.7;

    /// <summary>Largest change in one iteration, K.</summary>
    public const double MaxDeltaTPerStep = 25.0;

    /// <summary>Fewest and most iterations per step.</summary>
    public const int MinSteps = 1, MaxSteps = 30;

    /// <summary>The decay rate towards nominal of a loop with no producer.</summary>
    public const double DecayCoefficient = 0.15;

    /// <summary>Default coolant density (kg/m3) and heat capacity (kJ/kg K).</summary>
    public const double Density = 1000.0, HeatCapacity = 4.0;

    /// <summary>
    /// Steps every loop of <paramref name="members"/> by <paramref name="dt"/> seconds. <paramref name="temperatures"/> holds the loop temperatures (loop number to K) and is updated;
    /// a loop with no entry starts at <paramref name="initialTemperature"/>. Devices are resolved to heat modules by part and linked id. Returns one result per loop.
    /// </summary>
    public static IReadOnlyList<HeatLoopResult> Step(IReadOnlyList<HeatMember> members, IReadOnlyList<HeatDevice> devices, IDictionary<int, double> temperatures, double dt,
        double environmentTemperature, double initialTemperature)
    {
        foreach (var d in devices)
            d.Member = Resolve(members, d.PartId, d.LinkedModuleId);

        var results = new List<HeatLoopResult>();
        var loops = new SortedSet<int>();
        foreach (var m in members)
            loops.Add(m.Loop);
        var env = Math.Max(environmentTemperature, SpaceTemperature);
        foreach (var loop in loops)
        {
            var loopMembers = members.Where(m => m.Loop == loop).ToList();
            var loopDevices = devices.Where(d => d.Member is { } m && m.Loop == loop).OrderBy(d => d.Priority).ToList();
            var volume = loopMembers.Sum(m => Math.Max(0.0, m.Volume));
            var temperature = temperatures.TryGetValue(loop, out var t0) ? t0 : initialTemperature;
            var limit = loopMembers.Count == 0 ? double.MaxValue : loopMembers.Min(m => m.MaxTemperature > 0 ? m.MaxTemperature : double.MaxValue);
            if (volume <= 0 || dt <= 0)
            {
                temperatures[loop] = temperature;
                results.Add(new HeatLoopResult(loop, temperature, env, 0.0, volume, limit));
                continue;
            }
            var nominal = Nominal(loopMembers, loopDevices, env, temperature);
            var net = StepLoop(loopDevices, volume, ref temperature, ref nominal, dt, env, loopMembers);
            temperatures[loop] = temperature;
            results.Add(new HeatLoopResult(loop, temperature, nominal, net, volume, limit));
        }
        return results;
    }

    private static HeatMember? Resolve(IReadOnlyList<HeatMember> members, string partId, string moduleId)
    {
        HeatMember? first = null;
        foreach (var m in members)
        {
            if (!string.Equals(m.PartId, partId, StringComparison.Ordinal))
                continue;
            first ??= m;
            if (moduleId.Length > 0 && string.Equals(m.ModuleId, moduleId, StringComparison.Ordinal))
                return m;
        }
        return first;
    }

    // The loop's nominal temperature: volume-weighted mean over the modules that have a producer with an outlet temperature (each module's own mean of its producers' outlet temperatures).
    private static double Nominal(List<HeatMember> members, List<HeatDevice> devices, double env, double temperature)
    {
        double weighted = 0, volume = 0;
        foreach (var m in members)
        {
            double sum = 0;
            var n = 0;
            foreach (var d in devices)
                if (ReferenceEquals(d.Member, m) && d.OutletTemperature > 0 && d.Flux(temperature) > 0)
                {
                    sum += d.OutletTemperature;
                    n++;
                }
            if (n == 0)
                continue;
            weighted += sum / n * m.Volume;
            volume += m.Volume;
        }
        return volume <= 0 ? env : Math.Max(env, weighted / volume);
    }

    private static double StepLoop(List<HeatDevice> devices, double volume, ref double temperature, ref double nominal, double dt, double env, List<HeatMember> members)
    {
        var capacity = volume * Density * HeatCapacity;
        double net0 = 0;
        foreach (var d in devices)
            net0 += d.Flux(temperature);
        var predicted = net0 * 1000.0 / capacity * dt;
        var steps = (int)Math.Clamp(Math.Abs(predicted) / MaxDeltaTPerStep, MinSteps, MaxSteps);
        var h = dt / steps;
        var net = 0.0;
        for (var i = 0; i < steps; i++)
        {
            nominal = Nominal(members, devices, env, temperature);
            net = Iterate(devices, capacity, ref temperature, nominal, h, env);
        }
        return net;
    }

    private static double Iterate(List<HeatDevice> devices, double capacity, ref double temperature, double nominal, double dt, double env)
    {
        double net = 0, pos = 0;
        var fluxes = new double[devices.Count];
        for (var i = 0; i < devices.Count; i++)
        {
            var f = devices[i].Flux(temperature);
            fluxes[i] = f;
            devices[i].LastFlux = f;
            net += f;
            if (f > 0)
                pos += f;
        }
        var ideal = net * 1000.0 / capacity * dt;
        var old = temperature;
        var scale = Math.Clamp(Math.Abs(nominal - temperature) / 50.0, 0.0, 1.0);
        if (temperature > nominal)
        {
            temperature += net > 0 ? ideal : ideal * scale;
            if (Math.Abs(net) < 1e-12 && pos <= 0)
                temperature -= (temperature - nominal) * DecayCoefficient * 1000.0 / capacity * dt;
        }
        else if (temperature < nominal)
        {
            temperature += pos * 1000.0 / capacity * dt;
            temperature = Math.Clamp(temperature, 0.0, nominal);
        }
        else if (net > 0)
        {
            temperature += ideal;
        }
        var lossFlux = Math.Max(old - temperature, 0.0) * 0.001 * capacity / dt;
        var remaining = pos + lossFlux;
        for (var i = 0; i < devices.Count; i++)
        {
            double consumed = 0;
            if (fluxes[i] < 0)
            {
                var supply = Math.Min(remaining, -fluxes[i]);
                consumed = -supply;
                remaining -= supply;
            }
            devices[i].LastConsumed = consumed;
            devices[i].Consumed(consumed, dt, temperature, nominal);
        }
        temperature = Math.Max(temperature, env);
        return net;
    }
}
