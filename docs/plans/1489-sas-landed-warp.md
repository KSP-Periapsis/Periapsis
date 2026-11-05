# Plan 1489: assist hold through a landed warp, the launch-window "now", and the pad warp refusal

**Branch:** `1489-sas-landed-warp`. Owner reports 2026-11-04 on the home body's pad, fixes pre-approved.

## 1. Stability assist leaned the rocket at lift-off after a warp on the pad

Owner: waiting about 13 minutes on the pad, mostly at 10x, with assist on, the rocket lifted off leaning about 20 degrees; with assist off until launch it went straight up.

Diagnosis (measured, not assumed): the hold target must turn with the body (about 1 degree a minute on a 6 h day). `CarryAttitude` turns the hold on the legacy pin paths, but the contact path's warp hold (`TryApplyGroundContact`, `_holdingOnRails` branch, used by every craft with wheels, legs or hull contact points) carried the craft's attitude body-fixed and never touched `_holdAttitude`. After 900 s at 10x the hold was 15.05 degrees behind the craft (the body's 15 degrees), and assist steered to it at lift-off (a stock one-stage rocket without clamps: 15.2 degrees off vertical 8 s after lift-off). The clamped Kerbal X was not affected (its hold is re-seated each held step).

Fix: `HoldOnSurface` (the landed rails step) ends by re-capturing a hold-current target from the craft's own attitude when the craft is landed: while landed nothing moves relative to the ground, so the target is "where the craft is". Directional holds are recomputed every physics step and need nothing.

## 2. Launch window: LAUNCH NOW came up to 3 s early

Owner: target phase -16 degrees; LAUNCH NOW showed when the rounded phase reached -16 while the countdown still said 3 s.

Cause: `PadRendezvous.ScanInPlane` inserted a window at "now" whenever the phase error was within `NowToleranceRadians` (0.5 degrees, about 3 s of relative motion), and the readout rounded both angles to whole degrees. Fix: the tolerance is gone; a "now" window is inserted only when the exact crossing of the error through zero lies within a second either side of the present time (bisected, the window sits at the crossing itself), so the countdown, the angle and LAUNCH NOW reach zero together (`HudText` shows NOW under 1 s). Within 5 degrees of the needed angle the phase readout shows one decimal (`phase +15.8°   need +16.0°`).

## 3. Rails warp refused "inside the atmosphere" on the pad (not reproduced)

The only site that says it is `ClampWarpRateCore`, and only for the flown vessel: a distant craft in the air cannot block warp (the check reads the primary vessel only). A landed craft is allowed through `IsStandingStill` (landed, not crashed, no throttle, surface speed under 0.1 m/s). Routes tried in tests and in the harness: warp start/stop repeated six times at 10x and 100x with assist toggled (`PadWarpAndLaunchWindow1489Tests`), a save and load of the pad craft then warp, a 900 s warp of the stock Kerbal X, Kerbal 1 and a synthetic wheeled craft, and the `padtarget` harness phase. The landed state survived every switch and the warp was never refused. The one route that could give the message is `IsLanded` being false while the craft stands (a revert clears it until the launch re-sets it, a save written on rails restores not landed); neither was found on the pad. Left as is; a report with the route would reopen it.

## Tests

- `LandedHold096Tests`: warp 900 s at 10x and 100x keeps the body-fixed attitude and the hold (synthetic craft); install tier: Kerbal X and Kerbal 1 warped 900 s with assist then launched are within 1 degree of vertical 8 s after lift-off (Kerbal 1 failed with 15.2 degrees before the fix).
- `PadWarpAndLaunchWindow1489Tests`: repeated pad warps, warp after a save and load, the last ten seconds at 1x (angle, countdown and NOW change together, no early NOW, every second shows), whole degrees far from the target.
- Harness `padtarget` phase `padWarpHold`: 15 minutes at 100x on the pad with assist on, never refused, hold error under 0.5 degrees.

## Outcome

See the project plan entry. Plan 1485 (fixed physics tick) touches `Boot.cs` stepping in parallel; nothing here does.
