# 1981: DMagic DLL experiments, the remaining failures (seismic, laser, magnetometer reset, nearby vessel)

**Status:** partly done. Branch `1981-dmagic-seismic-laser-reset` from `origin/experimental-native-modssupport` (plan 1979's head). Not pushed. Two of the four open items are fixed (the laser's deploy and the magnetometer's reset); the seismic hammer and the nearby-vessel unload are diagnosed, not fixed.

## Goal

Plan 1979 left four DMagic DLL corpus failures open. Each is run alone, against the mod corpus (`PERIAPSIS_MOD_CORPUS`), and the cause is measured before a change is made.

## Results by test (run alone, corpus `KSP-modtest`)

| Test | Before | After | Cause |
|---|---|---|---|
| DMagicLaserFlightTests.Surface_laser_systems_check_opens_the_part_and_collect_files_the_result_after_the_clip | fail at line 68 (phase Retracted 0.5 s after Systems Check) | **pass** | the session opens a part for an experiment only from the config's stock animation modules (`ModuleAnimateGeneric`, `ModuleDeployablePart`); DMagic's `DMModuleScienceAnimate` is neither, so `PlayExperimentAnimation` returned. Fixed: a DLL module that plays its own clip (`ReplacesPortControls`) opens the part by its own state. |
| DMagicLaserFlightTests.Opened_laser_stays_open_after_save_and_load | fail at line 91 (part not open 15 s after Systems Check) | fail at line 107 | line 91 passes with the fix above. Line 107: the one-way latch (`periapsisOneWayStarted`) is not in the saved state. That is the save path (PersistentFieldWatch / SaveState), plan 1980's, not changed here. |
| FlightHookTests.Magnetometer_from_its_dll_runs_in_a_flight_session_and_its_result_is_the_sessions | fail at line 104 ("no such experiment") | **pass** (class: 2 of 2) | `ExperimentResetRefusal` bounds-checked the module index against the port's list only. The DLL's experiment (index 0, not in the port's list) was refused before `Reset` asked the module. Fixed: an external module decides, as `ExperimentRunRefusal` already does. |
| NativeFlightWorldTests.A_nearby_vessel_not_controlled_runs_its_dll_modules_is_saved_and_unloads | fail at line 198 (`VesselsLoaded` holds 2, expected 1) | fail at the same assertion | the test is right; the unload is late. `MirrorUnloaded` (the provider) runs in the same step before the session disposes the second craft's hosts (`DemoFreePlaySession.ExternalModules.cs`, the `_externalHosts` sweep). Its guard `_parts.Any(VesselKey)` still sees the DLL part, so the craft is skipped and its loaded stand-in (one pod part) stays loaded. Not fixed. |
| DMagicSeismicTests (2 tests, line 129/130) | fail at the thump ("can't impact the surface") | fail, same | see below |

## Seismic hammer (not fixed)

- The NullReferenceException in `DMSeismicHammer.Update` is one-time, not every frame. The IL offset of the throw is 0x16 (the `values = DMSeismicHandler.Instance.getSeismicHammer(flightID)` line): the handler's static `instance` is still null on the hammer's first Update, before the handler's `Start` has run. Later frames are clean (`values` is set). The test's `_exceptions == 0` still fails on it.
- The thump misses for a different reason. `RunThumper` casts from `ExtensionTransform` (`ThumperCasing`) along its forward (measured, after the run: `(-0.5, 0.2, 0.8)`), and the ground plane in `CastAtGround` needs a downward direction (`dot(direction, up) < 0`). The arm is posed by the clip `hammerAnimation`; the stand-in `Animation` keeps times and weights only and poses no geometry (`modhost/Stubs/UnityEngine.AnimationModule/Animation.cs`), and the clip's curves are not read from the model. So the arm never points down. The fix is a clip-curve reader and sampler for the part model, which is a larger change than this plan.

## Measurement method

- An IL dump of the DLL's methods (metadata only, through `Assembly.LoadFrom` and `GetILAsByteArray`), resolving each member token. Not committed.
- The NRE's IL offset from the exception's `StackTrace` frame (`GetILOffset`), captured in a temporary hook. Not committed.
- Probes of the hammer's fields, the ground ray and the animation states, run in the test process. Not committed.

## Changes

- `sim/Presentation/DemoFreePlaySession.ExperimentAnimation.cs`: `PlayExperimentAnimation(..., clipOwner)`. A DLL module with its own clip skips the config check; the one-shot rule still applies.
- `sim/Presentation/DemoFreePlaySession.ExternalModules.cs`: `SyncExternalScience` passes `clipOwner: host.Part.ReplacesPortControls`.
- `sim/Presentation/DemoFreePlaySession.ScienceRun.cs`: `ExperimentResetRefusal` returns null for an external module, so `ResetExperiment` asks the module.

## Checks

- Corpus, run alone: laser 1 pass; laser 2 fails at line 107 (plan 1980); FlightHookTests 2 of 2 pass; NativeFlightWorldTests 4 of 5 pass (A_nearby, line 198); DMagicSeismicTests 0 of 2.
- Quick tier: see the hand-back.
- `dotnet build` of the solution and the Godot head with `--no-incremental`: see the hand-back.
