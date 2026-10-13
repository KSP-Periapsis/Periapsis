# 219-daylight-start.md — New games start in daylight; the harness can set the time of day

**Status:** DONE (2026-10-13), narrowed. A new game's space centre opens in daylight; harness `SetDaytime`/`DescribeSun`. Launches still start at UT 0 (known-bugs "Launch worlds cannot start at a later time").
**Branch:** `219-daylight-start`

## Goal

A new game opens with the space centre in daylight, not at night. Tests and reviews can put the sun where they need it
with one harness call, instead of guessing warp durations.

## Problem

- A new game starts at UT 0 (`GameSave()` default; `DemoFreePlaySession` builds its world at `universalTime: 0`). At the
  stock pad that is night: plans 217 and 218 measured it, and needed a blind `StepWarp(10800, 1000)` to see anything,
  which flips day and night on each call.
- The harness has no day control (owner request, 2026-10-13).

## Solution

1. **`sim/Bodies/SiteDaylight.cs` (new, pure sim).**
   - `SunElevationDegrees(bodies, bodyId, latitudeRad, longitudeRad, ut)`: body and sun (the root body, `ParentId is
     null`, as `ElectricalSystem.ComputeSunDirectionBodyFrame` finds it) positions from `BodyPropagator.ComputePositions`
     at `ut`; the site's up direction rotated to inertial with the body's `RotationAngleAt(ut)` through `BodyFixedFrame`
     (same convention as the pad constants: geodetic lat/lon, see `ResolvePadBodyFixedPosition`); elevation =
     asin(up · unit(sun − body)).
   - `NextUtWithSunElevation(bodies, bodyId, lat, lon, fromUt, targetDegrees, rising)`: scan forward up to two rotation
     periods in steps of period/720, find the first crossing of the target in the requested direction, bisect to
     0.5 s. Throws if the body has no rotation period or no crossing exists.
2. **New game start.** Find where a new game's first world gets its UT (start: `StartMenuUI.HandOffToNewGame` →
   `WorldScene` → `DemoFreePlayHost`, with `WorldState.ActiveSavePointName == null` and no save to load; compare the
   resume path at `DemoFreePlayHost` around `Session.World.SetUniversalTime(loadedWorld.UniversalTime)`). For a brand-new
   game only, set the clock to `NextUtWithSunElevation(..., stock pad lat/lon, fromUt 0, 30°, rising: true)`
   (mid-morning; the value is project-chosen). Saved and resumed games keep their own time. The constant lives in sim
   (`DemoFreePlaySession.NewGameSunElevationDegrees = 30`).
3. **Harness.** `PeriapsisHarness.SetDaytime(double sunElevationDegrees = 45, bool morning = true)`: from the active
   vessel's site (or the pad when there's none), compute the next UT with that elevation (rising if morning, setting
   otherwise) and advance to it with the existing warp stepping (`StepWarp`'s path) so the vessel stays settled. Return
   the UT moved, and the elevation measured afterwards with `SunElevationDegrees`. Plus `DescribeSun()`: the current sun
   elevation and azimuth at the vessel. Rows in `docs/TESTING.md`.

## Verification

- Unit (Sim): elevation periodic over a solar day with values in [-90, 90]; `NextUtWithSunElevation` result has
  elevation within 0.05° of target, with the correct sign of the derivative; at the computed new-game UT the pad's sun
  elevation is 30° ± 0.05.
- Live: start a new game from the menu (or harness), space centre in daylight; `SetDaytime(45)` then render: lit.
- `dotnet test Periapsis.sln`: two `Passed!` lines.

## Outcome

**Shipped as planned for the space centre, narrowed for launches.**

- `sim/Bodies/SiteDaylight.cs` (Sonnet, reviewed): sun elevation/azimuth at a site, next UT with a given elevation.
  Frame convention proven by a sub-solar +90 / antipode −90 test.
- **How the clock is set:** nothing carries UT between scene loads, so the clock is chosen when the world is created:
  `DemoFreePlaySession.Create(startUniversalTime:)` (new parameter; every hard-coded 0 in the factory now uses it). The
  host passes the daylight UT for a fresh, non-resume space-centre entry only. Sonnet's first cut moved the clock after
  creation (`ApplyNewGameDaylightClock`); replaced, because it couldn't serve launches and was dead weight.
- **Launches stay at UT 0.** Passing the daylight UT to launches exposed a latent frame bug in `SeedAttitude`: the
  body-fixed strip direction was compared with the inertial position, right only at rotation angle 0. Fixed and
  regression-tested (`A_runway_spawn_faces_the_strip_whatever_the_start_time` fails without the fix). A runway spawn at
  T > 0 still crashes on its first step for a reason not yet found. Recorded in known-bugs with the measurements;
  launches keep UT 0 until then.
- **Harness:** `SetDaytime(elevation, morning)` and `DescribeSun()`. Review found `DescribeSun` used `DefaultBodyId`
  with no vessel (a different body), and fixed it to the pad's body.

| Check | Result |
|---|---|
| Fresh space centre, live | UT 11701, `DescribeSun`: 30.00° elevation, azimuth 89.9 (east, morning); render lit |
| `SetDaytime(60)` in flight / `SetDaytime(10, false)` at the hub | 60.00° rising / 10.00° setting, azimuth 270 |
| `dotnet test Periapsis.sln` | Data 806, Sim 2296 |
