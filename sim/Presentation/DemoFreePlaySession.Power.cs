// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 121: an unmanned craft needs charge to be steered, and lights draw charge.
/// <para>
/// <b>Control.</b> <see cref="HasControlAuthority"/> is the one predicate. When it is false the step zeroes the
/// pitch, yaw, roll and translation inputs, refuses staging, holds the throttle where it was, and suspends
/// stability assist (<see cref="AssistActive"/>); the reaction wheels already give no torque without charge. The
/// HUD says why through <see cref="ControlLostReason"/> and <see cref="LastControlMessage"/>.
/// </para>
/// <para>
/// <b>Lights.</b> The on/off state lives on <see cref="WorldVessel.LightStates"/> (sparse, part id to true), so it
/// is partitioned by staging and decoupling and saved with the vessel like chute and engine-mode state. The draw
/// of the lights that are on joins the constant draw of <see cref="ElectricalSystem.StepPool"/>.
/// </para>
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The HUD text when control is lost for want of power (plan 121).</summary>
    public static string NoPowerNoControlMessage => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_no_power");

    /// <summary>Plan 197: control lost because every command part aboard is hibernating, not for want of charge.</summary>
    public static string HibernatingNoControlMessage => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_hibernating");

    /// <summary>Plan 727: control lost because the craft has no command part and nobody aboard (the cockpit or probe core is gone).</summary>
    public static string NoCommandNoControlMessage => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_no_command");

    /// <summary>
    /// Plan 727: true when the controlled craft has neither a command part nor anybody aboard (judged by its parts when the catalogue models
    /// command parts, as plan 626 does). Such a wreck takes no input at all: no attitude, throttle (it goes to zero, so engines cut: our choice,
    /// the original keeps the throttle), staging, or action; it falls or glides, and the player can only watch, revert or switch vessel.
    /// </summary>
    public bool HasLostCommand =>
        World.Vessels.Count > PrimaryVesselIndex
        && World.Vessels[PrimaryVesselIndex].Kind == VesselKind.Craft
        && LacksCommandAndCrew(World.Vessels[PrimaryVesselIndex]) is true;

    /// <summary>The HUD text when a staging request is refused for want of power (plan 121).</summary>
    public static string NoPowerStagingRefusedMessage => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_x_staging_refused", NoPowerNoControlMessage);

    /// <summary>The action id that switches one light on or off (plan 121).</summary>
    public const string ActionToggleLight = "ToggleLight";

    private bool _controlLost;
    private double? _heldThrottle;
    private int _controlMessageSerial;
    private string? _controlMessage;

    /// <summary>
    /// Why the primary vessel cannot be steered right now, or null when it can (plan 121). The HUD shows it.
    /// </summary>
    public string? ControlLostReason => _controlLost ? ControlLossMessage() : null;

    /// <summary>
    /// Plan 197: why control is lost. "Hibernating" when the primary has command parts and every one of them is
    /// hibernating; otherwise "No power".
    /// </summary>
    private string ControlLossMessage()
    {
        if (World.Vessels.Count <= PrimaryVesselIndex)
            return NoPowerNoControlMessage;
        var entry = World.Vessels[PrimaryVesselIndex];
        if (HasLostCommand)
            return NoCommandNoControlMessage;
        if (CrewAllUnconscious)
            return CrewUnconsciousNoControlMessage;
        PrimaryHasCommandPart(entry); // refreshes _commandParts for this part list
        if (_commandParts is { Count: > 0 } commandParts)
        {
            foreach (var part in commandParts)
                if (!IsHibernating(entry, part))
                    return NoPowerNoControlMessage;
            return HibernatingNoControlMessage;
        }
        return NoPowerNoControlMessage;
    }

    /// <summary>
    /// The newest control message (loss of control, refused staging) and a serial that grows with each one, so a
    /// HUD says each once whatever the clock does (plan 121). Null before the first.
    /// </summary>
    public (int Serial, string Message)? LastControlMessage =>
        _controlMessage is null ? null : (_controlMessageSerial, _controlMessage);

    private void PostControlMessage(string message)
    {
        _controlMessageSerial++;
        _controlMessage = message;
    }

    /// <summary>
    /// Whether the primary vessel can be steered (plan 121): somebody is aboard, or a command part has charge.
    /// <list type="bullet">
    /// <item>Crew aboard any part: always.</item>
    /// <item>Otherwise a command part must be aboard and the EC pool above zero.</item>
    /// <item>Not judged, so true: no part catalogue, unlimited propellant, no charge storage at all (a fixture
    /// or a craft without an EC system, as for <see cref="IsOutOfPower"/>), and while the launch clamps hold the
    /// craft (the ground supplies the power, plan 078).</item>
    /// </list>
    /// </summary>
    public bool HasControlAuthority
    {
        get
        {
            if (World.Vessels.Count <= PrimaryVesselIndex)
                return true;
            var entry = World.Vessels[PrimaryVesselIndex];
            if (entry.Kind == VesselKind.Eva)
                return true;
            // Plan 727: no command part and nobody aboard: no control, whatever charge or storage is left (a wreck with no
            // charge storage at all used to count as "not judged" and kept full control).
            if (HasLostCommand)
                return false;
            if (UnlimitedPropellant || IsClampHeld)
                return true;
            if (entry.Crew is { Count: > 0 } crew)
            {
                // Plan 668: people who are out from g do not fly it; a probe core with charge still does.
                if (CrewGLimitsEnabled && HasConsciousCrew(entry))
                    return true;
                if (CrewGLimitsEnabled)
                {
                    if (!PrimaryHasProbeCore(entry))
                        return false;
                    if (_partCatalogueByName is null || entry.Inventory is not ResourceInventory probeInv || probeInv.PoolElectricChargeCapacity <= ElectricalSystem.Epsilon)
                        return true;
                    return probeInv.PoolElectricCharge > ElectricalSystem.Epsilon;
                }
                foreach (var seated in crew.Values)
                    if (seated.Count > 0)
                        return true;
            }
            if (_partCatalogueByName is null || entry.Inventory is not ResourceInventory inv)
                return true;
            if (inv.PoolElectricChargeCapacity <= ElectricalSystem.Epsilon)
                return true;
            return PrimaryHasCommandPart(entry) && inv.PoolElectricCharge > ElectricalSystem.Epsilon;
        }
    }

    private IReadOnlyList<CraftAssemblyPart>? _commandPartsChecked;
    private List<CraftAssemblyPart> _commandParts = new();

    /// <summary>Whether the primary has a command part that is not hibernating (plan 197: a sleeping one gives no control).</summary>
    private bool PrimaryHasCommandPart(WorldVessel entry)
    {
        var parts = entry.AssemblyParts;
        if (parts is null || _partCatalogueByName is null)
            return false;
        if (!ReferenceEquals(parts, _commandPartsChecked))
        {
            var found = new List<CraftAssemblyPart>();
            foreach (var part in parts)
            {
                if (part.PartName is { } name
                    && _partCatalogueByName.TryGetValue(name, out var def)
                    && CommandModuleData.HasCommandModule(def))
                    found.Add(part);
            }
            _commandPartsChecked = parts;
            _commandParts = found;
        }
        foreach (var part in _commandParts)
        {
            if (!IsHibernating(entry, part))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Stability assist as the physics sees it: the player's toggle, and only while the craft can be steered
    /// (plan 121). <see cref="StabilityAssistEnabled"/> itself keeps the player's choice, so assist comes back
    /// with the power.
    /// </summary>
    private bool AssistActive => StabilityAssistEnabled && !_controlLost && SasAvailable;

    /// <summary>
    /// Apply <see cref="HasControlAuthority"/> to this step's controls (plan 121). Reads the pool as the last
    /// step left it, after its draws, so a probe that empties mid-step loses control on the next one.
    /// </summary>
    private void ApplyControlAuthority()
    {
        var has = HasControlAuthority;
        if (has)
        {
            _controlLost = false;
            // Plan 429: an uncrewed vessel without a connection takes no (or only partial) pilot input; with the network off this does nothing.
            if (CommNetEnabled)
                ApplyCommNetControl();
            _heldThrottle = _controls.Throttle;
            return;
        }

        if (!_controlLost)
        {
            _controlLost = true;
            PostControlMessage(ControlLossMessage());
        }

        var lostCommand = HasLostCommand;
        if (_controls.StageRequested)
            PostControlMessage(lostCommand ? Periapsis.Data.Localization.OwnText.Get("#PERI_sim_x_staging_refused", NoCommandNoControlMessage) : NoPowerStagingRefusedMessage);

        // The throttle holds where it was when the power went; a craft that never had authority holds zero.
        // Plan 727: with no command part left the engines cut (owner's choice, an improvement on the original).
        if (lostCommand)
            _heldThrottle = 0.0;
        var held = _heldThrottle ?? 0.0;
        _controls = _controls with
        {
            Throttle = held,
            PitchRate = 0,
            YawRate = 0,
            RollRate = 0,
            TranslateRight = 0,
            TranslateUp = 0,
            TranslateForward = 0,
            StageRequested = false,
            // Plan 727: with no command part nothing steers the wheels or brakes either (a power loss leaves them to the pilot).
            WheelSteer = lostCommand ? 0 : _controls.WheelSteer,
            Brake = lostCommand ? 0 : _controls.Brake,
        };
    }

    // ── Lights ───────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Whether a part has a light the light switch drives: a <c>ModuleLight</c>, or (plan 373) a cabin or docking-port light, a <c>ModuleColorChanger</c> in the
    /// <c>Light</c> action group. The first draws the EC its config states; the second draws none.
    /// </summary>
    private bool IsLightPart(string partName) =>
        _ecConsumersByPartName is not null
        && _ecConsumersByPartName.TryGetValue(partName, out var e)
        && (string.Equals(e.ModuleType, EcConsumerData.ModuleNameLight, StringComparison.Ordinal)
            || string.Equals(e.ModuleType, EcConsumerData.ModuleNameColourLight, StringComparison.Ordinal));

    /// <summary>EC per second a light part draws while on: 0 for a part that is not a light, or whose light draws none (plan 373).</summary>
    private double LightRateOf(string partName) =>
        _ecConsumersByPartName is not null && _ecConsumersByPartName.TryGetValue(partName, out var e) ? e.RatePerInstance : 0.0;

    /// <summary>Whether a light is switched on (false for a part that is not a light, or an unknown part).</summary>
    public bool IsLightOn(int vesselIndex, string partInstanceId) =>
        vesselIndex >= 0 && vesselIndex < World.Vessels.Count
        && partInstanceId is not null
        && World.Vessels[vesselIndex].LightStates is { } lights
        && lights.TryGetValue(partInstanceId, out var on) && on;

    /// <summary>EC per second drawn by the lights that are on, for a vessel (plan 121).</summary>
    private double LightDrawRate(WorldVessel entry)
    {
        if (entry.LightStates is not { Count: > 0 } lights
            || entry.AssemblyParts is not { } parts
            || _ecConsumersByPartName is null)
            return 0.0;
        double total = 0;
        foreach (var part in parts)
        {
            if (part.PartName is { } name
                && lights.TryGetValue(part.PartInstanceId, out var on) && on
                && _ecConsumersByPartName.TryGetValue(name, out var rate))
                total += rate.RatePerInstance;
        }
        return total;
    }

    /// <summary>
    /// Turn every light that draws EC off when the vessel's charge pool is empty (plan 121). A craft with no charge storage
    /// is not judged. A cabin light that draws nothing (plan 373) has nothing to run out of and stays on.
    /// </summary>
    private void SwitchOffLightsWhenEmpty(int vesselIndex, bool poolEmpty)
    {
        if (!poolEmpty || vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return;
        var entry = World.Vessels[vesselIndex];
        if (entry.LightStates is not { Count: > 0 } lights)
            return;
        Dictionary<string, bool>? kept = null;
        if (entry.AssemblyParts is { } parts)
        {
            foreach (var part in parts)
            {
                if (part.PartName is { } name && lights.TryGetValue(part.PartInstanceId, out var on) && on && LightRateOf(name) <= 0.0)
                    (kept ??= new Dictionary<string, bool>(StringComparer.Ordinal))[part.PartInstanceId] = true;
            }
        }
        World.SetLightStates(vesselIndex, kept);
    }

    /// <summary>
    /// Switch one light on or off (plan 121). Returns null on success, or why not. Turning one on needs charge:
    /// an empty pool turns lights straight back off, so it is refused up front.
    /// </summary>
    public string? SetLight(int vesselIndex, string partInstanceId, bool on)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return "invalid vessel";
        var entry = World.Vessels[vesselIndex];
        if (!TryFindPart(entry, partInstanceId, out var part) || !IsLightPart(part.PartName))
            return "not a light";
        if (on && LightRateOf(part.PartName) > 0.0 && entry.Inventory is ResourceInventory inv
            && inv.PoolElectricChargeCapacity > ElectricalSystem.Epsilon && inv.PoolElectricCharge <= ElectricalSystem.Epsilon)
            return "no power";

        var dict = entry.LightStates is { } existing
            ? new Dictionary<string, bool>(existing, StringComparer.Ordinal)
            : new Dictionary<string, bool>(StringComparer.Ordinal);
        if (on)
            dict[partInstanceId] = true;
        else
            dict.Remove(partInstanceId);
        World.SetLightStates(vesselIndex, dict.Count > 0 ? dict : null);
        return null;
    }

    /// <summary>
    /// Switch every light on a vessel on or off (harness and any vessel-wide key). Returns how many lights it
    /// switched and the first refusal, if any.
    /// </summary>
    public (int Switched, string? Refusal) SetAllLights(int vesselIndex, bool on)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count
            || World.Vessels[vesselIndex].AssemblyParts is not { } parts)
            return (0, "invalid vessel");
        var switched = 0;
        string? refusal = null;
        foreach (var part in parts)
        {
            if (part.PartName is null || !IsLightPart(part.PartName))
                continue;
            var err = SetLight(vesselIndex, part.PartInstanceId, on);
            if (err is null)
                switched++;
            else
                refusal ??= err;
        }
        return (switched, refusal);
    }

    private static bool TryFindPart(WorldVessel entry, string partInstanceId, out CraftAssemblyPart part)
    {
        part = default;
        if (entry.AssemblyParts is not { } parts || partInstanceId is null)
            return false;
        foreach (var p in parts)
        {
            if (string.Equals(p.PartInstanceId, partInstanceId, StringComparison.Ordinal))
            {
                part = p;
                return true;
            }
        }
        return false;
    }

    // ── Panel tracking angles (save and load) ───────────────────────────────────────────

    /// <summary>
    /// Write the primary vessel's live panel tracking angles onto its world record so a save captures them
    /// (plan 121). Null when it has no tracking panel.
    /// </summary>
    private void SyncPanelAnglesToWorld()
    {
        if (World.Vessels.Count <= PrimaryVesselIndex)
            return;
        if (_panelTracking is not { } tracking)
            return;
        var angles = tracking.Angles();
        World.SetPanelAngles(PrimaryVesselIndex, angles.Count > 0 ? angles : null);
    }
}
