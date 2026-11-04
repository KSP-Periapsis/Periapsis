// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts.Modules;

/// <summary>
/// Plan 1464: the plugin modules of the Near Future Aeronautics parts that plan 1452 left inert, and the SCANsat resource display. Provenance <b>[P]</b>: the keys are the shipped configs'; the rules are read as
/// text from the mods' published source (no binary opened): <c>WBIHoverController</c> and <c>WBIPropSpinner</c> from https://github.com/Angel-125/KerbalActuators (<c>Controllers/WBIHoverController.cs</c>,
/// <c>Controllers/WBIPropSpinner.cs</c>), <c>AnimatedIntake</c> from https://github.com/ChrisAdderley/AnimatedIntakes (<c>AnimatedIntake.cs</c>), <c>SCANresourceDisplay</c> from
/// https://github.com/S-C-A-N/SCANsat (<c>SCAN_PartModules/SCANresourceDisplay.cs</c>, <c>SCAN_UI/UI_Framework/SCANuiUtil.cs</c> for the coarse bands).
/// </summary>
public static class AeronauticsModules
{
    /// <summary>The definitions registered by <see cref="ModuleBehaviourRegistry"/>.</summary>
    public static IReadOnlyList<ModuleBehaviourDefinition> All { get; } = new ModuleBehaviourDefinition[]
    {
        new HoverControllerDefinition(), new PropSpinnerDefinition(), new AnimatedIntakeDefinition(), new ScanResourceDisplayDefinition(),
    };

    private static string? Text(ConfigNode node, string key) => ModuleBehaviourRegistry.Text(node, key);
}

/// <summary>
/// <c>WBIHoverController</c> (lift fans and VTOL engines of Near Future Aeronautics): a vertical-speed hold for the part's own engine. While hover is on the part's engine ignores the main throttle: every physics step
/// it runs at full thrust when the vessel's climb rate is below the target and at zero otherwise (the published rule: <c>vessel.verticalSpeed &gt;= target ? 0 : 1</c>, times the engine's thrust limiter, which the sim
/// applies as for any engine; the engine's own spool-up smooths the on/off into an average, as in the original). Turning hover on sets the target to 0; the part window offers the original's events
/// (toggle, target up and down by <c>verticalSpeedIncrements</c>, kill = target 0 while on). The switch is saved with the vessel; the target is not (the original does not save it either).
/// <b>[H] gaps:</b> the original also acts on symmetry counterparts from the part window (each part here acts alone); the original's <c>guiVisible = false</c> hides these entries in the part window, here they are listed
/// (there is no other control for them); <c>updateThrottle</c> (the main throttle follows) is not read, no shipped part sets it.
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

    /// <inheritdoc />
    public override string Name => ModuleName;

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

/// <summary>
/// <c>AnimatedIntake</c> (the Near Future Aeronautics shock-cone intake): plays <c>CloseAnimationName</c> forward when the part's intake is switched off and back when it is switched on again (published source, [P]).
/// The intake here has no off switch (stock intakes carry none in this project), so the door clip stays at its start, the open door: the module is accepted and has nothing to follow. <b>[H]</b>: the
/// optional <c>LoopAnimationName</c> (a clip whose speed follows the throttle) is not shipped on any part and is not read.
/// </summary>
public sealed class AnimatedIntakeDefinition : ModuleBehaviourDefinition
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "AnimatedIntake";

    /// <inheritdoc />
    public override string Name => ModuleName;
}

