# 1706: modhost DMagic dead buttons: the surface laser's deploy opens nothing

**Branch:** `1706-modhost-dmagic-dead-buttons` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only), squashed onto it.
**Task doc:** `1706-modhost-dmagic-dead-buttons-task.md`. **Follows:** plan 1691 (census gaps: "DMagic: 4 presses show nothing (animation)").

## Problem
Plan 1691's part sweep (`-mods-part-sweep`, DLL modules through the stand-ins) listed DMagic presses that showed nothing. Re-running the sweep on the
current head (plan 1706, install copy of `KSP-modtest`): 6 DMagic presses, 2 refused (correct: the magnetometer and the telescope in atmosphere or on the
surface), 3 with no visible change:

| Part | Button | What the stand-in does (probe, same DLL route) |
|---|---|---|
| `dmsurfacelaser` | Systems Check (`External:0:e:deployEvent`) | Plays the `laserBlast` clip (5.29 s). The part never opens: the DLL leaves `IsDeployed` False for a one-way clip, and the session only moves the part's deploy state when `Deployed` changes. **Real bug.** |
| `dmsurfacelaser` | Collect Laser Data (`ScienceRun:0`) | Plays the clip, waits `waitForAnimationTime` = 4 s, then files the result (probe: 1 result, amount 18, subject `dmlaserblastscan@KerbinSrfLandedLaunchPad`). Correct as the original. The sweep read the window 0.3 s after the press, so it looked empty. |
| `dmscope` | Toggle Shutter (`External:1:e:toggleEvent`) | Plays `scopeShutter` (2.08 s) and sets `IsDeployed` True; the part opens. Works. Its window shows no readout, so the sweep reads it as nothing. |

Plan 1691 counted 4 such presses in its run; this run has 3 non-refused ones (the 4th was a refusal counted as nothing visible).

## Cause
`DemoFreePlaySession.ExternalModules` (the step that follows an external module's deploy state) plays the part's clip only when `IExternalPart.Deployed(k)`
changes. `NativePart.Deployed` reads the DLL's `IsDeployed` (DMagic's two-way clips set it). DMagic's laser is a one-way clip (`oneWayAnimation = true`,
the start event "Systems Check"): the DLL plays the clip and never sets `IsDeployed`. So the clip plays in the stand-in and nothing in the picture moves.
The part's raw config has the experiment and the `ModuleAnimateGeneric` the session needs (the adapted definition does; probe: `ExperimentOpensPart` true),
so the session path itself is intact.

## Fix
`modhost/Runtime/NativeModuleProvider.cs`, `NativePart.Deployed`: for a module with `oneWayAnimation = True`, the part counts as deployed once its clip
has started (any of the part's animators with that clip enabled or past time 0). Latched in `_oneWayStarted`, so the clip ending does not retract the part
(the session would otherwise play the retract). Two-way modules are unchanged.

## Harness
`godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs` (part sweep):
- A press's effect is read 0.3 s after the press, or, while nothing has changed, up to 6 s (the laser files its result after its 4 s clip; a clip plays for seconds).
  A press that changes its part is read at 0.3 s, as before.
- The part sweep's scenario budget is 1500 s (`PartSweepTimeoutSeconds`, set in `AddModPartSweepScript` through the scenario's `_timeoutSeconds`). The
  first two runs with a flat 6 s wait per press ran past the 600 s budget (`did not finish in time`).
- The part's deploy phase and fraction are part of the compared state (`deploy` in the diff), so an animation that opens or closes a part is recorded as
  what it did, not as "nothing visible". A toggle that only moves a clip now reads as a change.

## Tests
- `modhost/Tests/DMagicLaserFlightTests.cs` (corpus, Install tier): a surface laser on the pad. Systems Check opens the part within 0.5 s (phase Extending),
  it stays open after the clip ends (15 s later), Collect files a result after the wait (nothing at 1 s, a result at 7 s).
- Existing: `DMagicFromDllTests`, `NativeFlightWorldTests` (the scope/boom paths) must stay green.

## Outcome
- Part sweep (`-mods-part-sweep`, the install copy of `KSP-modtest`, pre-rebase base `f5ce8382`): `passed: true`, DMagic 6 pressed, 0 threw, 2 refused
  (the magnetometer and the telescope, both correct), 2 nothing visible (the two refused). Before: 3 non-refused presses showed nothing. Now:
  Systems Check `deploy: Extending 0,33` (the laser opens); Toggle Shutter `deploy: Extending 0,13`; Collect `deploy: Extending 0,14` (the result is filed
  at 4 s, after the first change was read, so the sweep line shows the open, not the result; the result is the test's check).
  Other mods: 0 threw; "nothing visible" remains for Kerbal Actuators' sample arm (15 of 15, the owner's rule: left out), and single presses
  (Near Future TransferResources, Firespitter/B9 TransferResources, SystemHeat slider) that the plan does not cover.
- Test: `DMagicLaserFlightTests` passes (corpus): the part opens within 0.5 s of Systems Check, stays open 15 s later, Collect files a result (amount 18 in
  the probe) after the clip. Targeted (`DMagic*`, `NativeFlightWorldTests`, `FlightHookTests`): 12 passed.
- Quick tier: three `Passed!` lines (Modhost 48, Data 1349, Sim 6171 + 1 skipped), 0 new warnings in the head and the test projects.
- Negative control: not run; the probe before the change showed `IsDeployed` False for the whole clip and the session plays the deploy only on a change.

## Not done
- A laser opened in one session is closed again after save and load: the DLL keeps no state for the one-way clip (`IsDeployed` stays False), so the
  latch is lost. Next: save the latch with the part's saved state.
- A second Systems Check press replays the clip in the stand-in, but the picture stays open (the part is already open, so no change is read).
- The sweep reads a press's first change; a result that files later (Collect's 4 s wait) is seen in the window only by the test.
- Kerbal Actuators' sample arm (owner's dependency rule) and the single-press "nothing visible" rows above are not in this plan.
