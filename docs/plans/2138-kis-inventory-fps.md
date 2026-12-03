# 2138: flight frame rate while a KIS container window is open

**Status:** cause measured; the per-icon cost is fixed (the world snapshot); the object left behind is a mod-owned light that is created once and is not a leak, so it is not destroyed. The owner's report that the rate stayed at about 15 fps after closing was **not reproduced** here (see "Not reproduced").

## Problem (owner, all mods on)

Flight holds 55 to 60 fps until KIS is used. Opening one KIS inventory window drops it to about 15 fps. Closing the window did not bring it back.

## Reproduction

- Save: a copy of the owner's quicksave (`modtest`, copied to a temp `-saves` root; the owner's folder was not loaded or written).
- Install: `KSP-modtest` (read-only), all 96 GameData mod folders loaded with `-mods`.
- Container: the SEQ-9 (`cargoContainer`), opened with its own part-window button event (`ToggleInventoryEvent`, through `KisFlightOpenWindow` / `KisFlightCloseWindow`), three open/close cycles.
- Harness: `-harness loaded-idle -cycle-container -cycles 3 -idle-seconds 15`, `PERIAPSIS_FRAME_PROF=1`, vsync off (set by the scenario), no `--max-fps`, `--audio-driver Dummy`, background. Phases: closed, open, closed, ... Each phase keeps its own wall times, profile scopes, raster renders and object counts (`loaded-idle.json`, `phases`).
- Machine: shared with other agents, so the absolute level moves between runs (closed phases between 10.4 and 12.4 ms). Compare the phases within one run, and the scopes, not the total.

## Causes (measured)

1. **Each icon render scanned the whole world.** `CameraRaster.RenderCore` copied the stand-in world's object list and walked every object and its components, for every render. A container window draws one icon per item, and the icon renders run from the window's draw pass. Per open phase (15 s) the icons cost 2.1 s of raster time (about 2.2 ms per frame) with zero draws, so the cost is the scan, not the drawing.
2. The same open phase raised `mod KIS OnGUI` from 0.0015 to 2.2 ms per frame, `np.gui` from 0.2 to 2.5 ms and `ext.whole-step` from 1.2 to 3.6 ms. All of this is the window being open.

## Fix

`CameraRaster.WorldFor()` (modhost/Stubs/UnityEngine.CoreModule/CameraRaster.cs): one snapshot of the world's mesh renderers (with their objects, in the world's order) and lights, rebuilt only when its key changes: the object count, `GameObject.ComponentVersion`, `GameObject.ActiveVersion`, `Transform.ParentVersion`, `Renderer.PeriapsisVersion`. Each render still tests what can change between renders itself: the layer, the enabled flag, destruction and activity. The per-camera culling is unchanged.

- Pixel identity: `CameraRasterTests.A_world_snapshot_shared_by_several_pictures_draws_what_a_fresh_scan_draws` renders three targets through a sequence (a model moves, one appears, one is switched off, one changes layer) with the cache on and off (`CameraRaster.WorldCache`) and compares every picture element by element. Passes.

## Results

Per phase, same harness and same three cycles. `before` = branch base (8ccc9bb7 plus the cycle harness); `after` = with the snapshot. Frame times are wall ms per frame, means over the phase. Scope values are ms per frame.

| phase | mean ms before | mean ms after | mod KIS OnGUI before -> after | np.gui before -> after | ext.whole-step before -> after | raster ms per phase before -> after |
|---|---|---|---|---|---|---|
| closed-0 | 12.26 | 11.16 | 0.0015 -> 0.0012 | 0.21 -> 0.17 | 1.16 -> 0.97 | 0 -> 0 |
| open-1 | 14.45 | 13.18 | 2.22 -> 0.61 | 2.48 -> 0.82 | 3.51 -> 1.81 | 2152 -> 558 |
| closed-1 | 12.00 | 12.11 | 0.0016 -> 0.0016 | 0.19 -> 0.20 | 1.07 -> 1.08 | 0 -> 0 |
| open-2 | 13.77 | 11.74 | 2.08 -> 0.49 | 2.31 -> 0.64 | 3.26 -> 1.45 | 2121 -> 501 |
| closed-2 | 12.16 | 12.47 | 0.0016 -> 0.0019 | 0.20 -> 0.23 | 1.08 -> 1.18 | 0 -> 0 |
| open-3 | 13.26 | 10.73 | 1.88 -> 0.41 | 2.10 -> 0.55 | 3.00 -> 1.27 | 1993 -> 455 |
| closed-3 | 12.38 | 10.39 | 0.0016 -> 0.0011 | 0.23 -> 0.15 | 1.17 -> 0.83 | 0 -> 0 |

