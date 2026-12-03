# 1979: DMagic DLL experiments file their results in a flight session

**Status:** partly done. Branch `1979-dmagic-dll-results-filed` from `origin/experimental-native-modssupport` (d39cd9c8, plan 1976's head). Not pushed. Two of the seven tests now pass, the rest move to later assertions (see table).

## Goal

Plan 1976 left seven DMagic corpus tests failing when run: the DLL experiments run from their own DLL (plan 1728 removed the hand-written port), and the DLL never files a result the session can see, or files a different one. Find the shared cause, fix it in ours, run each class alone.

## Shared cause (measured)

The DLL does file its result. The session never copies it.

- `FlightHookTests.Magnetometer` probe (temporary `Debug` loop, reverted): `ModuleScienceExperiment.GetData()` on the DLL module held one `ScienceData` at t = 3.5 s (the boom's wait is 3.48 s), `GameHooks.ResultPages` held one page, and the session's `ScienceStateOf(0, id).Module(0).Data` stayed null for the whole run.
- `DemoFreePlaySession.SyncExternalScience` (sim) walks the experiment modules of the **port's** part list (`ExperimentModulesOf(host.PartName)`). A DLL experiment the port does not list (DMagic's magnetometer, the laser, the seismic hammer, the recon scope) has no port index, so the loop never reached it. Its index is `request.ExperimentModules.Count + n` (plan 1976), so the loop ran zero times for these parts.

The DLL's own result, its deploy state and its one-way latch all go through `SyncExternalScience`, so none of them reached the session.

## Fix

- `IExternalPart.ExperimentCount` (new member, `sim/World/ExternalModules.cs`): one more than the highest experiment index the part runs. Only `NativePart` implements the interface (`modhost/Runtime/NativeModuleProvider.cs`).
- `SyncExternalScience` walks `Math.Max(port list count, ExperimentCount)`; a module past the port's list gets an empty experiment id (`ToScienceData` reads the experiment from the subject id, which DMagic writes as `<experiment>@<body><situation>`).
- The part-window action list (`DemoFreePlaySession.ScienceRun.cs`, the loop over a DLL-only experiment's run button): a DLL-only experiment with a held result offers the session's `ScienceReview:<k>` action, as a port module does. Without it a filed result could not be opened from the part window.

## Results by test (run alone, corpus `KSP-modtest`)

| Test | Before | After | Note |
|---|---|---|---|
| FlightHookTests.Recon_scope_from_its_dll_keeps_its_own_situation_rule | fail (result null) | **pass** | the sync fix |
| FlightHookTests.Magnetometer_from_its_dll_runs_in_a_flight_session_and_its_result_is_the_sessions | fail (line 83, result null) | fail at line 104 (`ResetExperiment` returns "no such experiment") | result now reaches the session, the part-window review action is offered; the reset path is open |
| NativeFlightWorldTests.A_nearby_vessel_not_controlled_runs_its_dll_modules_is_saved_and_unloads | fail (line 167, result null) | fail at line 198 (`VesselsLoaded` holds 2, expected 1) | the result is held and carried by the second vessel; the unload assertion is open |
| DMagicSeismicTests.The_seismic_hammer_alone_loads_arms_and_scores_from_its_dll | fail (line 129, thump "can't impact the surface") | fail, same | separate cause, see below |
| DMagicSeismicTests.An_armed_pod_100_m_away_pairs_with_the_hammer_from_their_dll | fail (line 129) | fail, same | separate cause, see below |
| DMagicLaserFlightTests.Surface_laser_systems_check_opens_the_part_and_collect_files_the_result_after_the_clip | fail | fail at line 68 (phase still Retracted 0.5 s after Systems Check) | the one-way clip does not move the part's phase; open |
| DMagicLaserFlightTests.Opened_laser_stays_open_after_save_and_load | fail | fail at line 91 (part not open 15 s after Systems Check) | same as above; open |

"Before" is the run with only the plan-1976 tree. The laser "before" run did not capture its message.

## Open (not fixed here)

- **Seismic hammer.** `DMSeismicHammer.Update` throws a `NullReferenceException` every frame (the inlined `setEmissive` on a signal-light renderer that the stand-in model lacks, or `values`), and `RunThumper`'s `rayImpact` misses the ground (the stand-in `Physics.Raycast` answers from `CastAtGround`, which needs the hammer's extension transform to point down within reach). The thump never files, so the result is not the sync's to copy. Needs the model's transform names and the extension clip checked against the stand-in.
- **Magnetometer reset.** `NativePart.Reset(module)` returns "no such experiment" in the test's reset call although `OwnsExperiment(module)` is true in `ExternalExperiment`; not explained yet.
- **Laser phase.** `DeployStateOf` for the DLL's one-way clip does not move; `NativePart.Deployed` reads the clip's animator state, which the test's flight does not show playing.
- **A_nearby.** Two vessels stay in `FlightGlobals.VesselsLoaded` after the second craft is moved 10 km away; the first `Assert.Single` on the unload is open.

## Checks

- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier: see the hand-back.
