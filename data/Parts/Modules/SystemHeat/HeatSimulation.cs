// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;

namespace Periapsis.Data.Parts.Modules.SystemHeat;

/// <summary>What the loops did, for the part window of one part (plan 1431).</summary>
public sealed class HeatPartReadout
{
    /// <summary>The loop result of each of the part's heat modules, by <c>moduleID</c>.</summary>
    public Dictionary<string, HeatLoopResult> LoopsByModule { get; } = new(StringComparer.Ordinal);

    /// <summary>The loop of the part's first heat module.</summary>
    public HeatLoopResult? First { get; internal set; }

    /// <summary>Values devices published (<c>moduleID.flux</c>, <c>moduleID.stored</c>, ...).</summary>
    public Dictionary<string, double> Values { get; } = new(StringComparer.Ordinal);

    /// <summary>The loop result a module links to: the one named, else the first.</summary>
    public HeatLoopResult? Loop(string moduleId) =>
        moduleId.Length > 0 && LoopsByModule.TryGetValue(moduleId, out var r) ? r : First;

    /// <summary>A published value, or 0.</summary>
    public double Value(string key) => Values.TryGetValue(key, out var v) ? v : 0.0;
}

/// <summary>The outcome of one heat step of a vessel (plan 1431).</summary>
/// <param name="Loops">One result per loop.</param>
/// <param name="Parts">What the loops did per part, for the part window.</param>
/// <param name="EcDrawRate">Electric charge per second the devices need.</param>
/// <param name="DestroyedParts">Plan 1440: the parts whose loop has stayed above their <c>maxTemp</c> for <see cref="HeatSimulation.OverheatDestroySeconds"/> (the session applies its stock overheat destruction to them).</param>
public sealed record HeatStepResult(IReadOnlyList<HeatLoopResult> Loops, IReadOnlyDictionary<string, HeatPartReadout> Parts, double EcDrawRate, IReadOnlyList<string>? DestroyedParts = null);

/// <summary>
/// Keeps the loop temperatures between steps and runs <see cref="HeatLoopModel"/> (plan 1431). One per session; keys carry the part id, so a vessel that is staged or docked keeps the
/// temperatures of the parts it still has (a loop's temperature is the mean of its members' last value). Saved with the part (plan 1440: <see cref="Export"/>, <see cref="Import"/>); a loop with no history starts at <see cref="InitialTemperature"/> <b>[H]</b>.
/// </summary>
public sealed class HeatSimulation
{
    /// <summary>Where a loop with no history starts, K (a craft on the pad).</summary>
    public const double InitialTemperature = 290.0;

    private readonly Dictionary<string, double> _memberTemperatures = new(StringComparer.Ordinal);

    /// <summary>State the devices keep (a sink's stored heat), keyed with the part id; handed to the devices by the session.</summary>
    public Dictionary<string, double> State { get; } = new(StringComparer.Ordinal);

    /// <summary>The key of a part's value in <see cref="State"/>.</summary>
    public static string StateKey(string partId, string key) => partId + "|" + key;

    /// <summary>Plan 1440 <b>[H]</b>: how long a part's loop may stay above the part's <c>maxTemp</c> before the part is destroyed by the stock overheat rule, seconds. The mod itself damages only reactor cores; a loop has no thermal mass of the part, so the time is the project's.</summary>
    public const double OverheatDestroySeconds = 5.0;

    /// <summary>The key of a loop member's remembered temperature in the saved form (<c>member@loop</c>).</summary>
    private const string MemberPrefix = "member@";

    /// <summary>
    /// Plan 1440: everything this simulation keeps for one part (device state, reactor core, sink heat, loop temperatures of its heat modules) as name/value pairs, for the save.
    /// Empty when it keeps nothing for the part.
    /// </summary>
    public IReadOnlyList<KeyValuePair<string, double>> Export(string partId)
    {
        var prefix = partId + "|";
        List<KeyValuePair<string, double>>? list = null;
        foreach (var (key, value) in State)
            if (key.StartsWith(prefix, StringComparison.Ordinal))
                (list ??= new()).Add(new KeyValuePair<string, double>(key.Substring(prefix.Length), value));
        var memberPrefix = partId + "#";
        foreach (var (key, value) in _memberTemperatures)
            if (key.StartsWith(memberPrefix, StringComparison.Ordinal))
                (list ??= new()).Add(new KeyValuePair<string, double>(MemberPrefix + key.Substring(memberPrefix.Length), value));
        return list is null ? Array.Empty<KeyValuePair<string, double>>() : list;
    }

