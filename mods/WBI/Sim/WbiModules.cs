// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Mods;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.Mod.WBI;

/// <summary>Plan 1525 (ADR-019): Wild Blue Industries' registration (the Kerbal Actuators modules the Near Future Aeronautics parts use).</summary>
public sealed class WbiMod : IPeriapsisMod
{
    /// <inheritdoc />
    public string Name => "Wild Blue Industries";

    /// <inheritdoc />
    public IReadOnlyList<ModuleBehaviourDefinition> Modules { get; } = new ModuleBehaviourDefinition[] { new HoverControllerDefinition(), new PropSpinnerDefinition() };

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ModNote> CompatibilityNotes { get; } = new Dictionary<string, ModNote>(StringComparer.OrdinalIgnoreCase)
    {
        ["WildBlueIndustries"] = new(ModStatus.WorksWithGaps, "Kerbal Actuators: the hover controller and rotor spinner work (used by Near Future Aeronautics). The sample arm and crane (2 parts, 5 modules) are left out by decision (dependency rule).", "1464"),
    };

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ModuleDocNote> ModuleNotes { get; } = new Dictionary<string, ModuleDocNote>(StringComparer.Ordinal)
    {
        [HoverControllerDefinition.ModuleName] = new("Near Future Aeronautics", "Stepped: vertical-speed hold for the part's own engine (full thrust below the target climb rate, none at or above it, the engine ignores the main throttle); part window actions toggle, target up and down, kill", "verticalSpeedIncrements"),
        [PropSpinnerDefinition.ModuleName] = new("Near Future Aeronautics", "State driver: the rotor transform turns while the engine runs, blades swap for a blurred disc at high thrust (heads turn the transforms)", "rotorTransformName, standardBladesName, blurredRotorName, rotorRotationAxis, rotorRPM, blurredRotorRPM, blurredRotorFactor, rotorSpoolTime, minThrustRotorBlur"),
    };
}

/// <summary>
/// Plan 1464: <c>WBIHoverController</c> and <c>WBIPropSpinner</c>, the plugin modules of the Near Future Aeronautics parts that plan 1452 left inert. Provenance <b>[P]</b>: the keys are the shipped configs'; the rules are read as
/// text from the mod's published source (no binary opened): https://github.com/Angel-125/KerbalActuators (<c>Controllers/WBIHoverController.cs</c>, <c>Controllers/WBIPropSpinner.cs</c>).
/// <para>
/// <c>WBIHoverController</c> (lift fans and VTOL engines of Near Future Aeronautics): a vertical-speed hold for the part's own engine. While hover is on the part's engine ignores the main throttle: every physics step
/// it runs at full thrust when the vessel's climb rate is below the target and at zero otherwise (the published rule: <c>vessel.verticalSpeed &gt;= target ? 0 : 1</c>, times the engine's thrust limiter, which the sim
/// applies as for any engine; the engine's own spool-up smooths the on/off into an average, as in the original). Turning hover on sets the target to 0; the part window offers the original's events
/// (toggle, target up and down by <c>verticalSpeedIncrements</c>, kill = target 0 while on). The switch is saved with the vessel; the target is not (the original does not save it either).
/// <b>[H] gaps:</b> the original also acts on symmetry counterparts from the part window (each part here acts alone); the original's <c>guiVisible = false</c> hides these entries in the part window, here they are listed
/// (there is no other control for them); <c>updateThrottle</c> (the main throttle follows) is not read, no shipped part sets it.
/// </para>
/// </summary>
public sealed class HoverControllerDefinition : ModuleBehaviourDefinition
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "WBIHoverController";

    /// <summary>The switch that holds hover on.</summary>
    public const string FlagHover = "Hover";

    /// <summary>The runtime value (m/s) that holds the target climb rate.</summary>
    public const string KeyVerticalSpeed = "verticalSpeed";

    /// <summary>Action ids.</summary>
    public const string ActionToggle = "ToggleHover", ActionUp = "VerticalSpeedUp", ActionDown = "VerticalSpeedDown", ActionKill = "KillVerticalSpeed";

    private static readonly ClimbHoldSpec Hold = new(ModuleName, FlagHover, KeyVerticalSpeed, Throttle);

    /// <inheritdoc />
    public override string Name => ModuleName;

    /// <inheritdoc />
    public override ClimbHoldSpec? ClimbHold => Hold;

    /// <summary>The engine's throttle (0 or 1, of its limiter) the hold asks for: full below the target climb rate, none at or above it.</summary>
    public static double Throttle(double climbRate, double targetClimbRate) => climbRate >= targetClimbRate ? 0.0 : 1.0;

    /// <inheritdoc />
    public override IModuleBehaviour? Create(ConfigNode module)
    {
        var step = ModuleBehaviourRegistry.Number(module, "verticalSpeedIncrements", 1.0);
        return new Instance(step > 0.0 ? step : 1.0);
    }

    private sealed class Instance : IModuleBehaviour
    {
        private readonly double _step;

        public Instance(double step) => _step = step;

        public string ModuleName => HoverControllerDefinition.ModuleName;

        public IReadOnlyList<ModuleAction> Actions { get; } = new[]
        {
            new ModuleAction(ActionToggle, "Toggle hover"),
            new ModuleAction(ActionUp, "Vertical speed +"),
            new ModuleAction(ActionDown, "Vertical speed -"),
            new ModuleAction(ActionKill, "Kill vertical speed"),
        };

        public ModuleStepOutput Step(IModuleStepContext c) => ModuleStepOutput.None;

        public IReadOnlyList<ModuleField> Fields(IModuleStepContext c)
        {
            var on = c.Flag(FlagHover);
            var fields = new List<ModuleField> { new("Hover", "Hover assist", on ? "On" : "Off") };
            if (on)
                fields.Add(new ModuleField("VerticalSpeed", "Vertical speed", (c.RuntimeValue(KeyVerticalSpeed) ?? 0.0).ToString("+0.#;-0.#;0", CultureInfo.InvariantCulture) + " m/s"));
            return fields;
        }

        public IReadOnlyList<FlagChange> Invoke(string actionId, IModuleStepContext c) =>
            actionId == ActionToggle ? new[] { new FlagChange(FlagHover, !c.Flag(FlagHover)) } : Array.Empty<FlagChange>();

        public IReadOnlyList<SettingChange> InvokeRuntime(string actionId, IModuleStepContext c)
        {
            var current = c.RuntimeValue(KeyVerticalSpeed) ?? 0.0;
            return actionId switch
            {
                ActionToggle => new[] { new SettingChange(KeyVerticalSpeed, 0.0) },
                ActionUp => new[] { new SettingChange(KeyVerticalSpeed, current + _step) },
                ActionDown => new[] { new SettingChange(KeyVerticalSpeed, current - _step) },
                ActionKill when c.Flag(FlagHover) => new[] { new SettingChange(KeyVerticalSpeed, 0.0) },
                _ => Array.Empty<SettingChange>(),
            };
        }
    }
}

