# 1975: modhost single-failure test classes (plans 1969, 1971, 1972 follow-up)

**Status:** done for the classes below; branch `1975-modhost-single-test-failures`, from `origin/experimental-native-modssupport` (2f6c6841). Not pushed.

## Goal

Plan 1969 grouped the 43 corpus failures; plans 1971 and 1972 narrowed some. This plan takes the classes that fail with one test each, run alone
(`PERIAPSIS_MOD_CORPUS=<corpus> dotnet test modhost/Tests --filter "FullyQualifiedName~<Class>"`), and fixes each cause that is ours. A class that
passes alone is marked order-dependent and left to plan 1973 (static state between worlds). MechJeb (plan 1965), the world-state reset (1973) and KIS
are out of scope.

## Results by class

| Class | Alone (before) | Result | Cause |
|---|---|---|---|
| RestrictedBinaryFormatTests | 1 failed of 5 | **fixed** | `Only_scansat_is_rewritten_across_the_corpus` pinned one redirected reference per DLL. Stale since plan 1635 (AppDomain), 1750 (UnityEngine module names) and 1768 (Assembly location calls): ContractConfigurator, KSPe, Scale and others carry 2 to 11. Renamed `Known_rewrites_are_among_the_corpus_rewrites`; each rewritten DLL must carry at least one. 5 of 5. |
| ModSetEditorTests | 1 failed of 2 | **fixed** | `Every_part_of_the_sixteen_mods_goes_through_the_editor_ship`: 3 NullReferenceExceptions in ReStock's `ColorPropertyMaterialModifier.Modify` (IL: `SetColor` on its parameter, which was null). Plan 1838 made `ModuleProceduralFairing` a companion stand-in, so ReStock's fairing pass now runs; the stand-in's four fairing `Material` fields were null. Fix: the stand-in makes the four materials (`modhost/Stubs/Assembly-CSharp/PartVariants.cs`). 2 of 2. |
| ModGuiWindowTests | 1 failed of 2 | **fixed** | `...reactor_control_window...` line 58: `provider.World.Vessel.parts` empty. Plan 1795: a craft's part sits on its own stand-in vessel, not always the active one. The test now searches `World.Vessels`. 2 of 2. |
| ModSetRoundTripTests | 1 failed of 1 | **partly fixed, open** | `ModStateProbe.Module` searched only the active vessel, so the scanner never started (`the scanner started`). Same plan 1795 cause: now searches `World.Vessels`, and `Read` reads the craft's vessel (`VesselWith`). Scanner, coverage, heat loop and contract now survive a resume. Still failing: the B9 subtype reads `Structural` after the resume where `MonoPropellant` was saved (test line 157). See known-bugs. |
| FlightComputerModsTests.The_pod_modules_... | 1 failed of 1 | **partly fixed, open** | Line 86 asserted a `ToolbarControl_NS` owner button. Plan 1807 (owner decision) keeps the toolbar wrapper's addons present and not started, so that button is no longer made; `SharedLibraryModsTests` asserts the same. Changed to `DoesNotContain`. The test then fails at line 100: the MechJeb main menu is hidden after the two toolbar presses. That is the menu toggle of plan 1965 (the same as `After_the_editor_...`, plan 1972), left alone. |
| RasterPropMonitorTests | 1 failed of 1 | **open** | Line 194: `resourceDepleted` reads True (the screen is dark) with 100 EC put on the cockpit part. Passed in plan 1644's run; the mod's power source was not measured. See known-bugs. |
| TerrainStandInTests | passes 12 of 12 | order-dependent | Plan 1973. |
| CustomBarnKitFromDllTests | passes 2 of 2 | order-dependent | Plan 1973. |
| ContractConfiguratorTests | passes 1 of 1 | order-dependent | Plan 1973. |
| BundleTextureCorpusTests | passes 2 of 2 | order-dependent | Plan 1973. |

Counts: 3 classes fixed (RestrictedBinaryFormat, ModSetEditor, ModGuiWindow), 2 partly fixed (ModSetRoundTrip, the pod test), 1 open
(RasterPropMonitor), 4 order-dependent.

## Changes

- `modhost/Runtime/ModStateProbe.cs`: `Module` searches every stand-in vessel of the world; new `VesselWith`; `Read` takes the craft's vessel.
  Used by the round-trip test only (and the head's harness checks through the same probe).
- `modhost/Tests/ModSetRoundTripTests.cs`: the craft's vessel for the heat and battery reads; a diagnostic line for it.
- `modhost/Tests/ModGuiWindowTests.cs`: the reactor module is found across the world's vessels.
- `modhost/Tests/RestrictedBinaryFormatTests.cs`: the stale count replaced by "at least one redirected reference"; renamed.
- `modhost/Tests/FlightComputerModsTests.cs`: line 86 expectation changed to the plan 1807 decision.
- `modhost/Stubs/Assembly-CSharp/PartVariants.cs`: `ModuleProceduralFairing` makes its four materials.

## Checks

- Each class run alone with `PERIAPSIS_MOD_CORPUS` set (results in the table above; ModSetEditor 2 of 2 and ModGuiWindow 2 of 2 after the fix).
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1347 passed; ModHost.Native 403 passed (7 skipped); Sim 6216 passed (1 skipped). Three `Passed!` lines.
- The full modhost suite was not run (per the agent rules: about 37 minutes, and the orchestrator runs it on merge).

## Next steps

- Plan 1973: the four order-dependent classes (state carried between worlds in one process).
- RasterPropMonitor: find which power source the mod reads (the vessel's resources or the part's) and make the test's power land there.
- ModSetRoundTrip: check which vessel the saved module states are applied to in the resumed world (by key, not by index).
- The pod test's MechJeb menu, with plan 1965.
