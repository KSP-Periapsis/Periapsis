# 1940: MechJeb intermittent errors on the Kerbal X ascent (partly diagnosed; goal not met)

Branch `1940-mechjeb-intermittent-errors`, from `origin/experimental-native-modssupport` (fcc3cd7d). Committed locally, not pushed.

## Goal and result

Goal: 4 of 4 Kerbal X ascents pass, with both mod-exception digests at 0 and an orbit reached.

**Not met.** 3 of 8 runs passed. The stage-stats NullReferenceException (a) is still present in 2 of 8 runs and is diagnosed only to its
innermost mod frame, not fixed. The fuel-flow max-steps count (b) is reduced by a sourced threshold value (one change kept), but the
evidence is 4 runs against 4, and the max-steps lines still appear in the baseline.

## Setup (identical for all 8 runs)

`editor-part-mods -mods-flight-computers -mods-autopilot ascent -ascent-until 12400`, `-craft "<install>/Ships/VAB/Kerbal X.craft"`, the 55-entry
mod list of plan 1891 (`docs/plans/1891-kopernicus-altitude.md`), `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` the same list,
`PERIAPSIS_FAULT_SITES=1`, `PERIAPSIS_HARNESS_STALL_S=600`, `--max-fps 30 --audio-driver Dummy --log-file <run>/out/godot.log`, fresh `-saves`
and `-content-settings` per run, install `KSP-modtest` (read only). Each run was a Godot process started by its own PID, one at a time, under
`C:\tmp\p1940-runs`. Head build: `godot/Periapsis.Godot.csproj`, 0 warnings.

Arm H (head, threshold 0): runs h1 to h4. Arm T (threshold 1E-12, see change 1): runs t1 to t4. Counts come from `godot.log` (`hit max steps` lines,
`NullReferenceException` lines) and `harness-editor-part-mods.json` (`passed`, `apoapsisMetres`, `periapsisMetres`, `modExceptions`,
`modLoggedExceptions`, `VacStats 2` `DeltaV`).

## Per-run table

| Run | Arm | Passed | Digested exceptions (`modExceptions`) | Logged by a mod (`modLoggedExceptions`) | `hit max steps` lines | `NullReferenceException` lines | Innermost mod frame of each NRE | Apoapsis / periapsis (m) | Stage 2 DeltaV (m/s) |
|---|---|---|---|---|---|---|---|---|---|
| h1 | H | no | 0 | 8 | 16 | 0 | none | 80,141 / 79,492 | 2553.4466 |
| h2 | H | **yes** | 0 | 0 | 0 | 0 | none | 80,112 / 79,373 | 2553.4468 |
| h3 | H | no | 0 | 2 | 4 | 0 | none | 80,109 / 79,374 | 2553.4465 |
| h4 | H | no | 3 | 2 | 4 | 3 | `MechJebModuleStageStats.RunSimulation` (via `MechJebModuleCustomInfoWindow.DrawGUI`, first NRE; the other two show no mod frame) | 80,112 / 79,406 | 2553.4466 |
| t1 | T | **yes** | 0 | 0 | 0 | 0 | none | 80,090 / 79,407 | 2553.4468 |
| t2 | T | **yes** | 0 | 0 | 0 | 0 | none | 80,102 / 79,376 | 2553.4462 |
| t3 | T | no | 1 | 0 | 0 | 1 | `MechJebModuleStageStats.RunSimulation` (via `MechJebModuleNodeExecutor.OnFixedUpdate`) | 80,119 / 79,368 | 2553.4461 |
| t4 | T | no | 1 | 0 | 0 | 1 | `MechJebModuleStageStats.RunSimulation` (via `MechJebModuleCustomInfoWindow.DrawGUI`, UT 12213.8) | 80,102 / 79,440 | 2553.4464 |

Notes on the table:
- "Passed" is the harness's own verdict. A run fails when either digest is non-zero (the ascent check of plan 1936 counts digested and logged
  exceptions).
- h1, h3 and h4 failed on the max-steps lines (logged by MechJeb as text), not on the NRE. h4 also failed on its 3 NREs.
- t3 and t4 failed on their one NRE each. Under the threshold, the max-steps count is 0 in all four runs.
- Stage 2 is the MechJeb vacuum stage row (`VacStats 2`), the same row plan 1939 checked. It is 2553.446 m/s in every run (arm H and arm T),
  so the change does not move MechJeb's stage delta-V (within 0.0001 %, well inside the 0.1 % limit).
- Stage 7 varies between runs of the same arm (3051 to 3092 m/s in H, not changed by T); it is not the stage-2 row the brief names.

## Change 1 (kept): the threshold default is the stock value, 1E-12

> **Correction (plan 1946, owner 2026-11-22):** the value is now our own choice, 1e-8, not a number taken from the original. Reading the
> game's own `Assembly-CSharp.dll` for it went beyond what this branch does (mods' DLLs only), so the value below is replaced. The reasoning
> stands: any small positive tolerance stops the step-limit loop; 1e-8 of a unit is far below anything a player can see. Not yet re-measured
> over several ascents at 1e-8.

- `modhost/Stubs/Assembly-CSharp/FlightComputers.cs`: `Part.resourceRequestRemainingThreshold` defaulted to 0; now `= 1e-12`.
- **Source of the value:** the install's `Assembly-CSharp.dll`, read with `docs/analysis-tools/modil --refs` and a metadata-only probe of the
  `ldc.r8` operand. `Part::.ctor` stores the literal 1E-12 to this field at IL offset 0x059B (`stfld` at 0x05A4). This is the stock constructor's
  own default, read from the install's IL (no decompiled source, no install config). [C] for the value; the probe was a scratch project in
  `C:\tmp\p1940-runs\r8probe`, deleted at the end.
