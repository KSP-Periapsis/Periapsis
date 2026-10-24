# Plan 607 — A craft left on EVA keeps its wheel physics

**Branch:** `607-left-craft-physics`. **Owner decision (2026-10-24):** full physics (wheels, suspension, slopes, brakes) for a craft its crew left, only while it is within about 200 m of the controlled vessel (the person); beyond that plan 586's slide, with a clean hand-over both ways (no jump, no velocity loss). Defaults follow the original game (every loaded vessel's wheels are simulated).

## Problem

Plan 586 kept a landed craft moving when control left it, but as a flat slide: no wheels, no suspension, no slopes (a rover left on the Mun's slope crept and slid wrongly), and brakes only as a fixed deceleration. Plan 604 had to raise its start speed to 0.5 m/s because the slide re-seated a parked craft on its lowest box (0.3 m above where its wheels rested) and boarding made it jump.

## Fix

- `DemoFreePlaySession.LeftCraft.cs` (new): a wheeled craft (at least one wheel that is not a leg) whose person steps out (`SwitchControlTo`, new primary a person, outgoing landed, not floating, within 200 m) is listed in `_rolling` with a `LeftCraftBody` (contact elements, hull points, friction anchors, spin). Each bubble step `StepRollingCraft` first asks `UseLeftCraftContact`: while the primary is closer than `LeftCraftFullPhysicsMetres` (200 m, the bubble's unpack range; 220 m to leave, so the edge does not flap) and the step is at most 0.25 s, `StepLeftCraftContact` runs the controlled vessel's own solver (`GroundContactDynamics.Step`, 50 ms outer chunks, 2 ms substeps) in the body-fixed frame: gravity plus the rotating-frame term, the craft's wheel and hull contacts, no driver input, brakes from the latch saved when control left (`_craftSwitches`). `RebuildContactElements` now calls a shared `BuildContactElements` so both use one rule. The craft is never "held" while near: parked with its brakes on it stays by static friction; without them it rolls as the controlled one does.
- Hand-over: contact -> slide: the craft's height over the surface is kept (`_leftHeight`) and the slide and the hold use it instead of re-seating on the lowest box; its ground velocity carries over (the slide only starts to slow it). Slide -> contact: the solver starts from the craft's pose with fresh anchors. A craft that was held (slide stopped it, or the person went past the pack range) wakes with its wheels when the person comes back within 200 m (`TryResumeLeftCraft`; only crafts that have a saved switch state, i.e. left on EVA). Boarding takes it out of `_rolling` and `_leftBodies`.
- The person must come back to board: the unchanged boarding rules apply.
- Legged landers, pods and anything without a wheel keep plan 586/604 behaviour (held, or slid if moving above 0.5 m/s).

## Outcome

`LeftCraftWheels607Tests` (Prospector Rover on the Mun at 10, 20, a slope: it creeps without a brake): braked, 0.05 m in 30 s with all four wheels loaded; unbraked, 41.271 m in 30 s, identical to the controlled rover on the same slope; crossing 230 m away and back: speed 0.748 -> 0.738 m/s across the hand-over, height steady to 0.0000 m per step, wheels take it again; boarding after wheel physics or after the slide: peak vertical speed under 0.07 m/s, height unchanged. `BoardingJump341Tests` and `EvaRollingCraft586Tests` stay green. Harness: `-harness rover-terrain -rt-left brake|free` (`PERIAPSIS_HARNESS_SECONDS=32`), numbers in the JSON's `leftCraft`.
