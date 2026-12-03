# Plan 1800: SCANsat's map windows from the toolbar (second pass)

**Status:** partly done (see Outcome). **Branch:** `mod-scansat-map-2` (from `experimental-native-modssupport` at c1374c6b), squashed into `experimental-native-modssupport`. Never `main`.
**Builds on:** 1798 (the visual map's colour; the toolbar strip opens, its toggles open nothing).

## Goal

The player presses SCANsat's toolbar map toggle in a flight and the big map draws with the body map and the scanned coverage. Fixed generically: no mod name in core.

## Cause so far (measured)

1. The toolbar strip's setup throws `NullReferenceException` in `SCANappLauncher.get_ZoomMap` (once per open, logged by the host). Setup stops before the strip's toggles get their listeners, so a click on a toggle is taken by the GUI (`LastInputTaken` names it) and nothing else happens. Why the getter dereferences null is not found: the getter's own fields (the launcher's `SCANappLauncherButton`, `_inMenu`, `_sticky`, `_hovering`, `uiElement`, `instance`) do not include a zoom map, so the null is a reference the getter reads from elsewhere [P].
2. The controller (`SCANcontroller`, scene component) holds `_mainMap` but not `_bigMap`, `_zoomMap`, `_instruments`, `_overlay`, `_settings` (all null, before and after the toolbar click). `bigMapBodyPQS`, `zoomMapBodyPQS`, `zoomMapBodyVisual`, `bigMapBodyScaledSpace`, `zoomMapBodyScaledSpace` and `landingTarget` are null; `bigMapBodyVisual` is set.
3. The prefabs are there. The bundle `GameData/SCANsat/Resources/scan_prefabs.scan` (UnityFS, 2019.4.18f1) loads without a warning, and `SCAN_UI_Loader` holds `_mainMapPrefab`, `_bigMapPrefab`, `_zoomMapPrefab` and `loadedPrefabs` (set), with `prefabsLoaded` set. So the prefab load is not the cause.
4. The map-open methods are not on `SCANcontroller` (its declared methods list has no `Open*`; the list shows `getVisualMapTexture`, `loadPQS`, `LoadVisualMapTexture`, `OnGUI`, `Start`, and the sensor and scan methods). A call to `OpenBigMap` on the controller and on its launcher (the `appLauncher` field) found no parameterless or single-`bool` overload and was not made. Where `OpenBigMap` lives is not found.

## Change

- `modhost/Stubs/UnityEngine.CoreModule/RectTransform.cs`: a runtime listener (`AddListener`) on `UnityEvent` and `UnityEvent<T0..T2>` runs through `EngineRuntime.Guard` (`CallListener`). An exception is logged as an exception (grouped and capped by the engine runtime's existing per-site count), and the listeners after it still run, as the engine runs them. Before, the exception escaped the event unlogged. Button clicks (`Button.onClick`) are a `UnityEvent`, so they are covered too.
- `modhost/Tests/UnityEventListenerTests.cs` (new, quick tier, 2 tests): a throwing listener is logged and the next one still runs (no argument; one argument).
- `modhost/Stubs/UnityEngine.AssetBundleModule/AssetBundle.cs`: a bundle path that does not exist is logged as a warning with the path (the engine returns null silently), and a named asset the bundle does not hold is logged once per name with the first names it does hold.
- `modhost/Runtime/NativeModuleProvider.cs`: `DescribeComponents(typeName, followField)` (harness diagnostic: a scene component's fields, statics included, as set or null, and optionally one field's value described the same way).
- `godot/Scripts/Harness/Flight/ScansatFlightCheck.cs`: at 8 s (`ToolbarMapAt`) the first toolbar toggle is clicked through the GUI input path (`GuiInput`, Click), the controller, the loader and the big map's component are described before and after the click, and the taken and dropped keys are logged.
- `sim/Docs/ModCompatibilityNotes.cs`: the SCANsat row is `WorksWithGaps`: the coverage, saves and readers work; the map windows from the toolbar do not open in a flight.

## Outcome

Run: `-harness scansat-flight -install C:/tmp/scm2-modtest -mods SCANsat,KerbalEngineer -craft <scanner craft> -site orbit -orbit-alt 100000 --max-fps 30`. The mod copy is `C:\tmp\scm2-modtest` (robocopy of KSP-modtest without `registry.locked`, plus the reference `PartDatabase.cfg`). The craft is a stock mk1 pod with a `scansat-radar-poseidon-3b-1` part (the scenario looks for a `scansat-radar*` part for the module; `SCANsat_Scanner` did not match). Run `run13`.

| Check | Before (1798) | After (1800, run13) |
|---|---|---|
| Listener exceptions logged | not logged | the new guard logs each one (none occurred in the run) |
| Toolbar toggle click | not done | taken by the GUI (`Canvas:SCAN_Toolbar/0`), no map opens |
| `_bigMap`, `_zoomMap` after the click | null | null |
| Toolbar setup NRE in `get_ZoomMap` | once per open | once per open (unchanged) |
| Map picture | toolbar strip only | toolbar strip only, no map, no coverage |
| Scan state at the map picture | scanning True | scanning True |

Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): ModHost.Native 113 of 113 (2 new), Data 1320 of 1320, Sim 6187 of 6188 (1 skipped, install tier). `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.

Pictures (in `C:\tmp\scm2-shots`): `scansat-flight-map.png` (40 s: the strip at the top right with six empty toggles, no map), `scansat-flight-engineer.png` (46 s), log `scansat-flight-run13.log`.

## Not done (open)

- The toolbar's setup throws before the strip's toggles get listeners (plan 1800 cause 1). Next step: find what `SCANappLauncher.get_ZoomMap` reads that is null (its IL, or a harness dump of the object it reads), and what our stand-in returns for it. The strip's listeners must exist before a click can do anything.
- Where SCANsat's `OpenBigMap` (and `OpenZoomMap`, `OpenMainMap`, `OpenInstruments`) is declared is not found. It is not a method of `SCANcontroller` or, by name with 0 or 1 `bool` arguments, of the launcher.
- Tool rail clipped at the bottom edge at 1152x648 (plan 1795's note, unchanged).