- The plan 1939 note that "the original's default value is not in any install data read here" is superseded: it is in the constructor IL.
- **Effect ([P], n = 4 per arm):** max-steps lines H = 16, 0, 4, 4 (mean 6); T = 0, 0, 0, 0. Stage 2 unchanged. Plan 1935's observed range for
  the head (16 to 20) was not repeated here, so the baseline spread is wider than one run suggests.
- **Caveat:** four runs per arm cannot show a rate. The count is zero in every threshold run, and non-zero in three of four head runs, which is
  consistent with the reduction but not a proof. A larger sample is the next step if the owner needs the number.
- **Test:** `modhost/Tests/NativeRuntimeTests.cs`, `A_new_part_starts_its_resource_request_threshold_at_the_stock_value` (1 of 1 passes).

## Problem (a): the MechJebModuleStageStats NullReferenceException (open)

Observed in h4 (3 times, UT 11994.9, 12027.8, 12064), t3 (UT 11895.5) and t4 (UT 12213.8). Each is logged by MechJeb's own catch as
`MechJebModuleCustomInfoWindow threw an exception in DrawGUI` (h4) or `MechJebModuleNodeExecutor threw an exception in OnFixedUpdate` (t3), and
its innermost mod frame is `MuMech.MechJebModuleStageStats.RunSimulation()`.

**Where the null can be (IL of `RunSimulation`, `docs/analysis-tools/modil` on the install's `MechJeb2.dll`, not decompiled):**
- 0x0013 `ComputerModule.get_Vessel()` then 0x0018 `Vessel.get_mainBody` (flight path, `LoadedSceneIsEditor` false), then 0x0043
  `CelestialBody.atmosphere` on that body. A null body faults at 0x0043.
- `ComputerModule.get_Vessel()` is `this.Part.vessel` (IL: `get_Part`, `ldfld Part::vessel`). A part with no vessel makes `Vessel` null, and
  0x0036 to 0x003B (`staticPressurekPa`) and 0x00B2 to 0x00B7 (`mach`) fault there.
- 0x00E8 to 0x010C (`SimVesselManager.Build` on the vessel's parts): the editor and flight vessel list.

**What the stand-in does (read, not changed):**
- `Vessel.mainBody` is set at vessel creation only when `FlightGlobals.currentMainBody` or `Planetarium.fetch.Home` is non-null
  (`modhost/Runtime/NativeWorld.cs:418`), and at each mirror (`NativeWorld.cs:502`). A vessel created before either is set stays null until its
  first mirror.
- `Part.vessel` is set in `CreateBarePart` (`NativeModuleProvider.cs:1552`) and in `NativeWorld.cs:958` (the `vessel` argument, default null).
  A part made without a vessel (a palette or prefab part in `PrefabOf`) keeps `vessel` null. `ComputerModule.get_Vessel()` then returns null for
  any MechJeb core on that part.

**Why the timing is not yet settled:** the h4 NREs came from the GUI pass (`DrawGUI` of the info window), t3's from `FixedUpdate` of the node
executor (a non-GUI path). So the null is in `RunSimulation`'s own reads, not only in the GUI timing. The NREs happen during coasts with no stage
press, in windows where the sample shows `stage=3`, `vessels=1`. Which read is null is **not established**: the fault-site path
(`FaultSite`, `NativeModuleProvider.cs:3552`) runs only for an exception object (`Emit`, line 311), and MechJeb's catch logs the exception as text,
so no IL offset reached the log. The trace text names the method, not the offset.

**Next step (not done):** make MechJeb's catch expose the exception object to `Emit` under `PERIAPSIS_FAULT_SITES=1` (or wrap the `DrawGUI` and
`OnFixedUpdate` entries in the stand-in with a diagnostic that records `ComputerModule.Part`, `Part.vessel` and `Vessel.mainBody` before the
call), then run the ascent until an NRE, and read which of the three is null. A fix is written only after that reading.

## Problem (b): FuelFlowSimulation "hit max steps" (threshold kept, not fully closed)

See change 1. The 100-step loop of `FuelFlowSimulation.SimulateStage` is the one plan 1936 and 1939 identified; the threshold is the input that
makes tiny remainders drain in small steps. The count fell to zero in four of four threshold runs. The loop itself is not changed.

## Verification

- Targeted: `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter "FullyQualifiedName~A_new_part_starts"`: 1 passed.
- Quick tier: `PERIAPSIS_KSP_INSTALL="<install>" dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`
  three `Passed!` lines, 0 failed: ModHost.Native 360 passed (7 skipped), Data 1335 passed, Sim 6210 passed (1 skipped).
- Warnings (`dotnet build --no-incremental`): modhost tests, modhost runtime, sim and godot, each 0 warnings, 0 errors.
- Licence headers: the new test lines sit in a file that already carries its header; no new source file was added.

## Open

- (a) The NRE's null: the diagnostic above, then a fix in `modhost/` with a test. Two of eight runs still fail on it.
- (b) A larger threshold sample (8 runs per arm) before the change is called a fix rather than a reduction.
- The max-steps lines in MechJeb's own text are not counted by the digest's exception groups beyond plan 1936's rule; not changed here.
