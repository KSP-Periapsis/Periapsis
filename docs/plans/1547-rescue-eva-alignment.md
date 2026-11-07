# 1547: a person stepping out is aligned with the camera, not held to the hatch ladder

**Fixes:** plan 1545 item 3 (EVA from a rescue vessel "somewhat aligned, but off at an angle").

## Problem

Owner, 2026-11-07: going on EVA from a rescue-contract vessel puts the person at an angle to the camera; it should be aligned (forward and up the camera's) as from other craft. Plan 1545's sim test could not reproduce it because it switched the ladder start off (`EvaStartsOnLadder = false`).

## Diagnosis (measured, Godot head, stock install)

`-harness eva -site pad -eva-script rescue` (new script, `EvaCheck.Rescue.cs`): the camera is turned (yaw +50, pitch +20), the person goes out with the game's defaults (ladder start on), and the angle of the drawn person's forward and up to the camera's is read at the exit, 1.5 s later, and (if held) after letting go.

| Source | Exit forward / up off the camera | After letting go |
|---|---|---|
| stranded cabin (`SpawnStrandedCabin`, switched to) | 150.2 / 56.4 deg | 0.2 / 0.2 deg |
| launched pod put in the same orbit (`PERIAPSIS_EVA_RESCUE=pod`) | 39.7 / 43.5 deg | 0.2 / 0.2 deg |

Cause: every stock pod has a ladder at its hatch, and a person who steps out of such a part starts holding it (plan 420), in the ladder's pose (facing the rungs, head along the ladder). That pose is not the camera's. A launched pod reads right only when the camera happens to sit behind it; a stranded cabin is seen from anywhere. The plain exit (plan 575/741 rule) already aligns exactly.

## Change

`GoEva` takes the ladder start only when the head's camera direction is unknown (`EvaCameraForward` null: headless, tests) or `EvaCameraBeforeLadder` is false. In the game the camera is always known, so the person takes the hatch exit aligned with the camera (0.01 deg) and grabs the ladder with the grab key. **Owner-visible consequence (a design choice for the owner to confirm or reverse):** a person no longer starts out holding the ladder in the game; the other way to satisfy "aligned" is to move the camera, which cannot give the person's up (the camera's up is the world's, the ladder's is the pod's axis).

## Reversed by plan 1549 (owner, 2026-11-07: "should start on the ladder")

`EvaCameraBeforeLadder` now defaults to false: a person steps out holding the hatch ladder as in the original, and is aligned with the camera on letting go (0.2 deg, measured above). The text and numbers below describe the 1547 behaviour with the flag on.

## Outcome

Rescue cabin: 0.01 / 0.02 deg at the exit, 0.23 / 0.25 deg after 1.5 s; launched pod 0.01 / 0.01, 0.23 / 0.25. Test: `EvaLadderSituation520Tests.A_person_stepping_out_with_a_camera_is_aligned_with_it_and_not_put_on_the_ladder` (install tier).
