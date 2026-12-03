# 1917: the MechJeb full-ascent run's mod exceptions (43 to 23, no new sites)

Branch `1917-ascent-mod-exceptions`, from `origin/experimental-native-modssupport` (970dc586). Committed locally, not pushed.

## Goal

Plan 1909's full ascent reaches orbit, but its own check ("no mod exception") fails. Group the exceptions by site, find the cause of each
group in the stand-ins, fix what can be fixed, and bring the count down with no new site.

## The run that carries the check

The check is in the autopilot scenario, not in `-harness ascent`: `editor-part-mods -mods-flight-computers -mods-autopilot ascent`
(`EditorCheck.FlightComputers.cs` line 189, `EditorCheck.AutopilotAscent.cs`). `-harness ascent` (player inputs) has no mod-exception check and
ignores `-ascent-until` (only the autopilot scenario reads it). Command, with `<install>` the read-only reference install (`KSP-modtest`),
`<runs>` the run folder and `<list>` the 60-entry mod list of plan 1891:

```
godot.windows.editor.double.x86_64.llvm.mono.console.exe --path godot --log-file <runs>/<run>/out/godot.log --max-fps 30 --audio-driver Dummy --
  -harness editor-part-mods -mods-flight-computers -mods-autopilot ascent -craft "<install>/Ships/VAB/Kerbal X.craft" -install <install>
  -out <runs>/<run>/out -saves <runs>/<run>/saves -content-settings <runs>/<run>/content.json -mod-log info -ascent-until 12400 -mods <list>
```

with `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS=<list>`. `-craft` is needed: without it the first attempt stopped on the editor
watchdog ("no frame of the scenario for 104 s", the body loading in the hub) and the retry with `-craft` passed that point.

## Before and after

| Run | Code | Exceptions (check) | Apoapsis | Periapsis | Orbit |
|---|---|---|---|---|---|
| base (`origin` tip 970dc586) | as pushed | 43 | 80,117 m | 79,441 m | closed (pe above 70 km) |
| after3 (this branch) | three changes below | 23 | 80,086 m | 79,385 m | closed |

Apsides are the flight's last sample (`harness-editor-part-mods.json`, `apoapsisMetres` and `periapsisMetres`, the autopilot's end). Both runs
end above the 70 km atmosphere with the orbit held, so the ascent still ends in a closed orbit. The harness check still fails with 23 (the scenario
needs zero); the count in the failure line is the one in `modExceptions`.

Site table (digest groups, `exceptionGroups`, the count at the check):

| Group (type at site) | Before | After | Fault site (IL, from `PERIAPSIS_FAULT_SITES=1`) | Cause, in the stand-in or the mod |
|---|---|---|---|---|
| FAR `FARPartGeometry.GeometryPartModule.SetupICrossSectionAdjusters`, NRE | 20 | 0 | `call EditorLogic.get_RootPart` (+7), the dereference after it | Fixed. A throwaway editor part (`NativeModuleProvider.WithEditorPart`) started its modules while the craft had no parts, so `EditorLogic.RootPart` was null. See change 1. |
| TweakScale `TweakScale.SetupFromConfig`, NRE | 17 | 17 | `+44`, in the `Scaletype==null` branch (`part.name` near `PartModule.get_part`) | Open. The module's own `part` reads null in its awake path and `ScaleType` is null (plan 1828's open problem). See "Open". |
| Kopernicus `RuntimeUtility.StarLightSwitcher` lambda (`GameScenes` event), NRE | 3 | 3 | `call StarComponent.SetAsActive` (+5) on `StarLightSwitcher.HomeStar` | Open. `HomeStar` is null when the scene event fires. |
| Kopernicus `ShadowMan.Init`, NRE | 2 | 2 | `+50`, near `ShadowMan.scaledSpaceCamera` and `Component.get_gameObject` | Open. The stock camera "Camera ScaledSpace" (plan 1845, `StockSystemPrefab.MakeStockCameras`) is not what `ShadowMan` finds. |
| KSPCommunityFixes `HasModuleImplementingFast`, NRE | 1 | 1 | `+0`, `Part.cachedModules` on a null `part` | Open. Plan 1857 fixed the FAR vessel-root case; this one is not traced. |
| MechJeb `MechJebModuleNodeExecutor` / `MechJebModuleStageStats.RunSimulation` (new) | 0 | 0 | | Appeared in one trial (below); not in the final code. |

Total: 43 to 23 (the check's count; the sampler's last value was 44 and 24, the same groups plus one late entry).

## Changes kept

