# 1869: the NFE reactor, and the ion engine that flames out (flight harness)

**Status:** on branch `1869-nf-ion-reactor` (from `1866-serialization-callbacks`, worktree `C:/tmp/p1869-nf`). Committed locally, not pushed, not merged.
Two of the three items are closed in the harness; the reactor is still open (see Open).

## 1. Module dropped on the second and later `ionArgon-0625` instances (fixed)

**Measured.** In the editor, the throwaway parts (`WithEditorPart`, `DescribePart`) called `NativePartHost.Create` with `ResolveModule`, while the craft
(`SupplyEditorCraft`) and the flight (`SupplyFlight`-side) used `ResolveWithCompanions`. `ModuleEnginesFX` is a companion (`NativeModuleProvider.Companions`):
`ResolveModule` answers null for it and `ResolveWithCompanions` answers the stand-in class. The harness log (per-module lines of `AddModules`, run 2)
showed `ModuleEnginesFX resolved=null` on 4 of 8 creates of the ion and `resolved=ModuleEnginesFX` on the others. The instance without it had 6 modules
against the prefab's 7, so the prefab copy (plan 1866) found no engine module to copy from.

**Changes.**
- `NativeModuleProvider.WithEditorPart` and `DescribePart` pass `ResolveWithCompanions`, as the craft and the flight do.
- `NativePartHost.AddModules` names a module that fails to add: `[1869] AddModules dropped module '<name>' (<type>) of part '<part>': <exception>`.
- `NativePartHost.Create` names a prefab module the instance does not have: `[1869] part '<part>': the prefab has N <type> module(s), the instance M; ...`.
  With the fix the run has no such line (run 4). The first case (a resolver null) is what the companion fix removes; the exception case is logged by the first line.

## 2. Ion engine "2 / 2 kN [active] [flamed out]" (cause found: the test craft fed the wrong propellant)

**Measured, not the stock path.** The engine's propellant is not argon in this install. `XenonHallThrusters/NFPropulsionXenonHETs.cfg` (in the
harness `-mods` list) renames the ion's `ArgonGas` propellant to `XenonGas`. The engine's thruster mix was `XenonGas=0/0` (no xenon in any tank); the
argon tank under it held 18,270 kg of `ArgonGas` that the engine never draws. `IsGroupLive` correctly reports the engine starved, and the stand-in reads
that as flamed out. The electric-charge path is not the cause: the EC mix entry is pool-based (`ElectricChargePerKg`, `EcRequiredForStep`), and the pool
was 12,009 of 12,010.

**Change (harness, `EditorCheck.ModPartFlight.cs`).** The engine's feed tank is the first tank of `PartFlightFeedTanks` (`argon-25-1`, `xenon-25-1`)
that holds one of the engine's own non-EC propellants (read from its `PROPELLANT` nodes), not a fixed argon tank.

**Result (run 11, `-mods-part-flight ionArgon-0625`, xenon-25-1 under it).** Launched; at 0 s "Engine: 2 / 2 kN [active]" (no `[flamed out]`),
`thrusting True`, EC pool 12,005.81 of 12,010 (falling from 12,010 while it thrusts). After the 5 s shutdown press, EC keeps falling slowly
(11,961.40 at 60 s). The xenon tank's amount was not read by the harness, so "xenon falling" is not measured. Argon is not drawn with the mod set
loaded: the engine burns xenon.

## 3. NFE reactor "Reactor has no fuel!", EC 0 (open)

**Measured.**
- SystemHeat's reactor (`ModuleSystemHeatFissionReactor.HandleResourceActivities`) requests `fuelThrottle * Ratio * timeStep` of the input resource with
  `NO_FLOW` and deactivates when the amount back is under 1e-13. The part holds `EnrichedUranium` 10 of 10 in the sim and in the host (run 9:
  `partResources(sim)` and `partRes(host)` agree). The host's `RequestPartResource` is not the cause for the amount.
- The first request is `demand=0` (run 9), and the module dump after it shows `CurrentReactorThrottle=100`, `burnRate=0`. `burnRate` is set from the
  same throttle and ratio, so the throttle or the time step was 0 on that first call, not the fuel.
- A guard that keeps the engine's step above 0 in `EngineRuntime.Tick` (a zero-length tick sets `FixedDeltaTime` to 0) did not change it (run 10: EC 0.00
  of 12,070, one "no fuel" line). The change was reverted; it is not in the branch.
- The harness's button presses (Enable Reactor, then Enable Manual Control with throttle 0) are after the first deactivation.

**Not done.** The first step's throttle (`CalculateGoalThrottle`) or time step is not traced yet. Recorded as an open entry in
`docs/plans/known-bugs.md`.

## Process

- Diagnostics were temporary (`TEMP-1869-DIAG`) and are removed; the committed diff is the three product/harness files above plus this plan and the
  known-bugs entry.
- Runs: 1 to 3 (module log, drop reason), 4 (companion fix: no prefab-mismatch line), 5 to 6 (propellant diagnosis), 7 to 10 (reactor), 11 (ion with xenon).
- The public SystemHeat source (`KSPModStewards/SystemHeat`) was read for the call site only, in `C:/tmp/p1869-src`, removed with the worktree.

## Tests

- Quick tier with `PERIAPSIS_KSP_INSTALL=<install>`: three `Passed!` lines, Failed 0 in each: Data 1,335 of 1,335,
  ModHost.Native 225 of 225, Sim 6,192 of 6,193 (1 skipped).
- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors. `dotnet build Periapsis.sln` with the full branch: no `warning CS`; the
  test project's CS0414 (`SerializedCopyCallbackTests.privateUnmarked`, inherited from plan 1866) is fixed by a read of the field.

## Open

1. Reactor: trace why the first fuel request is 0 (the throttle from `CalculateGoalThrottle` or the step passed to `HandleResourceActivities`), and
   whether the harness should enable the reactor after the first step. Entry in `docs/plans/known-bugs.md`.
2. Ion: the harness does not read xenon amounts; add a readout of the feed tank before the xenon-falling claim is final.
