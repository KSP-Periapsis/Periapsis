# 732 - FXModuleConstrainPosition: a turbofan's nozzle follows its gimballed nozzle point

**Fixes:** known-bugs entry "Parts: the afterburning turbofan's nozzle does not vector" (deleted from the list).

## Problem

The `J-404 "Panther"` (`jetEngineAfterburning.cfg`, part `turboJet`) vectors its thrust and its exhaust plume with the gimbal, in both Dry and Wet mode, but the drawn nozzle does not move. Owner report 2026-10-28.

## Measurements and causes

Model tree of the part (the `.mu` as built by the head, rest pose, part-local metres): `Gimbal` at y 0.75 holds `NozzlePoint` (0.625 above the pivot), `thrustTransform` and `smokePoint`; `Nozzle` (y 1.375, holding the nozzle meshes `NozzleOuter1/2`) and `NozzleInner` are siblings of `Gimbal`, not children. The head turns `Gimbal` (`PartPoseNodes.ApplyGimbal`), which carries the plume (it hangs under it) but not the sibling `Nozzle`. The config's `FXModuleConstrainPosition` (`matchPosition = true`, `matchRotation = false`, `CONSTRAINFX { targetName = NozzlePoint; moversName = Nozzle }`) is what ties them: every frame the original puts `Nozzle` at the world position of `NozzlePoint`. Nothing in our code read that module.

The only other stock part with the module is the small and medium landing gear (`GearSmall`, `GearMedium`): `matchRotation = true`, `SteeringActuator` (the scissor link's upper end) follows `SteeringPivot`. Read at once, at rest, the two share a world orientation (0 to 2.4e-6 degrees over 1,950 frames of the Aeris 4A's small gear), so reading it changes nothing until the wheel steers.

## Change

- `data/Parts/ConstrainPositionData.cs`: `ConstrainPositionData.TryParse` reads every active `FXModuleConstrainPosition` into `ConstrainSpec` pairs (target, mover, matchPosition, matchRotation); a block with both switches off or an incomplete pair gives nothing.
- `godot/Scripts/PartPoseNodes.cs`: `Capture` resolves the pairs to nodes (`Constraints`; a twin engine pairs one-to-one in model order) and keeps the part's poses object alive for them; `ApplyConstraints` sets the mover's local transform so its world position and/or rotation equals the target's, through the parent's world transform (so a flipped Radial twin, plan 638, and a retracting gear need no case), writing only when it changed.
- `godot/Scripts/VesselNodes.cs` `PosePart`: `ApplyConstraints` runs after the gimbal, deploy, wheel, surface and servo poses of the frame, as the original's late update does, so a Dry/Wet nozzle clip that rewrites `Nozzle` is overridden in its position as in the original.
- Not done: `FXModuleLookAtConstraint` (the gear's scissor links) stays unread; it is a different module.

## Tests

- `ConstrainPosition732Tests` (data): the position-only block, the rotation block, a part without one.
- Harness `gimbal-sense` (`GimbalSenseCheck.MeasureForcedConstraints`): any craft with a position constraint has its gimbal posed by hand to 8 degrees pitch and 5 degrees yaw, and the constrained node must move with its target within 2 mm, the target having moved at least 1 cm; `forcedConstraints` in the JSON, exit 1 otherwise. Independent of the engine burning, since the stock craft with this engine cannot lift itself on the pad.

## Outcome

Measured with the Aeris 4A with both turbofans replaced by `turboJet` (`-harness gimbal-sense`, `forcedConstraints`): before the change the nozzle moved 0.0000 m while its target moved 0.1027 m (both engines, the second one the flipped twin); after, the nozzle moved 0.1027 m, follow error 0.00000 m. The nozzle slides sideways with the pivot arc, since the config constrains position only (the nozzle meshes do not turn; the plume and thrust do). Gear rotation constraint at rest: 0 to 2.4e-6 degrees off.