1. **`modhost/Stubs/Assembly-CSharp/Loader.cs` (`EditorLogic.RootPart`) and `modhost/Runtime/NativeModuleProvider.cs` (`WithEditorPart`).**
   A throwaway editor part (the palette's and the option probes' `WithEditorPart`) is made, and its modules start (`UpdateModules`), while the
   craft's parts list is still empty. FAR's `SetupICrossSectionAdjusters` reads `EditorLogic.RootPart` then and dereferences null. The stand-in now
   answers with the part being made (the last of the vessel's parts list, `EditorLogic.CreatingParts`) while that list is empty, and clears it
   when the throwaway is done. The original's root is the craft's root; with no craft there is no root in the original either, so this is a
   stand-in choice, labelled [H]. The 20 FAR exceptions went to 0 in `after3`, with no new group.
2. **`modhost/Runtime/NativeModuleProvider.cs` (`FaultSite`) and `modhost/Runtime/ModLogDigest.cs` (`IsLayerAssembly`).** Diagnostic only, under
   `PERIAPSIS_FAULT_SITES=1`: the fault site is the innermost frame of any mod's assembly (it was the KIS assembly only), with the faulting
   instruction and the member tokens near it. The check's count does not change. `IsLayerAssembly` becomes internal for it.

## Tried and reverted

- **`Part.AddModule(string, bool)` builds its module with `AddComponentWithPart`** (the module's part is known before its awake; the other
  `AddModule` overload already does this). Found while reading how a B9 part adds TweakScale's module. It did not change the TweakScale count (17
  before and after), so it was not kept. It is still a real gap: a module added through the string overload wakes with a null `part`.
- **`EditorLogic.RootPart` fallback in `SupplyEditorCraft`** (the craft's own parts list being built). The FAR exceptions were not there, so it
  changed nothing for the count. Reverted.
- With both of the reverted edits in one trial, a new site appeared (MechJeb's node executor and stage stats, one exception). It was not in the
  base run and is not in the final code.

## Open (next steps, each with its fault site)

- **TweakScale, 17.** The fault is in `SetupFromConfig`'s `Scaletype==null` branch, where the module's `part` is read (`PartModule.get_part`
  near the fault). The mod's `scaleType` is null before that, which is plan 1828's open problem. Next: a try/catch probe around each statement
  of `SetupFromConfig` in a copy of the mod's DLL (not in the stand-in), as plan 1828 proposed, or read which `ScaleType` the prefab's
  TweakScale module holds at its awake (the prefab path wakes modules, `NativeWorld.PrefabOf`).
- **Kopernicus `StarLightSwitcher`, 3, and `ShadowMan.Init`, 2.** Both are star and camera setup for the scene events (the stand-ins of plans
  1845, 1861). The fault sites name the field (`HomeStar`, `scaledSpaceCamera`); the next step is which object the mod's own `Start` finds
  for each.
- **`HasModuleImplementingFast`, 1.** A part with a null `part` reaches `cachedModules`; the caller is not identified (the trace has no mod frame above it).

## Notes for the next run

- The harness watchdog (`EditorCheck.StallSeconds`, 90 s) ends the editor scenario while Kopernicus loads the bodies in the hub. It passed on
  the second attempt, so a slow machine can fail the run without a code fault.
- `-harness ascent` (player inputs) reaches the same numbers (apoapsis 116,347 m, periapsis 73,199 m, UT 13,937) with 4 TweakScale exceptions and
  no check. It is not the MechJeb run.
- A Godot process held `godot/.godot/mono/temp/bin/Debug/Periapsis.Mod.AlarmClock.dll` for part of the session, which failed the build's copy
  step (the build then produces no `Periapsis.Godot.dll`, and the run exits at once with "Cannot instantiate C# script"). Rebuilding after it
  exited fixed it.

## Verification

- `dotnet build Periapsis.sln --no-incremental`, `sim/Periapsis.Sim.csproj --no-incremental`, `modhost/Runtime/Periapsis.ModHost.Native.csproj --no-incremental`
  and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier, `dotnet test Periapsis.sln --no-build --filter "Tier!=Install&Tier!=Slow"` with `PERIAPSIS_KSP_INSTALL` set to the workshop's
  reference install: `Periapsis.ModHost.Native.Tests` 332 passed, 7 skipped, 0 failed (of 339); `Periapsis.Data.Tests` 1335 passed (of 1335);
  `Periapsis.Sim.Tests` 6196 passed, 1 skipped, 0 failed (of 6197). Three `Passed!` lines.
- Targeted: the harness scenario above, base and after3, as the table.
- No new source files (no licence header needed); the changed files already carry theirs.
