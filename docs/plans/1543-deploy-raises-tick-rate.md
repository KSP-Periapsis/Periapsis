# Plan 1543: a deploying part raises the physics rate

**Branch:** `1543-deploy-raises-tick-rate`. **Status:** implemented (owner pre-approved 2026-11-07).

## Goal

Owner: "Deploying antenna is choppy in orbit, that should temporary up physics ticks." In empty space the physics runs at the low rate (10 Hz, plan 1494). A deploy clip (antenna, solar panel, radiator, leg, bay, drill, experiment door) is posed from the sim's deploy fraction, which advances once per tick, so at 10 Hz the clip steps every 0.1 s.

## Design

- `PhysicsRateReason.PartAnimation` (512) and `PhysicsRateInputs.PartAnimating`; `PhysicsRateSelector.Reasons` maps one to the other. Same governor: up at once, down 3 s of real time after the last advancing step.
- The flag is read, not scanned. `StepDeployStates` already walks the deploy-state dictionary every step; it clears `_deployMovingInStep` at its head (primary vessel only) and sets it when a state's phase or progress changed. `ReadPhysicsRateInputs` passes it on; `ResetRateTracking` clears it. A craft with no deployables reads one false boolean.
- Plan 1495 said a deploying part's animation "has no sim path to read": wrong, the deploy fraction is sim state (`DeployState`), stepped by `StepDeployStates`. Corrected here.
- The step that finishes a deploy sets the flag too (the phase changed), so the last pose is drawn at the high rate and the 3 s hold follows.

## Not done: drawn-clip interpolation

The head draws `part.DeployFraction` of the latest tick (`DeployNodes.Apply`); `PoseBlend`/`CaptureFrame(blendAlpha)` cover roots only. Interpolating the clip time would need the previous tick's fraction in `RenderFrameSnapshot` (a contract change with two consumers) and a per-part blend. With the high rate held while a clip moves, a 3 to 5 s clip advances at 30 Hz or more, so the extra work buys nothing visible. Left out on purpose.

## Tests

`DynamicPhysicsRateTests.Each_trigger_alone_gives_its_reason` (PartAnimation case); `PartActionSessionTests.DeployInProgress_AddsThePartAnimationRateReason_UntilItEnds` (30/10 Hz session, flag absent before, present while the panel extends, absent after it is extended).

## Files

`sim/Presentation/PhysicsRate.cs`, `DemoFreePlaySession.PhysicsRate.cs`, `DemoFreePlaySession.Servos.cs` (the field), `DemoFreePlaySession.cs` (`StepDeployStates`); the two test files above.