The closed phases are the baseline in both runs (every scope within noise, no raster renders, `mod KIS OnGUI` at 0.002 ms). Nothing runs per frame after the container window closes: no raster renders, no KIS OnGUI, no extra GUI scope. The closed-phase frame time is not lower after close than before the first open in this run.

Per open, the world is rebuilt about eight times (`worldBuilds` 9 after the first open, 17 after the second, 25 after the third): the key changes between icon renders because KIS creates and activates models as it draws. That is still one scan per icon instead of the earlier per-icon scan of the whole world; a key that ignores those changes would need a per-frame build instead, and is left for a later plan.

## Object count and the object left behind

`engineObjects` goes 3081 (closed) to 3123 (open) to 3082 (closed), every cycle. The difference is:

- Open: `model` +8, `icon` +8, `KIS_concretepylon` +6 and the other KIS and ReStock items; `KASCamItem2..16` (8 items, one per icon) are all destroyed on close.
- Left behind: one `KASLight` (a root object with a `Transform` and a `Light`, activeSelf true, not in the destroy queue). It appears on the first open and stays at one through every later open and close, so it does not grow per open. It belongs to KAS's DLL, so the host does not destroy it (destroying a mod's light would change the mod's behaviour, and no growth was measured). Not changed.

## Not reproduced

- The owner's report: about 15 fps that does not return after close. Here the frame times after close are at the baseline, and no per-frame work remains. While open, before the fix, the window added about 2.2 ms per frame of KIS GUI work and about 2.3 ms of mod step work on this machine; the fix removes about 1.5 ms of the GUI part and about 1.5 ms of the step part.
- The likely difference: the owner's container was loaded with more work (more items, more mod windows open, or a different machine). A reproduction with the owner's own inventory state would settle it; that needs the owner's save point, which is not what we used.

## Tests

- `modhost/Tests/Periapsis.ModHost.Native.Tests.csproj`: `CameraRasterTests` (13 tests, all pass, including the new snapshot test). ModHost native suite (quick tier) 644 passed, 8 skipped, 0 failed.
- Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: Data 1395 passed, Sim 6342 passed (1 skipped), ModHost native 644 passed (8 skipped), 0 failed.
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Harness changes

- `-cycle-backpack` and `-cycle-container` (with `-cycles N`): phased open/close runs of `loaded-idle`, the container through its own part-button event, the backpack through Tab (held 0.3 s). Each phase reports wall times, profile scopes, raster renders and milliseconds, the registry counts (renderers, cameras, engine objects, world builds), the object-name census, the destroy queue and the KAS lights left behind.
- Vsync off for the run (`DisplayServer.WindowSetVsyncMode(Disabled)`).
- `NativeModuleProvider`: `RegistryCounts`, `ObjectNameCounts`, `LeftoverDetail`, `KisFlightContainerIds`.
- `EngineRuntime.PendingDestroy` (diagnostic).

## Files

- `modhost/Stubs/UnityEngine.CoreModule/CameraRaster.cs` (world snapshot, `WorldCache`, `CameraRasterWorldBuilds`)
- `modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs` (`PendingDestroy`)
- `modhost/Runtime/NativeModuleProvider.cs`, `modhost/Runtime/NativeModuleProvider.KisFlight.cs` (diagnostics)
- `modhost/Tests/CameraRasterTests.cs` (snapshot test)
- `godot/Scripts/Harness/Flight/LoadedIdleCheck.cs` (phases)
- `docs/plans/2138-kis-inventory-fps.md`
