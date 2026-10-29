# 741 - A person switched to is turned to the camera

Owner request 2026-10-29: "switching from craft to a kerbal, should align kerbal with the camera". The case that was hit: a stranded crew member floating alone in orbit (a rescue target, a separate EVA vessel that was never the player's crew), switched to with the vessel switch from the player's craft.

## Goal

When control moves to a person who is outside, the person turns to the camera: heading along the camera's horizontal forward (so forward walks away from the camera, the camera is behind them), head up. No jump of the camera.

## What the original does

Going outside from a hatch, the original places the person facing along the hatch and leaves the camera where it is; switching to an existing person leaves their facing as it was; they turn to the camera's heading only when the player moves them. `[H]`, from memory of play, not measured. The owner's wording overrides the default here (AGENTS.md: an owner design choice that improves on the original is recorded as such). Going outside already turned the person to the camera (plan 575); this plan extends the same rule to every switch.

## Solution

- `DemoFreePlaySession.SwitchControlTo` ends with `AlignPersonToCamera`: when the new primary is a person (`VesselKind.Eva`) who is not holding a ladder and not limp, and the head has given a camera direction (`EvaCameraForward`, set each frame from the orbit camera), the attitude is set by the plan 575 rule: standing on the ground, feet on the ground normal and heading = camera forward without its vertical part (`FacingAlongCamera`); otherwise (space, air) head along the camera's up, back to the camera (`FacingAttitudeAbout`). Landed with no heading (camera looking straight down) keeps the old facing.
- This covers any person vessel: the player's own crew, a rescue target (also one that was only a rails record), a switch from another person. Going outside goes through the same function and then sets its own attitude (unchanged).
- The camera does not move (it already follows the controlled vessel), so it ends behind the person with no jump; the head draws the person in the new attitude at once.
- No camera direction (headless, tests) leaves the person as they were.

## File changes

- `sim/Presentation/DemoFreePlaySession.Eva.cs`: `AlignPersonToCamera`, called at the end of `SwitchControlTo`.
- `tests/Periapsis.Sim.Tests/EvaSwitchAlign741Tests.cs`: new (ground headings, no camera, orbit, rails record).
- `godot/Scripts/EvaCheck.cs`: harness hooks `PERIAPSIS_EVA_CAM_YAW` (camera yaw before going outside) and `PERIAPSIS_EVA_SWITCH_YAW` (turn the camera, switch to the craft, put the person on rails, turn again, switch back, measure).

## Outcome

- `-harness eva` (Kerbal X, `-site pad` and `-site orbit`, `PERIAPSIS_EVA_CAM_YAW=40`, `PERIAPSIS_EVA_SWITCH_YAW=90`): heading of the drawn person against the camera's view direction about their up, in degrees: going outside pad 0.0, orbit 0.003; after the switch back with the camera turned a further 135 degrees and the person a rails record: pad 0.003, orbit 0.041; head against camera up 0.004 and 0.046 (off the ground; the pad person had become a rails record so the free-space rule applies, a standing person keeps feet on the ground, see the tests). Screenshots in the session scratchpad.
- Harness lesson: set the camera, wait about half a second, then switch; the orbit camera takes a turn over a few frames, and a same-frame read measured 43 degrees off.
- Sim tests: `EvaSwitchAlign741Tests` (4 cases plus 3 ground headings).
