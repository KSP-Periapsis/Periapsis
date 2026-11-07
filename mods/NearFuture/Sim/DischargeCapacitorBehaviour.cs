// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.Mod.NearFuture;

/// <summary>
/// <c>DischargeCapacitor</c> of Near Future Electrical (plans 1395, 1445, <b>[P]</b>): a part that turns electric charge into <c>StoredCharge</c> slowly and gives it back fast. Source of the rule: the mod's
/// published code (MIT), https://github.com/post-kerbin-mining-corporation/NearFutureElectrical/blob/master/Source/NearFutureElectrical/DischargeCapacitor.cs, read as text on 2026-11-02 and again on 2026-11-03;
/// no binary was opened. The rule: with recharge enabled and not discharging and <c>StoredCharge</c> below the part's capacity, each step takes <c>ChargeRate</c> electric charge per second from the vessel and adds
/// <c>ChargeRatio</c> StoredCharge per charge unit taken; while discharging it removes <c>dischargeActual</c> StoredCharge per second and adds the same amount of electric charge, one to one, and stops (the flag
/// clears) when the store is empty. Defaults of the code: <c>DischargeRate</c> 10, others 0; recharge starts off.
/// <list type="bullet">
/// <item><b>Slider (plan 1445):</b> <c>dischargeActual</c> is the player's discharge rate, between <c>DischargeRate x DischargeRateMinimumScalar</c> (default 0.5) and <c>DischargeRate</c>; it starts at
/// <c>DischargeRate</c> and is saved with the part. It is the module's numeric setting (key <c>dischargeActual</c>, the published field name; plan 1398's path), changed here by two actions of a tenth of
/// <c>DischargeRate</c> (the part window has no generic numeric slider row).</item>
/// <item><b>Catch-up (plan 1445):</b> on loading a vessel, a capacitor that was recharging (enabled, not discharging) gets <c>min(elapsed x ChargeRate, MaximumCharge) x ChargeRatio</c> StoredCharge without drawing any
/// charge, but only when the vessel's pool is at least a quarter full. The sim's counterpart of the load is the catch-up of a background vessel (<see cref="IModuleStepContext.IsCatchUp"/>): each sub-step applies
/// that rule instead of the normal charge draw. The pool's quarter test is made per sub-step (the mod makes it once, at load), <b>[P]</b>.</item>
/// <item><b>Heat (plan 1445):</b> with <c>DischargeGeneratesHeat</c> the discharge adds <c>HeatRate</c> kW of flux to the part itself each physics step while time warp is 100x or less (the mod calls
/// <c>part.AddThermalFlux</c>, the stock part thermal model, not a SystemHeat loop). Here <see cref="ModuleStepOutput.InternalHeatKw"/> gives the part that heat while the step is at most 2 s long. None of the 5 NF
/// capacitors sets it in the shipped config; the rule is covered by a unit test.</item>
/// </list>
/// Not built: the capacitor group window (a mod UI) and the colour changer driven by the charge fraction (plan 1403's colour drivers cover colour by state; the charge fraction is not one yet).
/// </summary>
public sealed class DischargeCapacitorBehaviour : ModuleBehaviourDefinition
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "DischargeCapacitor";

    /// <summary>The resource the capacitor stores into.</summary>
    public const string StoredResource = "StoredCharge";

    /// <summary>Switch names.</summary>
    public const string FlagEnabled = "Enabled", FlagDischarging = "Discharging";

    /// <summary>Action ids.</summary>
    public const string ActionDischarge = "Discharge", ActionEnable = "EnableCharging", ActionDisable = "DisableCharging", ActionToggle = "ToggleCharging", ActionRateUp = "DischargeRateUp", ActionRateDown = "DischargeRateDown";

    /// <summary>The setting key of the slider, the published field's name.</summary>
    public const string RateKey = "dischargeActual";

    /// <summary>The longest step (s) that still heats the part: the published gate is warp rate 100 or less at a 0.02 s physics step.</summary>
    public const double HeatStepLimitSeconds = 2.0;

    /// <summary>The pool fraction the load-time catch-up needs (published: electric charge / capacity at least 0.25).</summary>
    public const double CatchUpPoolFraction = 0.25;

    /// <inheritdoc />
    public override string Name => ModuleName;

    /// <inheritdoc />
    public override IModuleBehaviour? Create(ConfigNode module) => new Instance(
        ModuleBehaviourRegistry.Number(module, "ChargeRate", 0.0),
        ModuleBehaviourRegistry.Number(module, "ChargeRatio", 0.0),
        ModuleBehaviourRegistry.Number(module, "DischargeRate", 10.0),
        ModuleBehaviourRegistry.Number(module, "DischargeRateMinimumScalar", 0.5),
        ModuleBehaviourRegistry.Number(module, "MaximumCharge", 0.0),
        ModuleBehaviourRegistry.Bool(module, "DischargeGeneratesHeat", false),
        ModuleBehaviourRegistry.Number(module, "HeatRate", 0.0));

    /// <summary>The slider's range for a configured discharge rate and minimum scalar.</summary>
    public static (double Min, double Max) SliderRange(double dischargeRate, double minimumScalar) => (dischargeRate * minimumScalar, dischargeRate);

    /// <summary>
    /// The StoredCharge the published load-time catch-up adds for <paramref name="elapsedSeconds"/> away: <c>clamp(elapsed x ChargeRate, 0, MaximumCharge) x ChargeRatio</c>, nothing unless the pool is at
    /// least <see cref="CatchUpPoolFraction"/> full (and, as published, nothing when the capacitor was not recharging: the caller checks that).
    /// </summary>
    public static double CatchUpCharge(double elapsedSeconds, double chargeRate, double chargeRatio, double maximumCharge, double poolFraction) =>
        poolFraction >= CatchUpPoolFraction ? System.Math.Clamp(elapsedSeconds * chargeRate, 0.0, System.Math.Max(0.0, maximumCharge)) * chargeRatio : 0.0;

    private sealed class Instance : IModuleBehaviour
    {
        private const double Empty = 1e-6; // the published code's "empty" threshold
        private readonly double _chargeRate, _chargeRatio, _dischargeRate, _minScalar, _maximumCharge, _heatRate;
        private readonly bool _heats;

        public Instance(double chargeRate, double chargeRatio, double dischargeRate, double minScalar, double maximumCharge, bool heats, double heatRate)
        {
            _chargeRate = chargeRate;
            _chargeRatio = chargeRatio;
            _dischargeRate = dischargeRate;
            _minScalar = minScalar;
            _maximumCharge = maximumCharge;
            _heats = heats;
            _heatRate = heatRate;
        }

        public string ModuleName => DischargeCapacitorBehaviour.ModuleName;

        public IReadOnlyList<ModuleAction> Actions { get; } = new[]
        {
            new ModuleAction(ActionDischarge, "Discharge capacitor"),
            new ModuleAction(ActionEnable, "Enable recharge"),
            new ModuleAction(ActionDisable, "Disable recharge"),
            new ModuleAction(ActionToggle, "Toggle recharge"),
            new ModuleAction(ActionRateUp, "Raise discharge rate"),
            new ModuleAction(ActionRateDown, "Lower discharge rate"),
        };

        /// <summary>The player's discharge rate: the saved slider value kept inside the slider's range, the configured rate when never set.</summary>
        private double Actual(IModuleStepContext c)
        {
            var (min, max) = SliderRange(_dischargeRate, _minScalar);
            return System.Math.Clamp(c.Setting(RateKey) ?? _dischargeRate, System.Math.Min(min, max), max);
        }

        public ModuleStepOutput Step(IModuleStepContext c)
        {
            var dt = c.DeltaTime;
            var stored = c.Amount(StoredResource);
            var capacity = c.Capacity(StoredResource);
            if (c.Flag(FlagDischarging))
            {
                if (stored <= Empty)
                    return new ModuleStepOutput(FlagChanges: new[] { new FlagChange(FlagDischarging, false) });
                var rate = System.Math.Min(Actual(c), stored / System.Math.Max(dt, 1e-12));
                var heat = _heats && dt <= HeatStepLimitSeconds ? _heatRate : 0.0;
                return new ModuleStepOutput(EcGenerationRate: rate, OwnResourceChanges: new[] { new ResourceChange(StoredResource, -rate * dt) }, InternalHeatKw: heat);
            }
            if (c.Flag(FlagEnabled) && stored < capacity && _chargeRate > 0 && _chargeRatio > 0 && dt > 0)
            {
                if (c.IsCatchUp)
                {
                    // The published load-time rule: free charge when the pool is a quarter full (no draw on the pool).
                    var fraction = c.PoolCapacity > 0 ? c.PoolCharge / c.PoolCapacity : 0.0;
                    var gain = System.Math.Min(CatchUpCharge(dt, _chargeRate, _chargeRatio, _maximumCharge > 0 ? _maximumCharge : capacity, fraction), capacity - stored);
                    return gain > 0 ? new ModuleStepOutput(OwnResourceChanges: new[] { new ResourceChange(StoredResource, gain) }) : ModuleStepOutput.None;
                }
                // Charge taken: the configured rate, no more than the pool holds and the room left would use (stored gains ratio per unit).
                var wanted = _chargeRate * dt;
                var taken = System.Math.Min(wanted, System.Math.Min(c.PoolCharge, (capacity - stored) / _chargeRatio));
                if (taken > 0)
                    return new ModuleStepOutput(EcDrawRate: taken / dt, OwnResourceChanges: new[] { new ResourceChange(StoredResource, taken * _chargeRatio) });
            }
            return ModuleStepOutput.None;
        }

        public IReadOnlyList<ModuleField> Fields(IModuleStepContext c)
        {
            var stored = c.Amount(StoredResource);
            var capacity = c.Capacity(StoredResource);
            string status = c.Flag(FlagDischarging) ? "Discharging"
                : c.Flag(FlagEnabled) && stored < capacity ? "Charging"
                : stored <= 0 ? "Empty" : "Ready";
            var (min, max) = SliderRange(_dischargeRate, _minScalar);
            return new[]
            {
                new ModuleField("Status", "Status", status),
                new ModuleField("Charge", "Stored charge", stored.ToString("0.#", CultureInfo.InvariantCulture) + " / " + capacity.ToString("0.#", CultureInfo.InvariantCulture)),
                new ModuleField("ChargeRate", "Charge rate", _chargeRate.ToString("0.##", CultureInfo.InvariantCulture) + " EC/s"),
                new ModuleField("DischargeRate", "Discharge rate", Actual(c).ToString("0.##", CultureInfo.InvariantCulture) + "/s ("
                    + min.ToString("0.##", CultureInfo.InvariantCulture) + " to " + max.ToString("0.##", CultureInfo.InvariantCulture) + ")"),
            };
        }

        public IReadOnlyList<FlagChange> Invoke(string actionId, IModuleStepContext c) => actionId switch
        {
            ActionDischarge => c.Amount(StoredResource) > 0 ? new[] { new FlagChange(FlagDischarging, true) } : Array.Empty<FlagChange>(),
            ActionEnable => new[] { new FlagChange(FlagEnabled, true) },
            ActionDisable => new[] { new FlagChange(FlagEnabled, false) },
            ActionToggle => new[] { new FlagChange(FlagEnabled, !c.Flag(FlagEnabled)) },
            _ => Array.Empty<FlagChange>(),
        };

        public IReadOnlyList<SettingChange> InvokeSetting(string actionId, IModuleStepContext c)
        {
            var step = _dischargeRate * 0.1;
            var delta = actionId switch { ActionRateUp => step, ActionRateDown => -step, _ => 0.0 };
            if (delta == 0.0)
                return Array.Empty<SettingChange>();
            var (min, max) = SliderRange(_dischargeRate, _minScalar);
            var next = System.Math.Clamp(Actual(c) + delta, System.Math.Min(min, max), max);
            return System.Math.Abs(next - Actual(c)) < 1e-9 ? Array.Empty<SettingChange>() : new[] { new SettingChange(RateKey, next) };
        }
    }
}
