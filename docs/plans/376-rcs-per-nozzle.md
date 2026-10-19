# 376 - RCS fires only the nozzles that help the command

**Status:** DONE (2026-10-19). Shared `sim/Physics` and the Godot head (Unity frozen, ADR-017). Branch `376-rcs-per-nozzle`.
Also carries two small owner items: gear lamp glow (plan 373 follow-up) and the Messages window's close button.

## Problem

Owner: with RCS on, every thruster direction fires and every nozzle shows a cone.

## Cause (physical, not only visual)

Translation was already per nozzle (`TranslationForce`: duty = projection of the nozzle's push on the command, only when positive). The **rotation** path was not (`FlightControls.ControlTorque`, the RCS share): it gave **every** nozzle the same aggregate duty as soon as its torque axis had any component along the demand, fired it **backwards** (`-Direction`) when that component was negative, and charged propellant as that duty times the thrust of **all** thrusters. So a pitch or roll command lit all nozzles with a nonzero lever arm, and opposing nozzles both fired (their force was reported as a residual, plan 142). The head only drew the sim's duty arrays, so the cones were the sim's truth.

## Solution

1. `sim/Physics/RcsAllocation.cs` (new): `Duties(thrusters, translation, rotation)` = per nozzle `clamp(dot(push, translation) + dot(unit torque axis (lever arm x push), rotation), 0, 1)`; a nozzle must also be at least 0.25 aligned (cosine) with one of the commands, so a small off-axis share does not light the craft at a sliver of duty; the signed sum means opposing nozzles never both fire. `Force` and `MassFlow` (each nozzle's fired thrust over its own Isp) read the same duties.
2. `ControlTorque` converts the RCS share of the torque to per-axis fractions of capacity and allocates through it; the force residual and the propellant flow come from the duties (so propellant matches the fired thrust). The applied torque stays the idealised controller's demand (unchanged). `TranslationForce` uses the same alignment floor. The heads' cones already read the session's duty arrays, so they now show exactly the fired nozzles.
3. Plan 142's residual: it used the "a nozzle fires either way round" model; those expectations are rewritten (the drift now comes only from nozzles that push the way they fire; magnitudes in the tests).
4. Gear lamp glow: the stock flare materials carry a tint of alpha 0 (Godot's additive blend multiplies by it), so the flare quad drew nothing; each flare surface gets a copy with alpha 1 and colour at 55 %. The lens emission is boosted (x3; the stock lens masks are dim). A lit light gets a soft additive camera-facing sprite (`EffectShaders.LightGlow`, grows with distance) so every lamp reads as a bright point from afar; flare and sprite are drawn only while lit and never highlighted.
5. Messages window: the X button is removed (the rail button toggles it like the other windows).

## Tests

`RcsPerNozzle376Tests`: translate +X on a four-block ring fires exactly the four +X nozzles and the mass flow is their thrust over Isp; pure roll fires only the four tangential nozzles in the roll sense with a cancelling force; pitch propellant equals the fired thrust and is far below every nozzle; opposing nozzles never fire together (three mixed commands). Plan 142, `ControlAuthority` and `AsymmetricCraft281` rewritten where they pinned the old model.

## Verification

Harness `-harness rcs -site orbit` (Kerbal 2, temp saves and settings): fails empty; on a right translation 32 of 44 nozzles puffed before the change in the same scenario was every one with alignment, now 12 translation nozzles plus the assist's counter-torque nozzles only. `gearlights` with `PERIAPSIS_LIGHTS_SCRIPT=aeris` at night: lens and flare lit, plus far shots (`lights-gear-far40-on.png`, `-far150-on.png`). Pictures are not committed.

## Risk

| Concern | Mitigation |
|---|---|
| Alignment floor 0.25 and glow sizes are `[H]` | Constants |
| Torque is the demand, not the sum of the fired nozzles | Unchanged idealisation |
