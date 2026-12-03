# Plan 2018: ModuleManager counts as present; ReStock's install check finds its folder (issue 19)

**Status:** done on branch `2018-mm-dependency` (not pushed). Experimental mod branch only.

## Problem

Owner's log from the native mod host (GitHub issue 19, a full mod list):

1. `KSPCommunityFixes.dll: not loaded: it needs ModuleManager, which is not installed`, then `ROUtils.dll` needs KSPCommunityFixes and
   `ProceduralParts.dll` needs ROUtils. Also `FerramAerospaceResearch.dll` needs KSPCommunityFixes (the same chain, not in the issue).
2. `Scale_Sanitizer.dll: not loaded: it needs KSPe.UI, which is not installed`.
3. `[Restock] Error checking install location - could not find assembly url directory: ReStock/Plugins`.
4. `[Restock] No files found matching url Squad/...`.

## Causes

1. **ModuleManager (fixed).** The host presents ModuleManager itself: `AssemblyLoader.loadedAssemblies` lists it from the install's
   `ModuleManager*.dll` (`PresentedModuleManager`, plan 1789), so mods see it. The dependency check (`NativeModLoader.MissingDependencies`,
   plan 1635) only counted the DLLs of the enabled folders. A player's list that does not name the patcher's file (the owner's case) held
   back KSPCommunityFixes, and with it ROUtils, ProceduralParts and FerramAerospaceResearch. Measured: `ModuleManager.4.2.3.dll` is in
   `GameData` of the install with assembly name `ModuleManager` 4.2.3.0.
2. **KSPe.UI (no fix: correct).** No DLL of the install defines the assembly `KSPe.UI` (checked by assembly name of every DLL under
   `GameData`, metadata only). `KSPe.Light.Recall`, `KSPe.Light.TweakScale` and the other KSPe copies reference it; none ships it. Scale_Sanitizer
   (in `PluginData`) is held back as it should be.
3. **ReStock install check (fixed).** ReStock's `InstallChecker` takes the first child of the database root typed `GameData` and walks its url
   (`ReStock/Plugins`) from there. The root's first such child is the ModuleManager patch marker (plan 1631), which listed only the `Squad*`
   folders (plan 1653). ReStock found no `ReStock` folder there. Fixed: the marker lists every folder of the root (still no parsed configs).
4. **ReStock "No files found" (normal, no fix).** ReStock's blacklist names stock urls of the 1.x install: `Squad/Parts/Engine/liquidEngineMainsail/...`,
   `solidBoosterRT-10`, `liquidEngineLV-909`, `dockingPort/model000.dds`, `zDeprecated/...`. This install has the `_v2` folders
   (`liquidEngineMainsail_v2`, `liquidEngineLV-909_v2`) and `zDeprecated/*_v1`, and no such files. Lines are the files it removes that are not there.
   After fix 3 the check runs in a second load pass as well, so each of the 11 misses is logged twice (22 lines); still 11 distinct urls.

## Change

- `modhost/Runtime/NativeModLoader.cs`: `PresentedAssemblyNames(gameData)` (ModuleManager when the install's GameData holds a
  `ModuleManager*.dll` with that assembly name); `MissingDependencies(dlls, presentNames)` counts those names as present. `Load` passes the install's
  own GameData (not the protected overlay, which holds only the enabled folders).
- `modhost/Stubs/Assembly-CSharp/Loader.cs`: the patch marker's children are every folder of the root (plan 2018 comment); `PresentedModuleManager`
  reads the patcher's file from the install when the mods' GameData (an overlay in a harness run) has none.
- `modhost/Tests/ModDependencyPresenceTests.cs`: presented names (none without the file; not an assembly is not presented); the database root's
  first GameData child finds `ReStock/Plugins` and `Squad`; with the corpus (`PERIAPSIS_MOD_CORPUS`) KSPCommunityFixes is held back without the
  presented name and not with it.

## Counts (`-harness boot`, `-pick-install KSP-modtest`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` = `-mods`)

Two lists: the full standard list of `modhost/README.md` (`ModuleManager.4.2.3.dll` named), and the same list without that file (the owner's case).
Counts are lines in the run's `godot.log`.

| Line | Full list, before (r0) | Full list, after (r7) | No ModuleManager file, before (r1) | No ModuleManager file, after (r6) |
|---|---|---|---|---|
| `not loaded: it needs` (all) | 6 | 6 | 10 | 6 |
| of which ModuleManager (KSPCommunityFixes) | 0 | 0 | 1 | 0 |
| of which KSPCommunityFixes (ROUtils, FerramAerospaceResearch) | 0 | 0 | 3 | 0 |
| of which ROUtils (ProceduralParts) | 0 | 0 | 1 | 0 |
| of which KSPe.UI (Scale_Sanitizer) | 1 | 1 | 1 | 1 |
| of which a mod not installed (RemoteTech, KerbalKonstructs, BurstPQS, TestFlightCore, Waterfall) | 5 | 5 | 5 | 5 |
| `[Restock] Error checking install location` | 1 | 0 | 1 | 0 |
| `[Restock] No files found matching url` | 11 | 22 (11 urls, each twice) | 11 | 22 (11 urls, each twice) |
| Boot scenario passed | yes | yes | yes | yes |

Other `not loaded` lines (`Scale_Redist` stand-in, duplicate `KSPBurst.zRetooled`) are unchanged.

Intermediate runs on the way (same boot, not the final code): r2 and r3 (before the last two changes below, where the host's presence was read from the
overlay) showed the ModuleManager case still held back in r3, which is what the last change fixed (r4a, r5a, then r6 and r7 on the final build).

**What the three mods hit next.** With the chain loaded (r6, r7) KSPCommunityFixes, ROUtils and ProceduralParts log nothing of their own. The remaining
messages are the same as the full-list baseline (r0, where the patcher's file was listed and the chain already loaded): KSPBurst's Burst compiler
exception, FerramAerospaceResearch's `CountPixels` asset (not in the bundle this install has), KerbalEngineer's asset bundles at serialized version
15 (the reader handles 17 to 21), KSPTextureLoader's debug menu, B9TankSettings' existing tank types, Kopernicus's "No main menu object!", ShadowMan's
instance check. All are host-side gaps of other mods, recorded here, not fixed in this plan.

## Tests

- Targeted: `ModDependencyPresenceTests`, `PluginDataDllsTests`, `ModuleManagerLoaderTests`, `ModWriteOverlayHarnessTests` (24 passed, with
  `PERIAPSIS_MOD_CORPUS` set to the read-only install).
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Not done

- ReStock's duplicate pass (the second "No files found" set) is not deduplicated: it is ReStock's own second check, and the lines are correct.
- The README's standard-list line says 58 folders and 2 DLL files (60 entries); the list there has 59 entries. Not changed here.
