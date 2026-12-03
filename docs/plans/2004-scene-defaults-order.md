# Plan 2004: the scene defaults test fails after another class in the suite

**Status:** fixed on branch `2004-scene-defaults-order`, committed, not pushed.

## Problem

In the full modhost corpus suite (`PERIAPSIS_MOD_CORPUS` set, 586 tests), `StandInSceneDefaultsTests.The_placeholder_active_vessel_takes_the_home_body_once_bodies_are_mirrored` failed at its first assertion (line 23): `Assert.Null(FlightGlobals.ActiveVessel.mainBody)` found a `CelestialBody`. Alone, and in every pair tried, it passes (7 of 7 in its class).

The suite's other two failures (`DMagicSeismicTests`) are parked under their own plans and are not part of this one.

## Cause

`FlightGlobals.currentMainBody` is a process-wide static. Nothing clears it when a world starts: `FlightGlobals.ResetForHost()` dropped the instance and left the body in place. A flight sets it (`NativeWorld.Mirror`, and `RasterPropMonitorTests` sets it on line 81 without restoring it), so the body an earlier test left is still there when the next world is built.

`NativeWorld`'s constructor makes the placeholder active vessel with `GiveMainBody`, which takes `currentMainBody ?? Planetarium.fetch.Home`. A fresh world has no `Home` yet, so the stale static decided the placeholder's body. The stand-in test asserts the baseline that a new world's placeholder has none.

Why it is the static and not the test: any earlier test that mirrors a body does the same, so the polluter depends on the suite's class order. `RasterPropMonitorTests` is the one that sets it without restoring. In a run of `RasterPropMonitorTests`, `VesselMainBodyTests` and `StandInSceneDefaultsTests` together, the order was `VesselMainBodyTests`, `StandInSceneDefaultsTests`, `RasterPropMonitorTests`, so the pair did not reproduce the failure. The order of classes is not controllable from the filter, so the failure is reproduced deterministically by the new test below, not by a pair.

A game process starts with no current body, and a world reset must match that.

## Fix (host)

- `modhost/Stubs/Assembly-CSharp/World.cs`: `FlightGlobals.ResetForHost()` also sets `currentMainBody = null`. A new world starts with none, as a fresh game does; a flight sets it again on its first mirror.
- `modhost/Tests/VesselMainBodyTests.cs` (plan 1965): the test set the current body before building the world and expected the primary vessel to take it. That body is now dropped by the reset, which is the intended behaviour, so the test mirrors a home body into the world for the primary, then sets a current body for the vessels made after it (the new-vessel, unloaded and editor paths).

No test is changed to hide the leak: the static is reset by the world that owns it, and the stand-in test is unchanged.

## Regression test

`modhost/Tests/StandInSceneDefaultsTests.cs`: `A_new_world_drops_the_previous_worlds_current_body` sets a body as the current one, builds a world, and asserts that neither the current body nor the placeholder's has one. It fails on the code before this fix (the first assertion), and it does not depend on any other class running first.

## Verification

Corpus: `PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` = the mod test install (`KSP-modtest`).

| Run | Result |
|---|---|
| Pair and related: `RasterPropMonitorTests` + `StandInSceneDefaultsTests` + `VesselMainBodyTests` | 10 passed, 0 failed |
| `StandInSceneDefaultsTests` alone | 8 passed, 0 failed (7 before, plus the new fact) |
| `VesselMainBodyTests` alone | 1 passed |
| `RasterPropMonitorTests` alone | 1 passed |
| Quick tier, `Periapsis.ModHost.Native.Tests` (`--filter "Tier!=Install&Tier!=Slow"`) | 423 passed, 0 failed |
| Quick tier, `Periapsis.sln` (`Data`, `Sim`, `ModHost.Native`) | Data 1347 passed; Sim 6211 passed; ModHost.Native 423 passed. 0 failed |
| `dotnet build Periapsis.sln --no-incremental` | 0 warnings, 0 errors |
| `dotnet build godot/Periapsis.Godot.csproj --no-incremental` | 0 warnings, 0 errors |

The full corpus suite (586 tests) was not run here; it is the orchestrator's (AGENTS.md). The expected result there is the 586 minus the two parked `DMagicSeismicTests`.

## Not done

- The pairing of the real polluter in suite order was not reproduced; the new test covers the mechanism directly, and the reset covers every class that sets the static.
- Other stand-in statics that a world reset does not clear (`HighLogic.fetch`, `EngineersReport.Instance`, noted in plan 2003) are untouched.
