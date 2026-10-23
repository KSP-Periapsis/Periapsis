# 575 - EVA: face the camera, jetpack ramp

Owner decisions, 2026-10-23.

## Items

1. **Face the camera.** "When a crew member goes EVA, it should rotate to be in line with the camera and not the craft." The person stepping out (hatch or fallback exit) takes the camera's heading about their local up (ground normal when landed, radial up in space), back to the camera, so forward moves away from it. Position at the hatch and the up axis are unchanged. A person put on a ladder keeps the ladder's orientation (they face the rungs). Instant, not smoothed: the figure appears at that moment, so there is no turn to see. A camera looking straight along up has no heading and the hatch's outward direction is kept.
   - `DemoFreePlaySession.EvaCameraForward` (inertial, set by the head each frame from `FlightInput.CameraForward`, which Boot fills from the orbit camera: sim = (-bz, ... ) through the docs/23 axis map: sim = (x, -z, y) of the Godot forward), `FacingAlongCamera` is the pure rule.
2. **Jetpack ramp.** A tap is a small push, a hold ramps up, release drops at once, per axis (translation and rotation). `EvaJetpackRamp`: `StartFraction` 0.2 at key down, full after `RampSeconds` 0.75 s [H]; reversing restarts. Applied to the jetpack input in free flight; fuel use follows the input given, so it is proportional to the thrust actually produced.
3. **EVA science windows** (right click on a nearby craft's science part, EVA actions, scientist reset): not done in this branch, see Outcome.

## Outcome

Items 1 and 2: sim tests `EvaFacingRamp575Tests` (heading equals the camera's horizontal part on the ground for three directions; fallback; a 0.1 s tap gives under 40 % of the full impulse, a 2 s hold reaches 1.0, release gives 0, reversing restarts at 0.2). `EvaControls358Tests` "forward accelerates by the cfg power" now measures the second second of a hold (the first is the ramp). Eva/Crew/Airlock/Ladder/Hatch tests: 416 passed. `godot/` builds. No harness photograph of the facing was taken.
