# 121-ec-control-and-lights.md — Unpowered probes lose control; lights draw power

**Status:** DONE (2026-10-10). Unmanned craft lose control at an empty EC pool; lights draw power and switch; the
panel tracking angle is wrapped and saved. A light presenter (drawing the light) is a follow-up.
**Branch:** `121-ec-control-and-lights`
**Narrows:** backlog `electric-charge-part-two.md` (three of its items).

## Goal

1. **Control needs power on an unmanned craft.** A craft with no crew aboard and an empty ElectricCharge pool cannot
   be steered:
   - no pitch, yaw, roll or translation input;
   - no stability assist;
   - no reaction-wheel torque (wheels already need EC);
   - no staging;
   - no throttle change; the throttle holds where it was [H].

   A crewed craft, or one with charge left, is unaffected. The HUD says why ("No power — no control").
2. **Lights draw power and can be switched.** The 14 parts with `ModuleLight` (`resourceAmount` 0.005–0.04 EC/s, read
   by `EcConsumerData`) are off by default [H]. A part-window action turns them on and off, an on light draws its
   rate, and an empty pool turns lights off.
3. **Panel tracking angle.** It is wrapped to (−π, π] (the angle went to 630° in plan 077) and saved and loaded with
   the flight.

## Problem

Plan 076 ticked the control-loss rule but never enforced it, and lights draw nothing. The tracking angle grows without
bound and is not in flight saves (backlog `electric-charge-part-two.md`).

## Solution

- **Control.**
  - One predicate, `HasControlAuthority`: crew aboard any part, or ElectricCharge above zero while some command part
    (`CommandModuleData.HasCommandModule`) is aboard.
  - Applied where the controls are built for the step: input zeroed, assist suspended, stage requests refused (with
    a HUD message), throttle held.
  - The rule reads the pool after the step's draws, so a probe that empties mid-step loses control the next step
    [H].
- **Lights.**
  - Per-part on/off state on the vessel (like chute state). It is partitioned on staging and decoupling, and saved
    and loaded.
  - The draw joins the existing EC consumer sum when on. When the pool is empty, lights switch off.
  - A part-window action "Lights on"/"Lights off", and an action-group toggle if action groups exist for lights.
  - The light presenter, if the renderer has one, shows the state. If none exists, say so; drawing the light is a
    follow-up.
- **Tracking angle.** Wrapped on every update. Saved per panel part, with the same node pattern as chute or
  temperature state.

## Verification

- Sim tests:
  - unmanned with EC: control;
  - unmanned at 0 EC: inputs ignored, assist off, staging refused, throttle held;
  - crewed at 0 EC: control;
  - recharging restores control;
  - a light on draws its rate and off draws nothing;
  - an empty pool turns lights off;
  - light state and tracking angles survive save/load;
  - the angle is wrapped.
- Live: a probe-only craft in orbit with EC drained (harness) does not respond to pitch input. With a panel in the
  sun it recharges and responds again. A light toggled on shows its draw in the Resources tool.

## Outcome

- **Control.** `HasControlAuthority` (`DemoFreePlaySession.Power.cs`) is true with crew aboard, or with a command part
  and charge above zero.
  - It is not judged, so true, for: no catalogue, unlimited propellant, clamp-held, EVA, and craft with no EC storage.
  - `ApplyControlAuthority` zeroes rotation and translation input, refuses staging, holds the throttle and suspends
    assist (the player's toggle is kept).
  - The HUD message "No power — no control" is said once on loss and on each refused stage.
- **Lights.** `WorldVessel.LightStates` is split, merged and saved (`PERIAPSIS_LIGHT_STATES`). The draw goes into all
  three EC paths. An empty pool turns lights off. The part action is "Lights on"/"Lights off". There is no renderer
  light yet, and no action groups exist.
- **Tracking angle.** `PanelTrackingState.WrapAngle` keeps it in (−π, π], and it is saved as `PERIAPSIS_PANEL_ANGLES`.
  Fixed on the way: on resume, the default craft's tracking overrode the saved angles.
- **Tests.** 32 in `EcControlAndLights121Tests`. Three older test craft gained a `ModuleCommand` with no draw: they
  had storage but no command part, which the rule reads as uncontrolled. `dotnet test`: Data 711, Sim 1944.
- **Live.** Harness: `DrainCharge`, `SetLights`, `ControlStatus`.
  - Stock "Ion-Powered Space Probe" in a 100 km orbit:
    - powered, full pitch for 3 s gives 1.000 rad/s;
    - with the pool drained before every step, full pitch for 2 s gives **0.000 rad/s**;
    - recharged, full pitch for 1 s gives 0.967 rad/s.
  - Stock Bug-E Buggy: `SetLights(true)` switched 2 spotlights, and the draw rose 0.068 → 0.148 EC/s (+0.04 each);
    off returned it to 0.068.
- **Not checked live.** The probe read 1.5 EC/s of generation before and after a 900 s coast, so the dark side was not
  reached (or the readout shows capacity). The shadow test exists (`ElectricalSystem.FindOccluder`). The drained case
  was set up by draining each step instead.