/// <summary>
/// <c>SCANresourceDisplay</c> (the SCANsat resource scanners): a part-window row for one resource, <c>ResourceName</c>, showing its abundance under the vessel. Rule (<b>[P]</b>, published source): the row reads
/// "Too high" above the scanner's <c>MaxAbundanceAltitude</c> (the part's own <c>ModuleResourceScanner</c> of that resource at scanner type 0, else the <c>SCANsat</c> module's <c>max_alt</c>, else 0) unless landed;
/// "No data" where the spot is not covered by the resource scan; the abundance as a percent with two decimals where the high-resolution resource scan covers it; and a band of five points
/// ("10-15%", "0%" for none) where only the low-resolution scan does. <b>[H] gaps:</b> the mod's settings (hide zero resources, biome lock, the stock scanner's disable switch) are not read; the row is always shown.
/// </summary>
public sealed class ScanResourceDisplayDefinition : ModuleBehaviourDefinition
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "SCANresourceDisplay";

    /// <inheritdoc />
    public override string Name => ModuleName;

    /// <inheritdoc />
    public override IModuleBehaviour? Create(ConfigNode module) => Create(module, module);

    /// <inheritdoc />
    public override IModuleBehaviour? Create(ConfigNode module, ConfigNode part)
    {
        if (ModuleBehaviourRegistry.Text(module, "ResourceName") is not { Length: > 0 } resource)
            return null;
        var maxAltitude = 0.0;
        var found = false;
        foreach (var node in part.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var kind = ModuleBehaviourRegistry.Text(node, "name");
            if (kind == "ModuleResourceScanner" && ModuleBehaviourRegistry.Number(node, "ScannerType", 0.0) == 0.0 && ModuleBehaviourRegistry.Text(node, "ResourceName") == resource)
            {
                maxAltitude = ModuleBehaviourRegistry.Number(node, "MaxAbundanceAltitude", 0.0);
                found = true;
                break;
            }
        }
        if (!found)
            foreach (var node in part.Nodes)
                if (string.Equals(node.Name, "MODULE", StringComparison.Ordinal) && ModuleBehaviourRegistry.Text(node, "name") == ScanSatModuleDefinition.ModuleName)
                {
                    maxAltitude = ModuleBehaviourRegistry.Number(node, "max_alt", 500000.0);
                    break;
                }
        return new Instance(resource, maxAltitude);
    }

    /// <summary>The coarse band of a low-resolution reading: five-point steps ("10-15%"), "0%" when nothing (the published <c>LoResourceGroup</c>).</summary>
    public static string Band(double abundance)
    {
        if (abundance <= 0.0)
            return "0%";
        var low = Math.Floor(abundance * 100.0 / 5.0) * 5.0;
        return low.ToString("F0", CultureInfo.InvariantCulture) + "-" + (low + 5.0).ToString("F0", CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>The row's text for a vessel's place (the rule in the class summary).</summary>
    public static string Reading(ScanReadout? scan, string resource, double maxAltitude)
    {
        if (scan is null || scan.CoveredHere is null || scan.AbundanceHere is null)
            return "No data";
        if (!scan.Landed && scan.Altitude > maxAltitude)
            return "Too high";
        if (scan.CoveredHere(ScanTypes.ResourceHiRes))
            return scan.AbundanceHere(resource).ToString("P2", CultureInfo.InvariantCulture);
        if (scan.CoveredHere(ScanTypes.ResourceLoRes))
            return Band(scan.AbundanceHere(resource));
        return "No data";
    }

    private sealed class Instance : IModuleBehaviour
    {
        private readonly string _resource;
        private readonly double _maxAltitude;

        public Instance(string resource, double maxAltitude)
        {
            _resource = resource;
            _maxAltitude = maxAltitude;
        }

        public string ModuleName => ScanResourceDisplayDefinition.ModuleName;

        public IReadOnlyList<ModuleAction> Actions { get; } = Array.Empty<ModuleAction>();

        public ModuleStepOutput Step(IModuleStepContext c) => ModuleStepOutput.None;

        public IReadOnlyList<ModuleField> Fields(IModuleStepContext c) =>
            new[] { new ModuleField("Abundance:" + _resource, _resource + " [Surface]", Reading(c.Scan, _resource, _maxAltitude)) };

        public IReadOnlyList<FlagChange> Invoke(string actionId, IModuleStepContext c) => Array.Empty<FlagChange>();
    }
}
