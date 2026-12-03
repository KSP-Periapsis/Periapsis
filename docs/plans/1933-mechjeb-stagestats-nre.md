# 1933: MechJeb StageStats NullReferenceException (not reproduced; open)

Branch `1933-mechjeb-stagestats-nre`, from `origin/experimental-native-modssupport` (4b8b1f63). Findings only, no code change. Not pushed.

## Problem

MechJeb logs NullReferenceExceptions from `MechJebModuleCustomInfoWindow.DrawGUI` -> `MechJebModuleStageStats.RunSimulation`, seen
intermittently (plan 1923's first sample, 3 times; plan 1930's map/ascent run, 2 times).

## IL of the suspect (from metadata, `docs/analysis-tools/modil`, not decompiled)

`RunSimulation` (685 bytes). The NRE candidates are the field and call reads that dereference a value that can be null:

- Flight path (`LoadedSceneIsEditor` false): `ComputerModule.get_Vessel()` then `Vessel.get_mainBody` (0x0013-0x0018); then `CelestialBody.atmosphere`
  (0x0043) on that body. A null `Vessel` or a null `mainBody` faults there.
- `Vessel.staticPressurekPa`, `Vessel.atmDensity`, `Vessel.mach` reads (0x003B, 0x0077, 0x00B7), each on `get_Vessel()`.
- Vessel build: `Vessel.parts` is taken into `SimVesselManager.Build` (0x0104-0x0119); the `vessel`/`ship` object is passed as is.
- `VesselState` reads (`time`, `orbitalPosition`, `orbitalVelocity`, `forward`) from `ComputerModule.get_VesselState()` (0x01AB-0x01E6, and the atmo
  copy at 0x0244-0x027E). A null `VesselState` faults there.
- Editor path: `EditorBody` (0x0020) and `EditorLogic.fetch.ship` (0x00F4-0x00FE).

The stand-in `Vessel.mainBody` is `Body` (`modhost/Stubs/Assembly-CSharp/World.cs`, around line 1207): null until set. Which read is the null is
not established: the fault site (`PERIAPSIS_FAULT_SITES=1`) names the innermost frame and IL offset, and no run in this plan produced one.

## Runs (`C:/tmp/p1933-runs`, deleted at the end; one run at a time)

Build: `dotnet build godot/Periapsis.Godot.csproj` in the worktree, 0 warnings, 0 errors. Mod list: plan 1891 (55 entries). Install `KSP-modtest` (read only).
`PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods` the same list, `PERIAPSIS_FAULT_SITES=1`, `PERIAPSIS_HARNESS_STALL_S=600`,
`--max-fps 30 --audio-driver Dummy --log-file <run>/godot.log`, fresh `-saves` and `-content-settings`.

| Run | Scenario | Result | StageStats lines | NullReferenceException lines | Other mod exceptions |
|---|---|---|---|---|---|
| map1 | `-harness map -site orbit` | exit 0, `harness-map.json` written, `modExceptions.total` 0 | 0 | 0 | 0 |
| ascent1 | `editor-part-mods -mods-flight-computers -mods-autopilot ascent -ascent-until 12400` | reached UT 12402 and orbit (ap 80,152 m, pe 79,445 m); scenario **FAILED: the report could not be written** (its `out` folder was gone at the end, so `harness-editor-part-mods.json` is absent and the mod-exception digest is unavailable) | 0 | 0 | 16 `FuelFlowSimulation hit max steps of 100 steps` (MechJebLib, `SimulateStage`) |

The ascent reached orbit, but the 0-mod-exception condition is **not met**: the 16 `FuelFlowSimulation` exceptions are a different site (MechJebLib's
max-step guard), not the StageStats NRE, and need their own plan. The missing `out` folder is not explained by the run.

An earlier read of this run ("UT 12034, no shutdown marker") was wrong: the log was still growing, so the run was alive.

Not done: a third run (the plan's "0 StageStats sites in 3 runs"); the 0-mod-exception ascent check; the quick test tier and any targeted test
(no fix, so no test to write); the `godot/` and `modhost/` warning checks beyond the godot build.

## Open

- Reproduce with `PERIAPSIS_FAULT_SITES=1` and read the innermost frame and IL offset from the log. The ascent run reached its end but wrote no report.
- Check plan 1928's light prefab against `StageStats`: `StageStats` reads the vessel and its parts, not a prefab, so a prefab with no modules is not the
  read it does in `RunSimulation`; confirm this from the fault site, not from the IL alone.
- The `FuelFlowSimulation hit max steps` exceptions (ascent1) belong to a separate plan.
