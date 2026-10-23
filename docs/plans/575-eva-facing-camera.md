# 575 - EVA: face the camera, jetpack ramp, science window on other craft

Owner decisions, 2026-10-23.

## Items

1. **Orientation on stepping out.** "When a crew member goes EVA, it should rotate to be in line with the camera and not the craft", and "the head is up and the feet down".
   - On the ground: feet on the ground normal, only the heading follows the camera (back to the camera, forward moves away).
   - Off the ground (space, air): the person takes the camera's whole orientation: head along the camera's up, back to the camera, so they look upright on screen however the craft is rolled.
   - On a ladder at go-EVA: keeps the ladder's orientation. On letting go of a ladder the same rule runs (over a landed host: feet down and heading; otherwise the camera's orientation).
   - Instant, not smoothed (the figure appears at that moment; the release is also instant, a smooth ~0.3 s turn there is a later refinement).
   - `DemoFreePlaySession.EvaCameraForward` / `EvaCameraUp` (inertial; the head sets them each frame from `FlightInput.CameraForward` / `CameraUp`, which Boot fills from the orbit camera through the docs/23 axis map), `FacingAlongCamera` and `FacingAttitudeAbout` are the rules.
2. **Jetpack ramp.** A tap is a small push, a hold ramps up, release drops at once, per axis (translation and rotation). `EvaJetpackRamp`: `StartFraction` 0.2 at key down, full after `RampSeconds` 0.75 s [H]; reversing restarts. Free flight, jetpack input only; fuel use follows the input given.
3. **Science window on another craft while on EVA.** Already in the sim (plans 430, 452: reach-gated take data, run, reset, repair actions with refusal texts, `AddCrewSkillActions`). The gap was the head: a right click on another craft's part opened the vessel menu (plan 416), not the part window. Now, with a person controlled, a right click on a craft's part opens the part window like a left click (`Boot.cs`). Scientist reset of a spent single-use experiment (Mystery Goo, materials bay) now needs the install's `ScienceResetSkill` level of the Scientist trait (`CrewTraits.ScienceResetRefusal`: "Needs a level N scientist"; before, any scientist aboard).
   - Repair (engineer level per part kind, `CrewTraits.*RepairRefusal`) is unchanged and reaches other vessels' broken parts through the same window.

## Outcome

- Sim tests (`EvaFacingRamp575Tests`): heading equals the camera's horizontal part on the ground; in orbit with the craft rolled 0, 90 and 180 degrees the person's up and back are within 3 degrees of the camera's; tap/hold/release of the ramp. `EvaLadder214Tests`: release over a landed host gives feet down and the camera heading. `EvaScienceReset575Tests`: rule text; install-backed, a pilot beside the pad's goo is refused ("scientist" in the reason), a scientist resets it and runs it again. `EvaControls358Tests` "forward accelerates by the cfg power" now measures the second second of a hold.
- Harness (`-harness eva`, Kerbal X, low quality): orbit, `facingVsCameraHeadingDegrees` 0.004 and `drawnUpVsCameraUpDegrees` 0.004; on the pad (`-site pad`) heading 0.0, up 14.3 from the camera's up (feet on the ground, as intended).
- Not checked in the harness: the right-click window itself (no click pushed on a neighbour craft's thermometer), and a repair through the window; both sit on sim paths that existing tests cover (plans 430, 452).
