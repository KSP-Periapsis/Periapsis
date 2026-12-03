# 1988: the clip's last frame, and the seismic hammer mounted as a player mounts it

**Status:** item 1 fixed with a unit test. Item 2: the fixture is corrected, but `DMagicSeismicTests` still fails at the thump (line 130 after the plan's edits, the same assertion as before). The ray direction is recorded below and the work stops there, as the plan asked. Branch `1988-clip-end-and-hammer-mount` from `origin/experimental-native-modssupport` (plan 1986's head). Not pushed.

## Goal

Plan 1986 left two items open: the stand-in `Animation` skips a non-looping clip's last sample, and the seismic hammer's casing lies flat because the test craft hangs the hammer under the pod with its local Z up. Success is a finished non-looping clip posing its end frame, and a test fixture that mounts the hammer the way a player does, so that the thump ray can point at the ground.

## Problem

**Clip end.** `Animation.AdvanceStates` moves a state's time, and a `Once` state that reaches its end was disabled and rewound inside that call. `Animation.Sample` then skipped it, so the pose stopped at the sample before the clip's end, one tick short. Unity's `Once` (and `Default`, which the stand-in treats as `Once`) holds the last frame at the end and stops; `ClampForever` already sampled its end because it never disables.

**Mount.** `thumper.cfg` (`dmSeismicHammer`, in the mod-test install) sets `attachRules = 0,1,0,0,0` (surface attach, no stack) and `node_attach = 0,0,0.0525, 0,0,-1`. The hammer is therefore a surface-attached part whose local -Z is its attach normal, and its casing's forward follows its local +Y. The test fixture placed it at `pos = 0,0,-0.7` with identity rotation under the pod. The sim's vertical is craft +Z, so the hammer's local Z was world up and its local Y lay flat, and the casing never pointed down. The fixture's own comment already said the part should stand "upright as it is surface-attached (its own +Y up)", so the fixture was not doing what the comment says.

## Solution

- **Clip end (`modhost/Stubs/UnityEngine.AnimationModule/Animation.cs`).** A `Once` or `Default` state that reaches its end now has its time set to the end (the start for a reversed clip) and is queued. `Sample` poses every enabled state as before, then stops the queued states and rewinds them. A state started again (`Play`, `Blend`) before its queued stop keeps playing. `Loop`, `PingPong` and `ClampForever` are unchanged.
- **Mount (`modhost/Tests/DMagicSeismicTests.cs`, the craft text in `Fly`).** The hammer sits on the pod's +X side at `pos = 0.7,0,0`, with the quaternion `0.5,-0.5,-0.5,0.5` (local +Y to craft +Z, world up; local -Z to craft -X, toward the pod). The pod keeps its identity rotation. The rotation is a proper rotation (determinant +1), checked by hand against the quaternion's matrix. The pod test (`AddPod`) uses the same `Fly` and so mounts its pod the same way.

## What the thump does now (measured)

With temporary logging in the stand-in's `Physics.Raycast` (reverted, not in the diff), `The_seismic_hammer_alone_loads_arms_and_scores_from_its_dll` logs two rays:

| Ray | Origin (stand-in, Y up) | Direction | Max | Hit |
|---|---|---|---|---|
| 1 (probe, straight down) | (-1.0, -0.1, -0.4) | (0.0, -1.0, -0.1) | 4.83 | yes |
| 2 (thump, after the clip finished) | (-0.9, -1.3, -0.5) | (0.8, -0.5, 0.3) | 3.06 | no |

The thump direction is 60 degrees from straight down (30 degrees below horizontal), so it misses. The hammer's score (0.400) and its arming match the reference, so only the thump geometry differs. The clip has finished by the time of the thump (the test runs 12 s after the arm), so this is the rest pose. The casing's forward at rest is therefore not vertical with the mount above, which points to the rest pose of the arm (the `ThumperBody` counter-rotation not cancelling the arm exactly at the clip's end) or to the pod leaning on the pad. Which of these it is was not measured, and the plan stops here as asked.

## Files changed

| File | Change |
|---|---|
| `modhost/Stubs/UnityEngine.AnimationModule/Animation.cs` | Once/Default states pose their end frame before they stop (queued in `AdvanceStates`, stopped in `Sample`); `Play` and `Blend` cancel a queued stop |
| `modhost/Tests/StandInAnimationTests.cs` | New: Once poses its end and stops; Once short of its end keeps playing; ClampForever holds its end |
| `modhost/Tests/DMagicSeismicTests.cs` | Fixture: hammer surface-mounted on the pod's side with local +Y up |
| `docs/plans/1988-clip-end-and-hammer-mount.md` | This plan |

## Checks

- `StandInAnimationTests`: 3 of 3 pass (corpus not needed).
- `DMagicSeismicTests` (corpus `KSP-modtest`, run alone): 0 of 2 pass; both fail at the thump assertion, as before. The arm, arming and score are unchanged (0.400 alone; the pod test stops at the same line).
- Regression (corpus): `B9AnimationFromDllTests`, `DMagicLaserFlightTests`, `NativeFlightWorldTests`: see the hand-back.
- Quick tier and warning counts: see the hand-back.

## Future enhancements

1. Measure the casing's forward and the pod's up vector over the whole clip, to separate the arm's rest pose from a pod that leans on the pad.
2. Check the `Default` wrap mode's `[H]` assumption in the stand-in against a clip that sets its own wrap mode.
