// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 340: the brake, landing-gear and light switches the HUD shows as indicator buttons. Each state is read from the
/// vessel itself (never from the button), so a change made by a key, an action or a click all show the same way.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// The brake kept on by the HUD button (or an action). The B key is the original's held brake and stays held-only; this is the
    /// latched half, so the brake is applied while the key is down OR this is set.
    /// </summary>
    public bool BrakeLatched { get; set; }

    /// <summary>Plan 802 (owner design choice): anti-lock wheel brakes, on by default. Off only so a test or harness can measure locked wheels beside it.</summary>
    public bool AntiLockBrakes { get; set; } = true;

    /// <summary>
    /// Plan 477: a new launch in this session starts with the default control state, not the one the previous vessel left: stability assist on, hold-current, RCS off,
    /// the brake latch released, the navball's automatic frame, no target. Throttle starts over with the new <c>FlightControls</c>; gear, lights and group switches live on the
    /// new vessel's own record. (A vessel loaded from a save keeps its saved switches through <see cref="RestoreActionGroupSwitches"/>.)
    /// </summary>
    internal void ResetControlSwitchesForNewLaunch()
    {
        StabilityAssistEnabled = true;
        StabilityHoldMode = StabilityHoldMode.Current;
        RcsEnabled = false;
        BrakeLatched = false;
        ViewMode = FlightViewMode.Auto;
        ClearTarget();
        ResetManoeuvreForNewLaunch();
    }

    /// <summary>
    /// Plan 733: the live manoeuvre plan and the burn tracker belong to the vessel that is gone. A revert (or any new launch) in the same session starts with no nodes and no burn under
    /// way, or the old nodes and the paused or running burn showed on the new craft (the navball's burn arc partly filled with no node of its own).
    /// </summary>
    private void ResetManoeuvreForNewLaunch()
    {
        ManoeuvrePlan.Restore(System.Array.Empty<Vessel.ManoeuvreNode>(), -1);
        _burnExecution.End();
        _burnAccumulatedDeltaV = 0;
        _burnTargetNodeIndex = -1;
        _burnPaused = false;
        _burnPinnedPostBurn = null;
    }

    /// <summary>Flip <see cref="BrakeLatched"/> and return the new state.</summary>
    public bool ToggleBrakeLatch() => BrakeLatched = !BrakeLatched;

    /// <summary>The largest wheel steering angle (radians, positive to the pilot's right) among the controlled craft's wheels: the sign of the wheel nearest full lock, 0 with none (plan 375, a harness reading).</summary>
    public double LargestWheelSteeringAngleRadians
    {
        get
        {
            var best = 0.0;
            if (_wheelStates is { } states)
                foreach (var w in states)
                    if (System.Math.Abs(w.SteeringAngleRadians) > System.Math.Abs(best))
                        best = w.SteeringAngleRadians;
            return best;
        }
    }

    /// <summary>True while the brake is applied (the key held or the latch set).</summary>
    public bool BrakesApplied => BrakeLatched || _controls.Brake > 0.5;

    /// <summary>
    /// The landing gear state of the controlled vessel: null when it has no legs or gear, true when every one is down or going down
    /// (the same rule the G key uses to choose lowering or raising), false when any is up or going up.
    /// </summary>
    public bool? GearDown
    {
        get
        {
            if (_wheelsByPartName is null || World.Vessels.Count <= PrimaryVesselIndex)
                return null;
            var entry = World.Vessels[PrimaryVesselIndex];
            if (entry.AssemblyParts is not { } parts)
                return null;
            var any = false;
            foreach (var part in parts)
            {
                if (part.PartName is null || !_wheelsByPartName.TryGetValue(part.PartName, out var spec)
                    || !(spec.Kind == Data.Parts.WheelKind.Leg || spec.Deployable))
                    continue;
                any = true;
                if (DeployStateOf(entry, part.PartInstanceId).Phase is DeployPhase.Retracted or DeployPhase.Retracting)
                    return false;
            }
            return any ? true : null;
        }
    }

    /// <summary>The light state of the controlled vessel: null when it has no lights, true when any is on.</summary>
    public bool? LightsOn
    {
        get
        {
            if (World.Vessels.Count <= PrimaryVesselIndex || World.Vessels[PrimaryVesselIndex].AssemblyParts is not { } parts)
                return null;
            var any = false;
            foreach (var part in parts)
            {
                if (part.PartName is null || !IsLightPart(part.PartName))
                    continue;
                any = true;
                if (IsLightOn(PrimaryVesselIndex, part.PartInstanceId))
                    return true;
            }
            return any ? false : null;
        }
    }

    /// <summary>
    /// The U key and the HUD button: switch every light on when none is, else every light off. Returns a refusal ("no lights", or
    /// the first reason a light would not come on) or null.
    /// </summary>
    public string? ToggleAllLights()
    {
        if (LightsOn is not { } on)
            return "no lights";
        var (_, refusal) = SetAllLights(PrimaryVesselIndex, !on);
        return refusal;
    }
}
