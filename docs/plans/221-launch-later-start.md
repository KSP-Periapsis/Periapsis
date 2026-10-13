# 221-launch-later-start.md — Craft spawn correctly in a world that starts after UT 0; launches open in daylight

**Status:** DONE (2026-10-13).
**Branch:** `221-launch-later-start`
**Fixes:** known-bugs "Launch worlds cannot start at a later time".

## Goal

A launch, pad or runway, can start at any UT. Launch worlds now open in daylight like the space centre (plan 219).

## Problem

Plan 219 found that a world created with `startUniversalTime` > 0 wrecks a surface spawn on its first step (live: buggy
broken into 7 pieces 90 m along the runway; `Kerbal 1` on the pad, 58 m/s impact). Launches were held at UT 0 (night).

## Diagnosis (harness + headless)

- Harness: `SetLaunchStartUt(ut)` (host override `DemoFreePlayHost.LaunchStartUtOverride`) and `DescribeCrash()`
  (`DemoFreePlaySession.LastCrashSource`, the methods that declared the crash). The pad crash came from
  `ApplyImpactResult <- TryApplyGroundContact <- ApplySurfaceHold` on the first step, so it was not runway-specific.
- Headless repro with the stock `Kerbal 1` on a spinning body (`LandedHold096Tests`): passes for T ≤ 10700, kicks
  1.16 rad/s at 10900 and crashes from 11100 up. The kick grew with the body's rotation angle.
- **Root cause (Sonnet bisection, reviewed):** `CraftSpawn.SurfacePhysicsState` passed the **body-fixed** spawn point
  to `BodyFixedFrame.SurfaceVelocity`, which takes an **inertial** r. The spawn velocity was the right vector rotated by
  −θ: correct only near θ = 0, and about 2 × surface speed (~330 m/s) wrong at θ = π. The first contact step read that as
  ground speed. The old comment even claimed "velocity wants the body-fixed point".

## Changes

- `sim/Vessel/CraftSpawn.cs`: `SurfaceVelocity(inertialPosition, …)`, with a CORRECTION note.
- `DemoFreePlayHost`: every fresh non-resume world, hub or launch, starts at the daylight UT
  (`NewGameStartUniversalTime`); the harness launch override wins for launches.
- `VesselCollisionProbe`: measure only once a frame has been drawn for this session's clock (within 2 s), and map with
  that frame's rotation angle (the site is posed for the last drawn frame, one step behind the session). Neither was the
  cause; both were found wrong while ruling things out, and are kept as defensive corrections.
- Harness: `SetLaunchStartUt`, `DescribeCrash`, ground speed in `DescribeGroundGap`.
- Tests: `Corpus_stock_craft_stands_on_the_pad_whatever_the_start_time` (T = 0, 5400, 10900, 11701, 12500: no crash,
  first-step spin < 0.1 rad/s), `SurfacePhysicsStateFrameTests` (velocity = ω × r at the inertial position for any UT),
  `A_pad_spawn_stands_whatever_the_start_time` (toy plane, with and without a site flatten).

## Verification

| Check | Result |
|---|---|
| `dotnet test Periapsis.sln` | Data 806, Sim 2315 |
| Buggy, runway, daylight start (live) | UT 11739, sun 30.5°; on its spawn point, tilt 0.1°, landed, 1 vessel |
| `Kerbal 1`, pad, daylight start (live) | sun 30.6°; resting on the deck, landed, 1 vessel, 1.4 m/s settle (same as UT 0) |

## Outcome

As above. Saves that resume landed craft use their own path (`ApplyLoadedVesselState`) and were not re-checked here.