/// <summary>
/// <c>WBIPropSpinner</c>: turns the rotor transform of a propeller or lift fan while the part's engine runs and swaps its blades for a blurred disc at high thrust. One <see cref="PropSpinSpec"/> per module node
/// (a part has one per rotor). Keys (<b>[C]</b>, shipped configs): <c>rotorTransformName</c>, <c>standardBladesName</c> (a comma list), <c>blurredRotorName</c>, <c>rotorRotationAxis</c> (<c>x,y,z</c>), <c>rotorRPM</c>,
/// <c>blurredRotorRPM</c>, <c>blurredRotorFactor</c>, <c>rotorSpoolTime</c>, <c>minThrustRotorBlur</c> (percent). Rule (<b>[P]</b>, published source): the engine running spools the rotor up to full over
/// <c>rotorSpoolTime</c> (a stopped engine spools it down), it turns <c>rotorRPM * 60 * dt</c> degrees a step times the spool; at a thrust share of <c>minThrustRotorBlur</c> percent or more the blades are hidden, the
/// blurred disc is shown, the rotor turns <c>blurredRotorFactor</c> times faster and the disc turns <c>blurredRotorRPM * 60 * dt</c>. <b>[H] gaps:</b> the original's slow turn to a neutral angle after a stop, the
/// mirrored-blade variants (<c>mirrorBladesName</c>) and the reverse-thrust toggle with its tilt animation are not read; a rotor that is not blurred stops where it is.
/// </summary>
public sealed class PropSpinnerDefinition : ModuleBehaviourDefinition
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "WBIPropSpinner";

    /// <inheritdoc />
    public override string Name => ModuleName;

    /// <inheritdoc />
    public override IReadOnlyList<PropSpinSpec> PropSpins(ConfigNode module)
    {
        if (ModuleBehaviourRegistry.Text(module, "rotorTransformName") is not { Length: > 0 } rotor)
            return Array.Empty<PropSpinSpec>();
        var blades = (ModuleBehaviourRegistry.Text(module, "standardBladesName") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var axis = new[] { 0.0, 0.0, 1.0 };
        if (ModuleBehaviourRegistry.Text(module, "rotorRotationAxis") is { } text)
        {
            var parts = text.Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length == 3)
                for (var i = 0; i < 3; i++)
                    if (double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && !double.IsNaN(v) && !double.IsInfinity(v))
                        axis[i] = v;
        }
        var spool = ModuleBehaviourRegistry.Number(module, "rotorSpoolTime", 3.0);
        return new[]
        {
            new PropSpinSpec(rotor, blades, ModuleBehaviourRegistry.Text(module, "blurredRotorName") is { Length: > 0 } blurred ? blurred : null, axis[0], axis[1], axis[2],
                ModuleBehaviourRegistry.Number(module, "rotorRPM", 30.0), ModuleBehaviourRegistry.Number(module, "blurredRotorRPM", 0.0), ModuleBehaviourRegistry.Number(module, "blurredRotorFactor", 4.0),
                spool > 0.0 ? spool : 3.0, ModuleBehaviourRegistry.Number(module, "minThrustRotorBlur", 0.25) / 100.0),
        };
    }
}
