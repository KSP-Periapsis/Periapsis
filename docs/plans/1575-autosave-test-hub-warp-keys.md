# Plan 1575: a flaky autosave test, and the warp keys in the space centre

## Problem

1. `AutosaveRotationTests.An_autosave_right_after_another_replaces_it_without_pushing_the_older_ones_down` failed in a full-suite run on `9fd80f88` and when re-run alone elsewhere.
2. Owner, 2026-11-08: in the space centre the time-warp keys `.` and `,` do nothing; only the warp bar's buttons change the rate. The tracking station already had the keys (plan 725).

## Diagnosis

1. No commit broke it. `sim/Save` has no change since plan 1534 and the rotation code is unchanged since plan 850; the test passes on `origin/main` (`ff4cdfe1`) run alone with and without the install, so a bisect over 1560 to 1572 has nothing to find. The test's "right after" is the wall clock: `RotateAutosaves` leaves a persistent save written under `AutosaveRotateMinSeconds` (1 s) ago in place, and the test relied on the second `WriteSavePoint` finishing within 1 s of the third call. On a loaded machine (several agents, a full suite) it took longer, the rotation shifted `autosave-1` down and the assertions failed. The intended behaviour (plan 850) is unchanged; the test was racing it.
2. `RunTrackingFrame` polled the warp keys (`PollStationWarpKeys`); `RunHubFrame` never did. Plan 1566's alarm window takes no key focus (its buttons and pickers are `FocusMode.None`; only the name field is a `LineEdit`, and `KeyBindings.IsHeld` already refuses a polled key while a `LineEdit` has focus).

## Change

- Test: the `aged: false` case stamps the previous persistent save as written now, instead of trusting the clock.
- `sim/Presentation/WarpKeyEdges`: the station's poll made pure (one press per key, `flight.warp_faster`, `_alt`, `flight.warp_slower`, `flight.warp_reset`, `_alt`, the flight's ladder through `FlightInputRules.NextWarp`; an `active` flag that swallows a key held while another window owns the keyboard).
- `Boot.Hub.PollHubWarpKeys(active)`: used by `RunHubFrame` (active when no editor, settings window, craft picker or pause menu is open) and by the station (`PollStationWarpKeys`).

## Verification

`WarpKeyEdgesTests` (4), `AutosaveRotationTests` (7). `-harness hub` presses Period and Slash in the hub: the rate goes 1 to 10 (bar "WARP 10x") and back to 1 (`warpKeyFaster`, `warpKeyReset` in `harness-hub.json`). The station's existing `warpKey_*` checks stay as they were.
