# 1977: RasterPropMonitor's power read and the B9 subtype on resume

**Status:** done for the two classes below; branch `1977-rpm-power-and-b9-resume`, from `origin/experimental-native-modssupport` (14b3959a). Not pushed.

**Fixes:** the two `known-bugs.md` entries of plan 1975 ("RasterPropMonitor: the cockpit screens read dark in the test" and "ModSetRoundTrip: the B9 subtype is not restored after a resume") are deleted.

## Goal

Plan 1975 left two single-test failures open, each run alone with `PERIAPSIS_MOD_CORPUS` set:

1. `RasterPropMonitorTests.Prop_modules_of_an_internal_space_start_and_run`, line 194: `resourceDepleted` reads True with 100 EC on the cockpit part.
2. `ModSetRoundTripTests.A_career_with_all_sixteen_mods_survives_save_and_resume`, line 157: after a resume the B9 part's subtype reads Structural where MonoPropellant was saved.

## Causes

### 1. RPM reads dark: the claimed vessel is unloaded in the test

RPM's `RPMVesselComputer` does its work only while its vessel is loaded: `NativeWorld.Runs` enables a vessel module when `v.loaded` and `ShouldBeActive()` say so. Plan 1857 (`5e3f1eb7`, 2026-11-20) made a claimed vessel's `loaded` follow its root part (`PeriapsisLoadFollowsRoot`, `PeriapsisRefreshRoot`). The test claims its vessel with `world.VesselFor` (no parts yet, so `loaded` is false), then adds the cockpit part with `vessel.parts.Add(part)` and never refreshes the root. The vessel stays unloaded for the whole run.

Measured in the test before the fix: `vc.enabled` False, `dataUpdateCountdown` stuck at 2 over five ticks, and the screen's `ResourceDataStorage` entry for ElectricCharge at `current` 0 while the vessel's total read 100. Stock RPM takes ElectricCharge as `flowMode = STAGE_PRIORITY_FLOW` (`Squad/Resources/ResourcesGeneric.cfg`), so its amount comes from the stage part set, which is filled only by the vessel computer's module-list update, and that never ran.

After `PeriapsisRefreshRoot()` in the test (as a flight and the bare-part path already do after adding parts): `screen depleted False, first frame True`, exceptions 0, 8 screens.

Fix: the test refreshes the root after adding its part. The product path was right: a flight refreshes the root whenever it changes the part list.

### 2. The B9 subtype: the save cache misses the switch

`NativePartHost.SaveState` (plan 1867, `38a44314`, 2026-11-21) returns the last full save while `PersistentFieldWatch.Unchanged` reports that the persistent fields did not change. A B9 part switch's choice lives in `currentSubtypeIndex`, which is not a persistent field, but the switch's `OnSave` writes `currentSubtype` from it.

Measured: right after `SwitchSubtype("MonoPropellant")` a direct `ModuleB9PartSwitch.Save` writes `currentSubtype = MonoPropellant`, while the captured module state (`TickExternalModules` → `SaveState`, the text the head keeps) still held `currentSubtype = Structural` from the first save. The resumed flight applied that text, so it came back Structural.

Ruled out: the restore by vessel index (`SetExternalModuleStates(k, ...)`) is right here. The part keys are the craft file's own ids (`B9_Aero_HL_Extension_A_300`), stable across loads, and the scanner and heat loop were already restored by the same path. The test passed at plan 1644, before 1867 added the cache.

Fix: `PersistentFieldWatch` also walks `currentSubtypeIndex` of a `ModuleB9PartSwitch` (`SavedWithoutPersisting`), so a switch changes the watched sequence and the next capture is a full save. Only the B9 switch is affected; other modules keep the persistent-field rule.

## Changes

- `modhost/Tests/RasterPropMonitorTests.cs`: `vessel.PeriapsisRefreshRoot()` after the cockpit part is added (plan 1857 contract).
- `modhost/Runtime/PersistentFieldWatch.cs`: `SavedWithoutPersisting` (the B9 switch index is walked with the persistent fields).
- `docs/plans/known-bugs.md`: the two plan 1975 entries deleted.

## Checks

- `PERIAPSIS_MOD_CORPUS=<corpus> dotnet test modhost/Tests --filter "FullyQualifiedName~RasterPropMonitorTests"`: 1 of 1 passed (before: 1 failed, `resourceDepleted` True).
- The same with `FullyQualifiedName~ModSetRoundTripTests`: 1 of 1 passed (before: 1 failed, Structural after resume). Scanner, coverage, heat loop, contract and battery data unchanged in the same run.
- `PersistentFieldWatch` tests run with the round-trip class: all passed (13 of 13 in the combined run).
- Quick tier and build: see the hand-back.

## Not done

- The full modhost suite was not run (per the agent rules; the orchestrator runs it on merge).
- The B9 test classes plan 1976 is on were not touched; this change is confined to the save path (`PersistentFieldWatch`), which those classes also reach through the save and resume.
- MechJeb (plan 1965), the timing class and DMagic were not touched.
