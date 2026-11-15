# Plan 1696: high physics rate while an engine thrusts, and HUD readouts drawn between ticks

**Branch:** `1696-high-rate-while-thrusting-smooth-readouts`. **Status:** implemented, not merged.

## Problem

Owner report: during a steady full burn the physics drops to the low rate (10 Hz) about 3 s after the burn starts. Plan 1494's selector raises the rate for events (a throttle change, a stage press, input), but a steady burn changes nothing from one tick to the next, so no reason holds once the throttle has settled. The hold then runs out and the rate drops. At 10 Hz the flight readouts (altitude, speeds, apsides, the node's remaining Δv, the burn bar) step visibly, because they are read from the last tick only, while the picture was already drawn between ticks (plan 1485).

## Fix

1. **A thrust reason.** `PhysicsRateReason.Thrust` (1024) and `PhysicsRateInputs.ThrustActive`. The session feeds it from `IsThrusting`, which is one comparison of the last step's thrust acceleration (`FlightSession.LastThrustAccelerationWorldFrame`); no part scan per frame. A burn holds the high rate for as long as it lasts, and the governor's 3 s hold runs after it ends.
2. **HUD readouts drawn between the last two ticks.** The picture's blend (`PoseBlend`, `RenderBlendAlpha`) already takes the state before the last tick. The session now takes the HUD snapshot of that same state inside `StepFrame` (`_hudBefore`, only when `InterpolateRender` is on, i.e. the player's flight). `BuildFlightHudSnapshotBlended()` builds the current snapshot and blends it with `FlightHudBlend.Blend`, and `RenderUniversalTime` gives the UT the readouts show at the same alpha. `Boot.UpdateHud` uses both.
   - Blended: radar, sea-level and above-terrain altitude, surface, vertical and orbital speed, periapsis, apoapsis, target speed and distance, craft total Δv, the node's remaining Δv, the burn's remaining Δv and countdown, the landing seconds.
   - Taken from the later tick: everything that names the readout (situation, view frame, target kind, escape state, selected node, burn on or off, staging required), discrete values (throttle, TWR, counts), and the attitude and navball vectors (the navball has its own smoother, `NavballSmoother`).
   - A value present on one tick only is taken from the later tick. A readout that changes identity between the ticks is not blended at all.
   - Cleared with the pose: a hand `Step`, `ResetPhysicsClock`, `SetPhysicsRates`, `InvalidatePoseBlend` and a rails-warp frame drop the earlier snapshot, so the plain snapshot is drawn.

## Cost

One extra `BuildFlightHudSnapshot` per frame that runs a tick, on the player's flight (not in harness frames, which do not interpolate). The snapshot is the one the HUD already builds, so the frame does about one more snapshot build at 30 Hz. The blend itself is a copy of a record struct with about 15 lerps. This is the cost the owner's "keep the cost per frame small" asks about; it was not profiled separately (the `hud.build-snapshot` lap in the harness JSON would show it).

## Not in the flight HUD

The flight HUD has no time-to-apoapsis or time-to-periapsis readout (only the apsis altitudes, `HudText.ApoapsisValue`), so there is nothing to blend for "times to them". The UT readout is blended.

## Verification

- `dotnet test tests/Periapsis.Sim.Tests` for the new reason, the governor's steady burn, the blend (`FlightHudBlendTests`, including a session check that the blended radar altitude and UT are the halfway values between the state before the tick and after it), and the existing physics-rate and pose-blend tests (104 pass).
- Quick tier (`--filter "Tier!=Install&Tier!=Slow"`): Data 1346 passed; Sim had two failures, both by design of this plan, and are updated:
  - `A_long_vacuum_burn_at_the_low_rate...` now asserts the burn holds 30 Hz (it asserted a drop to 10 Hz during a burn, which is the bug).
  - `A_stage_press_and_a_throttle_change...` now cuts the throttle to zero before waiting for the drop, since a burn at 0.5 is itself a reason now.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- `-harness physics-rate -rate-script launch -site orbit -craft "Kerbal X.craft" -rate-seconds 12`: passed, 0 rate changes over the 12 s burn (high rate throughout; 338 ticks in 12 s).
- `-harness tick-smooth` (Kerbal 1, orbit): passed at 30, 60 and uncapped fps, ut/real 0.96 to 1.00, p95 frame-to-frame step 0.0003 to 0.0005.

## Not verified

- The before-state on `origin/main` was not re-run side by side (the owner's report is the baseline). A run of the same scenario on the old build would show the drop after about 3 s.
- The HUD readouts are not photographed or compared by eye; the smoothness claim rests on the unit test and the construction (both readouts and picture use the same alpha).
- `tick-smooth` measures the drawn speed, not the HUD text; its run is not specifically a sustained burn.
- The physics-rate run's log has `ERROR: Condition "!is_inside_tree()" is true` lines from Godot's C# bridge (a `Transform3D` read on a node outside the tree). Their source was not identified, and it was not checked whether they also appear on `origin/main`.
