# Plan 1599: Esc did not open the pause menu (map and flight), "Quicksaved" never left the screen

## Problem

Owner, 2026-11-09, build 30cb80b2: Esc in the map view only dimmed the map; later Esc in the flight view did nothing either and the "Quicksaved" toast stayed. The owner's log showed one exception on every frame:
`ArgumentOutOfRangeException: Near-parabolic e ≈ 1 is not supported` from `TwoBody.StateFromElements` via `RailsPropagator.ApplyImpulsiveDeltaVLocal`, `ManoeuvrePlan.ComputeChainedStates`, `DemoFreePlaySession.NodeBurnDirection`, `BuildFlightHudSnapshot`, `Boot.UpdateHud`. The owner had a manoeuvre node whose orbit is within 1e-10 of a parabola (an escape).

## Cause

1. The two-body maths refused every conic with |e − 1| ≤ 1e-10 (`ValidateConic`, and `ElementsFromState` for the same band and for an energy at rounding level), though a node can produce one.
2. Nothing stood between that exception and the frame: `UpdateHud` runs in `_Process` and in the paused frame, so the exception skipped the rest of the frame (message and toast timers, the HUD tick, the frame end), every frame.

With the exception removed (the fix), Esc over the open map opens the pause menu as in flight: the menu is on canvas layer 30, above the map's layers, and the new check sees it shown. The map-only dim could not be reproduced on its own in the harness, only through the exception above.

## Fix

- `sim/Orbit/TwoBody.cs`: a near-parabolic conic is a valid conic. `ElementsFromState` stores it as the representative e = 1 + ε/2 with a = p/(1 − e²) (p = h²/μ exact), and a mean anomaly n·τ (τ the Barker time since periapsis); `StateFromElements` solves Barker's equation in closed form (`StateFromParabolic`). The error against the true conic is of order |e − 1| ≤ 1e-10. `ValidateConic` no longer throws in the band.
- `DemoFreePlaySession.NodeBurnDirection`: a refusal from the chained fold keeps the node's last good direction.
- `Boot.UpdateHud`: each part (snapshot, refresh, messages, heat, tick, markers, end poll) runs in `GuardHud`: counted (`HudFailureCount`), logged once per part and message, never rethrown. `HudFaultName` injects a fault for the harness.
- `PauseCheck` (`-harness pause`): Esc over the open map opens the pause menu, shown, with its buttons, on a canvas layer above every other visible one (the debug layer excepted), and Esc again closes it with the map still open; with `hud.snapshot` made to throw every frame Esc still opens and closes the menu. (Esc in the tracking station is a different input path, `TrackingStation`, not touched; its harness scenario `tracking` is unchanged.)
- `NearParabolicTests`: e = 1 and 1 ± 1e-11, ± 1e-9 round trip state to elements to state; angular momentum and zero energy kept along the path; forward and back through new elements is the identity.