    /// <summary>Plan 1440: the reverse of <see cref="Export"/>: puts a saved part's state back (a loaded vessel keeps its loop temperatures, its sink heat and its reactor core).</summary>
    public void Import(string partId, IEnumerable<KeyValuePair<string, double>> pairs)
    {
        foreach (var (key, value) in pairs)
        {
            if (key.StartsWith(MemberPrefix, StringComparison.Ordinal))
                _memberTemperatures[partId + "#" + key.Substring(MemberPrefix.Length)] = value;
            else
                State[StateKey(partId, key)] = value;
        }
    }

    /// <summary>Runs one step. Members and devices are the vessel's, from the part window's modules.</summary>
    public HeatStepResult Step(IReadOnlyList<HeatMember> members, IReadOnlyList<HeatDevice> devices, double dt, double environmentTemperature)
    {
        var temps = new Dictionary<int, double>();
        var sums = new Dictionary<int, (double Sum, int N)>();
        foreach (var m in members)
            if (_memberTemperatures.TryGetValue(MemberKey(m), out var t))
            {
                sums.TryGetValue(m.Loop, out var s);
                sums[m.Loop] = (s.Sum + t, s.N + 1);
            }
        foreach (var (loop, s) in sums)
            temps[loop] = s.Sum / s.N;

        var loops = HeatLoopModel.Step(members, devices, temps, dt, environmentTemperature, InitialTemperature);
        foreach (var m in members)
            if (temps.TryGetValue(m.Loop, out var t))
                _memberTemperatures[MemberKey(m)] = t;
        if (_memberTemperatures.Count > 4096)
        {
            var live = new HashSet<string>(members.Select(MemberKey), StringComparer.Ordinal);
            foreach (var key in _memberTemperatures.Keys.Where(k => !live.Contains(k)).ToList())
                _memberTemperatures.Remove(key);
        }

        var byLoop = new Dictionary<int, HeatLoopResult>();
        foreach (var r in loops)
            byLoop[r.Loop] = r;
        var parts = new Dictionary<string, HeatPartReadout>(StringComparer.Ordinal);
        foreach (var m in members)
        {
            if (!parts.TryGetValue(m.PartId, out var readout))
                parts[m.PartId] = readout = new HeatPartReadout();
            var result = byLoop[m.Loop];
            readout.LoopsByModule[m.ModuleId] = result;
            readout.First ??= result;
        }
        double ec = 0;
        foreach (var d in devices)
        {
            if (!parts.TryGetValue(d.PartId, out var readout))
                parts[d.PartId] = readout = new HeatPartReadout();
            d.Publish(readout.Values);
            ec += d.EcDrawRate;
        }

        // Plan 1440: a part whose loop stays above its maxTemp is destroyed (the stock overheat rule) once it has been so for OverheatDestroySeconds; a cooler loop forgives at the same rate.
        List<string>? destroyed = null;
        foreach (var m in members)
        {
            if (m.MaxTemperature <= 0.0)
                continue;
            var key = StateKey(m.PartId, "overheatSeconds");
            State.TryGetValue(key, out var over);
            over = byLoop[m.Loop].Temperature > m.MaxTemperature ? over + dt : Math.Max(0.0, over - dt);
            if (over > 0.0)
                State[key] = over;
            else
                State.Remove(key);
            if (over >= OverheatDestroySeconds && (destroyed is null || !destroyed.Contains(m.PartId)))
                (destroyed ??= new()).Add(m.PartId);
        }
        return new HeatStepResult(loops, parts, ec, destroyed);
    }

    private static string MemberKey(HeatMember m) => m.PartId + "#" + m.Loop.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Plan 1440: the goal of a colour animator's scalar (by its <c>moduleID</c>) and how fast it moves there, per second (0 or less: at once).</summary>
public readonly record struct ScalarGoal(string Id, double Goal, double RatePerSecond);

/// <summary>Plan 1440: a module that drives a colour animator of its part (a radiator by its loop's temperature, a resource animator by a tank's fill). Implemented by behaviours; the session moves the scalars and the heads read them.</summary>
public interface IScalarModule
{
    /// <summary>The scalar goals of this module this step.</summary>
    IReadOnlyList<ScalarGoal> Scalars(IModuleStepContext context);
}

/// <summary>A part's heat module in the vessel's heat step (plan 1431): implemented by the behaviours that sit in a loop or act on one.</summary>
public interface IHeatModule
{
    /// <summary>The coolant this module adds to a loop (only <c>ModuleSystemHeat</c> does), else null.</summary>
    HeatMember? Member(IModuleStepContext context);

    /// <summary>The devices this module adds to the loops (radiator, exchanger, sink, converter), else empty.</summary>
    IReadOnlyList<HeatDevice> Devices(IModuleStepContext context);
}
