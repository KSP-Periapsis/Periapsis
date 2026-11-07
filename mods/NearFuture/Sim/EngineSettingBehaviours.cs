// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Parts.Modules;
using Periapsis.Sim.Curves;

namespace Periapsis.Mod.NearFuture;

/// <summary>
/// Plan 1398 (plan 1387 follow-up F7): the engine modules of Near Future Propulsion, as instances of one generic rule, "a numeric setting tunes the part's engine modules"
/// (<see cref="ModuleBehaviourDefinition.EngineTunings"/>, applied by <see cref="ModuleEngineTuning"/>; the stock engine path does the rest). <b>[P]</b>, from the mod's published MIT source read as text
/// on 2026-11-02, no binary opened: https://github.com/post-kerbin-mining-corporation/NearFuturePropulsion/blob/master/Source/VariableIspEngine.cs and .../VariablePowerEngine.cs.
/// <para>
/// <c>VariableISPEngine</c> (3 VASIMR parts): the "Efficiency" slider <c>CurThrustSetting</c> (0 to 100, step 1, here 10) is <c>t = setting / 100</c>; the mode's <c>IspThrustCurve</c> maps Isp to thrust, and
/// <c>Isp(t) = IspMin + (IspMax - IspMin) * t</c> over the curve's first and last key, <c>Thrust(t) = curve(Isp(t))</c>. The engine's <c>maxThrust</c> and vacuum Isp become those, the propellant flow is
/// <c>F / (Isp * g)</c> and the electric charge ratio is set so that full flow draws <c>EnergyUsage</c> EC/s (the draw is <c>EnergyUsage</c> times the throttle). Each mode (<c>VARIABLEISPMODE</c>) tunes the engine
/// module of the same position. Not built: <c>UseDirectThrottle = true</c> (Isp follows the live throttle; no NF part sets it), engine linking.
/// </para>
/// <para>
/// <c>VariablePowerEngine</c> (3 PIT parts): the slider <c>CurPowerSetting</c> (0 to 100) is <c>x = setting / 100</c>, and <c>PowerCurve(x)</c> (EC/s), <c>IspCurve(x)</c> and <c>HeatCurve(x)</c> are read at x;
/// the thrust stays <c>ConstantThrust</c>, the flow <c>ConstantThrust / (Isp * g)</c>, and the electric charge ratio is set so that full flow draws <c>PowerCurve(x)</c>. The default setting is 0
/// (<b>[P]</b>: the shipped engine node's numbers equal the curves at x = 0). The source also rewrites the sea-level and 4 atm Isp keys; here only the vacuum Isp is replaced. Not built: heat production
/// follows <c>HeatCurve</c> (our engine heat is the stock rule), engine linking.
/// </para>
/// </summary>
internal static class EngineSettingText
{
    public static string Num(double v, string unit) => v.ToString("0.###", CultureInfo.InvariantCulture) + " " + unit;
}

/// <summary>The variable-Isp engine module (plan 1398).</summary>
public sealed class VariableIspEngineBehaviour : ModuleBehaviourDefinition
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "VariableISPEngine";

    /// <summary>The setting key.</summary>
    public const string Key = "CurThrustSetting";

    /// <inheritdoc />
    public override string Name => ModuleName;

    /// <inheritdoc />
    public override string? SettingKey => Key;

    /// <inheritdoc />
    public override double DefaultSetting(ConfigNode module) => ModuleBehaviourRegistry.Number(module, Key, 0.0);

    /// <inheritdoc />
    public override IReadOnlyList<EngineTuning> EngineTunings(ConfigNode module, double setting)
    {
        var t = System.Math.Clamp(setting, 0.0, 100.0) / 100.0;
        var energy = ModuleBehaviourRegistry.Number(module, "EnergyUsage", 100.0);
        var list = new List<EngineTuning>();
        var index = 0;
        foreach (var mode in module.Nodes)
        {
            if (!string.Equals(mode.Name, "VARIABLEISPMODE", StringComparison.Ordinal))
                continue;
            var curveNode = mode.Nodes.FirstOrDefault(n => string.Equals(n.Name, "IspThrustCurve", StringComparison.Ordinal));
            if (curveNode is not null && CurveNode.Parse(curveNode) is { Count: > 0 } keys)
            {
                var curve = new HermiteCurve(keys);
                var low = keys[0].Time;
                var high = keys[keys.Count - 1].Time;
                var isp = low + (high - low) * t;
                list.Add(new EngineTuning(index, curve.Evaluate(isp), isp, energy));
            }
            index++;
        }
        return list;
    }

    /// <inheritdoc />
    public override IModuleBehaviour? Create(ConfigNode module) => new EngineSettingInstance(this, module, ModuleName);
}

