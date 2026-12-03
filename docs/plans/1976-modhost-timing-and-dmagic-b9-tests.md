# 1976: modhost corpus tests: timing, DMagic and B9 (class by class)

**Status:** partly done. Branch `1976-modhost-timing-and-dmagic-b9-tests` from `origin/experimental-native-modssupport` (4a8c623a, plan 1973's head). Not pushed.

## Goal

Plans 1969, 1971 and 1973 left a list of failing corpus classes. Run each alone, find the cause, fix ours.

## Results by class (run alone, corpus `KSP-modtest`)

| Class | Before | After | Cause |
|---|---|---|---|
| NativeFlightWorldTests | 5 of 5 failed (deterministic, both runs identical) | 4 of 5 pass; `A_nearby_vessel...` still fails | (1) editor throwaway vessel took the primary stand-in slot and joined `FlightGlobals.Vessels` (`NativeWorld.VesselFor`); (2) DMagic's experiment not run: the port lost its magnetometer (plan 1728), `ExperimentRunRefusal` refused before the DLL was asked, and DLL experiments had no index (`NativePart` ctor); (3) stale expectations (pod + boom craft, port toggle). |
| FlightHookTests | 2 failed | not re-run after edits | Compared with the removed DMagic port (plan 1728). Port halves removed; DLL result checked against the mod's config. |
| DMagicFromDllTests | 1 failed | not re-run after edits | Same port comparison; now checks the DLL against `MagBoom.cfg` literals. |
| DMagicSeismicTests | 2 failed | not re-run after edits | Port comparison; now checks the plan 1615/1616 measured values (0.400 alone, 0.578 with pod, files 24 / 34.65). |
| DMagicLaserFlightTests | 2 failed | not re-run | Expected to be fixed by the experiment index change (`RunExperiment` path). Unverified. |
| AlarmClockModTests | 3 failed | not run | Open. |
| SmokeScreenEffectsTests | 2 failed | not re-run | Replaced `Path.GetTempPath()` with `CorpusCopy.RunRoot` (AGENTS.md rule). Failure cause not measured. |
| B9PartSwitchFromDllTests, B9AnimationFromDllTests | 3 + 1 failed | not run | Open. |
| EditorDllActionTests | 3 failed | not run | Open. |

## Open: `A_nearby_vessel_not_controlled_runs_its_dll_modules_is_saved_and_unloads`

Fails alone (two runs). `RunExperiment` on the magnetometer returns null, but the DLL never files a result on the pad in this test, even with a 20 s bounded wait. `Second-run` settles are not the cause. The magnetometer test in `FlightHookTests` files its result with the same sequence, so the difference is still unknown. Not measured further.

## Sim change (needs review)

- `DemoFreePlaySession.ScienceRun.cs`: `ExperimentRunRefusal` asks external modules before the port's experiment list. The part window gets a run button for a DLL experiment with no port index (label from the DLL's `DeployExperiment` event).

## Checks

- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- Quick tier: Data 1347 passed, ModHost.Native 403 passed (7 skipped), Sim 6216 passed (1 skipped).

## Left for next pass

- `A_nearby_vessel...` (above).
- Re-run FlightHookTests, DMagicFromDllTests, DMagicSeismicTests, DMagicLaserFlightTests, SmokeScreenEffectsTests after these edits.
- AlarmClockModTests (wall-clock or warp-kill timing), B9 and EditorDllActionTests.
- Harmony per-world records (plan 1973 left open).
