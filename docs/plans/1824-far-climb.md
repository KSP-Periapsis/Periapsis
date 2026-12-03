# 1824: FAR flight test climbs and holds altitude; FAR stress template index

**Status:** not done. Step 1 has a result. Step 2's climb test is skipped (pilot not tuned). Step 3 is not traced. Branch `1824-far-climb`, based on `1818-far-standins` (`a2f4efb2`).

## Step 1: is our aero broken on the branch?

`PlaneHandling355Tests` (the reference install, `PERIAPSIS_KSP_INSTALL`) on both trees: **12 of 12 Passed on `1818-far-standins` and on `origin/main` (2d25ef4b)**. It does not fail on the branch.

Cruise probe (`Plane355.Make`, gear up, assist on, throttle holds the speed, 12 s settle, then 60 s; the same probe file in both trees, removed afterwards). Vertical speed and mean AoA:

| speed, altitude | main: Vs m/s | main: mean AoA | branch: Vs m/s | branch: mean AoA |
|---|---|---|---|---|
| 300 m/s, 5,800 m | -0.4 .. 0.0 | 4.16 deg | -0.4 .. 0.0 | 4.16 deg |
| 150 m/s, 1,000 m | +3.0 .. +3.4 | 2.98 deg | +3.0 .. +3.4 | 2.98 deg |

The numbers match to the printed digit, so our aerodynamics are unchanged by the branch.

The `FarFlightTests` "ours" level run (replace aero off, 150 m/s, 1,000 m, no pitch input) sank about 8 m/s (1,000 m to 520 m, 60 s, trim AoA 2.9 deg). That does not match the probe's +3 m/s, under a different set-up (the native host with `-mods` loaded, a different start). The cause is not traced; a difference in the craft under the mod set is the first suspect, not tested.

## Step 2: climb, then hold 1,300 m (FAR and our aero)

Cases `Far_climb_then_hold_altitude` and `Our_aero_climb_then_hold_altitude` in `modhost/Tests/FarFlightTests.cs`. Start at 1,000 m, 150 m/s (throttle holds speed, as in `Level`). Pitch pilot: proportional-derivative on altitude error (kp per metre below target, kd per m/s of climb over half a second). Pass: in the 10 % band (1,170 to 1,430 m) by 60 s and in it from 60 to 90 s.

| run | pilot | result |
|---|---|---|
| 1 | assist on, PitchRate = -nose-up demand (kp 0.002, kd 0.02) | Nose went down. 956 m at 5 s, 848 m at 10 s, 35 m at 30 s; the craft rested on the ground (0.5 m). |
| 2 | assist on, sign flipped | Dived into the ground at about 10 s (climb -150 m/s), rested at 76.5 m. |
| 3 | assist off, kp 0.001, kd 0.01 | Produced no result: the test process ended with the start lines only. Not investigated. |

Reading of runs 1 and 2: with the stability assist on, a sustained pitch input is cancelled by the trim (run 1 held AoA 3.3 deg for 30 s while sinking at 45 m/s), so the assist must be off for a pitch pilot to act. Positive `PitchRate` is nose-down (`sim/Physics/FlightControls.cs`). Run 1's sign was therefore the expected one, but the craft still sank.

Decision: the two climb cases are `Skip`ped with these numbers in the skip text. Tuning stopped here.

## Step 3: FARAeroStress.DetermineStressTemplate returns a short list

Not traced. The FAR source for this method is not reachable from this environment (the GitHub raw and web requests failed). The stand-in lists that could be short are not identified.

Next step: run the harness launch with `-mods <all non-stock>` and read the host digest's `near` member (`ModLogDigest.KeyOf`, the IL caller) for the `ArgumentOutOfRange` group. That names the FAR call that indexes the list; then check the stand-in that answers it.

## Test notes

- `FarFlightTests` cases return silently when another modhost context is loaded in the same process, so run each case alone (`--filter` on its full name). Multi-case runs give false passes.
- The mod corpus `KSP-modtest` cannot be the test corpus as is: a run rewrites logs and `ToolbarControl.cfg` in it and fails the corpus guard (plan 1659). Use a copy.
- A build may fail with MSB3027 when another run's testhost holds `xunit.abstractions.dll`; wait for that run to end.