/// <summary>The power-scaled engine module (plan 1398).</summary>
public sealed class VariablePowerEngineBehaviour : ModuleBehaviourDefinition
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "VariablePowerEngine";

    /// <summary>The setting key.</summary>
    public const string Key = "CurPowerSetting";

    /// <inheritdoc />
    public override string Name => ModuleName;

    /// <inheritdoc />
    public override string? SettingKey => Key;

    /// <inheritdoc />
    public override double DefaultSetting(ConfigNode module) => ModuleBehaviourRegistry.Number(module, Key, 0.0);

    private static HermiteCurve? CurveOf(ConfigNode module, string name) =>
        module.Nodes.FirstOrDefault(n => string.Equals(n.Name, name, StringComparison.Ordinal)) is { } node && CurveNode.Parse(node) is { Count: > 0 } keys ? new HermiteCurve(keys) : null;

    /// <inheritdoc />
    public override IReadOnlyList<EngineTuning> EngineTunings(ConfigNode module, double setting)
    {
        var x = System.Math.Clamp(setting, 0.0, 100.0) / 100.0;
        var power = CurveOf(module, "PowerCurve");
        var isp = CurveOf(module, "IspCurve");
        if (power is null || isp is null)
            return Array.Empty<EngineTuning>();
        var thrust = ModuleBehaviourRegistry.Number(module, "ConstantThrust", 10.0);
        return new[] { new EngineTuning(0, thrust, isp.Evaluate(x), power.Evaluate(x)) };
    }

    /// <inheritdoc />
    public override IModuleBehaviour? Create(ConfigNode module) => new EngineSettingInstance(this, module, ModuleName);
}

/// <summary>The part-window face of a module with an engine setting (plan 1398): the setting, what it gives each engine mode, and raise and lower actions.</summary>
internal sealed class EngineSettingInstance : IModuleBehaviour
{
    public const string ActionUp = "SettingUp", ActionDown = "SettingDown";

    private readonly ModuleBehaviourDefinition _definition;
    private readonly ConfigNode _module;

    public EngineSettingInstance(ModuleBehaviourDefinition definition, ConfigNode module, string name)
    {
        _definition = definition;
        _module = module;
        ModuleName = name;
        Actions = new[] { new ModuleAction(ActionUp, "Raise setting"), new ModuleAction(ActionDown, "Lower setting") };
    }

    public string ModuleName { get; }

    public IReadOnlyList<ModuleAction> Actions { get; }

    // Setting changes live in the part's saved module node, not in a step: nothing is stepped.
    public ModuleStepOutput Step(IModuleStepContext context) => ModuleStepOutput.None;

    private double Current(IModuleStepContext c) => c.Setting(_definition.SettingKey!) ?? _definition.DefaultSetting(_module);

    public IReadOnlyList<ModuleField> Fields(IModuleStepContext c)
    {
        var setting = Current(c);
        var fields = new List<ModuleField> { new("Setting", "Setting", EngineSettingText.Num(setting, "%")) };
        foreach (var t in _definition.EngineTunings(_module, setting))
        {
            var suffix = t.EngineIndex == 0 ? "" : " " + (t.EngineIndex + 1).ToString(CultureInfo.InvariantCulture);
            if (t.VacuumIsp is { } isp)
                fields.Add(new ModuleField("Isp" + t.EngineIndex, "Isp" + suffix, EngineSettingText.Num(isp, "s")));
            if (t.MaxThrustKn is { } f)
                fields.Add(new ModuleField("Thrust" + t.EngineIndex, "Thrust" + suffix, EngineSettingText.Num(f, "kN")));
            if (t.EcRateAtFull is { } ec)
                fields.Add(new ModuleField("Power" + t.EngineIndex, "Power at full thrust" + suffix, EngineSettingText.Num(ec, "EC/s")));
        }
        return fields;
    }

    public IReadOnlyList<FlagChange> Invoke(string actionId, IModuleStepContext context) => Array.Empty<FlagChange>();

    public IReadOnlyList<SettingChange> InvokeSetting(string actionId, IModuleStepContext c)
    {
        var (min, max, step) = _definition.SettingRange;
        var now = Current(c);
        var next = actionId switch
        {
            ActionUp => System.Math.Min(max, now + step),
            ActionDown => System.Math.Max(min, now - step),
            _ => now,
        };
        return System.Math.Abs(next - now) < 1e-9 ? Array.Empty<SettingChange>() : new[] { new SettingChange(_definition.SettingKey!, next) };
    }
}
