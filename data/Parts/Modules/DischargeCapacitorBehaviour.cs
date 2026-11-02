// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts.Modules;

/// <summary>
/// <c>DischargeCapacitor</c> of Near Future Electrical (plan 1395, <b>[P]</b>): a part that turns electric charge into <c>StoredCharge</c> slowly and gives it back fast. Source of the rule: the mod's
/// published code (MIT), https://github.com/post-kerbin-mining-corporation/NearFutureElectrical/blob/master/Source/NearFutureElectrical/DischargeCapacitor.cs, read as text on 2026-11-02; no binary was
/// opened. The rule: with recharge enabled and not discharging and <c>StoredCharge</c> below the part's capacity, each step takes <c>ChargeRate</c> electric charge per second from the vessel and adds
/// <c>ChargeRatio</c> StoredCharge per charge unit taken (the code's comment reads the other way round; its arithmetic multiplies); while discharging it removes <c>DischargeRate</c> StoredCharge per second
/// and adds the same amount of electric charge, one to one, and stops (the flag clears) when the store is empty. Defaults of the code: <c>DischargeRate</c> 10, others 0; recharge starts off.
/// <para>
/// Not built here (follow-up): the player's discharge-rate slider (<c>dischargeActual</c>, between <c>DischargeRateMinimumScalar</c> times <c>DischargeRate</c> and <c>DischargeRate</c>; the config rate is
/// used), the heat of a discharge (<c>DischargeGeneratesHeat</c>, none of the 5 NF capacitors sets it in the shipped config), the catch-up recharge on scene load, the capacitor group UI and the
/// colour changer driven by the charge fraction.
/// </para>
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
    public const string ActionDischarge = "Discharge", ActionEnable = "EnableCharging", ActionDisable = "DisableCharging", ActionToggle = "ToggleCharging";

    /// <inheritdoc />
    public override string Name => ModuleName;

    /// <inheritdoc />
    public override IModuleBehaviour? Create(ConfigNode module) => new Instance(
        ModuleBehaviourRegistry.Number(module, "ChargeRate", 0.0),
        ModuleBehaviourRegistry.Number(module, "ChargeRatio", 0.0),
        ModuleBehaviourRegistry.Number(module, "DischargeRate", 10.0));

    private sealed class Instance : IModuleBehaviour
    {
        private const double Empty = 1e-6; // the published code's "empty" threshold
        private readonly double _chargeRate, _chargeRatio, _dischargeRate;

        public Instance(double chargeRate, double chargeRatio, double dischargeRate)
        {
            _chargeRate = chargeRate;
            _chargeRatio = chargeRatio;
            _dischargeRate = dischargeRate;
        }

        public string ModuleName => DischargeCapacitorBehaviour.ModuleName;

        public IReadOnlyList<ModuleAction> Actions { get; } = new[]
        {
            new ModuleAction(ActionDischarge, "Discharge capacitor"),
            new ModuleAction(ActionEnable, "Enable recharge"),
            new ModuleAction(ActionDisable, "Disable recharge"),
            new ModuleAction(ActionToggle, "Toggle recharge"),
        };

        public ModuleStepOutput Step(IModuleStepContext c)
        {
            var dt = c.DeltaTime;
            var stored = c.Amount(StoredResource);
            var capacity = c.Capacity(StoredResource);
            if (c.Flag(FlagDischarging))
            {
                if (stored <= Empty)
                    return new ModuleStepOutput(FlagChanges: new[] { new FlagChange(FlagDischarging, false) });
                var rate = System.Math.Min(_dischargeRate, stored / System.Math.Max(dt, 1e-12));
                return new ModuleStepOutput(EcGenerationRate: rate, OwnResourceChanges: new[] { new ResourceChange(StoredResource, -rate * dt) });
            }
            if (c.Flag(FlagEnabled) && stored < capacity && _chargeRate > 0 && _chargeRatio > 0 && dt > 0)
            {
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
            return new[]
            {
                new ModuleField("Status", "Status", status),
                new ModuleField("Charge", "Stored charge", stored.ToString("0.#", CultureInfo.InvariantCulture) + " / " + capacity.ToString("0.#", CultureInfo.InvariantCulture)),
                new ModuleField("ChargeRate", "Charge rate", _chargeRate.ToString("0.##", CultureInfo.InvariantCulture) + " EC/s"),
                new ModuleField("DischargeRate", "Discharge rate", _dischargeRate.ToString("0.##", CultureInfo.InvariantCulture) + "/s"),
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
    }
}
