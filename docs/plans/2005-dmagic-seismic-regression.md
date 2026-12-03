# 2005: DMagic seismic tests fail alone (bisected to plan 1700; start-up NRE from the editor probe)

**Status:** fixed on branch `2005-dmagic-seismic-regression` (from `origin/experimental-native-modssupport`, 4f44c3cf). `DMagicSeismicTests` 2 of 2 alone. Two host-side fixes in `modhost/Runtime/NativeModuleProvider.cs`, plus the hammer's pose in the test restored to its pre-1988 value. Not pushed.

## Goal

`DMagicSeismicTests` (2 tests) passes alone on the current head. Plans 1983, 1986, 1988, 1992 and 1994 analysed it; plan 1994 found no single wrong side.

## Bisect

Good: `d6e839ee` (plan 1616). Bad: `4f44c3cf` (head). Run: `DMagicSeismicTests` only, the modhost native test project, `PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` set to the mod-test install.

- The first bisect pass counted a different failure (`no such experiment`, commits 1819 to 1847) as "skip", which mixed two failure modes. Restarted as a pure pass/fail bisect with good = `eb349684` (plan 1685).
- Over 441 commits, 8 runs: first failing commit **`71fe7a5d` (plan 1700)**; parent `fd789fd8` passes with the same test file and fixture.
- The failure at `71fe7a5d` is the thump: "Seismic Hammer can't impact the surface from here".

## Cause 1: the ground plane (plan 1700), the thump miss

Plan 1700 turns the active vessel's transform by its attitude (before, identity), so the parts turn with the craft. `CastAtGround` still used the pose-frame up (`UpInVessel`) as a world vector, so the ground plane was not square to the turned casing and the second cast missed.

Measured with transform dumps at the cast (diagnostics removed):

- `fd789fd8`: casing forward `+Y` = ground up `(0,1,-0.2)`; ray hits at 0.75 m; thump files 24.
- `71fe7a5d` without the fix: ground up stays in the pose frame, casing turned; second cast misses.

Fix: `up = nearest.transform.rotation * poseUp`. With it, the hammer-alone thump files 24 and the armed-pod thump files 34.655, both reference values.

## Cause 2: the fixture (plan 1988), not a host fault

Plan 1988 moved the hammer onto the pod's side with `rot = 0.5,-0.5,-0.5,0.5` so its ray would reach the ground. That quaternion maps the part's local +Y to the assembly's +Z, horizontal for this stand-in (up is +Y). Plan 1988's ray was the plan 1700 ground-frame bug, not a fixture fault. The test is back at the pre-1988 pose: `pos = 0,0,-0.7`, `rot = 0,0,0,1`, the hammer hanging under the pod with its casing along the pad's up.

## Cause 3: the start-up NRE (not plan 1700)

`DMSeismicHammer.Update` threw `NullReferenceException` once per run. The IL of `Update` reads `DMSeismicHandler.Instance` and `getSeismicHammer(flightID)` and then dereferences `values`; the handler does not exist yet at that point.

- `71fe7a5d` and its parent have no NRE (no `UpdateModules`/PartScale probe in those trees). Plan 1700 did not cause it.
- The source is `NativeModuleProvider.PartScale` (plan 1781), which builds a throwaway editor part and runs each DLL module's `Start` and `Update` (`UpdateModules`, plan 1761) while the craft is built for a flight (`CraftModuleMass.Bind` → `CraftAssembly.Build` → `DemoFreePlaySession.Create`).
- The stub's flight flag is on during that build, so DMagic's `Update` takes its flight branch on the throwaway part. The engine's editor part runs in the editor scene, where the flight flag is off.

Fix: `WithEditorPart` now clears `HighLogic.LoadedSceneIsFlight` while the throwaway part's modules start and update, and restores it in `finally`, next to the editor-flag handling of plan 1776. The throwaway's saved size and mass still apply (`UpdateModules` still runs `Update`, which TweakScale needs for its rescale). Skipping `Update` for every throwaway was not used: it would break TweakScale's rescale (plan 1761).

## Checks (on this branch, with both fixes and the fixture)

- `DMagicSeismicTests` (2 tests): 2 passed; thumps 24 and 34.655 (reference values), no exception.
- `NearFutureSolarFromDllTests` (plan 1700's commit lists it): 1 passed.
- `AngularRateFrameTests` (plan 1700, `Periapsis.Sim.Tests`): 1 passed.
- Quick tier (`--filter "Tier!=Install&Tier!=Slow"`): Data 1347 passed; ModHost native 416 passed, 7 skipped; Sim 6210 passed, 1 skipped.
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors. `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Open

- The bisect's `no such experiment` range (1819 to 1847) is a separate failure mode and was not investigated here.
